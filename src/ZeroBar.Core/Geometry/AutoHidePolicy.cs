using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Geometry;

/// <summary>En qué punto del ciclo de auto-ocultar está la barra.</summary>
public enum AutoHidePhase { Shown, Hiding, Hidden, Showing }

/// <summary>Qué región de ventana corresponde según el auto-ocultar (ver <see cref="AutoHidePolicy.RegionFor"/>).</summary>
public enum AutoHideRegion
{
    /// <summary>La del layout: las superficies (los clics pasan entre islas).</summary>
    Layout,
    /// <summary>La ventana entera: el mouse sigue "sobre la barra" aunque esté entre islas, y nada recorta el deslizamiento.</summary>
    Band,
    /// <summary>Solo la franja de <see cref="AutoHidePolicy.RevealStripPx"/> px pegada al borde de la pantalla.</summary>
    Strip,
}

/// <summary>
/// Datos de una ventana de nivel superior para decidir si "toca" la barra (<see cref="AutoHidePolicy.Touches"/>). <see cref="Bounds"/> es
/// el rect visible en píxeles físicos de pantalla (DWM <c>EXTENDED_FRAME_BOUNDS</c>, sin los bordes invisibles de redimensionar).
/// </summary>
public readonly record struct WindowFacts(
    PixelRect Bounds,
    bool Visible,
    bool Minimized,
    bool Cloaked,
    bool OwnProcess,
    bool Child,
    bool ToolWindow,
    bool NoActivate,
    bool ClickThrough,
    bool Topmost,
    string ClassName);

/// <summary>
/// Auto-ocultar de la barra (SPEC §Bordes dinámicos, PLAN §Decisiones T5c). Funciones puras: cuándo se oculta, qué región lleva la
/// ventana en cada fase, cuánto se desliza el contenido y qué ventanas "tocan" la barra en <see cref="AutoHideMode.WhenTouched"/>.
/// Las ventanas no se mueven: el contenido (WPF y composición) se desliza hacia el borde y la región queda en una franja de
/// <see cref="RevealStripPx"/> px pegada al borde para detectar el mouse.
/// </summary>
public static class AutoHidePolicy
{
    /// <summary>Alto (px físicos) de la franja del borde que, con la barra oculta, recibe el mouse para mostrarla.</summary>
    public const int RevealStripPx = 2;

    /// <summary>Gracia tras salir el mouse de la barra antes de ocultarla (cruzar un hueco o rozar el borde no la esconde).</summary>
    public const int HideDelayMs = 400;

    // Ventanas del shell que cubren el monitor o el borde y nunca cuentan como "tocar" la barra.
    private static readonly string[] ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    /// <summary>
    /// Si la barra debe quedar oculta. <paramref name="pointerOver"/> incluye la gracia de <see cref="HideDelayMs"/>;
    /// <paramref name="held"/> = algo de la barra está abierto (su menú) y la mantiene visible.
    /// </summary>
    public static bool ShouldHide(AutoHideMode mode, bool pointerOver, bool held, bool touched) => mode switch
    {
        AutoHideMode.Always => !pointerOver && !held,
        AutoHideMode.WhenTouched => touched && !pointerOver && !held,
        _ => false,
    };

    /// <summary>
    /// Región según la fase: oculta = franja del borde; animando = la ventana entera (para no recortar el deslizamiento); visible por
    /// auto-ocultar (<c>Always</c>, o <c>WhenTouched</c> con una ventana tocándola) = la ventana entera, así "salir de la barra" es salir de
    /// su banda y no de una isla; si no, la del layout.
    /// </summary>
    public static AutoHideRegion RegionFor(AutoHidePhase phase, AutoHideMode mode, bool touched) => phase switch
    {
        AutoHidePhase.Hidden => mode == AutoHideMode.Never ? AutoHideRegion.Layout : AutoHideRegion.Strip,
        AutoHidePhase.Hiding or AutoHidePhase.Showing => AutoHideRegion.Band,
        _ => mode == AutoHideMode.Always || (mode == AutoHideMode.WhenTouched && touched) ? AutoHideRegion.Band : AutoHideRegion.Layout,
    };

