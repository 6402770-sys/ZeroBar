// Origen: ZeroStart/src/ZeroStart.App/PipeServer.cs
using System.IO;
using System.IO.Pipes;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Ipc;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Shell;

/// <summary>
/// Pipe <see cref="PipeProtocol.ControlPipe"/> (SPEC §Pipes): una línea por conexión (<c>get-start-anchor</c> además recibe una línea de
/// respuesta). Servidor asíncrono sin polling (espera con await) y cliente con timeout de conexión. Sin tipos de WPF: lo usan también los modos de rescate antes de cargar WPF.
/// </summary>
public static class ControlPipe
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Manda un comando a la ZeroBar que corre. False si no hay ninguna que responda; <paramref name="serverPid"/> es su PID (0 si no se supo).</summary>
    public static bool TrySend(PipeCommand command, out uint serverPid)
    {
        serverPid = 0;
        try
        {
            using var client = new NamedPipeClientStream(".", PipeProtocol.ControlPipe, PipeDirection.Out);
            client.Connect(1000);
            serverPid = PipeInfo.ServerProcessId(client);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine(PipeProtocol.Format(command));
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Sirve el pipe hasta que se cancela <paramref name="ct"/>; llama a <paramref name="onCommand"/> (en un hilo del pool) por cada línea válida.</summary>
    public static async Task RunServerAsync(Action<PipeCommand> onCommand, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                // InOut: get-start-anchor se contesta por la misma conexión. Los clientes de solo escritura (TrySend, --quit) conectan igual.
                await using var server = new NamedPipeServerStream(PipeProtocol.ControlPipe, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                // Un cliente que conecta y no escribe (o no lee la respuesta) no puede dejar el servidor colgado.
                using var read = CancellationTokenSource.CreateLinkedTokenSource(ct);
                read.CancelAfter(ReadTimeout);
                using var reader = new StreamReader(server);
                string? line = await reader.ReadLineAsync(read.Token).ConfigureAwait(false);

                if (!PipeProtocol.TryParse(line, out PipeCommand? command) || command is null)
                    Log.Warn($"pipe {PipeProtocol.ControlPipe}: comando no reconocido: {line}");
                else if (command is GetStartAnchorCommand)
                {
                    // Desde el caché, sin tocar el hilo de UI. Respuesta de una línea y se cierra la conexión.
                    using var writer = new StreamWriter(server) { AutoFlush = false };
                    await writer.WriteLineAsync(PipeProtocol.FormatStartAnchorReply(StartAnchorCache.Current).AsMemory(), read.Token).ConfigureAwait(false);
                    await writer.FlushAsync(read.Token).ConfigureAwait(false);
                }
                else onCommand(command);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (OperationCanceledException) { /* el cliente no mandó nada a tiempo */ }
            catch (IOException)
            {
                // El cliente se fue o no hay instancias libres del pipe: seguir escuchando sin girar en falso.
                try { await Task.Delay(RetryDelay, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
            }
            catch (Exception ex)
            {
                Log.Error($"pipe {PipeProtocol.ControlPipe}: el servidor se detiene", ex);
                break;
            }
        }
    }
}
