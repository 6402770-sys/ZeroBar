using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Layout;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>
/// El clic de los widgets "X de Windows" (<see cref="WidgetTypes.NativeTwinOf"/>): la celda es la de su widget propio, pero en vez del panel de
/// ZeroBar abre la interfaz nativa de Windows. <see cref="ClickableCellView"/> la crea con <see cref="For"/> (null en los widgets propios) y
/// los widgets no crean su panel ni su <c>FlyoutHost</c>.
/// <para>
/// Alternar como la barra de Windows: los paneles del shell (Notificaciones, Configuración rápida, cada uno con su propia detección) no se cierran de ninguna otra forma que con su
/// atajo; la barra es WS_EX_NOACTIVATE, así que si el panel estaba en primer plano al apretar, sigue estándolo al soltar y el clic lo cierra
/// con su atajo; si no, lo abre. Clima (Win+W, que ya alterna solo) y Vista de tareas no tienen ese estado: siempre
/// hacen lo suyo (Vista de tareas con Win+Tab, que también alterna solo). Bluetooth abre Configuración → Bluetooth, como el doble clic en el ícono
/// nativo de la bandeja: no hay URI de la página de Bluetooth de la Configuración rápida (`ms-actioncenter:controlcenter/bluetooth` no abre nada en 26300).
/// </para>
/// <para>
/// Idioma no pasa por acá: <c>LanguageView.OnNativeClick</c> abre la réplica dibujada de "Distribución del teclado" (<c>InputSwitchPanel</c>); esta acción
/// (Configuración → Idioma y región) es solo el respaldo.
/// </para>
/// </summary>
internal sealed class NativeTwinClick
{
    private readonly string _name;
    private readonly Func<bool> _open;
    private readonly Func<bool>? _close; // el atajo que cierra el panel; null = sin estado
    private readonly Func<bool>? _isOpen; // si el panel que cierra _close está en primer plano
    private readonly bool _pressDismisses; // el panel se cierra solo con el clic fuera de él: si se cerró entre apretar y soltar, no se reabre
    private bool _openAtPress;
    private bool _openAtHover;

    private NativeTwinClick(string name, Func<bool> open, Func<bool>? close = null, Func<bool>? isOpen = null, bool pressDismisses = false)
    {
        _name = name;
        _open = open;
        _close = close;
        _isOpen = isOpen;
        _pressDismisses = pressDismisses;
    }

    /// <summary>La acción nativa del tipo <paramref name="type"/>, o null si no es un "X de Windows".</summary>
    public static NativeTwinClick? For(string type) => type switch
    {
        WidgetTypes.ClockWin => Uri("reloj", ShellLauncher.NotificationCenterUri, NativeWindow.SendWinN, NativeWindow.IsNotificationCenterForeground),
        // Como la barra de Windows 11, Volumen y Red abren la Configuración rápida. Con Win+A (no con su URI): así toma el primer plano y se
        // cierra sola al hacer clic fuera, como la nativa; abierta por URI quedaba sin foco y no se cerraba con nada.
        WidgetTypes.VolumeWin or WidgetTypes.ControlWin or WidgetTypes.NetworkWin =>
            new NativeTwinClick("configuración rápida", NativeWindow.SendWinA, NativeWindow.SendWinA, NativeWindow.IsQuickSettingsOpen, pressDismisses: true),
        WidgetTypes.BluetoothWin => new NativeTwinClick("bluetooth", () =>
        {
            ShellLauncher.OpenUri(ShellLauncher.BluetoothSettingsUri);
            return true;
        }),
        WidgetTypes.LanguageWin => new NativeTwinClick("idioma", () => { ShellLauncher.OpenUri(ShellLauncher.LanguageSettingsUri); return true; }),
        WidgetTypes.WeatherWin => new NativeTwinClick("clima", NativeWindow.SendWinW),
        WidgetTypes.SwitcherWin => new NativeTwinClick("vista de tareas", NativeWindow.SendWinTab),
        _ => null,
    };

    private static NativeTwinClick Uri(string name, string uri, Func<bool> close, Func<bool> isOpen) => new(name, () =>
    {
        ShellLauncher.OpenUri(uri);
        return true;
    }, close, isOpen, pressDismisses: true);

    /// <summary>Se llama al apretar el botón (antes del clic): anota si el panel del shell ya estaba abierto.</summary>
    public void NotePress()
    {
        _openAtPress = _openAtHover || _isOpen?.Invoke() == true;
        _openAtHover = false;
    }

    /// <summary>
    /// Se llama cuando el mouse entra a la celda: anota si el panel del shell estaba abierto. La Configuración rápida se cierra sola al apretar
    /// fuera de ella, y a veces ya se cerró cuando llega el aviso de apretar: sin esto el segundo clic la volvía a abrir.
    /// </summary>
    public void NoteHover()
    {
        _openAtHover = _isOpen?.Invoke() == true;
    }

    /// <summary>El mouse salió de la celda sin apretar: lo anotado al entrar ya no vale.</summary>
    public void ForgetHover() => _openAtHover = false;

    /// <summary>El clic: cierra el panel si estaba abierto al apretar; si no, abre lo nativo.</summary>
    public void Run()
    {
        bool wasOpen = _openAtPress;
        _openAtPress = false;
        if (wasOpen && _close is not null && _isOpen?.Invoke() == true)
        {
            if (!_close()) Log.Warn($"{_name}: SendInput no mandó el atajo; el panel de Windows queda abierto");
            return;
        }
        if (wasOpen && _pressDismisses) return; // el clic fuera del panel ya lo cerró

        if (!_open()) Log.Warn($"{_name}: SendInput no mandó el atajo; no se abrió nada");
        else if (_close is not null) _openAtHover = true; // se acaba de abrir con el mouse sobre la celda: el próximo clic lo cierra
    }
}
