using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets;

/// <summary>Cómo se ve lo apretado: <see cref="Icon"/> (celdas cuadradas y botones-glifo: el contenido se achica) o <see cref="Row"/> (filas anchas y botones de texto: solo se atenúa).</summary>
internal enum PressStyle { Icon, Row }

/// <summary>
/// Movimiento de la interfaz de los widgets y los paneles: piezas reusables (animar una propiedad, entrada con desplazamiento,
/// estado apretado, aparición de los popups). Regla general: todo respeta los ajustes. Si <see cref="Animations"/> da false (ajuste de
/// la barra o de Windows apagado) nada se anima: los estados cambian al instante. Las animaciones son de <c>BeginAnimation</c> sobre
/// <c>Opacity</c> y transformaciones (nada de layout) y siempre terminan soltando el reloj con el valor final ya fijado: en reposo
/// no queda ninguna animación viva.
/// </summary>
internal static class Motion
{
    /// <summary>Duraciones en ms.</summary>
    public const int PressMs = 80, ReleaseMs = 150, ShowMs = 200, HideMs = 120;

    /// <summary>Escala y opacidad del contenido apretado: variante ícono y opacidad de la variante fila.</summary>
    public const double IconScale = 0.88, IconOpacity = 0.8, RowOpacity = 0.7;

    public static readonly IEasingFunction EaseOut = Freeze(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction EaseIn = Freeze(new CubicEase { EasingMode = EasingMode.EaseIn });

    // La animación vigente por objeto y propiedad: un Completed de una animación ya reemplazada no debe pisar a la nueva.
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, DoubleAnimation>> Active = new();

    /// <summary>¿Hay que animar? Lo cablea <c>BarController</c> con los ajustes de animaciones de la barra y de Windows.</summary>
    public static Func<bool> Animations { get; set; } = static () => true;

    public static bool Enabled => Animations();

    private static T Freeze<T>(T easing) where T : Freezable
    {
        easing.Freeze();
        return easing;
    }

    // ---- Animar una propiedad ----

    /// <summary>
    /// Lleva <paramref name="prop"/> de <paramref name="from"/> (por defecto, el valor actual) a <paramref name="to"/>. Al terminar fija
    /// el valor final y suelta el reloj; <paramref name="done"/> se llama entonces (no si otra animación la reemplazó). Sin animaciones,
    /// fija el valor al instante y llama a <paramref name="done"/> de inmediato.
    /// </summary>
    public static void Animate(DependencyObject target, DependencyProperty prop, double to, int ms, IEasingFunction ease, double? from = null, Action? done = null)
    {
        var animatable = (IAnimatable)target;
        Dictionary<DependencyProperty, DoubleAnimation> active = Active.GetOrCreateValue(target);
        if (ms <= 0 || !Enabled)
        {
            active.Remove(prop);
            animatable.BeginAnimation(prop, null);
            target.SetValue(prop, to);
            done?.Invoke();
            return;
        }

        double start = from ?? (double)target.GetValue(prop);
        if (from is null && !active.ContainsKey(prop) && Math.Abs(start - to) < 1e-6)
        {
            done?.Invoke(); // ya está ahí y quieto: nada que animar (y ningún reloj que dejar vivo)
            return;
        }
        var animation = new DoubleAnimation(start, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd };
        animation.Completed += (_, _) =>
        {
            if (!active.TryGetValue(prop, out DoubleAnimation? current) || !ReferenceEquals(current, animation)) return;
            active.Remove(prop);
            target.SetValue(prop, to);
            animatable.BeginAnimation(prop, null);
            done?.Invoke();
        };
        active[prop] = animation;
        animatable.BeginAnimation(prop, animation);
    }

    /// <summary>Corta la animación de la propiedad (si hay) y fija <paramref name="value"/>.</summary>
    public static void Set(DependencyObject target, DependencyProperty prop, double value)
    {
        if (Active.TryGetValue(target, out Dictionary<DependencyProperty, DoubleAnimation>? active)) active.Remove(prop);
        ((IAnimatable)target).BeginAnimation(prop, null);
        target.SetValue(prop, value);
    }

    // ---- Entradas ----

    /// <summary>Aparición con fundido de 0 a 1 (solo si el elemento ya se ve: si no, nadie la vería y queda en su estado final).</summary>
    public static void FadeIn(UIElement element, int ms)
    {
        if (!element.IsVisible || !Enabled)
        {
            Set(element, UIElement.OpacityProperty, 1);
            return;
        }
        Animate(element, UIElement.OpacityProperty, 1, ms, EaseOut, from: 0);
    }

    /// <summary>Entrada con fundido y desplazamiento vertical de <paramref name="fromY"/> a 0 (ease-out).</summary>
    public static void Enter(UIElement element, double fromY, int ms)
    {
        TranslateTransform shift = ShiftOf(element);
        if (!element.IsVisible || !Enabled)
        {
            Set(element, UIElement.OpacityProperty, 1);
            Set(shift, TranslateTransform.YProperty, 0);
            return;
        }
        Animate(element, UIElement.OpacityProperty, 1, ms, EaseOut, from: 0);
        Animate(shift, TranslateTransform.YProperty, 0, ms, EaseOut, from: fromY);
    }

    /// <summary>Aparición con fundido y escala de <paramref name="fromScale"/> a 1 desde el centro (ease-out).</summary>
    public static void Pop(UIElement element, double fromScale, int ms)
    {
        ScaleTransform? scale = ScaleOf(element);
        if (!element.IsVisible || !Enabled || scale is null)
        {
            Set(element, UIElement.OpacityProperty, 1);
            if (scale is not null)
            {
                Set(scale, ScaleTransform.ScaleXProperty, 1);
                Set(scale, ScaleTransform.ScaleYProperty, 1);
            }
            return;
        }
        Animate(element, UIElement.OpacityProperty, 1, ms, EaseOut, from: 0);
        Animate(scale, ScaleTransform.ScaleXProperty, 1, ms, EaseOut, from: fromScale);
        Animate(scale, ScaleTransform.ScaleYProperty, 1, ms, EaseOut, from: fromScale);
    }

    // El elemento ya trae un TranslateTransform propio o se le pone uno.
    private static TranslateTransform ShiftOf(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform { IsFrozen: false } t) return t;
        var shift = new TranslateTransform();
        element.RenderTransform = shift;
        return shift;
    }

