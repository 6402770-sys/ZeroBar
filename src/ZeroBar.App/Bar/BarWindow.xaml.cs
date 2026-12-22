using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ZeroBar.App.Shell;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Bar;

/// <summary>
/// La ventana de la barra (docs/SPIKE-render.md §Técnica elegida): WPF sin <c>AllowsTransparency</c>, con el marco de DWM extendido
/// para que el alfa 0 sea transparente de verdad. Su rect lo fija <see cref="ShellHost"/> en píxeles físicos (nada de
/// Left/Top de WPF) y su forma es una región de ventana que arma <see cref="BarController"/>. Solo se cierra por el apagado propio.
/// </summary>
public partial class BarWindow : Window
{
    private readonly ShellHost _host;
    private bool _allowClose;

    public BarWindow(ShellHost host)
    {
        _host = host;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnStateChanged;

        // La ventana entera recibe los arrastres para avisar que hay uno encima; solo los botones que lo digan aceptan soltar.
        AllowDrop = true;
        PreviewDragEnter += (_, _) => DragPresence?.Invoke(true);
        PreviewDragLeave += (_, _) => DragPresence?.Invoke(false);
        PreviewDrop += (_, _) => DragPresence?.Invoke(false);
        DragEnter += RejectDrop;
        DragOver += RejectDrop;
    }

    private static void RejectDrop(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    public nint Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Capa de las superficies (una <see cref="SurfaceView"/> por isla).</summary>
    public Canvas SurfaceCanvas => SurfaceLayer;

    /// <summary>Capa del contenido (un <see cref="ZonePanel"/> por zona).</summary>
    public Canvas ContentCanvas => ContentLayer;

    /// <summary>Raíz de las dos capas: ahí llegan los clics que ningún widget marcó como manejados.</summary>
    public FrameworkElement InputRoot => Root;

    /// <summary>Windows cambió el tema claro/oscuro o el acento (<c>WM_SETTINGCHANGE "ImmersiveColorSet"</c>).</summary>
    public event Action? SystemColorsChanged;

    /// <summary><c>WM_MOUSEMOVE</c> / <c>WM_MOUSELEAVE</c> de la ventana (para el auto-ocultar; no se marcan como manejados).</summary>
    public event Action<PointerMessage>? Pointer;

    /// <summary>
    /// Un arrastre de otra ventana (OLE) entró a la barra (true) o salió (false). Mientras dura, el mouse es del origen y
    /// <see cref="Pointer"/> no avisa: lo usa el auto-ocultar.
    /// </summary>
    public event Action<bool>? DragPresence;

    /// <summary>
    /// La ventana cambió de lugar, de tamaño o de orden Z (<c>WM_WINDOWPOSCHANGED</c>; el argumento dice si cambió el orden Z). La
    /// <see cref="BackdropWindow"/> la sigue desde acá (rect y justo debajo en el orden Z).
    /// </summary>
    public event Action<bool>? PositionChanged;

    /// <summary>La ventana solo se cierra por el apagado propio (no por Alt+F4 ni nada externo).</summary>
    public void CloseForShutdown()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !_allowClose;
        base.OnClosing(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        nint hwnd = Handle;
        NativeWindow.AddToolWindowStyles(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is { } target) target.BackgroundColor = Colors.Transparent;
        foreach (string step in Glass.Apply(hwnd)) Log.Warn($"vidrio de DWM: falló {step}");

        _host.PlaceWindow(hwnd);
        source?.AddHook(_host.WndProc);
        source?.AddHook(OnMessage);
    }

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        PointerMessage pointer = ShellMessages.ClassifyPointer((uint)msg);
        if (pointer != PointerMessage.None) Pointer?.Invoke(pointer);
        else if (ShellMessages.IsColorSetChange((uint)msg, lParam)) SystemColorsChanged?.Invoke();
        else if (ShellMessages.IsWindowPosChanged((uint)msg, lParam, out bool zOrderChanged)) PositionChanged?.Invoke(zOrderChanged);
        return 0;
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized) return;
        WindowState = WindowState.Normal;
        _host.RequestLayout();
    }
}
