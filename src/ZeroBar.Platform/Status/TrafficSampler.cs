using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.Ndis;
using Windows.Win32.NetworkManagement.IpHelper;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Tráfico de red con <c>GetIfTable2</c> (IP Helper): suma los contadores de las interfaces activas, que no son loopback y son de hardware
/// (<c>HardwareInterface</c>: así vEthernet y los filtros no cuentan doble). Sin hilo ni timer propios: quien lo usa llama a <see cref="Sample"/>.
/// Una sola instancia por proceso (<see cref="Shared"/>): los totales de la sesión sobreviven a que la vista se recree. Un hilo a la vez (la UI).
/// </summary>
public sealed class TrafficSampler
{
    private const uint LoopbackType = 24;      // IF_TYPE_SOFTWARE_LOOPBACK
    private const byte HardwareFlag = 0x01;    // InterfaceAndOperStatusFlags.HardwareInterface

    private readonly TrafficMeter _meter = new();
    private long _lastTimestamp;

    public static TrafficSampler Shared { get; } = new();

    public ulong TotalIn => _meter.TotalIn;

    public ulong TotalOut => _meter.TotalOut;

    /// <summary>Interfaces activas de la última lectura (para el panel).</summary>
    public IReadOnlyList<NetAdapterInfo> Adapters { get; private set; } = [];

    /// <summary>Lee los contadores y calcula la tasa desde la lectura anterior con el tiempo real transcurrido.</summary>
    public TrafficSample Sample()
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = _lastTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
        _lastTimestamp = now;
        return _meter.Update(ReadCounters(), elapsed);
    }

    private unsafe List<InterfaceCounters> ReadCounters()
    {
        var counters = new List<InterfaceCounters>();
        var adapters = new List<NetAdapterInfo>();
        MIB_IF_TABLE2* table = null;
        try
        {
            if (PInvoke.GetIfTable2(out table) != WIN32_ERROR.NO_ERROR || table is null) return counters;
            for (uint i = 0; i < table->NumEntries; i++)
            {
                MIB_IF_ROW2* row = &table->Table.e0 + i;
                if (row->OperStatus != IF_OPER_STATUS.IfOperStatusUp) continue;
                if (row->Type == LoopbackType) continue;
                if ((row->InterfaceAndOperStatusFlags._bitfield & HardwareFlag) == 0) continue;
                counters.Add(new InterfaceCounters(row->InterfaceLuid.Value, row->InOctets, row->OutOctets));
                string name = row->Alias.ToString();
                if (string.IsNullOrWhiteSpace(name)) name = row->Description.ToString();
                adapters.Add(new NetAdapterInfo(name, row->ReceiveLinkSpeed));
            }
        }
        catch (Exception ex)
        {
            Log.Warn("tráfico: falló GetIfTable2", ex);
        }
        finally
        {
            if (table is not null) PInvoke.FreeMibTable(table);
        }
        Adapters = adapters;
        return counters;
    }
}
