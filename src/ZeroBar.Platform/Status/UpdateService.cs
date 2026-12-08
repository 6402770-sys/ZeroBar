using System.Diagnostics;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Actualizaciones (T17f): un servicio por proceso para el widget y su panel. Todo el estado es del hilo de UI; las comprobaciones corren en el pool y
/// vuelven por <c>post</c>. Las tres fuentes (Windows Update con <c>Online=false</c>, winget, Scoop) van en paralelo, cada una con su plazo
/// (<see cref="UpdatesRefreshPolicy"/>); una que falla o no está instalada se omite sin tumbar a las otras (<see cref="UpdateSourceResult"/>).
/// <para>
/// Comprueba solo mientras algún dueño está activo (<see cref="SetActive"/>: vista cargada y barra no auto-ocultada), con un
/// <see cref="System.Threading.Timer"/> de un solo disparo (sin timer si nadie está activo): al activarse, si la última comprobación tiene más de 6 h (o
/// no hay ninguna: 2 min después de arrancar), y después cada 6 h. <see cref="CheckNow"/> (el botón del panel) fuerza una comprobación en línea de Windows
/// Update. El último resultado vive solo en memoria. Nunca descarga ni instala nada.
/// </para>
/// </summary>
public sealed class UpdateService : IDisposable
{
    private readonly Action<Action> _post;
    private readonly HashSet<object> _active = [];
    private readonly System.Threading.Timer _timer;
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private readonly CancellationTokenSource _cts = new();
    private UpdatesSnapshot _snapshot = UpdatesSnapshot.Empty;
    private DateTimeOffset? _lastCheck;
    private bool _checking, _disposed;

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    public UpdateService(Action<Action> post)
    {
        _post = post;
        _timer = new System.Threading.Timer(_ => _post(OnTimer), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Cambió el estado (hilo de UI): empezó una comprobación o llegó su resultado.</summary>
    public event Action<UpdatesSnapshot>? Changed;

    public UpdatesSnapshot Current => _snapshot;

    /// <summary>Un dueño (una vista) pasa a estar activo o inactivo (hilo de UI). Sin dueños activos no hay timer ni comprobaciones.</summary>
    public void SetActive(object owner, bool active)
    {
        if (_disposed) return;
        bool changed = active ? _active.Add(owner) : _active.Remove(owner);
        if (changed) Schedule();
    }

    /// <summary>El botón "Buscar ahora" del panel (hilo de UI): comprueba ya, con Windows Update en línea. Si ya hay una en curso no hace nada.</summary>
    public void CheckNow()
    {
        if (_disposed || _checking) return;
        StartCheck(online: true);
    }

    private void OnTimer()
    {
        if (_disposed || _active.Count == 0 || _checking) return;
        StartCheck(online: false);
    }

    private void Schedule()
    {
        if (_disposed) return;
        if (_active.Count == 0 || _checking)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }
        _timer.Change(UpdatesRefreshPolicy.NextDelay(DateTimeOffset.UtcNow, _startedAt, _lastCheck), Timeout.InfiniteTimeSpan);
    }

    private void StartCheck(bool online)
    {
        _checking = true;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        _snapshot = _snapshot with { Checking = true };
        Changed?.Invoke(_snapshot);
        CancellationToken ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                Task<UpdateSourceResult> windows = Guard(UpdateSourceKind.Windows, _ => Task.Run(() => WindowsUpdateSource.Check(online)), UpdatesRefreshPolicy.WindowsTimeout(online), ct);
                Task<UpdateSourceResult> winget = Guard(UpdateSourceKind.Winget, WingetSource.CheckAsync, UpdatesRefreshPolicy.Winget, ct);
                Task<UpdateSourceResult> scoop = Guard(UpdateSourceKind.Scoop, token => Task.Run(() => ScoopSource.Check(token), token), UpdatesRefreshPolicy.Scoop, ct);
                UpdateSourceResult[] results = await Task.WhenAll(windows, winget, scoop).ConfigureAwait(false);
                _post(() => Complete(results));
            }
            catch (OperationCanceledException)
            {
                // se soltó el servicio: nada que publicar
            }
            catch (Exception ex)
            {
                Log.Warn("actualizaciones: falló la comprobación", ex);
                _post(() => Complete([]));
            }
        });
    }

    /// <summary>Corre una fuente con su plazo. Nunca lanza salvo por la cancelación del servicio; una que falla o se pasa del plazo queda como <see cref="UpdateSourceState.Failed"/> (una línea en el log).</summary>
    private static async Task<UpdateSourceResult> Guard(UpdateSourceKind kind, Func<CancellationToken, Task<UpdateSourceResult>> run, TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout); // las fuentes que entienden el token (winget) terminan limpio; las bloqueantes (Windows Update) las corta el WaitAsync
        try
        {
            return await Task.Run(() => run(cts.Token), CancellationToken.None).WaitAsync(timeout + TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            Log.Warn($"actualizaciones: {UpdatesText.SectionTitle(kind)} no respondió en {timeout.TotalSeconds:0} s; se omite");
            return UpdateSourceResult.Failed(kind);
        }
        catch (Exception ex)
        {
            Log.Warn($"actualizaciones: falló {UpdatesText.SectionTitle(kind)}; se omite", ex);
            return UpdateSourceResult.Failed(kind);
        }
    }

    private void Complete(UpdateSourceResult[] results)
    {
        if (_disposed) return;
        _checking = false;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        _lastCheck = now;
        _snapshot = new UpdatesSnapshot(results, now.ToLocalTime(), false);
        Changed?.Invoke(_snapshot);
        Schedule();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cts.Cancel();
        _timer.Dispose();
        _active.Clear();
        Changed = null;
    }
}

