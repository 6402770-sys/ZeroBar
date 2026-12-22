using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Composition;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Bar;

/// <summary>
/// Auto-ocultar de la barra (<see cref="AppearanceSettings.AutoHide"/>, SPEC §Bordes dinámicos, PLAN §Decisiones T5c). Las ventanas no se
/// mueven: el contenido de WPF (<c>RenderTransform</c> de la raíz) y la composición de Acrílico/Mica (<see cref="BackdropCompositor.Slide"/>)
/// se deslizan juntos hacia el borde, y la región de las dos ventanas (la aplica <see cref="BarController"/> con <see cref="Region"/>) queda
/// en una franja de <see cref="AutoHidePolicy.RevealStripPx"/> px pegada al borde. Como nada cambia de lugar ni de orden Z, el seguimiento de
/// la <see cref="BackdropWindow"/> desde <c>WM_WINDOWPOSCHANGED</c> no se entera.
/// <list type="bullet">
/// <item>Mouse: <c>WM_MOUSEMOVE</c> en la ventana (la franja, oculta) muestra; <c>WM_MOUSELEAVE</c> (<c>TrackMouseEvent</c>) arranca una
/// gracia de un tiro de <see cref="AutoHidePolicy.HideDelayMs"/> ms y después se oculta.</item>
/// <item><c>WhenTouched</c>: <see cref="WindowTouchWatcher"/> (hooks de eventos acotados) dice si alguna ventana toca la barra.</item>
/// <item>El menú del área vacía la mantiene visible mientras está abierto (<see cref="SetHeld"/>).</item>
/// </list>
/// Sin timers permanentes ni polling. Las decisiones son de <see cref="AutoHidePolicy"/> (Core). Hilo de UI.
/// </summary>
public sealed class AutoHideController
{
    private readonly BarWindow _window;
    private readonly Action _regionChanged;
    private readonly TranslateTransform _slide = new();
    private readonly DispatcherTimer _grace;
    private readonly WindowTouchWatcher _touch;
    private BackdropCompositor? _composition;

    private AutoHideMode _mode = AutoHideMode.Never;
    private BarEdge _edge = BarEdge.Bottom;
    private PixelRect _bounds;
    private double _scale = 1;
    private int _duration;
    private AutoHidePhase _phase = AutoHidePhase.Shown;
    private bool _initialized, _pointerOver, _tracking, _held, _touched, _stopped;
    private int _token;

    /// <param name="regionChanged">La región que corresponde cambió: la barra la vuelve a pedir con <see cref="Region"/>.</param>
    public AutoHideController(BarWindow window, Action regionChanged)
    {
        _window = window;
        _regionChanged = regionChanged;
        _window.InputRoot.RenderTransform = _slide;
        _grace = new DispatcherTimer(DispatcherPriority.Normal, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(AutoHidePolicy.HideDelayMs) };
        _grace.Tick += (_, _) =>
        {
            _grace.Stop(); // de un tiro
            Evaluate(animate: true);
        };
        _touch = new WindowTouchWatcher(action => window.Dispatcher.BeginInvoke(action, DispatcherPriority.Background));
        _touch.Changed += OnTouchChanged;
        _window.Pointer += OnPointer;
        _window.DragPresence += OnDragPresence;
    }

    /// <summary>Si la barra está oculta o ocultándose.</summary>
    public bool IsHidden => _phase is AutoHidePhase.Hidden or AutoHidePhase.Hiding;

    /// <summary><see cref="IsHidden"/> cambió (empezó a ocultarse o a mostrarse). Lo usan los widgets que animan solos (visualizer) para detenerse con la barra oculta.</summary>
    public event Action? HiddenChanged;

    /// <summary>
    /// Nuevos ajustes o geometría (desde <see cref="BarController"/> en cada dibujo): modo, borde, rect de la ventana, duración y zona que
    /// hay que tocar. La primera vez aplica el estado sin animar.
    /// </summary>
    public void Update(BarLayout layout, AppearanceSettings appearance, double scale)
    {
        if (_stopped) return;
        bool first = !_initialized;
        _initialized = true;
        bool geometryChanged = !first && (layout.Window != _bounds || appearance.Position != _edge || Math.Abs(scale - _scale) > 0.001);
        _bounds = layout.Window;
        _edge = appearance.Position;
        _scale = scale;
        _duration = SurfaceTransitions.DurationMs(appearance.Animations, SystemParameters.ClientAreaAnimation);

        if (appearance.AutoHide != _mode || first)
        {
            if (appearance.AutoHide != _mode) Log.Info($"auto-ocultar: {_mode} -> {appearance.AutoHide}");
            _mode = appearance.AutoHide;
            _grace.Stop();
            _pointerOver = CursorOverBar();
            if (_mode == AutoHideMode.WhenTouched)
            {
                _touch.Attach(AutoHidePolicy.TouchZone(layout));
                _touched = _touch.Touched;
            }
            else
            {
                _touch.Detach();
                _touched = false;
            }
        }
        else if (_mode == AutoHideMode.WhenTouched)
        {
            _touch.SetZone(AutoHidePolicy.TouchZone(layout));
        }

        // Otro alto, otro borde u otra escala: el desplazamiento de "oculta" ya no es el mismo; se reubica sin animar.
        if (geometryChanged && _phase != AutoHidePhase.Shown) Slide(hide: IsHidden, durationMs: 0);
        Evaluate(animate: !first);
    }

