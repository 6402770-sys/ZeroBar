using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Registro AppBar propio (<c>ABM_NEW/QUERYPOS/SETPOS/REMOVE</c>, no <c>ManagedShell.AppBar.AppBarWindow</c>): reserva
/// <see cref="BarLayout.Reserved"/>, que puede ser distinto de la ventana (docs/SPIKE-render.md). Hay que usarlo desde el hilo de UI.
/// </summary>
public sealed class AppBarRegistration
{
    /// <summary>Mensaje de callback del AppBar (llega con <c>ABN_*</c> en wParam); ver <see cref="ShellMessages"/>.</summary>
    public static readonly uint CallbackMessage = PInvoke.WM_APP + 0x2B;

    private nint _hwnd;

    public bool IsRegistered => _hwnd != 0;

    /// <summary><c>ABM_NEW</c> para <paramref name="hwnd"/>. Si ya estaba registrado, no hace nada.</summary>
    public void Register(nint hwnd)
    {
        if (_hwnd != 0) return;
        var data = NewData(hwnd);
        data.uCallbackMessage = CallbackMessage;
        if (PInvoke.SHAppBarMessage(PInvoke.ABM_NEW, ref data) == 0)
            Log.Warn("appbar: ABM_NEW devolvió 0 (ya había un AppBar para esta ventana)");
        _hwnd = hwnd;
    }

    /// <summary>
    /// Reserva <paramref name="desired"/> en el borde <paramref name="edge"/> (registra si hace falta) y devuelve el rect
    /// que el sistema concedió: si otra AppBar ocupa ese borde, el rect corrido hacia adentro con el mismo grosor.
    /// </summary>
    public PixelRect SetPos(nint hwnd, BarEdge edge, PixelRect desired)
    {
        if (_hwnd != hwnd) Remove();
        Register(hwnd);

        var data = NewData(hwnd);
        data.uEdge = edge == BarEdge.Top ? PInvoke.ABE_TOP : PInvoke.ABE_BOTTOM;
        data.rc = new RECT { left = desired.X, top = desired.Y, right = desired.Right, bottom = desired.Bottom };
        PInvoke.SHAppBarMessage(PInvoke.ABM_QUERYPOS, ref data);

        // QUERYPOS ajusta el borde que choca con otra barra; el grosor es el pedido.
        if (edge == BarEdge.Top) data.rc.bottom = data.rc.top + desired.Height;
        else data.rc.top = data.rc.bottom - desired.Height;
        PInvoke.SHAppBarMessage(PInvoke.ABM_SETPOS, ref data);

        return new PixelRect(data.rc.left, data.rc.top, data.rc.right - data.rc.left, data.rc.bottom - data.rc.top);
    }

    /// <summary><c>ABM_REMOVE</c>; no hace nada si no estaba registrado.</summary>
    public void Remove()
    {
        if (_hwnd == 0) return;
        var data = NewData(_hwnd);
        _hwnd = 0;
        PInvoke.SHAppBarMessage(PInvoke.ABM_REMOVE, ref data);
    }

    public void Activate()
    {
        if (_hwnd == 0) return;
        var data = NewData(_hwnd);
        PInvoke.SHAppBarMessage(PInvoke.ABM_ACTIVATE, ref data);
    }

    public void WindowPosChanged()
    {
        if (_hwnd == 0) return;
        var data = NewData(_hwnd);
        PInvoke.SHAppBarMessage(PInvoke.ABM_WINDOWPOSCHANGED, ref data);
    }

    private static unsafe APPBARDATA NewData(nint hwnd) => new() { cbSize = (uint)sizeof(APPBARDATA), hWnd = new HWND(hwnd) };
}
