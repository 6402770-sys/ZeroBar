namespace ZeroBar.Core.Tasks;

/// <summary>
/// Operaciones puras sobre la lista de fijadas (siempre devuelven una lista nueva): normalizar, fijar, desfijar y reordenar, y el
/// índice de destino al arrastrar una fijada.
/// </summary>
public static class PinList
{
    /// <summary>Identidad de una fijada para no repetirla: el AUMID si no tiene ruta; si no, la ruta (sin la carpeta de la versión) y los argumentos.</summary>
    public static string IdentityOf(PinnedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        string path = AppIdentity.ExeKey(app.Path);
        if (path.Length > 0) return "path:" + path + "|" + (app.Arguments ?? "").Trim();
        return "aumid:" + (app.AppUserModelId ?? "").Trim().ToLowerInvariant();
    }

    /// <summary>Sin nulls (strings null → ""), sin entradas vacías (ni ruta ni AUMID) y sin repetidas (queda la primera).</summary>
    public static IReadOnlyList<PinnedApp> Normalize(IEnumerable<PinnedApp?>? pins)
    {
        var result = new List<PinnedApp>();
        if (pins is null) return result;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in pins)
        {
            if (p is null) continue;
            var clean = p with
            {
                Name = p.Name?.Trim() ?? "",
                Path = p.Path?.Trim() ?? "",
                Arguments = p.Arguments?.Trim() ?? "",
                AppUserModelId = p.AppUserModelId?.Trim() ?? "",
            };
            if (clean.Path.Length == 0 && clean.AppUserModelId.Length == 0) continue;
            if (seen.Add(IdentityOf(clean))) result.Add(clean);
        }
        return result;
    }

    /// <summary>Agrega al final (o en <paramref name="index"/>); si ya está o no se puede lanzar, devuelve la lista igual.</summary>
    public static IReadOnlyList<PinnedApp> Add(IReadOnlyList<PinnedApp> pins, PinnedApp app, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(app);
        var normalized = Normalize([app]);
        if (normalized.Count == 0) return pins;
        string id = IdentityOf(normalized[0]);
        if (pins.Any(p => IdentityOf(p) == id)) return pins;
        var list = pins.ToList();
        list.Insert(index is int i ? Math.Clamp(i, 0, list.Count) : list.Count, normalized[0]);
        return list;
    }

    public static IReadOnlyList<PinnedApp> RemoveAt(IReadOnlyList<PinnedApp> pins, int index)
    {
        ArgumentNullException.ThrowIfNull(pins);
        if (index < 0 || index >= pins.Count) return pins;
        var list = pins.ToList();
        list.RemoveAt(index);
        return list;
    }

    /// <summary>Mueve la fijada <paramref name="from"/> a la posición <paramref name="to"/> de la lista final.</summary>
    public static IReadOnlyList<PinnedApp> Move(IReadOnlyList<PinnedApp> pins, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(pins);
        if (from < 0 || from >= pins.Count) return pins;
        to = Math.Clamp(to, 0, pins.Count - 1);
        if (from == to) return pins;
        var list = pins.ToList();
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        return list;
    }

    /// <summary>
    /// Al arrastrar una fijada: la posición destino según el centro del botón arrastrado (<paramref name="x"/>, relativo al primer botón)
    /// y el ancho de cada botón. Solo entre las fijadas: no se mezcla con las abiertas sin fijar.
    /// </summary>
    public static int DragTarget(double x, double cellWidth, int pinnedCount)
    {
        if (pinnedCount <= 0 || cellWidth <= 0 || !double.IsFinite(x)) return 0;
        return (int)Math.Clamp(Math.Floor(x / cellWidth), 0, pinnedCount - 1);
    }

    /// <summary>
    /// Al arrastrar una abierta sin fijar (como Windows 11): si el centro (<paramref name="x"/>, relativo al primer botón) cae en la zona
    /// de las fijadas, se fija en <c>Index</c> (la mitad izquierda de una celda inserta antes, la derecha después); si no, es la posición
    /// entre las abiertas.
    /// </summary>
    public static (bool ToPinned, int Index) OpenDragTarget(double x, double cellWidth, int pinnedCount, int openCount)
    {
        if (!double.IsFinite(x) || !double.IsFinite(cellWidth) || cellWidth <= 0) return (false, 0);
        pinnedCount = Math.Max(0, pinnedCount);
        if (x < pinnedCount * cellWidth)
            return (true, Math.Clamp((int)Math.Round(x / cellWidth), 0, pinnedCount));
        if (openCount <= 0) return (false, 0);
        double rel = Math.Floor((x - pinnedCount * cellWidth) / cellWidth);
        return (false, (int)Math.Clamp(rel, 0, openCount - 1));
    }

    /// <summary>
    /// Lugar final (índice en la fila) del botón arrastrado, con el mismo criterio que al soltar: fijada → <see cref="DragTarget"/>;
    /// abierta → la posición entre las fijadas si cae en su zona, o después de ellas.
    /// </summary>
    public static int DragSlot(bool isPinned, double center, double cellWidth, int pinnedCount, int visibleOpen)
    {
        if (isPinned) return DragTarget(center, cellWidth, pinnedCount);
        var (toPinned, index) = OpenDragTarget(center, cellWidth, pinnedCount, visibleOpen);
        return toPinned ? index : Math.Max(0, pinnedCount) + index;
    }

    /// <summary>Cuántas celdas (-1, 0 o +1) se corre el botón no arrastrado de <paramref name="index"/> al llevar uno de <paramref name="origin"/> a <paramref name="target"/>.</summary>
    public static int DragShift(int origin, int target, int index)
    {
        if (origin < target && index > origin && index <= target) return -1;
        if (target < origin && index >= target && index < origin) return 1;
        return 0;
    }

    /// <summary>Mueve la clave <paramref name="from"/> a la posición <paramref name="to"/> del orden de abiertas (lista nueva).</summary>
    public static IReadOnlyList<string> MoveOpen(IReadOnlyList<string> keys, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (from < 0 || from >= keys.Count) return keys;
        to = Math.Clamp(to, 0, keys.Count - 1);
        if (from == to) return keys;
        var list = keys.ToList();
        string item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        return list;
    }
}
