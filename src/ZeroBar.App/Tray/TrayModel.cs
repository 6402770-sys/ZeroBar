using System.Windows.Threading;
using ManagedShell.WindowsTray;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Tray;
using ZeroBar.Platform.Tray;

namespace ZeroBar.App.Tray;

/// <summary>
/// Estado del widget de bandeja, compartido por todas sus vistas: los íconos de <c>NotificationArea</c> (ManagedShell) sin los
/// ocultos ni los de volumen, red y energía (<see cref="TrayFilter"/>), repartidos entre "en la barra" (<see cref="Promoted"/>) y "en el
/// desplegable" (<see cref="Overflow"/>). El reparto lo manda ZeroBar, como en Windows 11, por arrastre: lo que el usuario puso o sacó
/// de la barra está en <c>settings.json</c> (<see cref="TraySettings"/>, <see cref="MoveToBar"/>, <see cref="MoveToFlyout"/>); lo que
/// nunca arrastró sigue a Windows (los promovidos de Configuración → Barra de tareas → Otros íconos de la bandeja, que se leen del
/// registro; mientras ZeroBar reemplaza la barra Windows escribe esos cambios tarde o nunca). Todo por eventos: los de ManagedShell y el
/// aviso del registro (<see cref="NotifyIconSettingsWatcher"/>); los cambios se agrupan en una recomputación por tanda
/// (<see cref="DispatcherPriority.Background"/> + un flag). Hilo de UI.
/// </summary>
public sealed class TrayModel : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _settings;
    private TraySource? _source;
    private NotifyIconSettingsWatcher? _watcher;
    private PromotedIcons _promoted = PromotedIcons.None;
    private bool _logNextRecompute = true; // el primer armado y el siguiente a cada cambio del registro quedan en el log
    private int _recomputeQueued;
    private bool _disposed;

    public TrayModel(Dispatcher dispatcher, SettingsStore settings)
    {
        _dispatcher = dispatcher;
        _settings = settings;
    }

    /// <summary>Los íconos que van en la barra, en el orden de ManagedShell. Cambia junto con <see cref="Changed"/>.</summary>
    public IReadOnlyList<TrayItem> Promoted { get; private set; } = [];

    /// <summary>Los íconos del desplegable.</summary>
    public IReadOnlyList<TrayItem> Overflow { get; private set; } = [];

    /// <summary>Cambió la lista (íconos que aparecen o desaparecen, promovidos) o algo de un ícono (imagen, título). Ya viene agrupado.</summary>
    public event Action? Changed;

    /// <summary>Conecta la bandeja de ManagedShell y empieza a vigilar el registro. Si ya había una conexión, la suelta.</summary>
    public void Attach(NotificationArea area)
    {
        ArgumentNullException.ThrowIfNull(area);
        if (_disposed) return;
        Detach();

        var source = new TraySource(area);
        source.Changed += Schedule;
        _source = source;

        var watcher = new NotifyIconSettingsWatcher(action => _dispatcher.BeginInvoke(action), OnSettingsChanged);
        _watcher = watcher;
        watcher.Start();
        _promoted = ReadPromoted(watcher);
        Schedule();
    }

    private static PromotedIcons ReadPromoted(NotifyIconSettingsWatcher watcher) => PromotedIcons.From(watcher.Read(), KnownFolders.Resolve);

    private void OnSettingsChanged()
    {
        if (_disposed || _watcher is not { } watcher) return;
        PromotedIcons next = ReadPromoted(watcher);
        if (next.SameAs(_promoted)) return; // el Explorador toca esas claves por otras cosas (instantáneas, tooltips)
        _promoted = next;
        Log.Info($"bandeja: cambió la configuración de íconos ({next.Count} promovidos)");
        _logNextRecompute = true;
        Schedule();
    }

    /// <summary>settings.json cambió desde afuera: vuelve a repartir los íconos con lo que el usuario dejó en <c>tray</c>.</summary>
    public void ReloadSettings()
    {
        _logNextRecompute = true;
        Schedule();
    }

    /// <summary>
    /// El usuario soltó <paramref name="item"/> en la barra: la guarda (con todos los íconos de su misma app) en el lugar
    /// <paramref name="index"/> de la barra SIN esos íconos (ver <see cref="TrayPlacement.MoveToBar"/>; también reordena dentro de la barra).
    /// Un ícono sin clave (ni GUID ni ruta) no se puede mover.
    /// </summary>
    public void MoveToBar(TrayItem item, int index)
    {
        ArgumentNullException.ThrowIfNull(item);
        string key = KeyOf(item);
        if (key.Length == 0) return;
        IReadOnlyList<string> barKeys = Promoted.Select(KeyOf).ToList();
        SaveTray(s => TrayPlacement.MoveToBar(s, barKeys, key, index), $"poner '{item.Title}' ({key}) en la barra, lugar {index}");
    }

    /// <summary>
    /// El usuario soltó <paramref name="item"/> en el desplegable: sale de la barra (con todos los íconos de su misma app) y queda en el
    /// lugar <paramref name="index"/> del desplegable SIN esos íconos (<see cref="int.MaxValue"/> = al final; ver
    /// <see cref="TrayPlacement.MoveToFlyout"/>; también reordena dentro del desplegable).
    /// </summary>
    public void MoveToFlyout(TrayItem item, int index)
    {
        ArgumentNullException.ThrowIfNull(item);
        string key = KeyOf(item);
        if (key.Length == 0) return;
        IReadOnlyList<string> flyoutKeys = Overflow.Select(KeyOf).ToList();
        SaveTray(s => TrayPlacement.MoveToFlyout(s, flyoutKeys, key, index), $"poner '{item.Title}' ({key}) en el desplegable, lugar {index}");
    }

    /// <summary>Clave del ícono en <c>settings.json</c> ("" si no se puede mover).</summary>
    public static string KeyOf(TrayItem item) => TrayPlacement.Key(item.Guid, item.Path);

    private void SaveTray(Func<TraySettings, TraySettings> change, string what)
    {
        if (_disposed) return;
        try
        {
            TraySettings current = _settings.Current.Tray;
            TraySettings next = change(current);
            if (next.SameAs(current)) return;
            _settings.Update(s => s with { Tray = next });
            Log.Info($"bandeja: {what}");
        }
        catch (Exception ex)
        {
            Log.Error($"bandeja: no se pudo guardar el cambio ({what})", ex);
            return;
        }
        _logNextRecompute = true;
        Schedule();
    }

    /// <summary>
    /// Saca ya los íconos de apps cerradas (la vista lo llama antes de abrir el desplegable). Casi nunca hay: salen solos cuando termina
    /// el proceso, salvo los de uno que no se pudo vigilar.
    /// </summary>
    public void RemoveDead()
    {
        if (!_disposed && _source?.RemoveDead() > 0) Recompute();
    }

    // Puede llamarse desde cualquier hilo (ManagedShell): el flag es atómico y el trabajo corre en el hilo de UI.
    private void Schedule()
    {
        if (_disposed || Interlocked.Exchange(ref _recomputeQueued, 1) == 1) return;
        _dispatcher.BeginInvoke(new Action(Recompute), DispatcherPriority.Background);
    }

    private void Recompute()
    {
        Volatile.Write(ref _recomputeQueued, 0);
        if (_disposed) return;
        try
        {
            _source?.RemoveDead(); // antes de repartir: el ícono de una app ya cerrada saldría duplicado al reabrirla
            var items = (_source?.Snapshot() ?? []).Where(i => TrayFilter.ShouldShow(i.IsHidden, i.Guid)).ToList();
            var entries = items.Select(i => (Key: KeyOf(i), RegistryPromoted: _promoted.IsPromoted(i.Guid, i.Path))).ToList();
            TraySettings tray = _settings.Current.Tray;
            TraySplit split = TrayPlacement.Split(entries, tray);

            if (_logNextRecompute)
            {
                var inBar = split.Bar.ToHashSet();
                foreach (int i in Enumerable.Range(0, items.Count))
                    Log.Info($"bandeja: '{items[i].Title}' guid={items[i].Guid} ruta={items[i].Path} clave={entries[i].Key} " +
                             $"registro={(entries[i].RegistryPromoted ? "promovido" : "no promovido")} → {(inBar.Contains(i) ? "barra" : "desplegable")}");
            }
            if (items.Count > 0) _logNextRecompute = false;
            Promoted = split.Bar.Select(i => items[i]).ToList();
            Overflow = split.Flyout.Select(i => items[i]).ToList();
        }
        catch (Exception ex)
        {
            Log.Error("bandeja: no se pudo armar la lista de íconos", ex);
            return;
        }
        // Un oyente que falla no debe tirar el dispatcher (sería el camino de crash) ni callar a los demás.
        if (Changed is not { } changed) return;
        foreach (Delegate d in changed.GetInvocationList())
        {
            try { ((Action)d)(); }
            catch (Exception ex) { Log.Error("bandeja: falló un oyente de Changed", ex); }
        }
    }

    private void Detach()
    {
        TraySource? source = _source;
        NotifyIconSettingsWatcher? watcher = _watcher;
        _source = null;
        _watcher = null;
        try { watcher?.Dispose(); } catch (Exception ex) { Log.Warn("bandeja: no se pudo soltar el registro", ex); }
        source?.Dispose();
    }

    /// <summary>Suelta la bandeja de ManagedShell (sin más eventos) y el registro (espera y evento liberados). Idempotente.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Detach();
        Promoted = [];
        Overflow = [];
    }
}
