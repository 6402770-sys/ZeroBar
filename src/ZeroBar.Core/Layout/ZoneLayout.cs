using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Layout;

/// <summary>Tipos de widget del MVP (SPEC §Modelo de la barra).</summary>
public static class WidgetTypes
{
    public const string Start = "start", Tasks = "tasks", Tray = "tray", Clock = "clock", Volume = "volume",
        Network = "network", Battery = "battery", Media = "media", Stats = "stats", Disk = "disk", Gpu = "gpu", Traffic = "traffic", Mic = "mic", Brightness = "brightness", Bluetooth = "bluetooth", PowerPlan = "powerplan", Language = "language", WinTitle = "wintitle", WinControls = "wincontrols", RecycleBin = "recyclebin", Desktops = "desktops", Weather = "weather", Pomodoro = "pomodoro", Notes = "notes", DoNotDisturb = "dnd", PowerMenu = "power", Switcher = "switcher", Apps = "apps", Control = "control", Custom = "custom", Servers = "servers", Notifications = "notifications", Updates = "updates", Wallpaper = "wallpaper", VsCode = "vscode", Spacer = "spacer", Separator = "separator";

    public static IReadOnlyList<string> All { get; } =
        [Start, Tasks, Tray, Clock, Volume, Network, Battery, Media, Stats, Disk, Gpu, Traffic, Mic, Brightness, Bluetooth, PowerPlan, Language, WinTitle, WinControls, RecycleBin, Desktops, Weather, Pomodoro, Notes, DoNotDisturb, PowerMenu, Switcher, Apps, Control, Custom, Servers, Notifications, Updates, Wallpaper, VsCode, Spacer, Separator];

    public static bool IsKnown(string? type) => type is not null && All.Contains(type);

    /// <summary>Un widget va una sola vez por zona, salvo espaciadores y separadores, que pueden repetirse.</summary>
    public static bool IsRepeatable(string type) => type is Spacer or Separator;
}

/// <summary>Cómo se muestra el widget de tareas según el espacio disponible.</summary>
public enum TasksDisplay { Labeled, IconsOnly, Overflow }

/// <summary>Medidas del widget de tareas, en píxeles lógicos.</summary>
/// <param name="Count">Botones (fijadas + abiertas).</param>
/// <param name="LabeledWidth">Ancho con su presentación normal (con etiquetas si las tiene; si no, igual a íconos solos).</param>
/// <param name="IconCell">Ancho de cada botón con ícono solo (40 en el diseño).</param>
/// <param name="OverflowButton">Ancho de la flecha de desborde.</param>
public readonly record struct TasksMeasure(int Count, double LabeledWidth, double IconCell, double OverflowButton)
{
    public double IconsOnlyWidth => Math.Max(0, Count) * IconCell;
}

/// <param name="VisibleCount">Botones visibles (el resto va al desborde).</param>
/// <param name="Width">Ancho que ocupa el widget, en píxeles lógicos.</param>
public readonly record struct TasksFit(TasksDisplay Display, int VisibleCount, double Width);

/// <summary>
/// Modelo de zonas (layout por defecto, validación, agregar/mover/quitar widgets) y ajuste del contenido cuando no entra:
/// <c>tasks</c> es el único widget que se comprime, primero a íconos solos y después con desborde (SPEC §Bordes dinámicos).
/// </summary>
public static class ZoneLayout
{
    private static readonly BarZone[] Zones = [BarZone.Left, BarZone.Center, BarZone.Right];

    /// <summary>Left = [] · Center = [start, tasks] · Right = [tray, media, network, volume, battery, clock].</summary>
    public static ZoneSettings CreateDefault() => new()
    {
        Left = [],
        Center = [W(WidgetTypes.Start), W(WidgetTypes.Tasks)],
        Right = [W(WidgetTypes.Tray), W(WidgetTypes.Media), W(WidgetTypes.Network), W(WidgetTypes.Volume),
            W(WidgetTypes.Battery), W(WidgetTypes.Clock)],
    };

    private static WidgetInstance W(string type) => new() { Id = type, Type = type };

