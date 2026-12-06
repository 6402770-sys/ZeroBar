// Origen: ZeroStart/src/ZeroStart.Core/Startup/StartupEntry.cs (sin --background: ZeroBar no lo acepta, un argumento desconocido sale con código 2)
namespace ZeroBar.Core.Startup;

public enum StartupAction { None, Write, Delete }

/// <summary>Lógica pura del valor Run "ZeroBar" (HKCU\...\Run): qué hacer dado el valor actual y el deseado.</summary>
public static class StartupEntry
{
    public const string ValueName = "ZeroBar";

    /// <summary>Comando que se registra: la ruta del exe entre comillas, sin argumentos (sin argumentos arranca la barra).</summary>
    public static string BuildCommand(string exePath) => $"\"{exePath}\"";

    /// <summary>
    /// Write = agregar o actualizar (no existe o difiere), Delete = borrar (existe y no se quiere),
    /// None = ya está como corresponde.
    /// </summary>
    public static StartupAction Decide(string? currentValue, string exePath, bool enabled)
    {
        if (!enabled) return currentValue is null ? StartupAction.None : StartupAction.Delete;
        return string.Equals(currentValue, BuildCommand(exePath), StringComparison.OrdinalIgnoreCase)
            ? StartupAction.None
            : StartupAction.Write;
    }
}
