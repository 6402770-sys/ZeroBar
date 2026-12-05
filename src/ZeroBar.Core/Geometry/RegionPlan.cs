namespace ZeroBar.Core.Geometry;

/// <summary>
/// Qué región de la ventana aplicar al empezar y al terminar un cambio de geometría (docs/SPIKE-render.md §Técnica elegida).
/// <see cref="Start"/> se aplica al empezar; <see cref="End"/> (si no es null) al terminar la animación. Nunca por cuadro.
/// </summary>
public sealed record RegionPlan(IReadOnlyList<HitRegion> Start, IReadOnlyList<HitRegion>? End)
{
    /// <summary>
    /// Sin animación: la nueva directamente. Con animación: al empezar la unión de lo que está aplicado y la nueva (la superficie
    /// puede cruzar cualquiera de las dos mientras se mueve) y al terminar la nueva. Si ya está aplicada la nueva, o la
    /// unión es la nueva (solo crece), no hace falta un segundo paso.
    /// </summary>
    /// <param name="applied">Lo que tiene la ventana ahora (incluye el resto de una animación interrumpida).</param>
    public static RegionPlan Create(IReadOnlyList<HitRegion> applied, IReadOnlyList<HitRegion> next, bool animated)
    {
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(next);
        if (!animated) return new RegionPlan(next, null);

        var nextSet = next.ToHashSet();
        var union = new List<HitRegion>(applied.Count + next.Count);
        var seen = new HashSet<HitRegion>();
        foreach (var r in applied) if (seen.Add(r)) union.Add(r);
        foreach (var r in next) if (seen.Add(r)) union.Add(r);

        return seen.SetEquals(nextSet) ? new RegionPlan(next, null) : new RegionPlan(union, next);
    }
}
