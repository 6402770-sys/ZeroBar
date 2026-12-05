using System.Globalization;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Ipc;

/// <summary>Comando de una línea de los pipes (SPEC §Pipes).</summary>
public abstract record PipeCommand;

/// <summary>ZeroBar → ZeroStart (<see cref="PipeProtocol.StartPipe"/>): abrir/cerrar el Inicio anclado a un punto.</summary>
/// <param name="Edge">Borde de la pantalla donde está la barra.</param>
/// <param name="X">Centro del botón, en píxeles físicos de pantalla.</param>
/// <param name="Y">Borde interno de la barra, en píxeles físicos de pantalla.</param>
public sealed record ToggleAtCommand(BarEdge Edge, int X, int Y) : PipeCommand;

/// <summary>A ZeroBar (<see cref="PipeProtocol.ControlPipe"/>): abrir la Configuración.</summary>
public sealed record ShowSettingsCommand : PipeCommand;

/// <summary>A ZeroBar: volver a leer el tema compartido.</summary>
public sealed record ReloadThemeCommand : PipeCommand;

/// <summary>A ZeroBar: salir restaurando la barra nativa.</summary>
public sealed record QuitCommand : PipeCommand;

/// <summary>
/// Formato y parseo de los comandos: una línea, palabras separadas por un espacio, números enteros en cultura invariante.
/// <c>toggle-at bottom|top &lt;x&gt; &lt;y&gt;</c> · <c>show-settings</c> · <c>reload-theme</c> · <c>quit</c>.
/// El parseo ignora mayúsculas y espacios de más, y rechaza argumentos sobrantes o faltantes.
/// </summary>
public static class PipeProtocol
{
    /// <summary>Pipe que sirve ZeroBar: <c>show-settings</c>, <c>reload-theme</c>, <c>quit</c>.</summary>
    public const string ControlPipe = "ZeroBar.Control";

    /// <summary>Pipe que sirve ZeroStart: ZeroBar le manda <c>toggle-at</c>.</summary>
    public const string StartPipe = "ZeroStart.Show";

    public const string ToggleAt = "toggle-at", ShowSettings = "show-settings", ReloadTheme = "reload-theme", Quit = "quit";

    public static string Format(PipeCommand command) => command switch
    {
        ToggleAtCommand t => string.Create(CultureInfo.InvariantCulture,
            $"{ToggleAt} {(t.Edge == BarEdge.Top ? "top" : "bottom")} {t.X} {t.Y}"),
        ShowSettingsCommand => ShowSettings,
        ReloadThemeCommand => ReloadTheme,
        QuitCommand => Quit,
        null => throw new ArgumentNullException(nameof(command)),
        _ => throw new ArgumentException($"Comando desconocido: {command.GetType().Name}", nameof(command)),
    };

    public static bool TryParse(string? line, out PipeCommand? command)
    {
        command = null;
        if (string.IsNullOrWhiteSpace(line)) return false;
        string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string verb = parts[0].ToLowerInvariant();

        if (parts.Length == 1)
        {
            command = verb switch
            {
                ShowSettings => new ShowSettingsCommand(),
                ReloadTheme => new ReloadThemeCommand(),
                Quit => new QuitCommand(),
                _ => null,
            };
            return command is not null;
        }

        if (verb != ToggleAt || parts.Length != 4) return false;
        BarEdge? edge = parts[1].ToLowerInvariant() switch
        {
            "bottom" => BarEdge.Bottom,
            "top" => BarEdge.Top,
            _ => null,
        };
        if (edge is null
            || !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(parts[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int y))
            return false;
        command = new ToggleAtCommand(edge.Value, x, y);
        return true;
    }
}
