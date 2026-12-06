using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tray;

/// <summary>Reparto de los íconos en la barra y en el desplegable: posiciones (índices en la lista de entrada) de cada grupo, en orden de dibujo.</summary>
public sealed record TraySplit(IReadOnlyList<int> Bar, IReadOnlyList<int> Flyout);

/// <summary>
/// Dónde va cada ícono de la bandeja. ZeroBar manda sobre Windows 11 por arrastre: lo que el usuario puso en la barra o sacó de ella
/// (<see cref="TraySettings"/>) gana; lo que nunca arrastró sigue a Windows (<c>IsPromoted</c> del registro). Todo puro; las claves
/// identifican al ícono entre sesiones (<see cref="Key"/>).
/// </summary>
public static class TrayPlacement
{
    /// <summary>
    /// Clave estable de un ícono: <c>guid:&lt;GUID&gt;</c> si la app lo registró con GUID; si no <c>path:&lt;ruta normalizada&gt;</c> (en
    /// minúsculas; varios íconos de un mismo ejecutable comparten clave y se mueven juntos). "" si no hay ni GUID ni ruta: ese ícono no
    /// se puede mover.
    /// </summary>
    public static string Key(Guid guid, string? path)
    {
        if (guid != Guid.Empty) return "guid:" + guid.ToString("D").ToLowerInvariant();
        string normalized = TrayPaths.Normalize(path, static _ => null);
        return normalized.Length == 0 ? "" : "path:" + normalized.ToLowerInvariant();
    }

    /// <summary>
    /// Reparte los íconos. A la barra van los de clave en <see cref="TraySettings.Shown"/> y los promovidos por Windows que el usuario
    /// no sacó (<see cref="TraySettings.Hidden"/>). Orden de la barra: primero los de Shown, por su posición en la lista, y después el
    /// resto en el orden de entrada. Desplegable: primero los de <see cref="TraySettings.FlyoutOrder"/>, por su posición en la lista, y
    /// después el resto en el orden de entrada. Los íconos con la misma clave van juntos (y en su orden
    /// de entrada). Un ícono sin clave nunca está en Shown ni en Hidden: va a la barra solo si Windows lo promueve.
    /// </summary>
    public static TraySplit Split(IReadOnlyList<(string Key, bool RegistryPromoted)> items, TraySettings settings)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(settings);

