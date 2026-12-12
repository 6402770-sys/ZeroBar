using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Presets;

/// <summary>
/// Aplicar, deshacer, guardar y borrar presets, y decidir cuál está en uso. Puro: recibe y devuelve <see cref="BarSettings"/>. Un preset
/// cambia solo la apariencia y los widgets de la barra: General, las fijadas, la bandeja y la lista de presets no se tocan (el tema
/// compartido vive en otro archivo).
/// </summary>
public static class PresetApplier
{
    /// <summary>Nombre cuando falta, y tope de largo de los nombres.</summary>
    public const string DefaultName = "Preset";
    public const int MaxNameLength = 40;

    /// <summary>Tope de presets guardados por el usuario.</summary>
    public const int MaxUserPresets = 50;

    /// <summary>
    /// La barra con la apariencia y los widgets del preset. Deja la barra anterior en <see cref="BarSettings.PresetBackup"/> (con
    /// <paramref name="appliedName"/>) para <see cref="RestoreBackup"/>. Con <paramref name="keepPanelOpacity"/> (presets de fábrica) se
    /// conservan la opacidad de los paneles de los widgets que ya tenía el usuario. Los widgets del preset sin ajustes reciben los del
    /// primer widget del mismo tipo que tenía la barra con ajustes (para no perder su ciudad, sus notas, etc.).
    /// </summary>
    public static BarSettings Apply(BarSettings current, AppearanceSettings appearance, ZoneSettings zones, string appliedName, bool keepPanelOpacity)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(zones);

        AppearanceSettings now = (current.Appearance ?? new()).Normalized();
        AppearanceSettings next = appearance.Normalized();
        if (keepPanelOpacity)
            next = next with
            {
                FlyoutOpacity = now.FlyoutOpacity,
                FlyoutOpacitySame = now.FlyoutOpacitySame,
                FlyoutOpacityByWidget = now.FlyoutOpacityByWidget,
            };

