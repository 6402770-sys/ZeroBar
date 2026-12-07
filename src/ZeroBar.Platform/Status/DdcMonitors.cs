using System.Management;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Devices.Display;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>Un monitor externo con brillo por DDC/CI: su manejador físico (hay que destruirlo), su rango crudo y su nombre.</summary>
internal sealed unsafe class DdcMonitor : IDisposable
{
    // OJO: el manejador físico puede ser 0 y ser válido (se vio con el controlador genérico): no usar IsNull como "cerrado".
    private readonly HANDLE _handle;
    private bool _open = true;

    public DdcMonitor(string id, string? name, HANDLE handle, uint min, uint max)
    {
        Id = id;
        Name = name;
        _handle = handle;
        Min = min;
        Max = max;
    }

    public string Id { get; }

    public string? Name { get; }

    public uint Min { get; }

    public uint Max { get; }

    /// <summary>Brillo actual en porcentaje, o null si el monitor no contesta.</summary>
    public int? ReadPercent()
    {
        if (!_open) return null;
        uint min = 0, current = 0, max = 0;
        if (PInvoke.GetMonitorBrightness(_handle, &min, &current, &max) == 0) return null;
        return BrightnessMath.ToPercent(current, min, max);
    }

    /// <summary>Escribe el brillo en porcentaje (se convierte al rango crudo del monitor). Devuelve false si el monitor no lo aceptó.</summary>
    public bool WritePercent(int percent)
    {
        if (!_open) return false;
        return PInvoke.SetMonitorBrightness(_handle, BrightnessMath.FromPercent(percent, Min, Max)) != 0;
    }

    public void Dispose()
    {
        if (!_open) return;
        _open = false;
        var monitor = new PHYSICAL_MONITOR { hPhysicalMonitor = _handle };
        PInvoke.DestroyPhysicalMonitors(1, &monitor);
    }
}

/// <summary>
/// Monitores externos por DDC/CI (dxva2): <c>EnumDisplayMonitors</c> → <c>GetPhysicalMonitorsFromHMONITOR</c> → <c>GetMonitorBrightness</c>.
/// Los que no soportan brillo por DDC/CI no entran. Todas las llamadas bloquean (decenas o cientos de ms): fuera del hilo de UI.
/// </summary>
internal static unsafe class DdcMonitors
{
    /// <summary>Enumera los monitores con brillo por DDC/CI; el que llama debe soltar cada uno (<see cref="DdcMonitor.Dispose"/>).</summary>
    public static List<DdcMonitor> Enumerate()
    {
        var handles = s_handles = new List<HMONITOR>();
        try { PInvoke.EnumDisplayMonitors(default, null, &EnumCallback, default); }
        finally { s_handles = null; }

        Dictionary<string, string>? friendly = null; // nombres de los EDID, solo si hace falta
        var result = new List<DdcMonitor>();
        foreach (HMONITOR hmonitor in handles)
        {
            try
            {
                string deviceName = DeviceNameOf(hmonitor);
                uint count = 0;
                if (!PInvoke.GetNumberOfPhysicalMonitorsFromHMONITOR(hmonitor, &count) || count == 0) continue;
                var physical = new PHYSICAL_MONITOR[count];
                fixed (PHYSICAL_MONITOR* p = physical)
                {
                    if (!PInvoke.GetPhysicalMonitorsFromHMONITOR(hmonitor, count, p)) continue;
                }
                for (int i = 0; i < physical.Length; i++)
                {
                    HANDLE handle = physical[i].hPhysicalMonitor;
                    uint min = 0, current = 0, max = 0;
                    if (PInvoke.GetMonitorBrightness(handle, &min, &current, &max) == 0 || max <= min)
                    {
                        var dead = physical[i];
                        PInvoke.DestroyPhysicalMonitors(1, &dead);
                        continue;
                    }
                    friendly ??= EdidNames();
                    string? name = friendly.TryGetValue(InterfaceKey(deviceName, count == 1 ? 0 : i), out string? edid) ? edid : DescriptionOf(physical[i]);
                    result.Add(new DdcMonitor($"ddc:{deviceName}:{i}", name, handle, min, max));
                }
            }
            catch (Exception ex)
            {
                Log.Warn("brillo: no se pudo leer un monitor por DDC/CI", ex);
            }
        }
        return result;
    }

    [ThreadStatic]
    private static List<HMONITOR>? s_handles;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumCallback(HMONITOR monitor, HDC hdc, RECT* rect, LPARAM param)
    {
        s_handles?.Add(monitor);
        return true;
    }

    private static string? DescriptionOf(PHYSICAL_MONITOR monitor)
    {
        string text = monitor.szPhysicalMonitorDescription.ToString().TrimEnd('\0').Trim();
        return text.Length == 0 ? null : text;
    }

