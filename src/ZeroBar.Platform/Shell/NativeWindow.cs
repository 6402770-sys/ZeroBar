using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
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

    /// <summary>La dueña de la ventana (<c>GetWindow(GW_OWNER)</c>); 0 si no tiene.</summary>
    public static nint OwnerOf(nint hwnd) => PInvoke.GetWindow(new HWND(hwnd), GET_WINDOW_CMD.GW_OWNER);

    /// <summary>La ventana inmediatamente encima en el orden Z (<c>GetWindow(GW_HWNDPREV)</c>); 0 si es la primera.</summary>
    public static nint WindowAbove(nint hwnd) => PInvoke.GetWindow(new HWND(hwnd), GET_WINDOW_CMD.GW_HWNDPREV);

    /// <summary>
    /// "0x… clase … pid …" de una ventana cualquiera, para el log. Solo lee datos del sistema (<c>GetClassName</c>,
    /// <c>GetWindowThreadProcessId</c>): no le manda mensajes, así que no espera a una app colgada.
    /// </summary>
    public static unsafe string Describe(nint hwnd)
    {
        if (hwnd == 0) return "ninguna";
        var h = new HWND(hwnd);
        char* buffer = stackalloc char[128];
        int length = PInvoke.GetClassName(h, buffer, 128);
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(h, &pid);
        return $"0x{hwnd:X} clase '{(length > 0 ? new string(buffer, 0, length) : "?")}' pid {pid}";
    }

    /// <summary>
    /// ¿El panel del Centro de notificaciones (y calendario) de Windows está en primer plano? Es una <c>Windows.UI.Core.CoreWindow</c> del
    /// proceso <c>ShellExperienceHost</c> (verificado en 26300; el título está traducido, así que no se mira). Solo lee datos del sistema.
    /// </summary>
    public static bool IsNotificationCenterForeground() => IsForeground("Windows.UI.Core.CoreWindow", "ShellExperienceHost");

    // La ventana de la Configuración rápida (ControlCenterWindow de ShellHost). No aparece en EnumWindows, FindWindow, EnumThreadWindows ni
    // recorriendo el orden Z (verificado en 26300), pero sobrevive al cerrarse (queda oculta, IsWindowVisible false): se anota la primera vez
    // que se la ve en primer plano y desde ahí basta con preguntar si está visible.
    private static nint s_quickSettings;

    /// <summary>
    /// ¿La Configuración rápida de Windows está abierta? En 26300 es una ventana <c>ControlCenterWindow</c> del proceso <c>ShellHost</c>. Abierta
    /// con Win+A toma el primer plano; abierta por URI no (por eso los "X de Windows" la abren con Win+A). Si está en primer plano se anota su
    /// ventana; si no, se mira si la anotada sigue visible. Solo lee datos del sistema.
    /// </summary>
    public static bool IsQuickSettingsOpen()
    {
        HWND foreground = PInvoke.GetForegroundWindow();
        if (IsForeground("ControlCenterWindow", "ShellHost"))
        {
            s_quickSettings = foreground;
            return true;
        }
        HWND known = new(s_quickSettings);
        if (s_quickSettings == 0 || !PInvoke.IsWindow(known)) return false;
        return PInvoke.IsWindowVisible(known);
    }

    /// <summary>¿La ventana en primer plano es de la clase <paramref name="className"/> y del proceso <paramref name="processName"/>? Solo lee.</summary>
    private static unsafe bool IsForeground(string className, string processName)
    {
        HWND h = PInvoke.GetForegroundWindow();
        if (h == HWND.Null) return false;
        char* buffer = stackalloc char[64];
        int length = PInvoke.GetClassName(h, buffer, 64);
        if (length <= 0 || !new ReadOnlySpan<char>(buffer, length).SequenceEqual(className)) return false;
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(h, &pid);
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)pid);
            return process.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false; // el proceso ya terminó
        }
    }

    /// <summary>
    /// Cierra el Centro de notificaciones con su atajo, Win+N (lo alterna). Es la única forma probada en 26300: el panel es de
    /// ShellExperienceHost (AppContainer) y no se cierra al quitarle el primer plano (SetForegroundWindow y AttachThreadInput fallan contra él),
    /// ni con <c>ms-actioncenter:</c> otra vez, ni con un WM_KEYDOWN Esc posteado. Solo se llama tras un clic del usuario en el widget y con el
    /// centro en primer plano; las cuatro teclas van en un solo <c>SendInput</c> para que Win nunca quede apretada. false si no entró todo.
    /// </summary>
    public static bool SendWinN() => SendWinKey(VIRTUAL_KEY.VK_N);

    /// <summary>Win+A: alterna la Configuración rápida de Windows (los "X de Windows" la cierran así; ver <see cref="SendWinN"/>). false si no entró todo.</summary>
    public static bool SendWinA() => SendWinKey(VIRTUAL_KEY.VK_A);

    /// <summary>Win+W: alterna el panel de Widgets de Windows (clima de Windows). false si no entró todo.</summary>
    public static bool SendWinW() => SendWinKey(VIRTUAL_KEY.VK_W);

    /// <summary>Win+Tab: alterna la Vista de tareas (la de explorer con el CLSID no hace nada sin la barra nativa). false si no entró todo.</summary>
    public static bool SendWinTab() => SendWinKey(VIRTUAL_KEY.VK_TAB);

    /// <summary>Win+<paramref name="key"/> en un solo <c>SendInput</c> (apretar Win, apretar y soltar la tecla, soltar Win), para que Win nunca quede apretada.</summary>
    private static unsafe bool SendWinKey(VIRTUAL_KEY key)
    {
        INPUT* inputs = stackalloc INPUT[4];
        static INPUT Key(VIRTUAL_KEY vk, bool up) => new()
        {
            type = INPUT_TYPE.INPUT_KEYBOARD,
            Anonymous = { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : 0 } },
        };
        inputs[0] = Key(VIRTUAL_KEY.VK_LWIN, false);
        inputs[1] = Key(key, false);
        inputs[2] = Key(key, true);
        inputs[3] = Key(VIRTUAL_KEY.VK_LWIN, true);
        return PInvoke.SendInput(4, inputs, sizeof(INPUT)) == 4;
    }

    /// <summary>Rect de la ventana en píxeles físicos de pantalla (<c>GetWindowRect</c>).</summary>
    public static PixelRect GetBounds(nint hwnd)
    {
        if (!PInvoke.GetWindowRect(new HWND(hwnd), out RECT r)) throw new InvalidOperationException("GetWindowRect falló");
        return new PixelRect(r.left, r.top, r.right - r.left, r.bottom - r.top);
    }

    /// <summary>
    /// Pone la ventana en primer plano (<c>SetForegroundWindow</c>) aunque sea <c>WS_EX_NOACTIVATE</c>: antes de abrir un menú propio, para
    /// que reciba el teclado y se cierre con un clic afuera. Windows lo permite porque el último input (el clic) fue para este proceso.
    /// </summary>
    public static bool BringToForeground(nint hwnd) => PInvoke.SetForegroundWindow(new HWND(hwnd));

    /// <summary>
    /// Durante un arrastre el último input es del programa de origen, así que Windows no deja que la barra cambie el primer plano (la ventana
    /// solo parpadearía). Un evento de mouse vacío (sin movimiento ni botones: no le llega a nadie) hace que el último input sea de este
    /// proceso. Llamarlo justo antes de activar una ventana o abrir algo desde un arrastre. false si no entró.
    /// </summary>
    public static unsafe bool ClaimLastInput()
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        return PInvoke.SendInput(1, &input, sizeof(INPUT)) == 1;
    }

    /// <summary>La ventana en primer plano es de este proceso (p. ej. para saber si <see cref="BringToForeground"/> funcionó).</summary>
    public static unsafe bool IsOwnProcessForeground()
    {
        HWND h = PInvoke.GetForegroundWindow();
        if (h == HWND.Null) return false;
        uint pid = 0;
        _ = PInvoke.GetWindowThreadProcessId(h, &pid);
        return pid == (uint)Environment.ProcessId;
    }

    private const int VkShift = 0x10;

    /// <summary>
    /// Mayús está apretada ahora (<c>GetAsyncKeyState</c>). La barra es <c>WS_EX_NOACTIVATE</c> y nunca recibe el teclado: el estado de
    /// teclas de su hilo (<c>Keyboard.Modifiers</c> de WPF) puede estar desactualizado.
    /// </summary>
    public static bool IsShiftDown() => (PInvoke.GetAsyncKeyState(VkShift) & 0x8000) != 0;

    /// <summary>
    /// Deja que el proceso del otro extremo de un pipe pase su ventana al primer plano (<c>AllowSetForegroundWindow</c>). Hay que
    /// llamarlo mientras este proceso tiene el último clic (la barra <c>NOACTIVATE</c> nunca está en primer plano): si no, Windows
    /// bloquea el cambio de foco de ZeroStart. False si no se pudo.
    /// </summary>
    public static bool AllowForegroundForPipeServer(Microsoft.Win32.SafeHandles.SafePipeHandle pipe) =>
        PInvoke.GetNamedPipeServerProcessId(pipe, out uint pid) && pid != 0 && PInvoke.AllowSetForegroundWindow(pid);

    /// <summary>
    /// Cede el primer plano a lo que se abra a continuación (<c>AllowSetForegroundWindow(ASFW_ANY)</c>), como hace <c>AppShell.Launch</c>
    /// con las fijadas. Llamarlo en el hilo del clic, antes de lanzar: la barra <c>NOACTIVATE</c> nunca tiene el foco.
    /// </summary>
    public static bool AllowAnyForeground() => PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);

    /// <summary>
    /// Hay un servidor del pipe <paramref name="name"/> (se busca por nombre en <c>\\.\pipe\</c>, sin conectarse; menos de 1 ms).
    /// <c>NamedPipeClientStream.Connect</c> reintenta hasta su timeout aunque el pipe no exista: esto deja fallar en el acto. Ante
    /// cualquier error dice que existe (el que llama espera con su propio timeout).
    /// </summary>
    public static bool PipeExists(string name)
    {
        try { return Directory.EnumerateFiles(@"\\.\pipe\", name).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }

    /// <summary>Posición del cursor en píxeles físicos de pantalla (<c>GetCursorPos</c>); null si no se pudo leer.</summary>
    public static (int X, int Y)? CursorPosition() =>
        PInvoke.GetCursorPos(out System.Drawing.Point p) ? (p.X, p.Y) : null;

    /// <summary>
    /// Pide <c>WM_MOUSELEAVE</c> para cuando el mouse salga de la ventana (o de su región): <c>TrackMouseEvent(TME_LEAVE)</c>. Hay que
    /// volver a pedirlo después de cada <c>WM_MOUSELEAVE</c>.
    /// </summary>
    public static unsafe bool TrackMouseLeave(nint hwnd)
    {
        var track = new TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
            hwndTrack = new HWND(hwnd),
        };
        return PInvoke.TrackMouseEvent(ref track);
    }

    /// <summary>
    /// Cambia el dueño de la ventana (<c>GWLP_HWNDPARENT</c>; 0 = sin dueño) sin recrearla. Una ventana dueña siempre queda debajo de las
    /// que posee, y al destruirse se lleva las que posee: antes de destruir un dueño hay que soltar a sus ventanas con <c>owner = 0</c>.
    /// </summary>
    public static void SetOwner(nint hwnd, nint owner) =>
        PInvoke.SetWindowLongPtr(new HWND(hwnd), WINDOW_LONG_PTR_INDEX.GWL_HWNDPARENT, owner);

    /// <summary>
    /// Deja <paramref name="hwnd"/> justo debajo de <paramref name="above"/> en el orden Z (<c>SetWindowPos</c> con insertAfter =
    /// <paramref name="above"/>, sin activar) y, a la vez, en <paramref name="rect"/>. Si <paramref name="above"/> es topmost,
    /// <paramref name="hwnd"/> pasa a serlo; si no, deja de serlo.
    /// <para>
    /// Medido con dos ventanas (dueña y poseída): cuando la poseída pasa a topmost, Windows no cambia a la dueña ("its owners are not
    /// changed"), y el primer <c>SetWindowPos</c> sobre la dueña solo la hace topmost sin dejarla pegada; el segundo sí. Por eso se verifica
    /// con <c>GetWindow(GW_HWNDPREV)</c> y se repite una vez. Al bajar (NOTOPMOST / BOTTOM) Windows ya arrastra a la dueña pegada.
    /// </para>
    /// </summary>
    public static void PlaceBehind(nint hwnd, nint above, PixelRect rect)
    {
        var h = new HWND(hwnd);
        var target = new HWND(above);
        // Si la de arriba es topmost (y es de esta dueña), basta con subir a la dueña a HWND_TOPMOST: Windows deja a sus ventanas justo
        // encima. Con insertAfter = la poseída, el ancla se corre al mover el grupo y otra ventana topmost podía quedar en el medio
        // (visto en vivo en T5b).
        nint ex = PInvoke.GetWindowLongPtr(target, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        if ((ex & (nint)WINDOW_EX_STYLE.WS_EX_TOPMOST) != 0)
        {
            PInvoke.SetWindowPos(h, HWND.HWND_TOPMOST, rect.X, rect.Y, rect.Width, rect.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            if (PInvoke.GetWindow(h, GET_WINDOW_CMD.GW_HWNDPREV) == target) return;
        }
        for (int attempt = 0; attempt < 2; attempt++)
        {
            PInvoke.SetWindowPos(h, target, rect.X, rect.Y, rect.Width, rect.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
            if (PInvoke.GetWindow(h, GET_WINDOW_CMD.GW_HWNDPREV) == target) return;
        }
    }
}