        return current with
        {
            PresetBackup = new PresetSnapshot { Appearance = now, Zones = ZoneLayout.Normalize(current.Zones), AppliedName = CleanName(appliedName) },
            Appearance = next,
            Zones = CarrySettings(ZoneLayout.Normalize(zones), ZoneLayout.Normalize(current.Zones)),
        };
    }

    /// <summary>Vuelve a la barra de <see cref="BarSettings.PresetBackup"/> y borra el respaldo. Sin respaldo, no cambia nada.</summary>
    public static BarSettings RestoreBackup(BarSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (current.PresetBackup is not { } backup) return current;
        return current with
        {
            Appearance = (backup.Appearance ?? new()).Normalized(),
            Zones = ZoneLayout.Normalize(backup.Zones),
            PresetBackup = null,
        };
    }

    /// <summary>Agrega al final un preset con la apariencia y los widgets (con sus ajustes) de la barra actual. Con la lista llena (<see cref="MaxUserPresets"/>) no agrega nada.</summary>
    public static BarSettings SaveCurrent(BarSettings current, string name, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(current);
        var list = (current.Presets ?? []).ToList();
        if (list.Count >= MaxUserPresets) return current;
        list.Add(new UserPreset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = CleanName(name),
            SavedAt = now,
            Appearance = (current.Appearance ?? new()).Normalized(),
            Zones = ZoneLayout.Normalize(current.Zones),
        });
        return current with { Presets = list };
    }

    /// <summary>Quita el preset guardado <paramref name="id"/> (si no existe, no cambia nada).</summary>
    public static BarSettings Delete(BarSettings current, string id)
    {
        ArgumentNullException.ThrowIfNull(current);
        var list = current.Presets ?? [];
        return list.Any(p => p?.Id == id) ? current with { Presets = list.Where(p => p?.Id != id).ToList() } : current;
    }

    /// <summary>
    /// ¿La barra actual es este preset? Compara la apariencia normalizada (con <paramref name="ignorePanelOpacity"/> sin contar la opacidad
    /// de los paneles, que los presets de fábrica no tocan) y los tipos de widget de cada zona en orden, con los de dentro de los grupos;
    /// no cuenta los ids ni los ajustes de los widgets.
    /// </summary>
    public static bool Matches(BarSettings current, AppearanceSettings appearance, ZoneSettings zones, bool ignorePanelOpacity)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(zones);
        return SameAppearance((current.Appearance ?? new()).Normalized(), appearance.Normalized(), ignorePanelOpacity)
            && Structure(ZoneLayout.Normalize(current.Zones)) == Structure(ZoneLayout.Normalize(zones));
    }

    /// <summary>La lista de presets guardados sin nulls, con nombres válidos, ids únicos, apariencia y zonas normalizadas y a lo sumo <see cref="MaxUserPresets"/> (quedan los primeros).</summary>
    public static IReadOnlyList<UserPreset> NormalizePresets(IEnumerable<UserPreset?>? presets)
    {
        var result = new List<UserPreset>();
        if (presets is null) return result;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (UserPreset? p in presets)
        {
            if (p is null) continue;
            if (result.Count >= MaxUserPresets) break;
            string id = p.Id?.Trim() ?? "";
            while (id.Length == 0 || !ids.Add(id)) id = Guid.NewGuid().ToString("N");
            result.Add(p with
            {
                Id = id,
                Name = CleanName(p.Name),
                Appearance = (p.Appearance ?? new()).Normalized(),
                Zones = ZoneLayout.Normalize(p.Zones),
            });
        }
        return result;
    }

    /// <summary>El respaldo con apariencia y zonas normalizadas y un nombre válido.</summary>
    public static PresetSnapshot NormalizeSnapshot(PresetSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return snapshot with
        {
            Appearance = (snapshot.Appearance ?? new()).Normalized(),
            Zones = ZoneLayout.Normalize(snapshot.Zones),
            AppliedName = CleanName(snapshot.AppliedName),
        };
    }

    /// <summary>Recortado, "Preset" si queda vacío y de a lo sumo <see cref="MaxNameLength"/> caracteres.</summary>
    public static string CleanName(string? name)
    {
        string clean = name?.Trim() ?? "";
        if (clean.Length > MaxNameLength) clean = clean[..MaxNameLength].TrimEnd();
        return clean.Length == 0 ? DefaultName : clean;
    }

    // Cada widget sin ajustes (también dentro de un grupo) toma los del primer widget del mismo tipo de la barra anterior que los tenía.
    private static ZoneSettings CarrySettings(ZoneSettings zones, ZoneSettings previous)
    {
        var byType = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (WidgetInstance w in ZoneLayout.Flatten(previous))
            if (w.Settings is { Count: > 0 } && !byType.ContainsKey(w.Type)) byType[w.Type] = w.Settings;
        if (byType.Count == 0) return zones;

        WidgetInstance Fill(WidgetInstance w) => w with
        {
            Settings = w.Settings.Count == 0 && byType.TryGetValue(w.Type, out var s) ? new Dictionary<string, string>(s) : w.Settings,
            Children = w.Children.Select(Fill).ToList(),
        };

        return new ZoneSettings
        {
            Left = zones.Left.Select(Fill).ToList(),
            Center = zones.Center.Select(Fill).ToList(),
            Right = zones.Right.Select(Fill).ToList(),
        };
    }

    private static bool SameAppearance(AppearanceSettings a, AppearanceSettings b, bool ignorePanelOpacity)
    {
        // El record compara los diccionarios por referencia: se sacan de la comparación y se comparan por contenido.
        IReadOnlyDictionary<string, int> none = new Dictionary<string, int>();
        if (!ignorePanelOpacity && !SameOpacities(a.FlyoutOpacityByWidget, b.FlyoutOpacityByWidget)) return false;
        AppearanceSettings x = a with { FlyoutOpacityByWidget = none }, y = b with { FlyoutOpacityByWidget = none };
        if (ignorePanelOpacity)
        {
            x = x with { FlyoutOpacity = 0, FlyoutOpacitySame = true };
            y = y with { FlyoutOpacity = 0, FlyoutOpacitySame = true };
        }
        return x == y;
    }

    private static bool SameOpacities(IReadOnlyDictionary<string, int> a, IReadOnlyDictionary<string, int> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out int v) && v == kv.Value);

    // "start,tasks|clock|tray,group(a,b)": los tipos de cada zona en orden, con los hijos de los grupos entre paréntesis.
    private static string Structure(ZoneSettings zones) => string.Join("|", new[] { zones.Left, zones.Center, zones.Right }
        .Select(list => string.Join(",", list.Select(w => w.Children.Count == 0 ? w.Type : $"{w.Type}({string.Join(",", w.Children.Select(c => c.Type))})"))));
}
