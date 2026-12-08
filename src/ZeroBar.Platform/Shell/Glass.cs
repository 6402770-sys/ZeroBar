using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Controls;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// "Vidrio" de DWM para la ventana de la barra (docs/SPIKE-render.md §Técnica elegida): el marco se extiende a todo el cliente
/// para que DWM respete el alfa 0 que pinta WPF, sin esquinas redondeadas ni borde del sistema. Probado en
/// <c>spikes/BorderRenderProbe</c> (<c>MakeGlass</c>).
/// </summary>
public static class Glass
{
    /// <summary>
    /// Hay que llamarlo en <c>SourceInitialized</c>, después de poner <c>HwndSource.CompositionTarget.BackgroundColor = Transparent</c>
    /// (eso es de WPF y lo hace la ventana). Devuelve los pasos que fallaron (vacío si salió todo bien).
    /// </summary>
    public static unsafe IReadOnlyList<string> Apply(nint hwnd)
    {
        var failed = new List<string>(3);
        var h = new HWND(hwnd);

        var margins = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
        if (PInvoke.DwmExtendFrameIntoClientArea(h, in margins).Failed) failed.Add("DwmExtendFrameIntoClientArea");

        var corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DONOTROUND;
        if (PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(DWM_WINDOW_CORNER_PREFERENCE)).Failed)
            failed.Add("DWMWA_WINDOW_CORNER_PREFERENCE");

        uint noBorder = PInvoke.DWMWA_COLOR_NONE;
        if (PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noBorder, sizeof(uint)).Failed)
            failed.Add("DWMWA_BORDER_COLOR");

        return failed;
    }

    /// <summary>
    /// Para una ventana opaca (no en capas) con marco propio: esquinas redondeadas de Windows 11 (<c>DWMWCP_ROUND</c>, radio 8, el de los
    /// flyouts) y sin el borde del sistema (el marco dibuja el suyo). Sin vidrio. Devuelve los pasos que fallaron (en Windows 10 las
    /// esquinas no existen: la ventana queda cuadrada).
    /// </summary>
    public static unsafe IReadOnlyList<string> ApplyRoundedFrame(nint hwnd)
    {
        var failed = new List<string>(2);
        var h = new HWND(hwnd);

        var corner = DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND;
        if (PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corner, sizeof(DWM_WINDOW_CORNER_PREFERENCE)).Failed)
            failed.Add("DWMWA_WINDOW_CORNER_PREFERENCE");

        uint noBorder = PInvoke.DWMWA_COLOR_NONE;
        if (PInvoke.DwmSetWindowAttribute(h, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &noBorder, sizeof(uint)).Failed)
            failed.Add("DWMWA_BORDER_COLOR");

        return failed;
    }
}
