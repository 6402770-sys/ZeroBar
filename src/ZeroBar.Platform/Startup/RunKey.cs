// Origen: ZeroStart/src/ZeroStart.Platform/Startup/RunKey.cs
using Microsoft.Win32;
using ZeroBar.Core.Startup;

namespace ZeroBar.Platform.Startup;

/// <summary>Sincroniza HKCU\Software\Microsoft\Windows\CurrentVersion\Run\ZeroBar con el setting (decide <see cref="StartupEntry"/>).</summary>
public static class RunKey
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static StartupAction Sync(string exePath, bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
        if (key is null) return StartupAction.None;
        var current = key.GetValue(StartupEntry.ValueName) as string;
        var action = StartupEntry.Decide(current, exePath, enabled);
        if (action == StartupAction.Write)
            key.SetValue(StartupEntry.ValueName, StartupEntry.BuildCommand(exePath), RegistryValueKind.String);
        else if (action == StartupAction.Delete)
            key.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
        return action;
    }
}
