using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Platform.Composition;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Bar;

/// <summary>
/// La ventana de atrás de la barra con Acrílico/Mica (docs/SPIKE-render.md §Técnica elegida, punto 4): sin contenido WPF, solo la
/// composición de <see cref="BackdropCompositor"/>. Es un <see cref="Window"/> de WPF vacío (no un hwnd propio) porque es lo que se
/// probó en el spike (c2-host / c2-mica) y reusa tal cual el vidrio de DWM y los estilos de <see cref="BarWindow"/>; un hwnd propio
/// obligaría a registrar una clase y a garantizar a mano que la superficie no pinte opaca.
/// <para>
/// Es <b>dueña</b> de la <see cref="BarWindow"/> (<c>GWLP_HWNDPARENT</c>, sin recrear la barra), así que Windows la mantiene debajo.
/// Además la sigue en cada <c>WM_WINDOWPOSCHANGED</c> de la barra con <c>SetWindowPos</c> sin activar y <c>insertAfter</c> = la barra:
/// mismo rect y justo debajo en el orden Z, también cuando <see cref="ShellHost"/> manda la barra al fondo por una app en pantalla completa y
/// cuando la devuelve a topmost. La región (hit-test) la copia <see cref="BarController"/> con <see cref="ApplyRegion"/>.
/// </para>
/// <para>
/// Se crea con <see cref="TryOpen"/> al pasar a Acrílico/Mica y se destruye con <see cref="Release"/> al volver a Sólido o al apagar.
/// <b>Hay que soltar a la barra antes de destruirla</b>: destruir un dueño destruye a sus ventanas, y <see cref="Release"/> lo hace primero.
/// Si el proceso muere, mueren las dos. Hilo de UI.
/// </para>
/// </summary>
public sealed class BackdropWindow : Window
{
    private readonly BarWindow _bar;
    private readonly BackdropKind _kind;
    private readonly BackdropStyle _style;
    private BackdropCompositor? _compositor;
    private BackdropFailure _failure;
    private string? _detail;
    private nint _hwnd;
    private bool _allowClose, _released, _syncing;

    private BackdropWindow(BarWindow bar, BackdropKind kind, BackdropStyle style)
    {
        _bar = bar;
        _kind = kind;
        _style = style;
        Title = "ZeroBar (fondo)";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AllowsTransparency = false;
        Background = Brushes.Transparent;
        SourceInitialized += OnSourceInitialized;
    }

    /// <summary>La composición de esta ventana; solo válida mientras no se llamó a <see cref="Release"/>.</summary>
    public BackdropCompositor Compositor => _compositor ?? throw new InvalidOperationException("la ventana de fondo ya se liberó");

    /// <summary>
    /// Crea la ventana, la hace dueña de la barra y la deja debajo de ella. Null si no se pudo (nada queda a medias: la barra sigue sin dueño);
    /// <paramref name="failure"/> dice si es que Mica no existe (no volver a probar) o un error.
    /// </summary>
    public static BackdropWindow? TryOpen(BarWindow bar, BackdropKind kind, BackdropStyle style, out BackdropFailure failure, out string? detail)
    {
        failure = BackdropFailure.None;
        detail = null;
        var window = new BackdropWindow(bar, kind, style);
        try
        {
            window.Show(); // SourceInitialized crea la composición antes de mostrarla
            if (window._compositor is null)
            {
                failure = window._failure == BackdropFailure.None ? BackdropFailure.Error : window._failure;
                detail = window._detail;
                window.Discard();
                return null;
            }

            NativeWindow.SetOwner(bar.Handle, window._hwnd); // la barra pasa a ser de la ventana de fondo
            window.Follow(force: true);
            bar.PositionChanged += window.OnBarPositionChanged;
            return window;
        }
        catch (Exception ex)
        {
            failure = BackdropFailure.Error;
            detail = ex.Message;
            Log.Error("no se pudo abrir la ventana de fondo", ex);
            window.Release();
            return null;
        }
    }

