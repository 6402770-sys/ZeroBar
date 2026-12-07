using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Un esquema de energía de Windows (GUID y nombre amigable).</summary>
public sealed record PowerPlan(Guid Id, string Name);

/// <summary>El plan activo; <see cref="None"/> si no se pudo leer.</summary>
public sealed record PowerPlanSnapshot(Guid Id, string Name)
{
    public static PowerPlanSnapshot None { get; } = new(Guid.Empty, "");
}

/// <summary>Glifo, textos y orden del widget de Plan de energía (puros).</summary>
public static class PowerPlanText
{
    /// <summary>Segoe Fluent Icons: E945 LightningBolt.</summary>
    public const string Glyph = "";

    /// <summary>Ancho máximo del nombre en la celda (px); lo que sobra va con puntos suspensivos.</summary>
    public const double CellMaxTextWidth = 120;

    /// <summary>Texto de la celda: el nombre del plan activo ("—" si no se conoce).</summary>
    public static string CellText(PowerPlanSnapshot snapshot) => string.IsNullOrWhiteSpace(snapshot.Name) ? "—" : snapshot.Name.Trim();

    public static string Tooltip(PowerPlanSnapshot snapshot, Lang lang)
    {
        string label = lang == Lang.En ? "Power plan" : "Plan de energía";
        return string.IsNullOrWhiteSpace(snapshot.Name) ? label : $"{label}: {snapshot.Name.Trim()}";
    }

    /// <summary>Los planes por nombre (sin distinguir mayúsculas), sin los de nombre vacío ni los GUID repetidos.</summary>
    public static IReadOnlyList<PowerPlan> Arrange(IEnumerable<PowerPlan> plans) =>
        plans
            .Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .GroupBy(p => p.Id)
            .Select(g => g.First() with { Name = g.First().Name.Trim() })
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id)
            .ToList();
}
