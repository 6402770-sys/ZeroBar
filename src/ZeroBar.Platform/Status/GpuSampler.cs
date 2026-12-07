using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.System.Performance;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Uso y memoria de la GPU con contadores PDH ("GPU Engine" y "GPU Adapter Memory", con comodín: PDH reexpande las instancias en cada lectura,
/// que aparecen y desaparecen con los procesos). La consulta queda abierta entre muestras y se cierra en <see cref="Dispose"/>. Nombre y memoria
/// dedicada total salen de DXGI, una sola vez. El uso es una tasa: la primera muestra devuelve <c>Percent = null</c>.
/// Seguro entre hilos (un candado): se puede llamar desde un hilo del pool; si los contadores no existen, <see cref="IsAvailable"/> pasa a false
/// y se registra una sola vez.
/// </summary>
public sealed class GpuSampler : IDisposable
{
    private const uint PdhMoreData = 0x800007D2;
    private const string EnginePath = @"\GPU Engine(*)\Utilization Percentage", MemoryPath = @"\GPU Adapter Memory(*)\Dedicated Usage";

    private readonly object _gate = new();
    private PdhCloseQuerySafeHandle? _query;
    private PDH_HCOUNTER _engine, _memory;
    private bool _opened, _disposed, _unavailableLogged;
    private int _collections;
    private byte[] _buffer = new byte[64 * 1024];
    private Dictionary<string, (string Name, ulong Dedicated)> _adapters = [];

    /// <summary>false si la máquina no tiene los contadores (o PDH falló): la celda muestra "—".</summary>
    public bool IsAvailable { get; private set; } = true;

    public GpuSnapshot Sample()
    {
        lock (_gate)
        {
            if (_disposed) return GpuSnapshot.Empty;
            if (!_opened) Open();
            if (!IsAvailable) return GpuSnapshot.Empty;

            if (PInvoke.PdhCollectQueryData(new PDH_HQUERY(_query!.DangerousGetHandle())) != 0) return GpuSnapshot.Empty;
            _collections++;

            List<GpuEngineSample> engines = ReadEngines();
            (string Adapter, int Percent)? busiest = _collections >= 2 ? GpuUsage.Busiest(engines) : null;
            string? adapter = busiest?.Adapter ?? PickAdapterWithoutLoad();
            ulong used = 0, total = 0;
            string? name = null;
            if (adapter is not null)
            {
                used = GpuUsage.DedicatedUsed(ReadMemory(), adapter);
                if (_adapters.TryGetValue(adapter, out var info))
                {
                    name = info.Name;
                    total = info.Dedicated;
                }
            }
            return new GpuSnapshot(name, busiest?.Percent, used, total, null);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _query?.Dispose();
            _query = null;
        }
    }

    private void Open()
    {
        _opened = true;
        try
        {
            if (PInvoke.PdhOpenQuery(null, 0, out _query) != 0
                || PInvoke.PdhAddEnglishCounter(_query, EnginePath, 0, out _engine) != 0
                || PInvoke.PdhAddEnglishCounter(_query, MemoryPath, 0, out _memory) != 0)
            {
                MarkUnavailable("sin contadores PDH de GPU en este equipo");
                return;
            }
            _adapters = ReadAdapters();
        }
        catch (Exception ex)
        {
            MarkUnavailable("falló PDH: " + ex.Message);
        }
    }

    private void MarkUnavailable(string reason)
    {
        IsAvailable = false;
        _query?.Dispose();
        _query = null;
        if (_unavailableLogged) return;
        _unavailableLogged = true;
        Log.Info("GPU: " + reason + "; el widget muestra \"—\"");
    }

    // Antes de la segunda muestra no hay uso; con un solo adaptador conocido el nombre y la memoria ya se pueden mostrar.
    private string? PickAdapterWithoutLoad() => _adapters.Count == 1 ? _adapters.Keys.First() : _adapters.OrderByDescending(a => a.Value.Dedicated).Select(a => a.Key).FirstOrDefault();

    private List<GpuEngineSample> ReadEngines()
    {
        var list = new List<GpuEngineSample>();
        ReadArray(_engine, (instance, value) =>
        {
            if (GpuUsage.AdapterKey(instance) is { } adapter && GpuUsage.EngineType(instance) is { } type)
                list.Add(new GpuEngineSample(adapter, type, value));
        });
        return list;
    }

    private List<GpuMemorySample> ReadMemory()
    {
        var list = new List<GpuMemorySample>();
        ReadArray(_memory, (instance, value) =>
        {
            if (GpuUsage.AdapterKey(instance) is { } adapter) list.Add(new GpuMemorySample(adapter, value));
        });
        return list;
    }

    /// <summary>Lee todas las instancias de un contador con comodín; descarta las que no tienen dato válido (instancias recién nacidas).</summary>
    private unsafe void ReadArray(PDH_HCOUNTER counter, Action<string, double> add)
    {
        uint size = 0, count = 0;
        uint status = PInvoke.PdhGetFormattedCounterArray(counter, PDH_FMT.PDH_FMT_DOUBLE, ref size, out count, out PDH_FMT_COUNTERVALUE_ITEM_W _);
        if (status != PdhMoreData || size == 0) return;
        if (_buffer.Length < size) _buffer = new byte[size + 4096];
        fixed (byte* p = _buffer)
        {
            var items = (PDH_FMT_COUNTERVALUE_ITEM_W*)p;
            status = PInvoke.PdhGetFormattedCounterArray(counter, PDH_FMT.PDH_FMT_DOUBLE, ref size, out count, out *items);
            if (status != 0) return;
            for (uint i = 0; i < count; i++)
            {
                // CStatus 0 = PDH_CSTATUS_VALID_DATA, 1 = NEW_DATA; lo demás no sirve.
                if (items[i].FmtValue.CStatus > 1 || items[i].szName.Value is null) continue;
                add(new string(items[i].szName.Value), items[i].FmtValue.Anonymous.doubleValue);
            }
        }
    }

    // ---- DXGI: nombre y memoria dedicada de cada adaptador, por LUID ----

    private static unsafe Dictionary<string, (string Name, ulong Dedicated)> ReadAdapters()
    {
        var result = new Dictionary<string, (string, ulong)>();
        try
        {
            PInvoke.CreateDXGIFactory1(out IDXGIFactory1* factory).ThrowOnFailure();
            for (uint i = 0; ; i++)
            {
                IDXGIAdapter1* adapter;
                if (factory->EnumAdapters1(i, &adapter).Failed) break;
                try
                {
                    DXGI_ADAPTER_DESC1 desc = adapter->GetDesc1();
                    if ((desc.Flags & DXGI_ADAPTER_FLAG.DXGI_ADAPTER_FLAG_SOFTWARE) != 0) continue; // "Microsoft Basic Render Driver"
                    string key = $"luid_0x{(uint)desc.AdapterLuid.HighPart:x8}_0x{desc.AdapterLuid.LowPart:x8}";
                    result[key] = (desc.Description.ToString().Trim('\0'), (ulong)desc.DedicatedVideoMemory);
                }
                finally
                {
                    adapter->Release();
                }
            }
            factory->Release();
        }
        catch (Exception ex)
        {
            Log.Warn("GPU: no se pudo enumerar los adaptadores con DXGI", ex);
        }
        return result;
    }
}