    /// <summary>La misma región que la barra (una <c>HRGN</c> propia por ventana): fuera de las superficies los clics siguen de largo.</summary>
    public void ApplyRegion(IReadOnlyList<HitRegion> regions)
    {
        if (_released || _hwnd == 0) return;
        try { WindowRegion.Apply(_hwnd, regions); }
        catch (Exception ex) { Log.Error("no se pudo aplicar la región de la ventana de fondo", ex); }
    }

    /// <summary>
    /// Suelta a la barra (sin dueño), libera la composición y cierra la ventana. Idempotente. Va en este orden porque destruir al dueño
    /// destruye a la barra.
    /// </summary>
    public void Release()
    {
        if (_released) return;
        _released = true;
        _bar.PositionChanged -= OnBarPositionChanged;
        try { NativeWindow.SetOwner(_bar.Handle, 0); }
        catch (Exception ex) { Log.Error("no se pudo soltar a la barra de la ventana de fondo", ex); }
        Discard();
    }

    // Libera la composición y cierra la ventana (la barra ya no es de ella).
    private void Discard()
    {
        _released = true;
        try { _compositor?.Dispose(); }
        catch (Exception ex) { Log.Warn("error al liberar la composición", ex); }
        _compositor = null;
        _allowClose = true;
        try { Close(); }
        catch (Exception ex) { Log.Warn("error al cerrar la ventana de fondo", ex); }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Un cierre externo (WM_CLOSE) se ignora: destruir a la dueña se llevaría a la barra.
        e.Cancel = !_allowClose && !Dispatcher.HasShutdownStarted;
        base.OnClosing(e);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        NativeWindow.AddToolWindowStyles(_hwnd);

        var source = HwndSource.FromHwnd(_hwnd);
        if (source?.CompositionTarget is { } target) target.BackgroundColor = Colors.Transparent;
        foreach (string step in Glass.Apply(_hwnd)) Log.Warn($"vidrio de DWM (fondo): falló {step}");
        source?.AddHook(OnMessage);
        ActiveLook.Apply(_hwnd); // si no, el backdrop del host cae a su color de reserva cuando Windows la da por inactiva

        NativeWindow.SetBounds(_hwnd, NativeWindow.GetBounds(_bar.Handle));
        _compositor = BackdropCompositor.TryCreate(_hwnd, _kind, _style, out _failure, out _detail);
    }

    // El rect lo manda la barra: se ignora lo que WPF quiera hacer por DPI o por minimizar.
    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (ActiveLook.TryHandle(hwnd, (uint)msg, lParam, out nint result))
        {
            handled = true;
            return result;
        }
        if (ShellMessages.Classify((uint)msg, wParam) is ShellMessage.DpiChanged or ShellMessage.MinimizeRequested) handled = true;
        return 0;
    }

    private void OnBarPositionChanged(bool zOrderChanged)
    {
        if (_syncing || _released) return;
        try { Follow(force: zOrderChanged); }
        catch (Exception ex) { Log.Error("la ventana de fondo no pudo seguir a la barra", ex); }
    }

    /// <summary>
    /// Mismo rect que la barra y justo debajo de ella en el orden Z (<c>SetWindowPos</c> con insertAfter = la barra, sin activar). Con
    /// <paramref name="force"/> false no hace nada si el rect ya coincide. Mover a la dueña por debajo de su ventana no mueve a la barra,
    /// pero igual puede generar otro <c>WM_WINDOWPOSCHANGED</c> en ella: <see cref="_syncing"/> corta el rebote.
    /// </summary>
    private void Follow(bool force)
    {
        PixelRect bounds = NativeWindow.GetBounds(_bar.Handle);
        if (!force && bounds == NativeWindow.GetBounds(_hwnd)) return;
        _syncing = true;
        try { NativeWindow.PlaceBehind(_hwnd, _bar.Handle, bounds); }
        finally { _syncing = false; }
    }
}
