using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Comprobaciones del Monitor de servidores (T17e): URL por HTTP <c>HEAD</c> (con <c>GET</c> de solo cabeceras si el servidor responde 405 o 501) y
/// host o IP por ping, con 5 s de espera por destino. Un solo <see cref="HttpClient"/> (User-Agent "ZeroBar", hasta 5 redirecciones, sin reutilizar
/// conexiones: el certificado se ve en cada handshake). El certificado se valida normalmente; uno inválido deja el destino caído con
/// <see cref="ServerFailure.Certificate"/>. La fecha de vencimiento se toma del certificado del servidor en el handshake.
/// </summary>
public static class ServerChecker
{
    private static readonly ConcurrentDictionary<string, DateTimeOffset> CertExpiry = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient Client = Create();

    private static HttpClient Create()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            PooledConnectionIdleTimeout = TimeSpan.Zero,
            PooledConnectionLifetime = TimeSpan.Zero,
            ConnectTimeout = ServerMonitorText.CheckTimeout,
            SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = ValidateCertificate },
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZeroBar", "1"));
        return client;
    }

    private static bool ValidateCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        string? host = sender switch
        {
            SslStream stream => stream.TargetHostName,
            HttpRequestMessage message => message.RequestUri?.Host,
            string name => name,
            _ => null,
        };
        if (host is not null && certificate is not null)
        {
            try { CertExpiry[host] = new X509Certificate2(certificate).NotAfter.ToUniversalTime(); }
            catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or ArgumentException) { }
        }
        return errors == SslPolicyErrors.None;
    }

    /// <summary>Comprueba un destino. No lanza (salvo cancelación del <paramref name="ct"/> de quien llama): cualquier fallo es un destino caído.</summary>
    public static async Task<ServerCheck> CheckAsync(ServerTarget target, CancellationToken ct)
    {
        try
        {
            return target.Url is { } url ? await CheckUrlAsync(url, ct).ConfigureAwait(false) : await PingAsync(target.Host).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new ServerCheck(ServerState.Down, Failure: ServerFailure.NoResponse);
        }
    }

    private static async Task<ServerCheck> PingAsync(string host)
    {
        try
        {
            using var ping = new Ping();
            PingReply reply = await ping.SendPingAsync(host, (int)ServerMonitorText.CheckTimeout.TotalMilliseconds).ConfigureAwait(false);
            return reply.Status == IPStatus.Success
                ? new ServerCheck(ServerState.Up, (int)reply.RoundtripTime)
                : new ServerCheck(ServerState.Down, Failure: ServerFailure.NoResponse);
        }
        catch (Exception ex) when (ex is PingException or System.Net.Sockets.SocketException or ArgumentException or InvalidOperationException)
        {
            return new ServerCheck(ServerState.Down, Failure: ServerFailure.NoResponse);
        }
    }

    private static async Task<ServerCheck> CheckUrlAsync(Uri url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ServerMonitorText.CheckTimeout);
        try
        {
            CertExpiry.TryRemove(url.Host, out _);
            (HttpStatusCode status, int ms, string host) = await SendAsync(HttpMethod.Head, url, timeout.Token).ConfigureAwait(false);
            if (status is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented)
                (status, ms, host) = await SendAsync(HttpMethod.Get, url, timeout.Token).ConfigureAwait(false);
            DateTimeOffset? expires = url.Scheme == Uri.UriSchemeHttps && (CertExpiry.TryGetValue(host, out DateTimeOffset e) || CertExpiry.TryGetValue(url.Host, out e)) ? e : null;
            return (int)status < 400
                ? new ServerCheck(ServerState.Up, ms, CertExpires: expires)
                : new ServerCheck(ServerState.Down, ms, ServerFailure.Http, (int)status, expires);
        }
        catch (HttpRequestException ex) when (HasTlsFailure(ex))
        {
            DateTimeOffset? expires = CertExpiry.TryGetValue(url.Host, out DateTimeOffset e) ? e : null;
            return new ServerCheck(ServerState.Down, Failure: ServerFailure.Certificate, CertExpires: expires);
        }
    }

    private static bool HasTlsFailure(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is AuthenticationException) return true;
        return false;
    }

    private static async Task<(HttpStatusCode Status, int Ms, string Host)> SendAsync(HttpMethod method, Uri url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        var watch = Stopwatch.StartNew();
        using HttpResponseMessage response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        watch.Stop();
        return (response.StatusCode, (int)watch.ElapsedMilliseconds, response.RequestMessage?.RequestUri?.Host ?? url.Host);
    }
}

/// <summary>
/// Estado vivo de un Monitor de servidores (T17e): una instancia por vista. Todo el estado es del hilo de UI; las comprobaciones corren en el pool, en
/// paralelo, y vuelven por <c>post</c>. Nunca hay dos tandas a la vez. No tiene timer: lo maneja la vista (solo con la vista cargada y la barra visible).
/// </summary>
public sealed class ServerMonitor
{
    private readonly Action<Action> _post;
    private CancellationTokenSource _cts = new();
    private bool _running;

    /// <param name="post">Ejecuta una acción en el hilo de UI; se puede llamar desde cualquier hilo.</param>
    public ServerMonitor(Action<Action> post, IReadOnlyList<ServerTarget> targets)
    {
        _post = post;
        Current = ServerSnapshot.For(targets);
    }

    /// <summary>Cambió el estado (hilo de UI): al empezar una tanda y al terminarla.</summary>
    public event Action<ServerSnapshot>? Changed;

    public ServerSnapshot Current { get; private set; }

    /// <summary>Empieza una tanda ya. Si hay una en curso o no hay destinos, no hace nada.</summary>
    public void CheckNow()
    {
        if (_running || Current.Targets.Count == 0) return;
        _running = true;
        Current = Current with { Checking = true };
        Changed?.Invoke(Current);
        IReadOnlyList<ServerTarget> targets = Current.Targets;
        CancellationToken ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            ServerCheck[]? results = null;
            try { results = await Task.WhenAll(targets.Select(t => CheckAsync(t, ct))).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            _post(() => Complete(targets, results));
        });
    }

    private static async Task<ServerCheck> CheckAsync(ServerTarget target, CancellationToken ct)
    {
        try { return await ServerChecker.CheckAsync(target, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return new ServerCheck(ServerState.Down, Failure: ServerFailure.NoResponse); }
    }

    private void Complete(IReadOnlyList<ServerTarget> targets, ServerCheck[]? results)
    {
        _running = false;
        if (!ReferenceEquals(targets, Current.Targets)) return;
        Current = results is null ? Current with { Checking = false } : new ServerSnapshot(targets, results, DateTimeOffset.Now, false);
        Changed?.Invoke(Current);
    }

    /// <summary>La vista se descargó: se cancela lo que esté en curso (el resultado se descarta al volver). La próxima tanda usa una señal nueva.</summary>
    public void Cancel()
    {
        _cts.Cancel();
        _cts.Dispose();
        _cts = new CancellationTokenSource();
    }
}
