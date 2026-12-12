using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Layout;

/// <summary>Tipos de widget del MVP (SPEC §Modelo de la barra).</summary>
public static class WidgetTypes
{
    public const string Start = "start", Tasks = "tasks", Tray = "tray", Clock = "clock", ClockWin = "clockwin", Volume = "volume", VolumeWin = "volumewin",
        Network = "network", NetworkWin = "networkwin", Battery = "battery", Media = "media", Stats = "stats", Disk = "disk", Gpu = "gpu", Traffic = "traffic", Mic = "mic", Brightness = "brightness", Bluetooth = "bluetooth", BluetoothWin = "bluetoothwin", PowerPlan = "powerplan", Language = "language", LanguageWin = "languagewin", WinTitle = "wintitle", WinControls = "wincontrols", RecycleBin = "recyclebin", Desktops = "desktops", Weather = "weather", WeatherWin = "weatherwin", Pomodoro = "pomodoro", Notes = "notes", DoNotDisturb = "dnd", PowerMenu = "power", Switcher = "switcher", SwitcherWin = "switcherwin", Apps = "apps", Control = "control", ControlWin = "controlwin", Custom = "custom", Servers = "servers", Notifications = "notifications", NotificationCenter = "notifcenter", Updates = "updates", Wallpaper = "wallpaper", VsCode = "vscode", Group = "group", Spacer = "spacer", Separator = "separator";

    public static IReadOnlyList<string> All { get; } =
        [Start, Tasks, Tray, Clock, ClockWin, Volume, VolumeWin, Network, NetworkWin, Battery, Media, Stats, Disk, Gpu, Traffic, Mic, Brightness, Bluetooth, BluetoothWin, PowerPlan, Language, LanguageWin, WinTitle, WinControls, RecycleBin, Desktops, Weather, WeatherWin, Pomodoro, Notes, DoNotDisturb, PowerMenu, Switcher, SwitcherWin, Apps, Control, ControlWin, Custom, Servers, Notifications, NotificationCenter, Updates, Wallpaper, VsCode, Group, Spacer, Separator];

    public static bool IsKnown(string? type) => type is not null && All.Contains(type);

    /// <summary>
    /// Widgets "X de Windows": el mismo contenido de celda y los mismos ajustes que su widget propio, pero el clic abre la interfaz nativa de
    /// Windows en vez del panel de ZeroBar. Devuelve el tipo propio (<c>clockwin</c> → <c>clock</c>) o null si <paramref name="type"/> no es
    /// uno de esos (la pareja <c>notifications</c> / <c>notifcenter</c> es anterior y va aparte).
    /// </summary>
    public static string? NativeTwinOf(string? type) => type switch
    {
        ClockWin => Clock,
        VolumeWin => Volume,
        NetworkWin => Network,
        BluetoothWin => Bluetooth,
        ControlWin => Control,
        LanguageWin => Language,
        SwitcherWin => Switcher,
        WeatherWin => Weather,
        _ => null,
    };

    public static bool IsNativeTwin(string? type) => NativeTwinOf(type) is not null;

    /// <summary>Un widget va una sola vez por zona (contando los que están dentro de grupos), salvo espaciadores, separadores y grupos, que pueden repetirse.</summary>
    public static bool IsRepeatable(string type) => type is Spacer or Separator or Group;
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
    /// dentro de una zona (contando lo que hay dentro de sus grupos), completa ids vacíos y hace únicos los ids repetidos en toda la barra.
    /// Solo <c>group</c> conserva <c>Children</c> (un solo nivel: un grupo dentro de un grupo se aplana, sus hijos pasan al grupo de afuera en su lugar);
    /// <c>tasks</c> nunca queda dentro de un grupo (se saca a la zona, justo después del grupo). Los grupos vacíos se conservan.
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
                string type = CleanType(w);
                if (!WidgetTypes.IsKnown(type)) continue;
                if (type != WidgetTypes.Group)
                {
                    if (!WidgetTypes.IsRepeatable(type) && !typesInZone.Add(type)) continue;
                    list.Add(Clean(w, type, usedIds));
                    continue;
                }