    /// <summary>La escala del elemento (centro 0,5 0,5), creándola si no tiene transformación; null si ya tiene otra que no es nuestra.</summary>
    internal static ScaleTransform? ScaleOf(UIElement element)
    {
        if (element.RenderTransform is ScaleTransform { IsFrozen: false } s) return s;
        if (element.RenderTransform is not { } current || (current.IsFrozen && current.Value.IsIdentity))
        {
            var scale = new ScaleTransform(1, 1);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            return scale;
        }
        return null;
    }

    // ---- Estado apretado ----

    /// <summary>
    /// Hover y apretado de una celda: fondo (hover → <see cref="BarResources.Hover"/>, apretado → <see cref="BarResources.Pressed"/>) y el
    /// efecto en el contenido según <paramref name="style"/>. No toca la lógica del clic: el dueño sigue disparándolo al soltar.
    /// Se salta el estado "apretado" si el mouse sale con el botón abajo (sin captura) y vuelve a él si vuelve a entrar con captura.
    /// </summary>
    public static PressVisual AttachPress(Border cell, PressStyle style = PressStyle.Icon, bool paintBackground = true, Func<bool>? restHover = null)
    {
        var press = new PressVisual(cell, style, paintBackground, restHover);
        cell.MouseEnter += (_, _) => press.SetOver(true);
        cell.MouseLeave += (_, _) => press.Leave();
        // handledEventsToo: los dueños marcan Handled en su propio down/up, y el efecto no depende del orden de los manejadores.
        cell.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => press.SetDown(true)), handledEventsToo: true);
        cell.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => press.SetDown(false)), handledEventsToo: true);
        cell.LostMouseCapture += (_, _) => press.SetDown(false);
        cell.MouseMove += (_, e) => { if (press.IsDown && cell.IsMouseCaptured) press.Track(e.GetPosition(cell)); };
        cell.Unloaded += (_, _) => press.Reset();
        return press;
    }
}

/// <summary>Estado visual de hover/apretado de una celda (ver <see cref="Motion.AttachPress"/>). Los dueños con lógica propia (tareas, bandeja, Zero) lo manejan a mano.</summary>
internal sealed class PressVisual
{
    private enum Back { Unset, Rest, Hover, Pressed }

