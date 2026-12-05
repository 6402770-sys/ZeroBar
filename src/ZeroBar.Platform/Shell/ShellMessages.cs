using Windows.Win32.UI.WindowsAndMessaging;
using Windows.Win32;

namespace ZeroBar.Platform.Shell;

/// <summary>Mensajes del mouse que le importan al auto-ocultar.</summary>
public enum PointerMessage { None, Move, Leave }

public enum ShellMessage
{
    None,
    /// <summary><c>WM_ACTIVATE</c> → <see cref="AppBarRegistration.Activate"/>.</summary>
    Activate,
    /// <summary><c>WM_WINDOWPOSCHANGED</c> → <see cref="AppBarRegistration.WindowPosChanged"/>.</summary>
    WindowPosChanged,
    /// <summary>Callback del AppBar con <c>ABN_POSCHANGED</c>: otra barra o el área de trabajo cambió.</summary>
    AppBarPosChanged,
    DisplayChanged,
    DpiChanged,
    /// <summary>El Explorador creó su barra (arranque propio de ManagedShell o reinicio del Explorador).</summary>
    TaskbarCreated,
    /// <summary><c>WM_SYSCOMMAND</c> con <c>SC_MINIMIZE</c>: hay que ignorarlo.</summary>
    MinimizeRequested,
}

/// <summary>Clasifica los mensajes de la ventana de la barra que le importan al shell host (sin exponer constantes Win32).</summary>
public static class ShellMessages
{
    public static ShellMessage Classify(uint message, nint wParam)
    {
        if (message == AppBarRegistration.CallbackMessage)
            return (uint)wParam == PInvoke.ABN_POSCHANGED ? ShellMessage.AppBarPosChanged : ShellMessage.None;
        if (message == NativeTaskbar.TaskbarCreatedMessage) return ShellMessage.TaskbarCreated;
        if (message == PInvoke.WM_ACTIVATE) return ShellMessage.Activate;
        if (message == PInvoke.WM_WINDOWPOSCHANGED) return ShellMessage.WindowPosChanged;
        if (message == PInvoke.WM_DISPLAYCHANGE) return ShellMessage.DisplayChanged;
        if (message == PInvoke.WM_DPICHANGED) return ShellMessage.DpiChanged;
        if (message == PInvoke.WM_SYSCOMMAND && ((uint)wParam & 0xFFF0) == PInvoke.SC_MINIMIZE) return ShellMessage.MinimizeRequested;
        return ShellMessage.None;
    }

    /// <summary><c>WM_MOUSEMOVE</c> → <see cref="PointerMessage.Move"/>; <c>WM_MOUSELEAVE</c> → <see cref="PointerMessage.Leave"/>.</summary>
    public static PointerMessage ClassifyPointer(uint message) =>
        message == PInvoke.WM_MOUSEMOVE ? PointerMessage.Move
        : message == PInvoke.WM_MOUSELEAVE ? PointerMessage.Leave
        : PointerMessage.None;

    /// <summary>
    /// <c>WM_SETTINGCHANGE</c> con lParam <c>"ImmersiveColorSet"</c>: cambió el tema claro/oscuro o el acento de Windows.
    /// (En ese mensaje lParam apunta a una cadena; solo se lee si el mensaje es ese.)
    /// </summary>
    public static bool IsColorSetChange(uint message, nint lParam)
    {
        if (message != PInvoke.WM_SETTINGCHANGE || lParam == 0) return false;
        try { return string.Equals(System.Runtime.InteropServices.Marshal.PtrToStringUni(lParam), "ImmersiveColorSet", StringComparison.Ordinal); }
        catch { return false; }
    }

    /// <summary>
    /// <c>WM_WINDOWPOSCHANGED</c>: la ventana cambió de lugar, de tamaño o de orden Z. <paramref name="zOrderChanged"/> es false si el
    /// mensaje trae <c>SWP_NOZORDER</c>. (lParam apunta a un <c>WINDOWPOS</c>; solo se lee si el mensaje es ese.)
    /// </summary>
    public static unsafe bool IsWindowPosChanged(uint message, nint lParam, out bool zOrderChanged)
    {
        zOrderChanged = false;
        if (message != PInvoke.WM_WINDOWPOSCHANGED || lParam == 0) return false;
        var pos = (WINDOWPOS*)lParam;
        zOrderChanged = (pos->flags & SET_WINDOW_POS_FLAGS.SWP_NOZORDER) == 0;
        return true;
    }
}