    private static string DeviceNameOf(HMONITOR monitor)
    {
        var info = new MONITORINFOEXW();
        info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info)) return $"monitor{(nint)monitor.Value}";
        return info.szDevice.ToString().TrimEnd('\0');
    }

    /// <summary>
    /// Clave para casar un monitor con su EDID: la ruta de interfaz del monitor del dispositivo de pantalla (<c>DISPLAY\VSCB73A\5&amp;...</c>),
    /// que es la misma que el <c>InstanceName</c> de <c>WmiMonitorID</c> sin el sufijo <c>_n</c>. Vacía si no se pudo.
    /// </summary>
    private static string InterfaceKey(string deviceName, int monitorIndex)
    {
        var device = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        {
            // EDD_GET_DEVICE_INTERFACE_NAME = 1: DeviceID trae la ruta de interfaz (\\?\DISPLAY#VSCB73A#5&...#{guid}).
            if (!PInvoke.EnumDisplayDevices(deviceName, (uint)monitorIndex, ref device, 1)) return "";
        }
        string path = device.DeviceID.ToString().TrimEnd('\0');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
        int guid = path.IndexOf("#{", StringComparison.Ordinal);
        if (guid >= 0) path = path[..guid];
        return path.Replace('#', '\\').ToUpperInvariant();
    }

    /// <summary>Nombres amistosos de los monitores conectados (<c>WmiMonitorID</c>: el EDID), por clave de interfaz. Vacío si WMI falla.</summary>
    private static Dictionary<string, string> EdidNames()
    {
        var names = new Dictionary<string, string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID");
            foreach (ManagementBaseObject item in searcher.Get())
            {
                using (item)
                {
                    string instance = (item["InstanceName"] as string ?? "").ToUpperInvariant();
                    int suffix = instance.LastIndexOf('_');
                    if (suffix > 0) instance = instance[..suffix];
                    if (item["UserFriendlyName"] is not ushort[] raw) continue;
                    string name = new string(raw.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                    if (instance.Length > 0 && name.Length > 0) names[instance] = name;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("brillo: no se pudieron leer los nombres de los monitores (WMI)", ex);
        }
        return names;
    }
}

/// <summary>
/// Panel interno (portátiles) por WMI, <c>root\wmi</c>: lee <c>WmiMonitorBrightness</c> y escribe con
/// <c>WmiMonitorBrightnessMethods.WmiSetBrightness</c>. Sin pantalla interna las clases no tienen instancias (o ni existen): lista vacía.
/// Bloquea: fuera del hilo de UI.
/// </summary>
internal static class WmiBrightness
{
    public const string IdPrefix = "wmi:";

    /// <summary>Instancias activas: id (<c>wmi:</c> + InstanceName) y brillo 0-100.</summary>
    public static List<(string Id, string Instance, int Percent)> ReadAll()
    {
        var list = new List<(string, string, int)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, Active, CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementBaseObject item in searcher.Get())
            {
                using (item)
                {
                    if (item["Active"] is false) continue;
                    string instance = item["InstanceName"] as string ?? "";
                    if (instance.Length == 0 || item["CurrentBrightness"] is null) continue;
                    list.Add((IdPrefix + instance, instance, Math.Clamp(Convert.ToInt32(item["CurrentBrightness"]), 0, 100)));
                }
            }
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.NotSupported or ManagementStatus.InvalidClass or ManagementStatus.InvalidNamespace)
        {
            // Sin panel interno o sin clase: lo normal en un equipo de escritorio.
        }
        catch (Exception ex)
        {
            Log.Warn("brillo: falló la lectura del panel interno (WMI)", ex);
        }
        return list;
    }

    public static int? ReadOne(string instance)
    {
        foreach (var item in ReadAll())
            if (item.Instance == instance) return item.Percent;
        return null;
    }

    /// <summary>Escribe el brillo (0-100) del panel interno <paramref name="instance"/>. Lanza si WMI lo rechaza.</summary>
    public static void Write(string instance, int percent)
    {
        string escaped = instance.Replace("\\", "\\\\").Replace("'", "\\'");
        using var searcher = new ManagementObjectSearcher(@"root\wmi", $"SELECT * FROM WmiMonitorBrightnessMethods WHERE InstanceName = '{escaped}'");
        foreach (ManagementObject item in searcher.Get().Cast<ManagementObject>())
        {
            using (item) item.InvokeMethod("WmiSetBrightness", [(uint)1, (byte)Math.Clamp(percent, 0, 100)]);
            return;
        }
        throw new InvalidOperationException("WmiMonitorBrightnessMethods sin instancia para " + instance);
    }
}
