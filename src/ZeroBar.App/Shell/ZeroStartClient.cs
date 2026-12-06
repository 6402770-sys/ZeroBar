using System.IO;
using System.IO.Pipes;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Shell;

/// <summary>
/// Cliente del pipe <see cref="PipeProtocol.StartPipe"/> de ZeroStart (SPEC §Pipes): manda <c>toggle-at</c> fuera del hilo de UI y, si
/// ZeroStart no responde, abre el Inicio nativo en el hilo de UI. Nunca lanza; ignora llamadas mientras hay un envío en curso.
/// </summary>
internal sealed class ZeroStartClient
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(300);

    private readonly Action<Action> _runOnUi;
    private int _busy;

    /// <param name="runOnUi">Ejecuta una acción en el hilo de UI (Dispatcher.BeginInvoke).</param>
    public ZeroStartClient(Action<Action> runOnUi) => _runOnUi = runOnUi;

    /// <summary>Pide a ZeroStart abrir/cerrar el Inicio anclado en (<paramref name="x"/>, <paramref name="y"/>); no bloquea.</summary>
    public void Toggle(BarEdge edge, int x, int y)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
        long clicked = Environment.TickCount64;
        _ = Task.Run(async () =>
        {
            try
            {
                if (!await TrySendAsync(new ToggleAtCommand(edge, x, y)).ConfigureAwait(false))
                    _runOnUi(() => OpenNativeStart(clicked));
            }
            catch (Exception ex)
            {
                Log.Warn($"inicio: envío fallido: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }
        });
    }

    private static async Task<bool> TrySendAsync(PipeCommand command)
    {
        try
        {
            // Sin ZeroStart corriendo, el Inicio nativo se abre en el acto (los 300 ms son para un ZeroStart que no contesta).
            if (!NativeWindow.PipeExists(PipeProtocol.StartPipe)) return false;
            using var client = new NamedPipeClientStream(".", PipeProtocol.StartPipe, PipeDirection.Out);
            using var cts = new CancellationTokenSource(ConnectTimeout);
            await client.ConnectAsync(cts.Token).ConfigureAwait(false);
            // Antes de pedirle que se muestre: sin esto Windows no deja que ZeroStart pase al primer plano.
            if (!NativeWindow.AllowForegroundForPipeServer(client.SafePipeHandle)) Log.Warn("inicio: no se pudo ceder el primer plano a ZeroStart");
            await using var writer = new StreamWriter(client) { AutoFlush = true };
            await writer.WriteLineAsync(PipeProtocol.Format(command)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void OpenNativeStart(long clicked)
    {
        try
        {
            bool ok = NativeTaskbar.OpenStartMenu();
            long ms = Environment.TickCount64 - clicked;
            Log.Info(ok ? $"inicio: ZeroStart no responde, se abrió el Inicio nativo ({ms} ms desde el clic)" : "inicio: ZeroStart no responde y no hay barra del Explorador");
        }
        catch (Exception ex)
        {
            Log.Warn($"inicio: no se pudo abrir el Inicio nativo: {ex.Message}");
        }
    }
}
