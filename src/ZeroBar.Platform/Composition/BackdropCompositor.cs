// Origen: spikes/BorderRenderProbe/Surfaces.cs (SingleWindowSurface, la ventana de atrás de c2-host y c2-mica) y Native.cs
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.WinRT;
using Windows.Win32.System.WinRT.Composition;
using WinRT;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Theme;
using WUC = Windows.UI.Composition;

namespace ZeroBar.Platform.Composition;

/// <summary>Qué backdrop de composición va detrás de las superficies.</summary>
public enum BackdropKind
{
    /// <summary><c>CreateHostBackdropBrush()</c>: acrílico del sistema.</summary>
    Acrylic,
    /// <summary><c>TryCreateBlurredWallpaperBackdropBrush()</c>: Mica real (Windows 11).</summary>
    Mica,
}

/// <summary>Por qué no se pudo crear o cambiar el backdrop (<see cref="BackdropFailure.MicaUnavailable"/>: caer a Sólido y no volver a probar).</summary>
public enum BackdropFailure { None, MicaUnavailable, Error }

/// <summary>
/// Tinte sobre el backdrop y contorno de cada superficie. <see cref="OutlineWidthPx"/> es el ancho visible en píxeles físicos
/// (0 = sin contorno): el trazo se dibuja centrado en el borde y el clip deja pasar solo la mitad de adentro.
/// </summary>
public readonly record struct BackdropStyle(Argb Tint, Argb Outline, int OutlineWidthPx);

/// <summary>
/// Composición del fondo Acrílico/Mica detrás de la ventana de la barra (docs/SPIKE-render.md §Técnica elegida, punto 4). Sin WPF: recibe
/// datos planos (rects en píxeles de la ventana, radio, colores ARGB). Por superficie mantiene un <c>ContainerVisual</c> con clip
/// redondeado cuyo <c>Size</c> sigue al contenedor por <c>ExpressionAnimation</c>, y como hijos el backdrop, el tinte y el
/// contorno (mismo trazo que el clip, así se mueven juntos). Los cambios de rect y opacidad son animaciones de composición: corren en
/// DWM, sin costo por cuadro en el hilo de UI.
/// <para>
/// Hilo de UI (el de la ventana). La cola de despacho y el <c>Compositor</c> se crean una sola vez por proceso y se reusan entre
/// ventanas; cada instancia tiene su <c>DesktopWindowTarget</c> y debe liberarse con <see cref="Dispose"/> <i>antes</i> de destruir la ventana.
/// </para>
/// </summary>
public sealed class BackdropCompositor : IDisposable
{
    private const double AnimationEaseX1 = 0.33, AnimationEaseY1 = 1, AnimationEaseX2 = 0.68, AnimationEaseY2 = 1; // ease-out cúbica (≈ CubicEase de WPF)

    // Una sola vez por hilo de UI. El controlador se guarda para que la cola viva todo el proceso.
    private static Windows.System.DispatcherQueueController? s_queueController;
    private static WUC.Compositor? s_compositor;

    /// <summary>Mica solo existe en Windows 11 (build 22000+). Aun así <see cref="TryCreate"/> / <see cref="SetKind"/> verifican que el pincel exista.</summary>
    public static bool IsMicaSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    private readonly WUC.Compositor _compositor;
    private readonly Windows.UI.Composition.Desktop.DesktopWindowTarget _target;
    private readonly WUC.ContainerVisual _root;
    private readonly WUC.CubicBezierEasingFunction _ease;
    private readonly Dictionary<int, Surface> _surfaces = [];
    private BackdropKind _kind;
    private BackdropStyle _style;
    private bool _disposed;

    private BackdropCompositor(nint hwnd, BackdropKind kind, BackdropStyle style)
    {
        _kind = kind;
        _style = style;
        _compositor = SharedCompositor();
        if (!Accent.EnableHostBackdrop(hwnd)) throw new InvalidOperationException("SetWindowCompositionAttribute(ACCENT_ENABLE_HOSTBACKDROP) falló");

        _target = CreateTarget(_compositor, hwnd);
        _root = _compositor.CreateContainerVisual();
        _target.Root = _root;
        _ease = _compositor.CreateCubicBezierEasingFunction(
            new Vector2((float)AnimationEaseX1, (float)AnimationEaseY1), new Vector2((float)AnimationEaseX2, (float)AnimationEaseY2));
    }

