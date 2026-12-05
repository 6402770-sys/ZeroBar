using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Espera a que un proceso termine con <c>OpenProcess(SYNCHRONIZE)</c> + <c>WaitForSingleObject</c>. No usa
/// <c>Process.WaitForExit</c>: en el spike T2a no volvía en el modo watchdog.
/// </summary>
public static class ProcessWait
{
    public const uint Infinite = 0xFFFFFFFF;

    /// <summary>True si el proceso ya no existe o terminó dentro de <paramref name="timeoutMs"/>; false si sigue vivo.</summary>
    public static bool WaitForExit(uint pid, uint timeoutMs)
    {
        using var handle = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE, false, pid);
        if (handle.IsInvalid) return true;
        return PInvoke.WaitForSingleObject(handle, timeoutMs) == WAIT_EVENT.WAIT_OBJECT_0;
    }
}
