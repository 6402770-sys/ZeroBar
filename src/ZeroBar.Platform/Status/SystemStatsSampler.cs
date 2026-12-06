using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.SystemInformation;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Lee CPU (GetSystemTimes) y memoria (GlobalMemoryStatusEx). Sin hilo ni timer propios: quien lo usa decide cuándo llamar a <see cref="Sample"/>.
/// La CPU es el uso desde la llamada anterior; el constructor hace una lectura inicial para que la primera ya tenga delta.
/// </summary>
public sealed class SystemStatsSampler
{
    private CpuTimes _previous = ReadTimes();

    public StatsSnapshot Sample()
    {
        CpuTimes now = ReadTimes();
        int cpu = CpuUsage.FromTimes(_previous, now);
        _previous = now;

        ulong total = 0, used = 0;
        int ram = 0;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (PInvoke.GlobalMemoryStatusEx(ref mem))
        {
            total = mem.ullTotalPhys;
            used = total - Math.Min(total, mem.ullAvailPhys);
            ram = Math.Clamp((int)mem.dwMemoryLoad, 0, 100);
        }
        return new StatsSnapshot(cpu, ram, used, total);
    }

    private static CpuTimes ReadTimes()
    {
        return PInvoke.GetSystemTimes(out var idle, out var kernel, out var user)
            ? new CpuTimes(ToTicks(idle.dwHighDateTime, idle.dwLowDateTime), ToTicks(kernel.dwHighDateTime, kernel.dwLowDateTime), ToTicks(user.dwHighDateTime, user.dwLowDateTime))
            : default;
    }

    private static ulong ToTicks(int high, int low) => ((ulong)(uint)high << 32) | (uint)low;
}
