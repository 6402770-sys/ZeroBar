// Origen: ZeroStart/src/ZeroStart.Platform/Input/PipeInfo.cs
using System.IO.Pipes;
using Windows.Win32;

namespace ZeroBar.Platform.Shell;

public static class PipeInfo
{
    /// <summary>PID del proceso dueño del servidor del pipe al que <paramref name="client"/> está conectado; 0 si no se pudo saber.</summary>
    public static uint ServerProcessId(NamedPipeClientStream client)
        => PInvoke.GetNamedPipeServerProcessId(client.SafePipeHandle, out uint pid) ? pid : 0;
}
