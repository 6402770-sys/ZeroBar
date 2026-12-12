using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Idioma de entrada activo (T15b): el HKL del hilo de la ventana en primer plano (<c>GetKeyboardLayout(GetWindowThreadProcessId(...))</c>),
/// que es lo que Windows muestra en su indicador. Sin timers; mientras hay un oyente de <see cref="StatusWatcher{T}.Changed"/> hay dos fuentes:
/// <list type="bullet">
/// <item>cambio de ventana: un <c>SetWinEventHook(EVENT_SYSTEM_FOREGROUND)</c> fuera de contexto (con <c>WINEVENT_SKIPOWNPROCESS</c>: las
/// ventanas de la propia barra nunca cuentan, así el "objetivo" es siempre la última ventana ajena, también con un panel abierto);</item>
/// <item>cambio de idioma en la misma ventana: <c>RegisterShellHookWindow</c> sobre una ventana de solo mensajes propia y el aviso
/// <c>HSHELL_LANGUAGE</c> (ManagedShell no expone eso: su vigilante de tareas no lo reenvía, así que no hay un gancho de shell disponible en la app).</item>
/// </list>
/// Ambas fuentes solo piden una relectura agrupada en el hilo de UI. <see cref="Request"/> cambia el idioma de la ventana objetivo
/// (<c>WM_INPUTLANGCHANGEREQUEST</c>) y adelanta lo pedido hasta el próximo aviso real.
/// </summary>
public sealed unsafe class InputLanguageWatcher : StatusWatcher<LanguageSnapshot>
{
    private const string ClassName = "ZeroBarLanguageSink";
    private const uint HShellLanguage = 0x19;
    private const uint HShellHighBit = 0x8000;

    private static InputLanguageWatcher? s_current;
    private static uint s_shellHookMessage;

    private HWINEVENTHOOK _hook;
    private HWND _window;
    private nint _instance;
    private nint _target;       // la última ventana de otro proceso que estuvo en primer plano
    private long _assumed;      // HKL pedido por el panel y todavía sin confirmar (0 = ninguno)
    private bool _classRegistered, _shellHooked;

    public InputLanguageWatcher(Action<Action> post) : base(post) { }

    protected override LanguageSnapshot Fallback => LanguageSnapshot.None;

    /// <summary>La ventana ajena que estaba en primer plano antes de que la barra lo tomara (0 si no hay).</summary>
    public nint TargetWindow => _target;