    /// <summary>
    /// Deja las zonas válidas: null → layout por defecto (zonas null → vacías), quita tipos desconocidos y repetidos
    /// dentro de una zona, completa ids vacíos y hace únicos los ids repetidos en toda la barra.
    /// </summary>
    public static ZoneSettings Normalize(ZoneSettings? zones)
    {
        if (zones is null) return CreateDefault();
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        var result = new ZoneSettings();
        foreach (var zone in Zones)
        {
            var list = new List<WidgetInstance>();
            var typesInZone = new HashSet<string>(StringComparer.Ordinal);
            foreach (var w in zones[zone] ?? [])
            {
                if (w is null) continue;
                string type = w.Type?.Trim().ToLowerInvariant() ?? "";
                if (!WidgetTypes.IsKnown(type)) continue;
                if (!WidgetTypes.IsRepeatable(type) && !typesInZone.Add(type)) continue;
                string id = string.IsNullOrWhiteSpace(w.Id) || usedIds.Contains(w.Id) ? NewId(type, usedIds) : w.Id;
                usedIds.Add(id);
                list.Add(w with { Id = id, Type = type, Settings = w.Settings ?? new Dictionary<string, string>() });
            }
            result = result.With(zone, list);
        }
        return result;
    }

    public static bool CanAdd(ZoneSettings zones, BarZone zone, string type) =>
        WidgetTypes.IsKnown(type) && (WidgetTypes.IsRepeatable(type) || zones[zone].All(w => w.Type != type));

    /// <summary>Agrega un widget nuevo en <paramref name="index"/> (al final si es null o se pasa). Si no se puede, devuelve las zonas sin cambios.</summary>
    public static ZoneSettings Add(ZoneSettings zones, BarZone zone, string type, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (!CanAdd(zones, zone, type)) return zones;
        var ids = AllIds(zones);
        var list = zones[zone].ToList();
        list.Insert(ClampIndex(index, list.Count), new WidgetInstance { Id = NewId(type, ids), Type = type });
        return zones.With(zone, list);
    }

