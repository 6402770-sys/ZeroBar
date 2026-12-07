// Origen: ZeroStart/src/ZeroStart.Core/AppPaths.cs
namespace ZeroBar.Core;

public static class AppPaths
{
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZeroBar");

    public static string SettingsFile { get; } = Path.Combine(Root, "settings.json");

    /// <summary>Estado original de la barra nativa (SPEC §Invariante de seguridad): existe mientras ZeroBar la tiene oculta.</summary>
    public static string TaskbarStateFile { get; } = Path.Combine(Root, "taskbar-state.json");

    /// <summary>Último pronóstico bueno del widget Clima (T15d), para mostrar algo al instante tras reiniciar.</summary>
    public static string WeatherFile { get; } = Path.Combine(Root, "weather.json");

    /// <summary>Notas y pendientes del widget Notas (T15d2b).</summary>
    public static string NotesFile { get; } = Path.Combine(Root, "notes.json");

    public static string LogFile { get; } = Path.Combine(Root, "zerobar.log");

    /// <summary>Carpeta común a ZeroBar y ZeroStart (<c>%LOCALAPPDATA%\Zero</c>).</summary>
    public static string SharedRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zero");

    /// <summary>Tema compartido (SPEC §Tema compartido Zero).</summary>
    public static string ThemeFile { get; } = Path.Combine(SharedRoot, "theme.json");

    public static void EnsureCreated() => Directory.CreateDirectory(Root);
}
