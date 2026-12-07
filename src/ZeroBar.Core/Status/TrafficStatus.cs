using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Contadores acumulados de una interfaz (<paramref name="Id"/> = su LUID).</summary>
public readonly record struct InterfaceCounters(ulong Id, ulong InOctets, ulong OutOctets);

/// <summary>Bytes por segundo recibidos y enviados.</summary>
public readonly record struct TrafficRate(double DownBps, double UpBps);

/// <summary>Una lectura: la tasa (<paramref name="HasRate"/> false en la primera, que solo fija la base) y los totales de la sesión.</summary>
public readonly record struct TrafficSample(TrafficRate Rate, bool HasRate, ulong TotalIn, ulong TotalOut);

/// <summary>Una interfaz activa para el panel: nombre y velocidad de enlace en bits por segundo (0 si no se sabe).</summary>
public sealed record NetAdapterInfo(string Name, ulong LinkSpeedBps);

public static class TrafficMath
{
    /// <summary>Diferencia de un contador acumulado; si retrocedió (reinicio o cambio de interfaz) no cuenta: 0.</summary>
    public static ulong Delta(ulong previous, ulong now) => now >= previous ? now - previous : 0;

    /// <summary>Tasa entre dos lecturas de contadores. Sin tiempo transcurrido (o negativo) da 0; un contador que retrocede da 0 en esa dirección.</summary>
    public static TrafficRate Rate(InterfaceCounters previous, InterfaceCounters now, double elapsedSeconds)
    {
        if (!(elapsedSeconds > 0)) return default;
        return new TrafficRate(Delta(previous.InOctets, now.InOctets) / elapsedSeconds, Delta(previous.OutOctets, now.OutOctets) / elapsedSeconds);
    }
}

/// <summary>
/// Suma las diferencias por interfaz entre lecturas (así una interfaz que aparece o desaparece no mete un salto: la nueva solo fija su base)
/// y acumula los totales desde la primera lectura. Un solo hilo a la vez.
/// </summary>
public sealed class TrafficMeter
{
    private readonly Dictionary<ulong, InterfaceCounters> _previous = [];
    private bool _hasBaseline;
    private ulong _totalIn, _totalOut;

    public ulong TotalIn => _totalIn;

    public ulong TotalOut => _totalOut;

    public TrafficSample Update(IReadOnlyList<InterfaceCounters> now, double elapsedSeconds)
    {
        ulong din = 0, dout = 0;
        foreach (InterfaceCounters c in now)
        {
            if (_previous.TryGetValue(c.Id, out InterfaceCounters prev))
            {
                din += TrafficMath.Delta(prev.InOctets, c.InOctets);
                dout += TrafficMath.Delta(prev.OutOctets, c.OutOctets);
            }
        }
        _previous.Clear();
        foreach (InterfaceCounters c in now) _previous[c.Id] = c;

        bool hadBaseline = _hasBaseline;
        _hasBaseline = true;
        _totalIn += din;
        _totalOut += dout;
        if (!hadBaseline || !(elapsedSeconds > 0)) return new TrafficSample(default, false, _totalIn, _totalOut);
        return new TrafficSample(new TrafficRate(din / elapsedSeconds, dout / elapsedSeconds), true, _totalIn, _totalOut);
    }
}

/// <summary>Textos del widget de tráfico (puros).</summary>
public static class TrafficText
{
    public const string Missing = "—";

    /// <summary>Valores de la celda de más ancho: se miden con la fuente real y se reserva el mayor.</summary>
    public static readonly string[] WorstCases = ["99,9 MB/s", "999 MB/s", "99,9 KB/s", "99,9 GB/s"];

    public static string Down(TrafficRate? rate, Lang lang) => "↓ " + (rate is { } r ? ByteFormat.Rate(r.DownBps, lang) : Missing);

    public static string Up(TrafficRate? rate, Lang lang) => "↑ " + (rate is { } r ? ByteFormat.Rate(r.UpBps, lang) : Missing);

    /// <summary>"↓ 1,2 MB/s  ↑ 40 KB/s" (la forma de una línea).</summary>
    public static string OneLine(TrafficRate? rate, Lang lang) => Down(rate, lang) + "  " + Up(rate, lang);

    public static string Tooltip(TrafficSample s, Lang lang)
    {
        bool en = lang == Lang.En;
        return (en ? "Received this session: " : "Recibido en esta sesión: ") + ByteFormat.Size(s.TotalIn, lang) + "\n"
            + (en ? "Sent this session: " : "Enviado en esta sesión: ") + ByteFormat.Size(s.TotalOut, lang);
    }

    /// <summary>Velocidad de enlace para el panel ("1 Gbps"), vacía si no se sabe.</summary>
    public static string Link(NetAdapterInfo adapter, Lang lang) => ByteFormat.LinkSpeed(adapter.LinkSpeedBps, lang);
}
