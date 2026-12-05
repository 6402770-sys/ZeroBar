using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Shell;

/// <summary>Operaciones Win32 sobre la ventana de la barra, siempre en píxeles físicos de pantalla.</summary>
public static class NativeWindow
{
    private const SET_WINDOW_POS_FLAGS NoMoveSizeActivate =
        SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE;

    /// <summary>Estilos extendidos <c>WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE</c>: sin botón en la barra de tareas y sin robar el foco.</summary>
    public static void AddToolWindowStyles(nint hwnd)
    {
        var h = new HWND(hwnd);
        nint ex = PInvoke.GetWindowLongPtr(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        ex |= (nint)(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW | WINDOW_EX_STYLE.WS_EX_NOACTIVATE);
        PInvoke.SetWindowLongPtr(h, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, ex);
    }

    /// <summary>Mueve y dimensiona la ventana sin cambiar su orden Z ni activarla.</summary>
    public static void SetBounds(nint hwnd, PixelRect rect) =>
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.Null, rect.X, rect.Y, rect.Width, rect.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER);

    public static void SetTopmost(nint hwnd) =>
        PInvoke.SetWindowPos(new HWND(hwnd), HWND.HWND_TOPMOST, 0, 0, 0, 0, NoMoveSizeActivate);

    /// <summary>Quita el topmost y manda la ventana al fondo del orden Z (para dejar pasar una app en pantalla completa).</summary>
    public static void SendToBottom(nint hwnd)
    {
        var h = new HWND(hwnd);
        PInvoke.SetWindowPos(h, HWND.HWND_NOTOPMOST, 0, 0, 0, 0, NoMoveSizeActivate);
        PInvoke.SetWindowPos(h, HWND.HWND_BOTTOM, 0, 0, 0, 0, NoMoveSizeActivate);
    }
}
