using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Geometry;

public enum SurfaceChangeKind
{
    /// <summary>Sin cambio visible.</summary>
    None,
    /// <summary>Se aplica directo, sin animar (agregar, quitar o actualizar).</summary>
    Snap,
    /// <summary>Cambia el ancho / la posición X: se anima desde el valor actual.</summary>
    Resize,
    /// <summary>La superficie aparece: opacidad 0 → 1.</summary>
    Appear,
    /// <summary>La superficie desaparece: opacidad 1 → 0 y se quita al terminar.</summary>
    Disappear,
}

/// <param name="Zone">Clave de la superficie (null = la barra entera).</param>
/// <param name="From">Estado anterior (null si es nueva).</param>
/// <param name="To">Estado nuevo (null si desaparece).</param>
public sealed record SurfaceChange(BarZone? Zone, BarSurface? From, BarSurface? To, SurfaceChangeKind Kind);

/// <summary>Qué hacer con cada superficie al pasar de un layout al siguiente (SPEC §Bordes dinámicos: 150 ms, desde el ancho anterior).</summary>
public static class SurfaceTransitions
{
    public const int AnimationMs = 150;

    /// <summary>150 ms, o 0 si los ajustes o "Efectos de animación" de Windows lo apagan.</summary>
    public static int DurationMs(bool settingEnabled, bool systemEnabled) => settingEnabled && systemEnabled ? AnimationMs : 0;

    /// <summary>
    /// Cambios para pasar de <paramref name="previous"/> a <paramref name="next"/>, en orden de <paramref name="next"/> y después
    /// las que desaparecen. Con <paramref name="animate"/> en false (cambio de modo, de ventana, sin duración) todo es
    /// <see cref="SurfaceChangeKind.Snap"/>. Con true: misma superficie con otro ancho/X (y mismo Y/alto) = Resize; nueva = Appear;
    /// que se va = Disappear.
    /// </summary>
    public static IReadOnlyList<SurfaceChange> Diff(IReadOnlyList<BarSurface> previous, IReadOnlyList<BarSurface> next, bool animate)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        var result = new List<SurfaceChange>(previous.Count + next.Count);
        var matched = new HashSet<BarZone?>();

        foreach (var to in next)
        {
            var from = previous.FirstOrDefault(p => p.Zone == to.Zone);
            if (from is not null) matched.Add(to.Zone);
            result.Add(new SurfaceChange(to.Zone, from, to, KindOf(from, to, animate)));
        }
        foreach (var from in previous)
            if (!matched.Contains(from.Zone))
                result.Add(new SurfaceChange(from.Zone, from, null, animate ? SurfaceChangeKind.Disappear : SurfaceChangeKind.Snap));
        return result;
    }

    private static SurfaceChangeKind KindOf(BarSurface? from, BarSurface to, bool animate)
    {
        if (from is null) return animate ? SurfaceChangeKind.Appear : SurfaceChangeKind.Snap;
        if (from == to) return SurfaceChangeKind.None;
        bool sameBand = from.Rect.Y == to.Rect.Y && from.Rect.Height == to.Rect.Height;
        bool moved = from.Rect.X != to.Rect.X || from.Rect.Width != to.Rect.Width;
        return animate && sameBand && moved ? SurfaceChangeKind.Resize : SurfaceChangeKind.Snap;
    }
}