/// <summary>Abre una terminal visible con un comando de actualización (lo arma <see cref="UpdateCommands"/>); lo que se ejecuta lo ve y lo decide el usuario.</summary>
public static class UpdateTerminal
{
    /// <summary>¿Hay <c>wt.exe</c> (Windows Terminal)? Es un alias de ejecución en <c>%LOCALAPPDATA%\Microsoft\WindowsApps</c>.</summary>
    public static bool HasWindowsTerminal()
    {
        try
        {
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Abre la terminal. Si falla lo registra y sigue (un clic que no hace nada es mejor que una excepción en la barra).</summary>
    public static void Run(TerminalLaunch launch)
    {
        try
        {
            Process.Start(new ProcessStartInfo(launch.FileName, launch.Arguments) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"no se pudo abrir la terminal ({launch.FileName})", ex);
        }
    }

    /// <summary>"Actualizar todo" de winget en una terminal visible. Con Windows Terminal o App Installer entre lo pendiente, en una consola propia (si no, la actualización cierra su propia pestaña).</summary>
    public static void WingetAll(IEnumerable<string> pendingIds) =>
        Run(UpdateCommands.Cmd(UpdateCommands.WingetUpgradeAll, HasWindowsTerminal(), UpdateCommands.NeedsOwnConsole(pendingIds)));

    /// <summary>Actualizar un paquete de winget (<c>winget upgrade --id … --exact</c>). No hace nada si el id no es seguro para una línea de comandos.</summary>
    public static void WingetOne(string id)
    {
        if (UpdateCommands.WingetUpgradeOne(id) is not { } command)
        {
            Log.Warn("actualizaciones: id de winget con caracteres no permitidos; no se abre la terminal");
            return;
        }
        Run(UpdateCommands.Cmd(command, HasWindowsTerminal(), UpdateCommands.NeedsOwnConsole([id])));
    }

    /// <summary>"Actualizar todo" de Scoop en PowerShell: <c>scoop update; scoop update *</c>.</summary>
    public static void ScoopAll() => Run(UpdateCommands.PowerShell(UpdateCommands.ScoopUpgradeAll, HasWindowsTerminal()));
}
