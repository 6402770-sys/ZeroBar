using System.IO;
using System.Diagnostics;

namespace ZeroBar.App.Shell;

/// <summary>Lanza el propio ejecutable con otros argumentos (watchdog).</summary>
internal static class SelfProcess
{
    public static void Start(string arguments)
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Environment.ProcessPath es null");
        string args = arguments;
        // Bajo "dotnet ZeroBar.App.dll" el ejecutable es dotnet.exe: hay que pasarle también la DLL.
        if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            args = $"\"{Path.Combine(AppContext.BaseDirectory, typeof(SelfProcess).Assembly.GetName().Name + ".dll")}\" {arguments}"; // Location es "" en single-file (IL3000)

        using Process? process = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
    }
}
