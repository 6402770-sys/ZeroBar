// Origen: ZeroStart/src/ZeroStart.Core/AppPaths.cs
namespace ZeroBar.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroBar");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");

    /// <summary>Carpeta común a ZeroBar y ZeroStart (<c>%LOCALAPPDATA%\Zero</c>).</summary>
    public static string SharedRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zero");

    /// <summary>Tema compartido (SPEC §Tema compartido Zero).</summary>
    public static string ThemeFile { get; } = Path.Combine(SharedRoot, "theme.json");

    public static void EnsureCreated() => Directory.CreateDirectory(Root);
}