    /// <summary>Las <see cref="HitRegion"/> (relativas a la ventana) para <paramref name="kind"/>.</summary>
    public static IReadOnlyList<HitRegion> Region(AutoHideRegion kind, IReadOnlyList<HitRegion> layout, PixelRect window, BarEdge edge)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return kind switch
        {
            AutoHideRegion.Band => [new HitRegion(new PixelRect(0, 0, window.Width, window.Height), 0)],
            AutoHideRegion.Strip => [new HitRegion(RevealStrip(window, edge), 0)],
            _ => layout,
        };
    }

    /// <summary>La franja de <see cref="RevealStripPx"/> px del lado del borde de la pantalla, relativa a la ventana.</summary>
    public static PixelRect RevealStrip(PixelRect window, BarEdge edge)
    {
        int h = Math.Min(RevealStripPx, Math.Max(0, window.Height));
        return new PixelRect(0, edge == BarEdge.Top ? 0 : window.Height - h, window.Width, h);
    }

    /// <summary>
    /// Desplazamiento vertical (px físicos) del contenido: 0 visible; oculta, el alto entero de la ventana hacia el borde (abajo +, arriba −),
    /// así sale por el borde de la pantalla y no queda nada a la vista.
    /// </summary>
    public static int SlideOffset(BarEdge edge, int windowHeight, bool hidden) =>
        !hidden ? 0 : edge == BarEdge.Top ? -windowHeight : windowHeight;

    /// <summary>
    /// Zona (pantalla) que una ventana tiene que pisar para "tocar" la barra: toda la banda de la ventana en alto y, en ancho, las superficies
    /// más el margen al borde a cada lado (en Islas/Dinámica una ventana en la esquina que no llega a ninguna isla no la toca). Sin
    /// superficies, la ventana entera.
    /// </summary>
    public static PixelRect TouchZone(BarLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        PixelRect w = layout.Window;
        if (layout.Surfaces.Count == 0) return w;
        int left = layout.Surfaces.Min(s => s.Rect.X), right = layout.Surfaces.Max(s => s.Rect.Right);
        int margin = Math.Max(0, layout.Surfaces.Min(s => s.Rect.Y)); // la ventana es simétrica: arriba de la superficie = margen al borde
        int x0 = Math.Max(0, left - margin), x1 = Math.Min(w.Width, right + margin);
        return new PixelRect(w.X + x0, w.Y, Math.Max(0, x1 - x0), w.Height);
    }

    /// <summary>
    /// Si la ventana cuenta para <see cref="AutoHideMode.WhenTouched"/>: visible, no minimizada ni oculta por DWM, de otro proceso, de nivel
    /// superior, y no es del shell ni una superposición (herramienta, sin activar, transparente al clic o siempre visible: menús, Inicio,
    /// overlays). Las ventanas siempre visibles se excluyen porque son popups del sistema o de otras apps, no ventanas de trabajo.
    /// </summary>
    public static bool IsCandidate(WindowFacts f) =>
        f.Visible && !f.Minimized && !f.Cloaked && !f.OwnProcess && !f.Child
        && !f.ToolWindow && !f.NoActivate && !f.ClickThrough && !f.Topmost
        && !f.Bounds.IsEmpty
        && !ShellClasses.Contains(f.ClassName, StringComparer.Ordinal);

    /// <summary>Si la ventana es candidata y su rect visible pisa <paramref name="zone"/>.</summary>
    public static bool Touches(WindowFacts f, PixelRect zone) => IsCandidate(f) && !f.Bounds.Intersect(zone).IsEmpty;

    /// <summary>Si el punto (pantalla, px físicos) cae dentro de <paramref name="rect"/> (derecha/abajo exclusivos).</summary>
    public static bool Contains(PixelRect rect, int x, int y) => x >= rect.X && x < rect.Right && y >= rect.Y && y < rect.Bottom;
}
