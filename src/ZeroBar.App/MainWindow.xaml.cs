using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using ZeroBar.App.Shell;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App;

/// <summary>
/// Ventana provisoria de T4 (T5 la reemplaza): sin bordes, sin botón en la barra de tareas, siempre arriba. Su posición la fija
/// <see cref="ShellHost"/> en píxeles físicos (nada de Left/Top de WPF).
/// </summary>
public partial class MainWindow : Window
{
    private readonly ShellHost _host;
    private bool _allowClose;

    public MainWindow(ShellHost host)
    {
        _host = host;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnStateChanged;
    }

    public nint Handle => new WindowInteropHelper(this).Handle;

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
        _host.PlaceWindow(hwnd);
        HwndSource.FromHwnd(hwnd)?.AddHook(_host.WndProc);
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized) return;
        WindowState = WindowState.Normal;
        _host.RequestLayout();
    }
}
