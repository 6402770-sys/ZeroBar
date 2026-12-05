using Windows.Win32;
using Windows.Win32.Foundation;

namespace ZeroBar.Platform.Composition;

/// <summary>
/// Hace que DWM trate como activa a una ventana que nunca se activa (<c>WS_EX_NOACTIVATE</c>): responde siempre
/// <c>WM_NCACTIVATE</c> con <c>DefWindowProc(..., TRUE)</c> y lo manda una vez al crearla. Sin esto, el <c>HostBackdropBrush</c>
/// pasa a su color de reserva (#202020 en oscuro, #F9F9F9 en claro) en cuanto Windows considera inactiva a la ventana: se vio en
/// vivo en T5b. Es el truco de docs/SPIKE-render.md §Hallazgos que deciden (comportamiento no documentado de DWM).
/// </summary>
public static class ActiveLook
{
    /// <summary>Para el hook de mensajes de la ventana: true si era <c>WM_NCACTIVATE</c> y ya se respondió en <paramref name="result"/>.</summary>
    public static bool TryHandle(nint hwnd, uint message, nint lParam, out nint result)
    {
        result = 0;
        if (message != PInvoke.WM_NCACTIVATE) return false;
        result = PInvoke.DefWindowProc(new HWND(hwnd), message, new WPARAM(1), new LPARAM(lParam));
        return true;
    }

    /// <summary>Lo manda una vez tras crear la ventana, para que DWM la pinte activa desde el principio.</summary>
    public static void Apply(nint hwnd) =>
        PInvoke.SendMessage(new HWND(hwnd), PInvoke.WM_NCACTIVATE, new WPARAM(1), new LPARAM(0));
}
