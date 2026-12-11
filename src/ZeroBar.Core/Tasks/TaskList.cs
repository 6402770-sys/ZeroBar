namespace ZeroBar.Core.Tasks;

/// <summary>
/// Arma los botones de la barra como Windows 11 con "combinar siempre": primero las fijadas en su orden (con sus ventanas), después
/// las apps abiertas sin fijar, en el orden en que apareció su primera ventana. Cada app es un solo botón.
/// </summary>
public static class TaskList
{
    /// <param name="openOrder">Orden (claves de grupo) de las abiertas sin fijar que el usuario armó arrastrando: van primero, en ese
    /// orden; el resto al final en orden de aparición. Las claves que ya no existen se ignoran.</param>
    public static IReadOnlyList<TaskButton> Build(IReadOnlyList<ResolvedPin> pins, IReadOnlyList<TaskWindow> windows,
        IReadOnlyList<string>? openOrder = null)
    {
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(windows);

        var pinWindows = new List<TaskWindow>[pins.Count];
        for (int i = 0; i < pins.Count; i++) pinWindows[i] = [];
        var groups = new List<(string Key, List<TaskWindow> Windows)>();
        var groupIndex = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var w in windows)
        {
            int pin = -1;
            for (int i = 0; i < pins.Count && pin < 0; i++)
                if (AppIdentity.Matches(pins[i], w)) pin = i;
            for (int i = 0; i < pins.Count && pin < 0; i++)
                if (AppIdentity.MatchesOtherProfile(pins[i], w)) pin = i;
            if (pin >= 0)
            {
                pinWindows[pin].Add(w);
                continue;
            }
            string key = AppIdentity.KeyOf(w);
            if (!groupIndex.TryGetValue(key, out int g))
            {
                g = groups.Count;
                groupIndex[key] = g;
                groups.Add((key, []));
            }
            groups[g].Windows.Add(w);
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<TaskButton>(pins.Count + groups.Count);
        for (int i = 0; i < pins.Count; i++)
            result.Add(new TaskButton(Unique("pin|" + AppIdentity.KeyOf(pins[i]), used), i, pins[i], pinWindows[i]));
        if (openOrder is { Count: > 0 })
        {
            var ordered = new List<(string Key, List<TaskWindow> Windows)>(groups.Count);
            var placed = new HashSet<string>(StringComparer.Ordinal);
            foreach (string k in openOrder)
                if (groupIndex.TryGetValue(k, out int gi) && placed.Add(k)) ordered.Add(groups[gi]);
            foreach (var g in groups)
                if (!placed.Contains(g.Key)) ordered.Add(g);
            groups = ordered;
        }
        foreach (var (key, list) in groups)
            result.Add(new TaskButton(Unique(key, used), -1, null, list));
        return result;
    }

    // Dos fijadas de la misma app (un .lnk y su .exe) no pueden compartir clave.
    private static string Unique(string key, HashSet<string> used)
    {
        if (used.Add(key)) return key;
        for (int n = 2; ; n++)
            if (used.Add($"{key}#{n}")) return $"{key}#{n}";
    }
}