    private readonly Border _cell;
    private readonly PressStyle _style;
    private readonly bool _paintBackground;
    private readonly Func<bool>? _restHover;
    private Back _back;
    private bool _over, _down, _suppressed, _hoverEnabled = true, _shown;
    private UIElement? _target;
    private ScaleTransform? _scale;

    public PressVisual(Border cell, PressStyle style, bool paintBackground, Func<bool>? restHover)
    {
        _cell = cell;
        _style = style;
        _paintBackground = paintBackground;
        _restHover = restHover;
    }

    /// <summary>Cambió algo visible (mouse encima o apretado).</summary>
    public event Action? Changed;

    public bool IsOver => _over;

    public bool IsDown => _down;

    /// <summary>Se está mostrando apretado (botón abajo, mouse encima, sin suprimir).</summary>
    public bool IsPressed => _shown;

    /// <summary>Mientras sea true no se muestra apretado (p. ej. empezó un arrastre): vuelve a escala 1 al instante. Se limpia al soltar.</summary>
    public bool Suppressed
    {
        get => _suppressed;
        set
        {
            if (_suppressed == value) return;
            _suppressed = value;
            Update(instant: true);
        }
    }

    /// <summary>false = sin fondo de hover (una celda que se arrastra). El dueño lo vuelve a poner al entrar el mouse.</summary>
    public bool HoverEnabled
    {
        get => _hoverEnabled;
        set
        {
            if (_hoverEnabled == value) return;
            _hoverEnabled = value;
            Update();
        }
    }

    public void SetOver(bool over)
    {
        if (_over == over) return;
        _over = over;
        Update();
    }

    /// <summary>El mouse salió. Sin captura, soltar afuera no es clic: el botón apretado se da por soltado.</summary>
    public void Leave()
    {
        _over = false;
        if (!_cell.IsMouseCaptured) _down = false;
        Update();
    }

    public void SetDown(bool down)
    {
        if (down ? _down : !_down && !_suppressed) return;
        _down = down;
        if (!down) _suppressed = false; // la supresión dura lo que dura el botón apretado
        Update();
    }

    /// <summary>Con el mouse capturado no hay Enter/Leave: la posición decide si "sigue encima".</summary>
    public void Track(Point position)
    {
        if (_suppressed) return;
        SetOver(new Rect(_cell.RenderSize).Contains(position));
    }

    /// <summary>Vuelve a pintar (cambió algo que el dueño aporta, como "la app está activa").</summary>
    public void Refresh() => Update();

    /// <summary>Vuelta al reposo al instante (la celda se descargó).</summary>
    public void Reset()
    {
        _over = false;
        _down = false;
        _suppressed = false;
        Update(instant: true);
    }

    private void Update(bool instant = false)
    {
        bool pressed = _down && _over && !_suppressed;
        if (_paintBackground)
        {
            bool restHover = _restHover?.Invoke() == true;
            // Un estado de reposo que se ve (la app activa en tareas) no se pisa con un fondo más claro: apretado conserva el hover.
            Back want = pressed && !restHover ? Back.Pressed
                : pressed || _hoverEnabled && (_over || restHover) ? Back.Hover
                : Back.Rest;
            if (want != _back)
            {
                _back = want;
                switch (want)
                {
                    case Back.Pressed: _cell.SetResourceReference(Border.BackgroundProperty, BarResources.Pressed); break;
                    case Back.Hover: _cell.SetResourceReference(Border.BackgroundProperty, BarResources.Hover); break;
                    default: _cell.Background = Brushes.Transparent; break; // no nulo: así recibe el mouse
                }
            }
        }
        if (pressed != _shown)
        {
            _shown = pressed;
            ApplyContent(pressed, instant);
        }
        Changed?.Invoke();
    }