                var group = Clean(w, type, usedIds);
                var children = new List<WidgetInstance>();
                var lifted = new List<WidgetInstance>();
                foreach (var c in FlattenCandidates(w.Children))
                {
                    string childType = CleanType(c);
                    if (!WidgetTypes.IsKnown(childType)) continue;
                    if (!WidgetTypes.IsRepeatable(childType) && !typesInZone.Add(childType)) continue;
                    (childType == WidgetTypes.Tasks ? lifted : children).Add(Clean(c, childType, usedIds));
                }
                list.Add(group with { Children = children });
                list.AddRange(lifted);
            }
            result = result.With(zone, list);
        }
        return result;
    }

    private static string CleanType(WidgetInstance w) => w.Type?.Trim().ToLowerInvariant() ?? "";

    private static IReadOnlyList<WidgetInstance> Kids(WidgetInstance w) => w.Children ?? [];

    // Copia con tipo e id válidos y sin hijos (el que llama los pone si es un grupo).
    private static WidgetInstance Clean(WidgetInstance w, string type, HashSet<string> usedIds)
    {
        string id = string.IsNullOrWhiteSpace(w.Id) || usedIds.Contains(w.Id) ? NewId(type, usedIds) : w.Id;
        usedIds.Add(id);
        return w with { Id = id, Type = type, Settings = w.Settings ?? new Dictionary<string, string>(), Children = [] };
    }

    // Los hijos de un grupo, con los grupos anidados reemplazados por sus propios hijos (en su lugar, a cualquier profundidad).
    private static IEnumerable<WidgetInstance> FlattenCandidates(IReadOnlyList<WidgetInstance>? children)
    {
        foreach (var c in children ?? [])
        {
            if (c is null) continue;
            if (CleanType(c) == WidgetTypes.Group)
                foreach (var inner in FlattenCandidates(c.Children)) yield return inner;
            else
                yield return c;
        }
    }

    /// <summary>Todos los widgets de la lista, grupos y los que tienen adentro (cada grupo antes de sus hijos), en orden.</summary>
    public static IEnumerable<WidgetInstance> Flatten(IEnumerable<WidgetInstance> widgets)
    {
        ArgumentNullException.ThrowIfNull(widgets);
        foreach (var w in widgets)
        {
            yield return w;
            foreach (var child in Kids(w)) yield return child;
        }
    }

    /// <summary>Todos los widgets de la barra (zona izquierda, centro, derecha), con los de dentro de los grupos.</summary>
    public static IEnumerable<WidgetInstance> Flatten(ZoneSettings zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return Zones.SelectMany(z => Flatten(zones[z]));
    }

    /// <summary>¿Se puede poner un widget de este tipo en la zona? Un tipo no repetible va una vez por zona, también contando lo que hay en sus grupos.</summary>
    public static bool CanAdd(ZoneSettings zones, BarZone zone, string type) =>
        WidgetTypes.IsKnown(type) && (WidgetTypes.IsRepeatable(type) || Flatten(zones[zone]).All(w => w.Type != type));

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

    /// <summary>
    /// ¿Se puede poner un widget de este tipo dentro del grupo <paramref name="groupId"/>? No si no es un grupo, ni para <c>tasks</c>
    /// ni para otro grupo, ni si el tipo no es repetible y ya está en la zona del grupo.
    /// </summary>
    public static bool CanAddToGroup(ZoneSettings zones, string groupId, string type)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return Find(zones, groupId) is { Widget.Type: WidgetTypes.Group } group && CanHold(zones, group.Zone, type);
    }

    private static bool CanHold(ZoneSettings zones, BarZone groupZone, string type) =>
        type is not (WidgetTypes.Group or WidgetTypes.Tasks) && CanAdd(zones, groupZone, type);

    /// <summary>Agrega un widget nuevo dentro del grupo en <paramref name="index"/> (al final si es null o se pasa). Si no se puede, devuelve las zonas sin cambios.</summary>
    public static ZoneSettings AddToGroup(ZoneSettings zones, string groupId, string type, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (!CanAddToGroup(zones, groupId, type)) return zones;
        var zone = Find(zones, groupId)!.Value.Zone;
        var widget = new WidgetInstance { Id = NewId(type, AllIds(zones)), Type = type };
        return InsertChild(zones, zone, groupId, widget, index);
    }

    /// <summary>
    /// Quita el widget <paramref name="id"/>. Si es un grupo, sus widgets pasan a la zona en el lugar del grupo ("desagrupar"): nunca se pierden.
    /// Si está dentro de un grupo, sale del grupo.
    /// </summary>
    public static ZoneSettings Remove(ZoneSettings zones, string id)
    {
        ArgumentNullException.ThrowIfNull(zones);
        var result = zones;
        foreach (var zone in Zones)
        {
            var next = Without(zones[zone], id, out _, ungroup: true);
            if (!ReferenceEquals(next, zones[zone])) result = result.With(zone, next);
        }
        return result;
    }

    /// <summary>
    /// Mueve el widget <paramref name="id"/> (de una zona o de dentro de un grupo, de donde sale) a <paramref name="zone"/> en
    /// <paramref name="index"/> (posición en la lista final de la zona). Si no existe o la zona destino ya tiene ese tipo (y no es repetible;
    /// para un grupo, cualquiera de los que lleva adentro), devuelve las zonas sin cambios.
    /// </summary>
    public static ZoneSettings Move(ZoneSettings zones, string id, BarZone zone, int index)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (Find(zones, id) is not { } found) return zones;
        var (from, widget) = found;
        if (from != zone && !Flatten([widget]).All(w => CanAdd(zones, zone, w.Type))) return zones;

        var result = zones.With(from, Without(zones[from], id, out _, ungroup: false));
        var target = result[zone].ToList();
        target.Insert(ClampIndex(index, target.Count), widget);
        return result.With(zone, target);
    }

    /// <summary>
    /// Mete el widget <paramref name="id"/> (de una zona, de otra zona o de otro grupo) en el grupo <paramref name="groupId"/> en
    /// <paramref name="index"/> (posición en los hijos del grupo ya sin el widget). Si no existe, el destino no es un grupo, es un grupo
    /// (o el mismo), es <c>tasks</c> o su tipo no repetible ya está en la zona del grupo, devuelve las zonas sin cambios.
    /// </summary>
    public static ZoneSettings MoveIntoGroup(ZoneSettings zones, string id, string groupId, int index)
    {
        ArgumentNullException.ThrowIfNull(zones);
        if (Find(zones, groupId) is not { Widget.Type: WidgetTypes.Group } group || Find(zones, id) is not { } item) return zones;
        if (item.Widget.Type is WidgetTypes.Group or WidgetTypes.Tasks) return zones;
        if (item.Zone != group.Zone && !CanHold(zones, group.Zone, item.Widget.Type)) return zones;

        var without = zones.With(item.Zone, Without(zones[item.Zone], id, out _, ungroup: false));
        return InsertChild(without, group.Zone, groupId, item.Widget, index);
    }

    /// <summary>Como <see cref="MoveIntoGroup"/>, con la posición como la ve quien arrastra: el hueco de inserción contado sobre los hijos del grupo <i>antes</i> de sacar el widget.</summary>
    public static ZoneSettings MoveIntoGroupToSlot(ZoneSettings zones, string id, string groupId, int slot)
    {
        ArgumentNullException.ThrowIfNull(zones);
        int fromIndex = Find(zones, groupId) is { } g ? Kids(g.Widget).ToList().FindIndex(w => w.Id == id) : -1;
        return MoveIntoGroup(zones, id, groupId, fromIndex >= 0 && slot > fromIndex ? slot - 1 : slot);
    }

    private static ZoneSettings InsertChild(ZoneSettings zones, BarZone zone, string groupId, WidgetInstance widget, int? index) =>
        zones.With(zone, Replace(zones[zone], groupId, g =>
        {
            var kids = Kids(g).ToList();
            kids.Insert(ClampIndex(index, kids.Count), widget);
            return g with { Children = kids };
        }));

    private readonly record struct Found(BarZone Zone, WidgetInstance Widget);

    private static Found? Find(ZoneSettings zones, string id)
    {
        foreach (var zone in Zones)
            if (Flatten(zones[zone]).FirstOrDefault(w => w.Id == id) is { } widget) return new Found(zone, widget);
        return null;
    }

    // La lista sin el widget <id> (de la lista o de dentro de un grupo). Con ungroup, si es un grupo sus hijos quedan en su lugar.
    // Misma instancia si no estaba.
    private static IReadOnlyList<WidgetInstance> Without(IReadOnlyList<WidgetInstance> list, string id, out WidgetInstance? removed, bool ungroup)
    {
        removed = null;
        List<WidgetInstance>? copy = null;
        for (int i = 0; i < list.Count; i++)
        {
            var w = list[i];
            if (w.Id == id)
            {
                copy ??= list.Take(i).ToList();
                removed ??= w;
                if (ungroup && w.Type == WidgetTypes.Group) copy.AddRange(Kids(w));
                continue;
            }
            var kids = Kids(w);
            if (kids.Count > 0)
            {
                var remaining = Without(kids, id, out var inner, ungroup: false);
                if (!ReferenceEquals(remaining, kids))
                {
                    copy ??= list.Take(i).ToList();
                    removed ??= inner;
                    copy.Add(w with { Children = remaining });
                    continue;
                }
            }
            copy?.Add(w);
        }
        return copy ?? list;
    }

    // La lista con <f> aplicada al widget <id> (de la lista o de dentro de un grupo). Misma instancia si no cambió nada.
    private static IReadOnlyList<WidgetInstance> Replace(IReadOnlyList<WidgetInstance> list, string id, Func<WidgetInstance, WidgetInstance> f)
    {
        List<WidgetInstance>? copy = null;
        for (int i = 0; i < list.Count; i++)
        {
            var w = list[i];
            var next = w;
            if (w.Id == id) next = f(w);
            else if (Kids(w).Count > 0)
            {
                var kids = Replace(w.Children, id, f);
                if (!ReferenceEquals(kids, w.Children)) next = w with { Children = kids };
            }
            if (ReferenceEquals(next, w)) continue;
            copy ??= list.ToList();
            copy[i] = next;
        }
        return copy ?? list;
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
        return Flatten(zones).Any(w => w.Type == type);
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
            var list = Replace(zones[zone], id, widget =>
            {
                var current = widget.Settings ?? new Dictionary<string, string>();
                bool has = current.TryGetValue(key, out string? existing);
                if (value is null ? !has : has && existing == value) return widget;

                var next = new Dictionary<string, string>(current);
                if (value is null) next.Remove(key);
                else next[key] = value;
                return widget with { Settings = next };
            });
            if (!ReferenceEquals(list, zones[zone])) return zones.With(zone, list);
        }
        return zones;
    }

    /// <summary>
    /// ¿Las dos listas arman las mismas vistas? Mismo id y tipo en el mismo orden, los mismos ajustes (por contenido: la igualdad de
    /// <c>record</c> compara el diccionario por referencia) y los mismos hijos (si no, un grupo con otro contenido no reconstruiría la barra).
    /// </summary>
    public static bool SameWidgets(IReadOnlyList<WidgetInstance>? a, IReadOnlyList<WidgetInstance>? b)
    {
        a ??= [];
        b ??= [];
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id || a[i].Type != b[i].Type || !SameSettings(a[i].Settings, b[i].Settings)
                || !SameWidgets(a[i].Children, b[i].Children)) return false;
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
        Flatten(zones).Select(w => w.Id).ToHashSet(StringComparer.Ordinal);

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
