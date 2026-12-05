using System.Windows;
using System.Windows.Controls;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>Datos de la barra que un widget necesita al crearse; si cambia algo (el alto), la barra recrea las vistas.</summary>
/// <param name="BarHeight">Alto de la barra en píxeles lógicos (<c>Appearance.Height</c>).</param>
public sealed record WidgetContext(int BarHeight)
{
    /// <summary>Alto de las celdas de los widgets: 40 (SPEC §Diseño), o el de la barra si es menor.</summary>
    public int CellHeight => Math.Min(40, BarHeight);
}

/// <summary>
/// Contrato de las vistas de widgets (T6-T10 las implementan; hoy hay vistas de relleno en <see cref="FillerWidgets"/>).
/// <list type="bullet">
/// <item>Alto = alto de la barra; el contenido se centra vertical.</item>
/// <item>Medida estable: el ancho solo cambia cuando cambia el contenido del widget (nunca por hover, tema o posición), porque
/// la geometría de la barra se recalcula con el ancho natural de cada zona.</item>
/// <item>Sin timers ni polling propios salvo los del presupuesto de SPEC.</item>
/// <item>Colores: pinceles de <see cref="Theming.BarResources"/> con <c>SetResourceReference</c> (cambian solos con el tema).</item>
/// <item>Clic derecho: si el widget maneja el suyo, marca <c>e.Handled = true</c> en <c>MouseRightButtonUp</c>; si no, sube hasta
/// la barra y se abre el menú del área vacía.</item>
/// </list>
/// </summary>
public abstract class WidgetView : Border
{
    protected WidgetView(WidgetInstance instance, WidgetContext context)
    {
        Instance = instance;
        Context = context;
        Height = context.BarHeight;
        VerticalAlignment = VerticalAlignment.Center;
        UseLayoutRounding = true;
    }

    public WidgetInstance Instance { get; }

    public WidgetContext Context { get; }
}
