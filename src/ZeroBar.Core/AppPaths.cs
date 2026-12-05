// Origen: ZeroStart/src/ZeroStart.Core/AppPaths.cs
namespace ZeroBar.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroBar");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");

    public static void EnsureCreated() => Directory.CreateDirectory(Root);
}