    public static ZoneSettings Remove(ZoneSettings zones, string id)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var result = zones;
        foreach (var zone in Zones)
            if (zones[zone].Any(w => w.Id == id))
                result = result.With(zone, zones[zone].Where(w => w.Id != id).ToList());
        return result;
    }

    /// <summary>
    /// Mueve el widget <paramref name="id"/> a <paramref name="zone"/> en <paramref name="index"/> (posición en la lista final).
    /// Si no existe o la zona destino ya tiene ese tipo (y no es repetible), devuelve las zonas sin cambios.
    /// </summary>
    public static ZoneSettings Move(ZoneSettings zones, string id, BarZone zone, int index)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var from = Zones.Cast<BarZone?>().FirstOrDefault(z => zones[z!.Value].Any(w => w.Id == id));
        if (from is null) return zones;
        var widget = zones[from.Value].First(w => w.Id == id);
        if (from != zone && !CanAdd(zones, zone, widget.Type)) return zones;

        var result = zones.With(from.Value, zones[from.Value].Where(w => w.Id != id).ToList());
        var target = result[zone].ToList();
        target.Insert(ClampIndex(index, target.Count), widget);
        return result.With(zone, target);
    }

    /// <summary>
    /// Como <see cref="Move"/>, pero con la posición tal como la ve quien arrastra: <paramref name="slot"/> es el hueco de inserción
    /// (0 = antes del primero, n = después del último) contado sobre la lista de <paramref name="zone"/> <i>antes</i> de sacar el widget.
    /// Soltar justo antes o después de sí mismo no cambia nada.
    /// </summary>
    public static ZoneSettings MoveToSlot(ZoneSettings zones, string id, BarZone zone, int slot)
    {
        ArgumentNullException.ThrowIfNull(zones);
        int fromIndex = zones[zone].ToList().FindIndex(w => w.Id == id);
        int index = fromIndex >= 0 && slot > fromIndex ? slot - 1 : slot;
        return Move(zones, id, zone, index);
    }

    /// <summary>¿Hay un widget de este tipo en alguna zona? (El catálogo de la configuración marca "ya está" así, no por zona.)</summary>
    public static bool IsPresent(ZoneSettings zones, string type)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return Zones.Any(z => zones[z].Any(w => w.Type == type));
    }

    /// <summary>
    /// Pone el ajuste <paramref name="key"/> del widget <paramref name="id"/> en <paramref name="value"/> (null lo quita, y el widget vuelve
    /// al default de ese ajuste). Si el widget no existe o el ajuste ya tiene ese valor, devuelve las zonas sin cambios (misma instancia).
    /// </summary>
    public static ZoneSettings SetWidgetSetting(ZoneSettings zones, string id, string key, string? value)
    {
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        foreach (var zone in Zones)
        {
            var list = zones[zone];
            int index = -1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Id == id) { index = i; break; }
            if (index < 0) continue;

            var widget = list[index];
            var current = widget.Settings ?? new Dictionary<string, string>();
            bool has = current.TryGetValue(key, out string? existing);
            if (value is null ? !has : has && existing == value) return zones;

            var next = new Dictionary<string, string>(current);
            if (value is null) next.Remove(key);
            else next[key] = value;
            var copy = list.ToList();
            copy[index] = widget with { Settings = next };
            return zones.With(zone, copy);
        }
        return zones;
    }

    /// <summary>
    /// ¿Las dos listas arman las mismas vistas? Mismo id y tipo en el mismo orden y los mismos ajustes (por contenido: la igualdad de
    /// <c>record</c> compara el diccionario por referencia).
    /// </summary>
    public static bool SameWidgets(IReadOnlyList<WidgetInstance>? a, IReadOnlyList<WidgetInstance>? b)
    {
        a ??= [];
        b ??= [];
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].Type != b[i].Type || !SameSettings(a[i].Settings, b[i].Settings)) return false;
        return true;
    }

    private static bool SameSettings(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b)
    {
        int ca = a?.Count ?? 0, cb = b?.Count ?? 0;
        if (ca != cb) return false;
        if (ca == 0) return true;
        foreach (var (key, value) in a!)
            if (!b!.TryGetValue(key, out string? other) || other != value) return false;
        return true;
    }

    /// <summary>Cómo mostrar las tareas en <paramref name="available"/> píxeles lógicos.</summary>
    public static TasksFit FitTasks(TasksMeasure measure, double available)
    {
        int count = Math.Max(0, measure.Count);
        if (!double.IsFinite(available) || available < 0) available = 0;
        if (measure.LabeledWidth <= available) return new TasksFit(TasksDisplay.Labeled, count, measure.LabeledWidth);
        if (measure.IconsOnlyWidth <= available) return new TasksFit(TasksDisplay.IconsOnly, count, measure.IconsOnlyWidth);

        int visible = measure.IconCell > 0
            ? (int)Math.Clamp(Math.Floor((available - measure.OverflowButton) / measure.IconCell), 0, count)
            : 0;
        return new TasksFit(TasksDisplay.Overflow, visible, visible * measure.IconCell + measure.OverflowButton);
    }

    /// <summary>
    /// Ajusta las tareas que están en <paramref name="tasksZone"/> al espacio que deja la geometría. <paramref name="input"/>
    /// trae el ancho de las otras zonas; <paramref name="restOfZone"/> es el ancho de los demás widgets de la zona de tareas.
    /// Devuelve el ajuste y el input listo para <see cref="BarGeometry.Compute"/>.
    /// </summary>
    public static (TasksFit Fit, BarGeometryInput Input) FitTasks(
        BarGeometryInput input, BarZone tasksZone, double restOfZone, TasksMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!double.IsFinite(restOfZone) || restOfZone < 0) restOfZone = 0;
        double available = BarGeometry.MaxZoneWidth(input, tasksZone) - restOfZone;
        var fit = FitTasks(measure, available);
        return (fit, input with { Content = input.Content.With(tasksZone, restOfZone + fit.Width) });
    }

    private static int ClampIndex(int? index, int count) => index is int i ? Math.Clamp(i, 0, count) : count;

    private static HashSet<string> AllIds(ZoneSettings zones) =>
        Zones.SelectMany(z => zones[z]).Select(w => w.Id).ToHashSet(StringComparer.Ordinal);

    // Primer id libre: "clock", "clock-2", "clock-3"… Determinista para que los tests y los diffs de settings.json sean estables.
    private static string NewId(string type, HashSet<string> used)
    {
        if (!used.Contains(type)) return type;
        for (int n = 2; ; n++)
        {
            string id = $"{type}-{n}";
            if (!used.Contains(id)) return id;
        }
    }
}
