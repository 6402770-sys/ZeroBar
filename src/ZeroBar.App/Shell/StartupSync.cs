// Origen: ZeroStart/src/ZeroStart.App/App.xaml.cs (SyncStartup)
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Startup;
using ZeroBar.Platform.Startup;

namespace ZeroBar.App.Shell;

/// <summary>Valor Run "ZeroBar" = "exe" según <c>GeneralSettings.LaunchAtStartup</c>. En Debug nunca toca el registro.</summary>
public static class StartupSync
{
    public static void Sync(bool enabled)
    {
        string exe = Environment.ProcessPath ?? "";
        if (exe.Length == 0) return;
#if DEBUG
        Log.Info($"inicio con Windows: Debug, no se toca el registro (LaunchAtStartup={enabled}, {StartupEntry.BuildCommand(exe)})");
#else
        try { RunKey.Sync(exe, enabled); }
        catch (Exception ex) { Log.Warn("inicio con Windows: no se pudo sincronizar la clave Run", ex); }
#endif
    }
}