    /// <summary>
    /// Crea la composición sobre <paramref name="hwnd"/> (ya con su vidrio de DWM). Devuelve null y la causa si no se pudo; con
    /// <see cref="BackdropFailure.MicaUnavailable"/> el llamador debe dibujar Sólido (ya se logueó).
    /// </summary>
    public static BackdropCompositor? TryCreate(nint hwnd, BackdropKind kind, BackdropStyle style, out BackdropFailure failure, out string? detail)
    {
        failure = BackdropFailure.None;
        detail = null;
        BackdropCompositor? created = null;
        try
        {
            created = new BackdropCompositor(hwnd, kind, style);
            if (!created.BrushIsAvailable(kind))
            {
                failure = BackdropFailure.MicaUnavailable;
                detail = "el compositor no dio el pincel de Mica (TryCreateBlurredWallpaperBackdropBrush devolvió null)";
                Log.Warn($"composición: {detail}");
                created.Dispose();
                return null;
            }
            return created;
        }
        catch (Exception ex)
        {
            failure = BackdropFailure.Error;
            detail = ex.Message;
            Log.Error("composición: no se pudo crear el backdrop", ex);
            created?.Dispose();
            return null;
        }
    }

    /// <summary>Cambia entre Acrílico y Mica en todas las superficies. False (sin cambios) si es Mica y el compositor no da el pincel.</summary>
    public bool SetKind(BackdropKind kind)
    {
        if (_disposed || kind == _kind) return !_disposed;
        if (!BrushIsAvailable(kind))
        {
            Log.Warn("composición: el compositor no dio el pincel de Mica (TryCreateBlurredWallpaperBackdropBrush devolvió null)");
            return false;
        }
        _kind = kind;
        foreach (var s in _surfaces.Values) s.BackdropSprite.Brush = CreateBackdropBrush(kind);
        return true;
    }

    /// <summary>Tinte y contorno de todas las superficies (los de las que se creen después también). Sin efecto si no cambió.</summary>
    public void SetStyle(BackdropStyle style)
    {
        if (_disposed || style == _style) return;
        _style = style;
        foreach (var s in _surfaces.Values) s.ApplyStyle(style);
    }

    /// <summary>
    /// Pone la superficie <paramref name="key"/> en <paramref name="rect"/> (relativo a la ventana, en píxeles físicos) con el radio dado.
    /// Si no existía, se crea ahí sin animar el rect. Con <paramref name="animate"/> y duración &gt; 0 anima Offset/Size desde donde
    /// está ahora; con <paramref name="fadeIn"/> anima la opacidad hasta 1 (una superficie nueva arranca en 0). Sin animación
    /// aplica directo y deja la opacidad en 1. El radio nunca se anima.
    /// </summary>
    public void Place(int key, PixelRect rect, int radius, int durationMs, bool animate, bool fadeIn)
    {
        if (_disposed) return;
        bool isNew = !_surfaces.TryGetValue(key, out Surface? s);
        if (s is null)
        {
            s = new Surface(this, rect, radius);
            _surfaces[key] = s;
            _root.Children.InsertAtTop(s.Container);
        }
        s.SetRadius(radius);

        bool animateRect = animate && !isNew && durationMs > 0;
        bool animateFade = fadeIn && durationMs > 0;
        if (animateRect) AnimateRect(s, rect, durationMs);
        else SetRect(s, rect);

        if (animateFade)
        {
            if (isNew) s.Container.Opacity = 0f;
            AnimateOpacity(s, 1f, durationMs);
        }
        else
        {
            s.Container.StopAnimation("Opacity");
            s.Container.Opacity = 1f;
        }
    }

    /// <summary>Opacidad → 0 en <paramref name="durationMs"/>; la superficie se quita después con <see cref="Prune"/>. Sin duración, la quita ya.</summary>
    public void Fade(int key, int durationMs)
    {
        if (_disposed || !_surfaces.TryGetValue(key, out Surface? s)) return;
        if (durationMs > 0) AnimateOpacity(s, 0f, durationMs);
        else Remove(key);
    }

    /// <summary>Quita la superficie ya.</summary>
    public void Remove(int key)
    {
        if (_disposed || !_surfaces.Remove(key, out Surface? s)) return;
        _root.Children.Remove(s.Container);
        s.Dispose();
    }

    /// <summary>
    /// Auto-ocultar (T5c): desliza todas las superficies juntas en vertical hasta <paramref name="offsetY"/> px (Offset de la raíz; 0 =
    /// visible) con la misma curva que WPF, o de golpe con duración 0. Independiente de las animaciones de cada superficie.
    /// </summary>
    public void Slide(int offsetY, int durationMs)
    {
        if (_disposed) return;
        var to = new Vector3(0, offsetY, 0);
        if (durationMs <= 0)
        {
            _root.StopAnimation("Offset");
            _root.Offset = to;
            return;
        }
        var offset = _compositor.CreateVector3KeyFrameAnimation();
        offset.InsertKeyFrame(1f, to, _ease);
        offset.Duration = TimeSpan.FromMilliseconds(durationMs);
        _root.StartAnimation("Offset", offset);
    }

