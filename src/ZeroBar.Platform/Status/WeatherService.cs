using System.Net.Http.Headers;
using ZeroBar.Core;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.IO;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>HTTP de Open-Meteo: un solo <see cref="HttpClient"/> (10 s de espera, User-Agent genérico "ZeroBar", respuestas de hasta 256 KB).</summary>
public static class WeatherHttp
{
    private static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        var client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(10),
            MaxResponseContentBufferSize = 256 * 1024,
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZeroBar", "1"));
        return client;
    }

    public static Task<string> GetStringAsync(string url, CancellationToken ct) => Client.GetStringAsync(url, ct);

    /// <summary>Busca ciudades por nombre (hasta 5). Lanza si no hay conexión o el servicio falla; una búsqueda sin resultados da lista vacía.</summary>
    public static async Task<IReadOnlyList<GeocodingResult>> SearchAsync(string query, Lang lang, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        string json = await GetStringAsync(WeatherApi.GeocodingUrl(query, lang), ct).ConfigureAwait(false);
        return WeatherApi.ParseGeocoding(json);
    }

    /// <summary>Pide el pronóstico y lo parsea. Lanza <see cref="HttpRequestException"/>/<see cref="TaskCanceledException"/> si falla la red y <see cref="InvalidDataException"/> si la respuesta no sirve.</summary>
    public static async Task<(WeatherForecast Forecast, string Raw)> FetchForecastAsync(WeatherLocation location, WeatherUnits units, CancellationToken ct)
    {
        string raw = await GetStringAsync(WeatherApi.ForecastUrl(location, units), ct).ConfigureAwait(false);
        if (!WeatherApi.TryParseForecast(raw, location, units, DateTimeOffset.UtcNow, out WeatherForecast? forecast) || forecast is null)
            throw new InvalidDataException("respuesta del pronóstico ilegible");
        return (forecast, raw);
    }
}