    /// <summary>La región que corresponde (relativa a la ventana) dada la del layout <paramref name="layout"/>.</summary>
    public IReadOnlyList<HitRegion> Region(IReadOnlyList<HitRegion> layout)
    {
        if (!_initialized || _bounds.IsEmpty) return layout;
        return AutoHidePolicy.Region(AutoHidePolicy.RegionFor(_phase, _mode, _touched), layout, _bounds, _edge);
    }

    /// <summary>
    /// La composición de Acrílico/Mica vigente (null con Sólido). Una nueva arranca ya en la posición actual (oculta o visible), sin animar.
    /// </summary>
    public void SetComposition(BackdropCompositor? composition)
    {
        if (ReferenceEquals(composition, _composition)) return;
        _composition = composition;
        if (composition is null || !_initialized) return;
        composition.Slide(AutoHidePolicy.SlideOffset(_edge, _bounds.Height, IsHidden), 0);
        composition.SetVisible(_phase != AutoHidePhase.Hidden);
    }

    /// <summary>Algo de la barra (su menú) está abierto: no se oculta hasta que se cierre.</summary>
    public void SetHeld(bool held)
    {
        if (_stopped || held == _held) return;
        _held = held;
        if (!held)
        {
            // Mientras estuvo abierto el menú, los mensajes del mouse fueron a él: se mira una vez dónde quedó el cursor.
            _pointerOver = CursorOverBar();
            _grace.Stop();
        }
        Evaluate(animate: true);
    }

    /// <summary>Apagado limpio: suelta los hooks y la gracia. La barra queda como esté (la ventana se cierra enseguida).</summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        _grace.Stop();
        _touch.Detach();
        _window.Pointer -= OnPointer;
        _window.DragPresence -= OnDragPresence;
    }

    // ---- Eventos ----

    private void OnPointer(PointerMessage message)
    {
        if (_stopped) return;
        switch (message)
        {
            case PointerMessage.Move:
                if (!_tracking) _tracking = NativeWindow.TrackMouseLeave(_window.Handle);
                PointerEntered();
                break;
            case PointerMessage.Leave:
                _tracking = false;
                PointerLeft();
                break;
        }
    }

    // Un arrastre de otra ventana cuenta como el mouse encima, sin TrackMouseLeave: el mouse es del origen y avisaría la salida en el acto.
    private void OnDragPresence(bool over)
    {
        if (_stopped) return;
        if (over) PointerEntered();
        else PointerLeft();
    }

    private void PointerEntered()
    {
        if (_pointerOver && !_grace.IsEnabled) return; // lo más común: el mouse se mueve sobre la barra visible
        _pointerOver = true;
        _grace.Stop();
        Evaluate(animate: true);
    }

    private void PointerLeft()
    {
        if (!_pointerOver) return;
        _pointerOver = false;
        if (_mode == AutoHideMode.Never) return;
        _grace.Stop();
        _grace.Start(); // la gracia cuenta como "mouse encima" hasta que vence
    }

    private void OnTouchChanged(bool touched)
    {
        if (_stopped || _mode != AutoHideMode.WhenTouched || touched == _touched) return;
        _touched = touched;
        Log.Info(touched ? "auto-ocultar: una ventana toca la barra" : "auto-ocultar: ninguna ventana toca la barra");
        Evaluate(animate: true);
    }

    // ---- Estado ----

    private void Evaluate(bool animate)
    {
        if (_stopped || !_initialized) return;
        bool hide = AutoHidePolicy.ShouldHide(_mode, _pointerOver || _grace.IsEnabled, _held, _touched);
        if (hide != IsHidden) Slide(hide, animate ? _duration : 0);
        else _regionChanged(); // misma fase, pero la región puede depender de "tocada" o del modo
    }

    /// <summary>Desliza el contenido de WPF y la composición juntos hasta oculto o visible (150 ms ease-out, o de golpe con 0).</summary>
    private void Slide(bool hide, int durationMs)
    {
        int token = ++_token;
        int offset = AutoHidePolicy.SlideOffset(_edge, _bounds.Height, hide);
        bool wasHidden = IsHidden;
        _phase = hide ? AutoHidePhase.Hiding : AutoHidePhase.Showing;
        if (wasHidden != IsHidden) HiddenChanged?.Invoke();
        if (!hide) _composition?.SetVisible(true);
        _regionChanged(); // la ventana entera mientras se desliza: la región no recorta el movimiento
        _composition?.Slide(offset, durationMs);

        double y = offset / _scale;
        if (durationMs <= 0)
        {
            Complete(token, hide, y);
            return;
        }
        var animation = new DoubleAnimation(y, TimeSpan.FromMilliseconds(durationMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        animation.Completed += (_, _) => Complete(token, hide, y);
        _slide.BeginAnimation(TranslateTransform.YProperty, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private void Complete(int token, bool hide, double y)
    {
        if (token != _token) return; // otra animación tomó el control
        _slide.Y = y; // primero el valor final y después se suelta la animación: sin parpadeo
        _slide.BeginAnimation(TranslateTransform.YProperty, null);
        _phase = hide ? AutoHidePhase.Hidden : AutoHidePhase.Shown;
        if (hide) _composition?.SetVisible(false);
        _regionChanged();
    }

    private bool CursorOverBar() =>
        !_bounds.IsEmpty && NativeWindow.CursorPosition() is { } p && AutoHidePolicy.Contains(_bounds, p.X, p.Y);
}
