using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Brillo de las pantallas (T15b): panel interno por WMI (<see cref="WmiBrightness"/>) y monitores externos por DDC/CI
/// (<see cref="DdcMonitors"/>). No es un <c>StatusWatcher</c>: no hay avisos del sistema (los monitores externos no los dan), así que no
/// cuesta nada hasta el primer <see cref="Refresh"/> y no hay timers: se lee al cargar el widget, al abrir el panel y tras escribir.
/// <para>
/// Las llamadas nativas bloquean (DDC/CI tarda decenas de ms), así que corren en el pool, serializadas por un candado (<c>_io</c>); los
/// resultados vuelven al hilo de UI con <c>post</c>. Todo lo público es del hilo de UI. Las escrituras se coalescen por pantalla con
/// <see cref="BrightnessWriteGate"/>: una en vuelo y, de lo que llegue mientras tanto, solo lo último.
/// </para>
/// </summary>
public sealed class BrightnessService : IDisposable
{
    private readonly Action<Action> _post;
    private readonly object _io = new();
    private readonly Dictionary<string, BrightnessWriteGate> _gates = []; // hilo de UI

    // Protegidos por _io: lo que quedó de la última enumeración.
    private List<DdcMonitor> _ddc = [];
    private Dictionary<string, string> _wmi = []; // id -> InstanceName
    private bool _disposed;

    private int _generation; // hilo de UI: descarta lecturas viejas
    private BrightnessSnapshot _current = BrightnessSnapshot.Unknown;

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    public BrightnessService(Action<Action> post) => _post = post;

    /// <summary>Cambió la instantánea (hilo de UI): pantallas nuevas o quitadas, o un brillo distinto.</summary>
    public event Action<BrightnessSnapshot>? Changed;

    /// <summary>Lo último que se sabe (<see cref="BrightnessSnapshot.Unknown"/> hasta la primera lectura).</summary>
    public BrightnessSnapshot Current => _current;

    /// <summary>
    /// Vuelve a enumerar las pantallas y leer su brillo, fuera del hilo de UI; el resultado llega por <see cref="Changed"/> solo si
    /// cambió. Las pantallas con una escritura pendiente conservan el valor que se les pidió (la lectura puede ser anterior).
    /// </summary>
    public void Refresh()
    {
        if (_disposed) return;
        int generation = ++_generation;
        Task.Run(() =>
        {
            BrightnessSnapshot snapshot;
            try { snapshot = Scan(); }
            catch (Exception ex)
            {
                Log.Warn("brillo: falló la enumeración de pantallas", ex);
                return;
            }
            _post(() => Apply(snapshot, generation));
        });
    }

    /// <summary>Muescas de la rueda (positivo sube) sobre todas las pantallas ajustables, cada una desde su valor.</summary>
    public void ChangeByWheel(int notches)
    {
        if (notches == 0) return;
        foreach (BrightnessMonitor monitor in _current.Monitors)
        {
            int target = BrightnessMath.AfterWheel(monitor.Percent, notches);
            if (target != monitor.Percent) SetPercent(monitor.Id, target);
        }
    }

    /// <summary>Pone el brillo de una pantalla en <paramref name="percent"/> (0-100). Se refleja ya en <see cref="Current"/>; la escritura se coalesce.</summary>
    public void SetPercent(string id, int percent)
    {
        if (_disposed) return;
        percent = Math.Clamp(percent, 0, 100);
        if (_current.Monitors.All(m => m.Id != id)) return;
        Publish(_current.WithPercent(id, percent));

        if (!_gates.TryGetValue(id, out BrightnessWriteGate? gate)) _gates[id] = gate = new BrightnessWriteGate();
        if (gate.Submit(percent) is not { } first) return; // ya hay una en vuelo: queda como pendiente
        Task.Run(() => WriteLoop(id, gate, first));
    }

    private void WriteLoop(string id, BrightnessWriteGate gate, int value)
    {
        int? next = value;
        int lastWritten = value;
        while (next is { } v)
        {
            lastWritten = v;
            Write(id, v);
            next = gate.Complete();
        }
        // Tras la última escritura se relee (WMI redondea al nivel más cercano). Los monitores DDC/CI no: un monitor lento contesta con el
        // valor viejo recién escrito y la interfaz saltaría hacia atrás.
        lock (_io)
        {
            if (_disposed || !_wmi.TryGetValue(id, out string? instance)) return;
            int? actual = WmiBrightness.ReadOne(instance);
            if (actual is not { } read || read == lastWritten) return;
            _post(() => { if (!gate.IsBusy) Publish(_current.WithPercent(id, read)); });
        }
    }

    private void Write(string id, int percent)
    {
        lock (_io)
        {
            if (_disposed) return;
            try
            {
                if (_wmi.TryGetValue(id, out string? instance)) WmiBrightness.Write(instance, percent);
                else if (_ddc.FirstOrDefault(m => m.Id == id) is { } monitor)
                {
                    if (!monitor.WritePercent(percent)) Log.Warn($"brillo: el monitor '{monitor.Name}' no aceptó el brillo {percent}");
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"brillo: no se pudo escribir el brillo de '{id}'", ex);
            }
        }
    }

    // ---- Enumeración (pool) ----

    private BrightnessSnapshot Scan()
    {
        lock (_io)
        {
            if (_disposed) return _current;
            foreach (DdcMonitor old in _ddc) old.Dispose();
            _ddc = [];
            _wmi = [];

            var monitors = new List<BrightnessMonitor>();
            foreach (var panel in WmiBrightness.ReadAll())
            {
                _wmi[panel.Id] = panel.Instance;
                monitors.Add(new BrightnessMonitor(panel.Id, null, panel.Percent, IsInternal: true));
            }
            _ddc = DdcMonitors.Enumerate();
            foreach (DdcMonitor ddc in _ddc)
            {
                if (ddc.ReadPercent() is { } percent) monitors.Add(new BrightnessMonitor(ddc.Id, ddc.Name, percent, IsInternal: false));
            }
            return new BrightnessSnapshot(true, BrightnessText.Sort(monitors));
        }
    }

    // ---- Hilo de UI ----

    private void Apply(BrightnessSnapshot scanned, int generation)
    {
        if (_disposed || generation != _generation) return;
        // Lo que el usuario está moviendo manda sobre la lectura.
        var merged = scanned.Monitors
            .Select(m => _gates.TryGetValue(m.Id, out BrightnessWriteGate? gate) && gate.IsBusy && _current.Monitors.FirstOrDefault(c => c.Id == m.Id) is { } mine
                ? m with { Percent = mine.Percent }
                : m)
            .ToList();
        Publish(new BrightnessSnapshot(true, merged));
    }

    private void Publish(BrightnessSnapshot next)
    {
        if (next.Equals(_current)) return;
        _current = next;
        Changed?.Invoke(next);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Changed = null;
        lock (_io)
        {
            foreach (DdcMonitor monitor in _ddc) monitor.Dispose();
            _ddc = [];
            _wmi = [];
        }
    }
}
