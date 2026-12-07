using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ZeroBar.App.Bar;

/// <summary>
/// Ubica los submenús de un <see cref="ContextMenu"/> con el estilo de Wpf.Ui. Su plantilla de ítem pone el Popup con
/// <c>Placement="Right"</c>, <c>VerticalOffset="-20"</c> y el borde con margen transparente (sombra) de 10 arriba y 30 abajo: cuando
/// el submenú no entra hacia abajo WPF lo voltea alineando el <i>fondo del popup</i> con el fondo del ítem, y como el offset no se
/// invierte y los 30 px de sombra quedan abajo, el submenú visible termina ~40 px más arriba que el ítem (sin superponerse con él).
/// Acá el popup pasa a <c>Custom</c>: el borde visible alinea su tope con el del ítem si entra en el área de trabajo; si no, su fondo
/// con el del ítem. A la derecha del ítem, o a la izquierda si no hay lugar.
/// </summary>
internal static class SubmenuPlacement
{
    /// <summary>Margen transparente del borde del submenú en la plantilla de Wpf.Ui (izq., arriba, der., abajo); se lee del popup si se puede.</summary>
    private static readonly Thickness DefaultShadow = new(12, 10, 12, 30);

    /// <summary>Corrige la ubicación del submenú de <paramref name="item"/> (cuando se carga, con la plantilla ya aplicada). Loaded no burbujea: va ítem por ítem.</summary>
    public static void Attach(MenuItem item) => item.Loaded += (_, _) => Fix(item);

    private static void Fix(MenuItem item)
    {
        if (!item.HasItems || item.Template?.FindName("Popup", item) is not Popup popup || popup.Placement == PlacementMode.Custom) return;
        Thickness shadow = (popup.Child as FrameworkElement) is { } root && FindBorder(root) is { } border ? border.Margin : DefaultShadow;
        popup.PlacementTarget = item; // sin esto el destino es un elemento interno de la plantilla, no el ítem
        popup.HorizontalOffset = 0;
        popup.VerticalOffset = 0;
        popup.Placement = PlacementMode.Custom;
        popup.CustomPopupPlacementCallback = (popupSize, targetSize, _) => [Place(item, popupSize, targetSize, shadow)];
    }

    private static Border? FindBorder(FrameworkElement root) =>
        root as Border ?? (root as Panel)?.Children.OfType<Border>().FirstOrDefault();

    /// <summary>Posición del popup relativa al ítem (px lógicos). El borde visible es el popup menos el margen de sombra.</summary>
    private static CustomPopupPlacement Place(MenuItem item, Size popup, Size target, Thickness shadow)
    {
        double visibleW = popup.Width - shadow.Left - shadow.Right, visibleH = popup.Height - shadow.Top - shadow.Bottom;
        Rect work = WorkAreaOf(item, out Point itemOrigin);

        // Horizontal: borde visible pegado al lado derecho del ítem; a la izquierda si no entra.
        double x = target.Width - shadow.Left;
        if (itemOrigin.X + target.Width + visibleW > work.Right) x = -popup.Width + shadow.Right;

        // Vertical: tope con tope; si no entra, fondo con fondo (el ítem y el submenú siempre se superponen).
        double y = -shadow.Top;
        if (itemOrigin.Y + visibleH > work.Bottom)
        {
            y = target.Height - popup.Height + shadow.Bottom;
            if (itemOrigin.Y + target.Height - visibleH < work.Top) y = work.Top - itemOrigin.Y - shadow.Top; // más alto que el área: arriba de todo
        }
        return new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal);
    }

    /// <summary>Área de trabajo del monitor del ítem y el origen del ítem en pantalla, ambos en px lógicos (independientes del DPI).</summary>
    private static Rect WorkAreaOf(MenuItem item, out Point itemOrigin)
    {
        Point px = item.PointToScreen(new Point(0, 0));
        Matrix fromDevice = PresentationSource.FromVisual(item)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        itemOrigin = fromDevice.Transform(px);
        System.Drawing.Rectangle wa = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)px.X, (int)px.Y)).WorkingArea;
        Point topLeft = fromDevice.Transform(new Point(wa.Left, wa.Top)), bottomRight = fromDevice.Transform(new Point(wa.Right, wa.Bottom));
        return new Rect(topLeft, bottomRight);
    }
}

/// <summary>Rect en pantalla (px lógicos) de un elemento de la barra, para ubicar menús relativos a él.</summary>
internal static class PopupChrome
{
    /// <summary>Rect de <paramref name="element"/> en pantalla, en px lógicos.</summary>
    public static Rect ScreenRect(FrameworkElement element)
    {
        Matrix fromDevice = PresentationSource.FromVisual(element)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        Point a = fromDevice.Transform(element.PointToScreen(new Point(0, 0)));
        Point b = fromDevice.Transform(element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
        return new Rect(a, b);
    }
}