    /// <summary>Muestra u oculta todo el árbol (oculta del todo, DWM no compone el desenfoque de algo que ya salió de la ventana).</summary>
    public void SetVisible(bool visible)
    {
        if (_disposed) return;
        _root.IsVisible = visible;
    }

    /// <summary>Quita todas las superficies cuya clave no esté en <paramref name="keep"/> (las que terminaron de desvanecerse).</summary>
    public void Prune(IReadOnlyCollection<int> keep)
    {
        if (_disposed) return;
        foreach (int key in _surfaces.Keys.Where(k => !keep.Contains(k)).ToArray()) Remove(key);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _root.Children.RemoveAll();
            foreach (var s in _surfaces.Values) s.Dispose();
            _surfaces.Clear();
            _target.Root = null;
            _target.Dispose();
            _root.Dispose();
            _ease.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("composición: error al liberar el backdrop", ex);
        }
    }

    // ---- Animación ----

    private static void SetRect(Surface s, PixelRect r)
    {
        s.Container.StopAnimation("Offset");
        s.Container.StopAnimation("Size");
        s.Container.Offset = new Vector3(r.X, r.Y, 0);
        s.Container.Size = new Vector2(r.Width, r.Height);
    }

    // Sin keyframe en 0: arranca desde el valor que tiene la propiedad ahora, aunque haya otra animación a mitad (como SnapshotAndReplace de WPF).
    private void AnimateRect(Surface s, PixelRect r, int durationMs)
    {
        var duration = TimeSpan.FromMilliseconds(durationMs);
        var offset = _compositor.CreateVector3KeyFrameAnimation();
        offset.InsertKeyFrame(1f, new Vector3(r.X, r.Y, 0), _ease);
        offset.Duration = duration;
        var size = _compositor.CreateVector2KeyFrameAnimation();
        size.InsertKeyFrame(1f, new Vector2(r.Width, r.Height), _ease);
        size.Duration = duration;
        s.Container.StartAnimation("Offset", offset);
        s.Container.StartAnimation("Size", size);
    }

    private void AnimateOpacity(Surface s, float to, int durationMs)
    {
        var opacity = _compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1f, to, _ease);
        opacity.Duration = TimeSpan.FromMilliseconds(durationMs);
        s.Container.StartAnimation("Opacity", opacity);
    }

    // ---- Pinceles ----

    private WUC.CompositionBrush? CreateBackdropBrush(BackdropKind kind) => kind == BackdropKind.Mica
        ? _compositor.TryCreateBlurredWallpaperBackdropBrush()
        : _compositor.CreateHostBackdropBrush();

    private bool BrushIsAvailable(BackdropKind kind)
    {
        if (kind == BackdropKind.Acrylic) return true;
        var probe = CreateBackdropBrush(kind);
        probe?.Dispose();
        return probe is not null;
    }

    private static Windows.UI.Color ToColor(Argb c) => Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);

    // ---- Contexto compartido y puente con Win32 ----

    private static WUC.Compositor SharedCompositor()
    {
        if (s_compositor is not null) return s_compositor;
        if (Windows.System.DispatcherQueue.GetForCurrentThread() is null)
        {
            var options = new DispatcherQueueOptions
            {
                dwSize = (uint)Marshal.SizeOf<DispatcherQueueOptions>(),
                threadType = DISPATCHERQUEUE_THREAD_TYPE.DQTYPE_THREAD_CURRENT,
                apartmentType = DISPATCHERQUEUE_THREAD_APARTMENTTYPE.DQTAT_COM_STA,
            };
            PInvoke.CreateDispatcherQueueController(options, out Windows.System.DispatcherQueueController controller).ThrowOnFailure();
            s_queueController = controller;
        }
        s_compositor = new WUC.Compositor();
        return s_compositor;
    }

    /// <summary>
    /// <c>ICompositorDesktopInterop::CreateDesktopWindowTarget</c> sobre el IUnknown del compositor. La IID sale de CsWin32; la llamada va
    /// por la ranura 3 de la vtable porque el método generado devuelve el tipo WinRT administrado con un marshaler personalizado, que no
    /// sirve en un puntero a función (así lo probó el spike).
    /// </summary>
    private static unsafe Windows.UI.Composition.Desktop.DesktopWindowTarget CreateTarget(WUC.Compositor compositor, nint hwnd)
    {
        nint unknown = ((IWinRTObject)compositor).NativeObject.ThisPtr;
        Guid iid = ICompositorDesktopInterop.IID_Guid;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out nint interop));
        try
        {
            var create = (delegate* unmanaged[Stdcall]<nint, HWND, BOOL, nint*, HRESULT>)(*(void***)interop)[3];
            nint target;
            // isTopmost = false: el visual raíz no se pone por encima de otras ventanas de la misma aplicación.
            create(interop, new HWND(hwnd), false, &target).ThrowOnFailure();
            try { return Windows.UI.Composition.Desktop.DesktopWindowTarget.FromAbi(target); } // FromAbi toma su propia referencia
            finally { Marshal.Release(target); } // y se suelta la del puntero crudo (igual que el marshaler de CsWin32)
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    // ---- Una superficie ----

    private sealed class Surface : IDisposable
    {
        public readonly WUC.ContainerVisual Container;
        public readonly WUC.SpriteVisual BackdropSprite;
        private readonly WUC.CompositionRoundedRectangleGeometry _geometry;
        private readonly WUC.CompositionColorBrush _tint;
        private readonly WUC.CompositionColorBrush _stroke;
        private readonly WUC.CompositionSpriteShape _outline;
        private readonly WUC.ExpressionAnimation _sizeBinding;
        private readonly WUC.RectangleClip _clip;
        private readonly WUC.ExpressionAnimation _clipRight, _clipBottom;

        public Surface(BackdropCompositor owner, PixelRect rect, int radius)
        {
            WUC.Compositor c = owner._compositor;
            BackdropStyle style = owner._style;

            Container = c.CreateContainerVisual();
            Container.Offset = new Vector3(rect.X, rect.Y, 0);
            Container.Size = new Vector2(rect.Width, rect.Height);

            BackdropSprite = c.CreateSpriteVisual();
            BackdropSprite.RelativeSizeAdjustment = Vector2.One;
            BackdropSprite.Brush = owner.CreateBackdropBrush(owner._kind);

            _tint = c.CreateColorBrush(ToColor(style.Tint));
            var tintSprite = c.CreateSpriteVisual();
            tintSprite.RelativeSizeAdjustment = Vector2.One;
            tintSprite.Brush = _tint;

            // El clip y el contorno comparten la geometría; su Size sigue al contenedor (también mientras se anima).
            _geometry = c.CreateRoundedRectangleGeometry();
            _geometry.CornerRadius = new Vector2(radius, radius);
            _geometry.Size = Container.Size;
            _sizeBinding = c.CreateExpressionAnimation("container.Size");
            _sizeBinding.SetReferenceParameter("container", Container);
            _geometry.StartAnimation("Size", _sizeBinding);
            // Clip rectangular con radios (con antialiasing): el geométrico no suaviza y la curva se veía serruchada.
            _clip = c.CreateRectangleClip();
            _clip.Right = rect.Width;
            _clip.Bottom = rect.Height;
            _clipRight = c.CreateExpressionAnimation("container.Size.X");
            _clipRight.SetReferenceParameter("container", Container);
            _clipBottom = c.CreateExpressionAnimation("container.Size.Y");
            _clipBottom.SetReferenceParameter("container", Container);
            _clip.StartAnimation("Right", _clipRight);
            _clip.StartAnimation("Bottom", _clipBottom);
            SetClipRadius(radius);
            Container.Clip = _clip;

            _stroke = c.CreateColorBrush(ToColor(style.Outline));
            _outline = c.CreateSpriteShape(_geometry);
            _outline.StrokeBrush = _stroke;
            var outlineVisual = c.CreateShapeVisual();
            outlineVisual.RelativeSizeAdjustment = Vector2.One;
            outlineVisual.Shapes.Add(_outline);

            Container.Children.InsertAtTop(BackdropSprite);
            Container.Children.InsertAtTop(tintSprite);
            Container.Children.InsertAtTop(outlineVisual);
            ApplyStyle(style);
        }

        public void SetRadius(int radius)
        {
            _geometry.CornerRadius = new Vector2(radius, radius);
            SetClipRadius(radius);
        }

        private void SetClipRadius(int radius)
        {
            var r = new Vector2(radius, radius);
            _clip.TopLeftRadius = r;
            _clip.TopRightRadius = r;
            _clip.BottomLeftRadius = r;
            _clip.BottomRightRadius = r;
        }

        public void ApplyStyle(BackdropStyle style)
        {
            _tint.Color = ToColor(style.Tint);
            _stroke.Color = ToColor(style.Outline);
            // El trazo va centrado en el borde y el clip corta la mitad de afuera: para ver N px hacen falta 2N.
            _outline.StrokeThickness = Math.Max(0, style.OutlineWidthPx) * 2f;
        }

        public void Dispose()
        {
            try
            {
                _geometry.StopAnimation("Size");
                _clip.StopAnimation("Right");
                _clip.StopAnimation("Bottom");
                Container.Children.RemoveAll();
                Container.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warn("composición: error al liberar una superficie", ex);
            }
        }
    }
}