    // El efecto va en el contenido (el hijo de la celda), no en el fondo.
    private void ApplyContent(bool pressed, bool instant)
    {
        UIElement? child = pressed ? _cell.Child : _target ?? _cell.Child;
        if (child is null) return;
        if (pressed && !ReferenceEquals(_target, child))
        {
            _target = child;
            _scale = null;
        }
        int ms = instant || !Motion.Enabled ? 0 : pressed ? Motion.PressMs : Motion.ReleaseMs;
        double opacity = !pressed ? 1 : _style == PressStyle.Icon ? Motion.IconOpacity : Motion.RowOpacity;
        Motion.Animate(child, UIElement.OpacityProperty, opacity, ms, Motion.EaseOut);
        if (_style != PressStyle.Icon) return;
        _scale ??= Motion.ScaleOf(child);
        if (_scale is null) return;
        double scale = pressed ? Motion.IconScale : 1;
        Motion.Animate(_scale, ScaleTransform.ScaleXProperty, scale, ms, Motion.EaseOut);
        Motion.Animate(_scale, ScaleTransform.ScaleYProperty, scale, ms, Motion.EaseOut);
    }
}

/// <summary>
/// Aparición y cierre animados del marco de un popup (paneles y desplegables). El marco lleva un margen transparente de
/// <see cref="Slack"/> arriba y abajo para que el desplazamiento no se recorte con los bordes de la ventana del popup: quien lo usa
/// compensa el offset vertical del popup (<see cref="Slack"/> hacia el lado de la barra). Abrir: fundido y 12 px desde el lado de la
/// barra, 200 ms ease-out. Cerrar (<see cref="BeginHide"/>): fundido y 8 px hacia la barra, 120 ms ease-in.
/// </summary>
internal sealed class PopupMotion
{
    public const double Slack = 12, ShowOffset = 12, HideOffset = 8;

    private readonly FrameworkElement _frame;
    private readonly TranslateTransform _shift = new();
    private double _dir = 1; // +1: el panel está arriba de la barra (la barra queda abajo)
    private int _version;

    public PopupMotion(FrameworkElement frame)
    {
        _frame = frame;
        frame.Margin = new Thickness(0, Slack, 0, Slack);
        frame.RenderTransform = _shift;
    }

    /// <summary>Se está cerrando con animación (el popup sigue abierto hasta que termine).</summary>
    public bool Hiding { get; private set; }

    /// <summary>Deja el marco listo y lanza la aparición. Va justo antes de <c>IsOpen = true</c>. <paramref name="above"/>: el panel se abre arriba de la barra.</summary>
    public void Show(bool above)
    {
        _dir = above ? 1 : -1;
        Reset();
        if (!Motion.Enabled) return;
        Motion.Set(_frame, UIElement.OpacityProperty, 0);
        Motion.Set(_shift, TranslateTransform.YProperty, _dir * ShowOffset);
        Motion.Animate(_frame, UIElement.OpacityProperty, 1, Motion.ShowMs, Motion.EaseOut);
        Motion.Animate(_shift, TranslateTransform.YProperty, 0, Motion.ShowMs, Motion.EaseOut);
    }

    /// <summary>Anima el cierre y al terminar llama a <paramref name="done"/> (el dueño cierra el popup). false = sin animaciones: cerrar ya.</summary>
    public bool BeginHide(Action done)
    {
        if (Hiding) return true;
        if (!Motion.Enabled) return false;
        Hiding = true;
        int version = ++_version;
        _frame.IsHitTestVisible = false; // mientras se va, no responde al mouse
        Motion.Animate(_frame, UIElement.OpacityProperty, 0, Motion.HideMs, Motion.EaseIn);
        Motion.Animate(_shift, TranslateTransform.YProperty, _dir * HideOffset, Motion.HideMs, Motion.EaseIn, done: () =>
        {
            if (version == _version) done();
        });
        return true;
    }

    /// <summary>Se pidió abrir durante el cierre: vuelve a abierto desde donde esté, sin parpadeo.</summary>
    public void CancelHide()
    {
        if (!Hiding) return;
        Hiding = false;
        _version++;
        _frame.IsHitTestVisible = true;
        Motion.Animate(_frame, UIElement.OpacityProperty, 1, Motion.ShowMs, Motion.EaseOut);
        Motion.Animate(_shift, TranslateTransform.YProperty, 0, Motion.ShowMs, Motion.EaseOut);
    }

    /// <summary>Estado abierto y quieto, sin animaciones vivas (el popup se cerró o va a abrirse sin animar).</summary>
    public void Reset()
    {
        _version++;
        Hiding = false;
        _frame.IsHitTestVisible = true;
        Motion.Set(_frame, UIElement.OpacityProperty, 1);
        Motion.Set(_shift, TranslateTransform.YProperty, 0);
    }
}
