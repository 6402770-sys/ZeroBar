using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Ejecuta el comando del widget "Comando personalizado" (T17e): <c>cmd.exe /d /s /c "comando"</c> sin ventana, con stdout y stderr leídos como UTF-8 y
/// recortados a 64 KB cada uno. Pasado <see cref="CustomCommandText.Timeout"/> (o al cancelar) mata el árbol de procesos. Corre en cualquier hilo;
/// quien llama se encarga de no lanzar dos a la vez.
/// </summary>
public static class CustomCommandRunner
{
    private const int MaxChars = 64 * 1024;

    /// <summary>Ejecuta y devuelve cómo terminó. Cancelar mata el proceso y devuelve un resultado con <see cref="CommandOutcome.ExitCode"/> nulo y sin tiempo agotado.</summary>
    public static async Task<CommandOutcome> RunAsync(string command, CancellationToken ct)
    {
        var psi = new ProcessStartInfo("cmd.exe")
        {
            // chcp 65001: la consola del cmd pasa a UTF-8 antes del comando, así ping/dir/etc. no salen con acentos rotos al leerlos como UTF-8.
            Arguments = $"/d /s /c \"chcp 65001>nul & {command}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException("Process.Start devolvió null");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return new CommandOutcome(null, false, "", "", ex.Message);
        }
        using (process)
        {
            try { process.StandardInput.Close(); } // el comando no debe quedar esperando entrada
            catch (IOException) { }
            Task<string> stdout = ReadCappedAsync(process.StandardOutput), stderr = ReadCappedAsync(process.StandardError);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(CustomCommandText.Timeout);
            bool timedOut = false, cancelled = false;
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                timedOut = !ct.IsCancellationRequested;
                cancelled = ct.IsCancellationRequested;
                Kill(process);
            }
            // Con el árbol muerto los pipes se cierran; si algún nieto sobrevive y los retiene, no se espera de más.
            await Task.WhenAny(Task.WhenAll(stdout, stderr), Task.Delay(timedOut || cancelled ? 1000 : 5000)).ConfigureAwait(false);
            string o = stdout.IsCompletedSuccessfully ? stdout.Result : "", e = stderr.IsCompletedSuccessfully ? stderr.Result : "";
            return new CommandOutcome(timedOut || cancelled ? null : process.ExitCode, timedOut, o, e);
        }
    }

    private static void Kill(Process process)
    {
        try { process.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException) { /* ya terminó */ }
    }

    /// <summary>Lee todo el flujo (para que el proceso no se bloquee) pero se queda con los primeros <see cref="MaxChars"/> caracteres.</summary>
    private static async Task<string> ReadCappedAsync(StreamReader reader)
    {
        var sb = new StringBuilder();
        var buffer = new char[4096];
        int n;
        try
        {
            while ((n = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                if (sb.Length < MaxChars) sb.Append(buffer, 0, Math.Min(n, MaxChars - sb.Length));
        }
        catch (IOException) { }
        return sb.ToString();
    }
}