        var shownPos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in settings.Shown ?? [])
            if (!string.IsNullOrWhiteSpace(key)) shownPos.TryAdd(key.Trim(), shownPos.Count);
        var hidden = new HashSet<string>((settings.Hidden ?? []).Select(k => k?.Trim() ?? ""), StringComparer.OrdinalIgnoreCase);
        var flyoutPos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in settings.FlyoutOrder ?? [])
            if (!string.IsNullOrWhiteSpace(key)) flyoutPos.TryAdd(key.Trim(), flyoutPos.Count);

        var ordered = new List<(int Index, int Pos)>(); // los de Shown, con su posición en Shown
        var rest = new List<int>();                     // promovidos por Windows y no sacados
        var flyoutOrdered = new List<(int Index, int Pos)>(); // los de FlyoutOrder, con su posición
        var flyoutRest = new List<int>();
        for (int i = 0; i < items.Count; i++)
        {
            string key = (items[i].Key ?? "").Trim();
            if (key.Length > 0 && shownPos.TryGetValue(key, out int pos)) ordered.Add((i, pos));
            else if (items[i].RegistryPromoted && (key.Length == 0 || !hidden.Contains(key))) rest.Add(i);
            else if (key.Length > 0 && flyoutPos.TryGetValue(key, out int fpos)) flyoutOrdered.Add((i, fpos));
            else flyoutRest.Add(i);
        }
        // Estable: List.Sort no lo es, OrderBy sí (las mismas claves quedan en su orden de entrada).
        List<int> bar = [.. ordered.OrderBy(o => o.Pos).Select(o => o.Index), .. rest];
        List<int> flyout = [.. flyoutOrdered.OrderBy(o => o.Pos).Select(o => o.Index), .. flyoutRest];
        return new TraySplit(bar, flyout);
    }

    /// <summary>
    /// Settings con <paramref name="key"/> en la barra en la posición <paramref name="index"/> (también reordena dentro de la barra).
    /// <paramref name="currentBarKeys"/> son las claves de la barra de hoy, una por celda y en su orden; <paramref name="index"/> cuenta
    /// sobre esa lista SIN las celdas de <paramref name="key"/> (se acota a 0..cantidad). Shown queda con toda la barra en orden (sin
    /// repetidas: varias celdas con la misma clave son un solo lugar) y Hidden y FlyoutOrder sin la clave. Una clave vacía no se mueve.
    /// </summary>
    public static TraySettings MoveToBar(TraySettings settings, IReadOnlyList<string> currentBarKeys, string key, int index)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(currentBarKeys);
        key = key?.Trim() ?? "";
        if (key.Length == 0) return settings;

        List<string> shown = currentBarKeys
            .Where(k => !string.IsNullOrWhiteSpace(k) && !string.Equals(k.Trim(), key, StringComparison.OrdinalIgnoreCase))
            .Select(k => k.Trim()).ToList();
        shown.Insert(Math.Clamp(index, 0, shown.Count), key);
        return (settings with
        {
            Shown = shown,
            Hidden = Without(settings.Hidden, key),
            FlyoutOrder = Without(settings.FlyoutOrder, key),
        }).Normalized();
    }

    /// <summary>
    /// Settings con <paramref name="key"/> en el desplegable en la posición <paramref name="index"/> (también reordena dentro del
    /// desplegable): fuera de Shown y en Hidden (va al desplegable aunque Windows la promueva). <paramref name="currentFlyoutKeys"/> son
    /// las claves del desplegable de hoy, una por celda y en su orden; <paramref name="index"/> cuenta sobre esa lista SIN las celdas de
    /// <paramref name="key"/> (se acota a 0..cantidad; <see cref="int.MaxValue"/> = al final). FlyoutOrder queda con todo el desplegable
    /// en orden (sin repetidas ni íconos sin clave). Una clave vacía no se mueve.
    /// </summary>
    public static TraySettings MoveToFlyout(TraySettings settings, IReadOnlyList<string> currentFlyoutKeys, string key, int index)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(currentFlyoutKeys);
        key = key?.Trim() ?? "";
        if (key.Length == 0) return settings;

        // Con las celdas sin clave todavía adentro: el índice las cuenta; se descartan al normalizar.
        List<string> order = currentFlyoutKeys
            .Where(k => !string.Equals(k?.Trim(), key, StringComparison.OrdinalIgnoreCase))
            .Select(k => k?.Trim() ?? "").ToList();
        order.Insert(Math.Clamp(index, 0, order.Count), key);
        return (settings with
        {
            Shown = Without(settings.Shown, key),
            Hidden = [.. settings.Hidden ?? [], key],
            FlyoutOrder = order,
        }).Normalized();
    }

    private static List<string> Without(IReadOnlyList<string>? keys, string key) =>
        (keys ?? []).Where(k => !string.Equals(k?.Trim(), key, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// Hueco (linear, 0..<paramref name="count"/>) del desplegable donde cae un ícono soltado en (<paramref name="x"/>, <paramref name="y"/>),
    /// medidos desde la esquina de la grilla de celdas de <paramref name="cell"/> de lado con <paramref name="columns"/> columnas:
    /// la fila es <c>floor(y / cell)</c> (acotada a las filas que hay) y el hueco dentro de la fila es <see cref="DropIndex"/> con
    /// <paramref name="columns"/>; hueco = fila × columnas + hueco de la fila, acotado a <paramref name="count"/>. Como en
    /// <see cref="DropIndex"/>, vale sobre la grilla completa: <see cref="InsertIndex"/> lo pasa a un índice de <see cref="MoveToFlyout"/>.
    /// </summary>
    public static int FlyoutGap(double x, double y, double cell, int columns, int count)
    {
        count = Math.Max(0, count);
        columns = Math.Max(1, columns);
        if (cell <= 0 || count == 0 || double.IsNaN(y)) return 0;
        int rows = (count + columns - 1) / columns;
        int row = (int)Math.Clamp(Math.Floor(y / cell), 0, rows - 1);
        return Math.Min(row * columns + DropIndex(x, cell, columns), count);
    }

    /// <summary>
    /// Hueco de la barra donde cae un ícono soltado a <paramref name="xFromRowStart"/> (desde el borde izquierdo de la primera celda),
    /// con celdas de <paramref name="cell"/> de ancho: <c>round(x / cell)</c> acotado a 0..<paramref name="count"/>. Hueco 0 = antes de la
    /// primera celda; <paramref name="count"/> = después de la última. <paramref name="count"/> es la cantidad de celdas de la fila tal
    /// como se ve (con la del ícono arrastrado si viene de la barra); para pasarlo a un índice sobre la lista sin las celdas arrastradas,
    /// <see cref="InsertIndex"/>. (Si el llamador ya excluyó el ícono de <paramref name="count"/>, el resultado vale tal cual para <see cref="MoveToBar"/>.)
    /// </summary>
    public static int DropIndex(double xFromRowStart, double cell, int count)
    {
        count = Math.Max(0, count);
        if (cell <= 0 || double.IsNaN(xFromRowStart)) return 0;
        double slot = Math.Round(xFromRowStart / cell, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(slot, 0, count);
    }

    /// <summary>
    /// Pasa un hueco de <see cref="DropIndex"/> (sobre la fila completa <paramref name="barKeys"/>) al índice de <see cref="MoveToBar"/>
    /// (sobre la fila sin las celdas de <paramref name="key"/>): resta las celdas de esa clave que quedan antes del hueco.
    /// </summary>
    public static int InsertIndex(int gap, IReadOnlyList<string> barKeys, string key)
    {
        ArgumentNullException.ThrowIfNull(barKeys);
        gap = Math.Clamp(gap, 0, barKeys.Count);
        int before = 0;
        for (int i = 0; i < gap; i++)
            if (string.Equals(barKeys[i]?.Trim(), key?.Trim(), StringComparison.OrdinalIgnoreCase)) before++;
        return gap - before;
    }
}
