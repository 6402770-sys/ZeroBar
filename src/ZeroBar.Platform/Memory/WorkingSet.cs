// Origen: ZeroStart/src/ZeroStart.Platform/Memory/WorkingSet.cs
using Windows.Win32;

namespace ZeroBar.Platform.Memory;

public static class WorkingSet
{
    /// <summary>Recorta el working set del proceso (equivale a SetProcessWorkingSetSizeEx(-1, -1)).</summary>
    public static void Trim()
    {
        PInvoke.SetProcessWorkingSetSizeEx(PInvoke.GetCurrentProcess(), nuint.MaxValue, nuint.MaxValue, 0);
    }
}
