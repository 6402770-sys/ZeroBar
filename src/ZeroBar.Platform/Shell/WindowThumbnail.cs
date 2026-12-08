using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Miniatura en vivo de otra ventana (DWM, T18): <c>DwmRegisterThumbnail</c> engancha la ventana de origen a un rect de la ventana de
/// destino y DWM la sigue dibujando sola, sin timers ni capturas nuestras. Se dibuja <b>encima</b> del contenido de la ventana de destino
/// y no recibe el mouse. La ventana de destino no puede ser en capas (layered): DWM no compone bien miniaturas sobre ellas. Hilo de UI.
/// <para>
/// Todos los rects son píxeles físicos y relativos al área cliente de la ventana de destino. <see cref="Dispose"/> la desregistra (si no,
/// DWM la sigue dibujando hasta que muere la ventana de destino).
/// </para>
/// </summary>
public sealed class WindowThumbnail : IDisposable
{
    private nint _id;

    private WindowThumbnail(nint id) => _id = id;

    /// <summary>
    /// Registra la miniatura de <paramref name="source"/> en <paramref name="destination"/>. Null si DWM no la dio (ventana ya cerrada,
    /// sin composición, etc.); no deja nada registrado.
    /// </summary>
    public static WindowThumbnail? Register(nint destination, nint source)
    {
        if (destination == 0 || source == 0) return null;
        try
        {
            HRESULT hr = PInvoke.DwmRegisterThumbnail(new HWND(destination), new HWND(source), out nint id);
            if (hr.Failed || id == 0)
            {
                Log.Info($"miniatura: DwmRegisterThumbnail devolvió 0x{hr.Value:X8}");
                return null;
            }
            return new WindowThumbnail(id);
        }
        catch (Exception ex)
        {
            Log.Warn("miniatura: DwmRegisterThumbnail falló", ex);
            return null;
        }
    }

    /// <summary>La ventana está minimizada (<c>IsIconic</c>): DWM no tiene qué mostrar de ella.</summary>
    public static bool IsMinimized(nint window) => window != 0 && PInvoke.IsIconic(new HWND(window));

    /// <summary>Tamaño actual de la ventana de origen en píxeles físicos (<c>DwmQueryThumbnailSourceSize</c>); null si no se pudo leer o es 0.</summary>
    public (int Width, int Height)? SourceSize()
    {
        if (_id == 0) return null;
        try
        {
            if (PInvoke.DwmQueryThumbnailSourceSize(_id, out var size).Failed || size.Width <= 0 || size.Height <= 0) return null;
            return (size.Width, size.Height);
        }
        catch (Exception ex)
        {
            Log.Warn("miniatura: DwmQueryThumbnailSourceSize falló", ex);
            return null;
        }
    }

    /// <summary>Dónde se dibuja (<paramref name="destination"/>, relativo al cliente de la ventana de destino), visible, opaca y con el marco de la ventana de origen. False si falló.</summary>
    public bool Update(PixelRect destination)
    {
        if (_id == 0) return false;
        try
        {
            var properties = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = PInvoke.DWM_TNP_RECTDESTINATION | PInvoke.DWM_TNP_VISIBLE | PInvoke.DWM_TNP_SOURCECLIENTAREAONLY | PInvoke.DWM_TNP_OPACITY,
                rcDestination = new RECT { left = destination.X, top = destination.Y, right = destination.Right, bottom = destination.Bottom },
                opacity = 255,
                fVisible = true,
                fSourceClientAreaOnly = false,
            };
            return PInvoke.DwmUpdateThumbnailProperties(_id, in properties).Succeeded;
        }
        catch (Exception ex)
        {
            Log.Warn("miniatura: DwmUpdateThumbnailProperties falló", ex);
            return false;
        }
    }

    /// <summary>Desregistra la miniatura. Idempotente.</summary>
    public void Dispose()
    {
        nint id = _id;
        if (id == 0) return;
        _id = 0;
        try { _ = PInvoke.DwmUnregisterThumbnail(id); }
        catch (Exception ex) { Log.Warn("miniatura: DwmUnregisterThumbnail falló", ex); }
    }
}
