using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// La rueda del mouse mientras dura un arrastre de OLE (<c>DoDragDrop</c>): el bucle modal de arrastre saca los mensajes de la cola del hilo
/// pero descarta <c>WM_MOUSEWHEEL</c>, así que WPF nunca lo ve y la página no se puede scrollear arrastrando. Un hook <c>WH_MOUSE</c> del
/// <b>propio hilo</b> (no global: solo ve los mensajes que este hilo saca de su cola) avisa cada movimiento de la rueda. Se instala justo antes
/// de <c>DoDragDrop</c> y se suelta al volver (<see cref="Dispose"/>); no come el mensaje. Hilo de UI.
/// </summary>
public sealed unsafe class DragWheelHook : IDisposable
{
    private const uint WmMouseWheel = 0x020A;

    // Uno a la vez (un arrastre a la vez por hilo de UI). El callback es un método estático [UnmanagedCallersOnly]: no hay delegado que mantener vivo.
    private static Action<int>? s_onWheel;

    private HHOOK _hook;

    private DragWheelHook(HHOOK hook) => _hook = hook;

    /// <summary>Empieza a avisar la rueda del hilo actual (<paramref name="onWheel"/> recibe el delta: 120 por muesca, positivo = hacia arriba). null si no se pudo.</summary>
    public static DragWheelHook? Start(Action<int> onWheel)
    {
        s_onWheel = onWheel;
        HHOOK hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE, &Proc, HINSTANCE.Null, PInvoke.GetCurrentThreadId());
        if (hook.IsNull)
        {
            s_onWheel = null;
            Log.Warn("arrastre: no se pudo poner el hook de la rueda; no se scrollea con la rueda mientras se arrastra");
            return null;
        }
        return new DragWheelHook(hook);
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static LRESULT Proc(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code >= 0 && (uint)wParam.Value == WmMouseWheel && s_onWheel is { } onWheel)
        {
            try
            {
                var info = (MOUSEHOOKSTRUCTEX*)lParam.Value;
                onWheel((short)(info->mouseData >> 16));
            }
            catch (Exception ex)
            {
                Log.Warn("arrastre: falló el scroll con la rueda", ex); // un escape acá tumbaría el proceso
            }
        }
        return PInvoke.CallNextHookEx(HHOOK.Null, code, wParam, lParam);
    }

    public void Dispose()
    {
        s_onWheel = null;
        if (!_hook.IsNull) PInvoke.UnhookWindowsHookEx(_hook);
        _hook = HHOOK.Null;
    }
}
