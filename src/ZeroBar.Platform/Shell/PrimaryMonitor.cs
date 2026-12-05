using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Shell;

/// <summary>Monitor entero (no el área de trabajo) en píxeles físicos y su escala (DPI / 96).</summary>
public readonly record struct MonitorInfo(PixelRect Rect, double Scale);

public interface IPrimaryMonitor
{
    MonitorInfo Get();
}

/// <summary>El monitor principal (MVP: la barra vive solo ahí).</summary>
public sealed class PrimaryMonitor : IPrimaryMonitor
{
    public unsafe MonitorInfo Get()
    {
        HMONITOR monitor = PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        if (!PInvoke.GetMonitorInfo(monitor, ref info))
            throw new InvalidOperationException("GetMonitorInfo falló para el monitor principal");

        double scale = 1;
        if (PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _).Succeeded && dpiX > 0)
            scale = dpiX / 96.0;

        var r = info.rcMonitor;
        return new MonitorInfo(new PixelRect(r.left, r.top, r.right - r.left, r.bottom - r.top), scale);
    }
}
