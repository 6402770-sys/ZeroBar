using System.IO;
using System.Windows.Threading;
using ZeroBar.Core;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Live;

/// <summary>
/// Cambios en vivo sin recrear ventanas: vigila <c>settings.json</c> y el <c>theme.json</c> compartido. Los eventos de
/// <see cref="FileSystemWatcher"/> (hilo del pool) se pasan al hilo de UI y se juntan con un debounce de 200 ms: un
/// <see cref="DispatcherTimer"/> de un tiro que solo existe tras un evento (el único timer permitido acá, SPEC §Presupuesto).
/// Los guardados propios (<see cref="SettingsStore.Changed"/>) se ignoran: su archivo coincide con el que se anotó al guardar.
/// </summary>
public sealed class ConfigWatcher : IDisposable
{
    private const int DebounceMs = 200;

    private readonly Dispatcher _dispatcher;
    private readonly SettingsStore _settings;
    private readonly Action _reloadTheme;
    private readonly Action _settingsReloaded;
    private readonly List<FileSystemWatcher> _watchers = [];

    private DispatcherTimer? _timer;
    private bool _settingsDirty, _themeDirty, _disposed;
    private volatile FileStamp? _ownSave;

    private sealed record FileStamp(DateTime LastWriteUtc, long Length);

    /// <param name="reloadTheme">Vuelve a leer el tema (hilo de UI).</param>
    /// <param name="settingsReloaded">Los ajustes se recargaron desde el archivo (<see cref="SettingsStore.Load"/> no avisa): aplicar (hilo de UI).</param>
    public ConfigWatcher(Dispatcher dispatcher, SettingsStore settings, Action reloadTheme, Action settingsReloaded)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _reloadTheme = reloadTheme;
        _settingsReloaded = settingsReloaded;
    }

    public void Start()
    {
        _settings.Changed += OnOwnSave;
        _settings.Persisted += OnPersisted;
        Watch(Path.GetDirectoryName(_settings.Path)!, Path.GetFileName(_settings.Path), settings: true);
        Watch(AppPaths.SharedRoot, Path.GetFileName(AppPaths.ThemeFile), settings: false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _settings.Changed -= OnOwnSave;
        _settings.Persisted -= OnPersisted;
        foreach (var w in _watchers)
        {
            w.EnableRaisingEvents = false;
            w.Dispose();
        }
        _watchers.Clear();
        StopTimer();
    }

    private void Watch(string directory, string fileName, bool settings)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var watcher = new FileSystemWatcher(directory, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
            };
            FileSystemEventHandler onChange = (_, _) => Post(settings);
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Deleted += onChange;
            watcher.Renamed += (_, _) => Post(settings); // el guardado atómico (temp + move) llega como rename o como create
            watcher.Error += (_, e) => Log.Warn($"watcher de {fileName}: {e.GetException().Message}");
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
        catch (Exception ex)
        {
            Log.Warn($"no se pudo vigilar {fileName}; los cambios externos no se aplican en vivo", ex);
        }
    }

    private void Post(bool settings)
    {
        try
        {
            _dispatcher.BeginInvoke(new Action(() =>
            {
                if (_disposed) return;
                if (settings) _settingsDirty = true; else _themeDirty = true;
                StopTimer();
                _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher) { Interval = TimeSpan.FromMilliseconds(DebounceMs) };
                _timer.Tick += OnTick;
                _timer.Start();
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or TaskCanceledException)
        {
            // el dispatcher ya se apagó
        }
    }

    private void StopTimer()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        StopTimer();
        bool settings = _settingsDirty, theme = _themeDirty;
        _settingsDirty = _themeDirty = false;

        if (settings)
        {
            try
            {
                // Sin guardado propio previo, un archivo borrado (Stamp null) no es "propio": vuelve a los valores por defecto.
                if (_ownSave is { } own && Stamp(_settings.Path) == own)
                {
                    Log.Info("settings.json: cambio propio, se ignora");
                }
                else
                {
                    Log.Info("settings.json cambió desde afuera: recargando");
                    _settings.Load();
                    _settingsReloaded();
                }
            }
            catch (Exception ex) { Log.Error("no se pudo recargar settings.json", ex); }
        }
        if (theme)
        {
            try
            {
                Log.Info("theme.json cambió: recargando el tema");
                _reloadTheme();
            }
            catch (Exception ex) { Log.Error("no se pudo recargar el tema", ex); }
        }
    }

    /// <summary>Anota cómo quedó el archivo tras un guardado propio (puede llamarse desde cualquier hilo).</summary>
    private void OnOwnSave(BarSettings _) => _ownSave = Stamp(_settings.Path);

    /// <summary>Guardado diferido (<see cref="SettingsStore.Flush"/>): el archivo recién escrito también es propio.</summary>
    private void OnPersisted() => _ownSave = Stamp(_settings.Path);

    private static FileStamp? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