    protected override void OnStart()
    {
        s_current = this;
        uint ownPid = (uint)Environment.ProcessId;
        HWND foreground = PInvoke.GetForegroundWindow();
        uint pid = 0;
        if (!foreground.IsNull) PInvoke.GetWindowThreadProcessId(foreground, &pid);
        if (!foreground.IsNull && pid != ownPid) _target = foreground;
        _assumed = 0;

        _hook = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HMODULE.Null, &ForegroundCallback, 0, 0,
            PInvoke.WINEVENT_OUTOFCONTEXT | PInvoke.WINEVENT_SKIPOWNPROCESS);
        if (_hook.IsNull) Log.Warn("idioma: SetWinEventHook(foreground) falló; el cambio de ventana no se avisa");
        CreateSink();
    }

    protected override void OnStop()
    {
        if (ReferenceEquals(s_current, this)) s_current = null;
        if (!_hook.IsNull) PInvoke.UnhookWinEvent(_hook);
        _hook = default;
        DestroySink();
        _target = 0;
        _assumed = 0;
    }

    protected override LanguageSnapshot Read()
    {
        long hkl = _assumed != 0 ? _assumed : KeyboardLayouts.CurrentOf(_target != 0 && PInvoke.IsWindow(new HWND(_target)) ? _target : PInvoke.GetForegroundWindow());
        if (hkl == 0) return LanguageSnapshot.None;
        InputLayout layout = KeyboardLayouts.Describe(hkl);
        int langId = (int)(hkl & 0xFFFF);
        int sameLanguage = KeyboardLayouts.Installed().Count(l => (l.Hkl & 0xFFFF) == langId);
        return new LanguageSnapshot(hkl, LanguageText.Code(layout), layout.LanguageName, layout.LayoutName,
            LanguageText.LayoutTag(layout), sameLanguage > 1);
    }

    /// <summary>
    /// Pide a la ventana objetivo que cambie a <paramref name="hkl"/> (<c>WM_INPUTLANGCHANGEREQUEST</c>, wParam 0) y le devuelve el primer plano
    /// (la barra lo tenía por el panel). Hasta el próximo aviso real la celda muestra lo pedido. false si no hay ventana objetivo.
    /// </summary>
    public bool Request(long hkl)
    {
        HWND target = new(_target);
        if (_target == 0 || !PInvoke.IsWindow(target)) return false;
        PInvoke.PostMessage(target, PInvoke.WM_INPUTLANGCHANGEREQUEST, 0, (nint)hkl);
        PInvoke.SetForegroundWindow(target);
        _assumed = hkl;
        Refresh();
        return true;
    }

    /// <summary>
    /// Anota como objetivo la ventana en primer plano ahora (la llama el panel de idioma justo antes de abrirse; la barra es WS_EX_NOACTIVATE,
    /// así que sigue siendo la que el usuario estaba usando). Sin esto el objetivo era la última ventana ajena que avisó el gancho, que puede ser
    /// vieja: si el usuario estaba en una ventana de ZeroBar (el gancho salta el propio proceso), elegir un idioma traía al frente otra app.
    /// </summary>
    public void CaptureForeground()
    {
        HWND foreground = PInvoke.GetForegroundWindow();
        if (foreground.IsNull || (nint)foreground == _target) return;
        _target = foreground;
        _assumed = 0;
        Refresh(); // el idioma marcado como activo es el de esta ventana
    }

    /// <summary>Devuelve el primer plano a la ventana objetivo sin pedir cambio (se eligió el idioma que ya estaba). false si no hay ventana objetivo.</summary>
    public bool ReturnForeground()
    {
        HWND target = new(_target);
        if (_target == 0 || !PInvoke.IsWindow(target)) return false;
        PInvoke.SetForegroundWindow(target);
        return true;
    }

    // ---- Avisos ----

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void ForegroundCallback(HWINEVENTHOOK hook, uint evt, HWND hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            InputLanguageWatcher? self = s_current;
            if (self is null || hwnd.IsNull) return;
            // El primer plano que devuelve Request a la ventana objetivo no borra lo pedido: la ventana puede no haber procesado el cambio todavía.
            if (self._target != (nint)hwnd) self._assumed = 0;
            self._target = hwnd;
            self.RequestRefresh();
        }
        catch (Exception ex) { Log.Error("idioma: error en el callback de primer plano", ex); }
    }

    // Ventana de solo mensajes que recibe el aviso del shell (HSHELL_LANGUAGE).
    private void CreateSink()
    {
        try
        {
            _instance = (nint)PInvoke.GetModuleHandle(default(PCWSTR)).Value; // el exe; GetHINSTANCE da -1 en el publish de un solo archivo
            s_shellHookMessage = PInvoke.RegisterWindowMessage("SHELLHOOK");
            fixed (char* className = ClassName)
            {
                var wc = new WNDCLASSW { lpfnWndProc = &SinkProc, hInstance = new HINSTANCE(_instance), lpszClassName = className };
                _classRegistered = PInvoke.RegisterClass(&wc) != 0 || Marshal.GetLastWin32Error() == 1410; // 1410 = la clase ya existe
                if (!_classRegistered) throw new InvalidOperationException($"RegisterClass falló ({Marshal.GetLastWin32Error()})");
                _window = PInvoke.CreateWindowEx(0, className, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, default, new HINSTANCE(_instance), null);
            }
            if (_window.IsNull) throw new InvalidOperationException($"CreateWindowEx falló ({Marshal.GetLastWin32Error()})");
            _shellHooked = PInvoke.RegisterShellHookWindow(_window);
            if (!_shellHooked) Log.Warn("idioma: RegisterShellHookWindow falló; el cambio de idioma en la misma ventana no se avisa");
        }
        catch (Exception ex)
        {
            Log.Warn("idioma: no se pudo crear la ventana de avisos del shell", ex);
            DestroySink();
        }
    }

    private void DestroySink()
    {
        if (_shellHooked) PInvoke.DeregisterShellHookWindow(_window);
        _shellHooked = false;
        if (!_window.IsNull) PInvoke.DestroyWindow(_window);
        _window = default;
        if (_classRegistered)
        {
            fixed (char* className = ClassName) PInvoke.UnregisterClass(className, new HINSTANCE(_instance));
        }
        _classRegistered = false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SinkProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (msg == s_shellHookMessage && s_shellHookMessage != 0 && ((uint)wParam & ~HShellHighBit) == HShellLanguage)
            {
                InputLanguageWatcher? self = s_current;
                if (self is not null)
                {
                    self._assumed = 0;
                    self.RequestRefresh();
                }
            }
        }
        catch (Exception ex) { Log.Error("idioma: error en la ventana de avisos", ex); }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}