/// <summary>
/// Clima (T15d): un servicio por proceso para el widget y su panel. Todo el estado es del hilo de UI; el pedido HTTP corre en el pool y vuelve
/// por <c>post</c>. Pide solo mientras algún dueño está activo (<see cref="SetActive"/>: vista cargada y barra no auto-ocultada): al activarse
/// si el dato tiene más de 30 minutos, después cada 30 minutos con un <see cref="System.Threading.Timer"/> de un solo disparo (sin timer si
/// nadie está activo), y al abrir el panel si tiene más de 10 (<see cref="RefreshIfStale"/>). Ante un fallo conserva el último dato bueno, marca
/// el error y reintenta con retroceso exponencial (<see cref="WeatherRefreshPolicy"/>); el log recibe una línea por racha de fallos. El último dato
/// bueno se guarda en <c>weather.json</c> (escritura atómica) y se lee al elegir la ciudad, así hay algo que mostrar al reiniciar.
/// </summary>
public sealed class WeatherService : IDisposable
{
    private readonly Action<Action> _post;
    private readonly string _cachePath;
    private readonly HashSet<object> _active = [];
    private readonly System.Threading.Timer _timer;
    private WeatherLocation? _location;
    private WeatherUnits _units;
    private WeatherState _state = WeatherState.Empty;
    private DateTimeOffset? _lastAttempt;
    private int _failures, _fetchId;
    private bool _fetching, _loggedStreak, _disposed;
    private CancellationTokenSource _cts = new();

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    /// <param name="cachePath">Dónde se guarda el último pronóstico bueno (default <see cref="AppPaths.WeatherFile"/>).</param>
    public WeatherService(Action<Action> post, string? cachePath = null)
    {
        _post = post;
        _cachePath = cachePath ?? AppPaths.WeatherFile;
        _timer = new System.Threading.Timer(_ => _post(OnTimer), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Cambió el estado (hilo de UI).</summary>
    public event Action<WeatherState>? Changed;

    public WeatherState Current => _state;

    /// <summary>Elige la ciudad y las unidades (hilo de UI). Igual a lo que ya hay: nada. Si cambia, se descarta lo pedido, se carga el caché de esa ciudad si lo hay y se vuelve a pedir si hay un dueño activo.</summary>
    public void Configure(WeatherLocation? location, WeatherUnits units)
    {
        if (_disposed) return;
        if (_location?.Key == location?.Key && _units == units) return;
        _location = location;
        _units = units;
        _fetchId++;
        _fetching = false;
        _cts.Cancel();
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        _failures = 0;
        _lastAttempt = null;
        _loggedStreak = false;
        _state = location is null ? WeatherState.Empty : new WeatherState(LoadCache(location, units), WeatherError.None);
        Changed?.Invoke(_state);
        Schedule();
    }

    /// <summary>Un dueño (una vista) pasa a estar activo o inactivo (hilo de UI). Sin dueños activos no hay timer ni pedidos.</summary>
    public void SetActive(object owner, bool active)
    {
        if (_disposed) return;
        bool changed = active ? _active.Add(owner) : _active.Remove(owner);
        if (changed) Schedule();
    }

    /// <summary>Al abrir el panel: pide ya si el dato tiene más de <paramref name="maxAge"/> (y el último intento no fue hace menos de 10 s).</summary>
    public void RefreshIfStale(TimeSpan maxAge)
    {
        if (_disposed || _location is null || _fetching) return;
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (!WeatherRefreshPolicy.IsStale(_state.Data?.FetchedAt, now, maxAge)) return;
        if (_lastAttempt is { } last && now - last < WeatherRefreshPolicy.MinRetry) return;
        StartFetch();
    }

    private void OnTimer()
    {
        if (_disposed || _active.Count == 0) return;
        StartFetch();
    }

    private void Schedule()
    {
        if (_disposed) return;
        if (_active.Count == 0 || _location is null || _fetching)
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }
        TimeSpan delay = WeatherRefreshPolicy.NextDelay(DateTimeOffset.UtcNow, _state.Data?.FetchedAt, _lastAttempt, _failures);
        _timer.Change(delay, Timeout.InfiniteTimeSpan);
    }

    private void StartFetch()
    {
        if (_fetching || _location is not { } location) return;
        _fetching = true;
        _lastAttempt = DateTimeOffset.UtcNow;
        int id = ++_fetchId;
        WeatherUnits units = _units;
        CancellationToken ct = _cts.Token;
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        _ = Task.Run(async () =>
        {
            (WeatherForecast, string)? result = null;
            WeatherError error = WeatherError.None;
            string? detail = null;
            try { result = await WeatherHttp.FetchForecastAsync(location, units, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException)
            {
                error = ex is HttpRequestException { StatusCode: not null } ? WeatherError.Service : WeatherError.Offline;
                detail = ex.GetType().Name + ": " + ex.Message;
            }
            catch (Exception ex)
            {
                error = WeatherError.Service;
                detail = ex.GetType().Name + ": " + ex.Message;
            }
            _post(() => Complete(id, location, units, result, error, detail));
        });
    }

    private void Complete(int id, WeatherLocation location, WeatherUnits units, (WeatherForecast Forecast, string Raw)? result, WeatherError error, string? detail)
    {
        if (_disposed || id != _fetchId) return;
        _fetching = false;
        if (result is { } ok)
        {
            _failures = 0;
            _loggedStreak = false;
            _state = new WeatherState(ok.Forecast, WeatherError.None);
            SaveCache(location, units, ok.Forecast.FetchedAt, ok.Raw);
        }
        else
        {
            _failures++;
            if (!_loggedStreak)
            {
                _loggedStreak = true;
                Log.Warn($"clima: falló el pedido ({detail}); se reintenta con retroceso");
            }
            _state = _state with { Error = error };
        }
        Changed?.Invoke(_state);
        Schedule();
    }

    private WeatherForecast? LoadCache(WeatherLocation location, WeatherUnits units)
    {
        try
        {
            return File.Exists(_cachePath) ? WeatherCache.Read(AtomicFile.ReadAllBytesWithoutBom(_cachePath), location, units) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void SaveCache(WeatherLocation location, WeatherUnits units, DateTimeOffset fetchedAt, string raw)
    {
        _ = Task.Run(() =>
        {
            try { AtomicFile.Write(_cachePath, fs => WeatherCache.Write(fs, location, units, fetchedAt, raw)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                Log.Warn("clima: no se pudo guardar weather.json", ex);
            }
        });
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
