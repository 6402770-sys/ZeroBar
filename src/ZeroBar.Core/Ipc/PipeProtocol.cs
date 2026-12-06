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
/// De ZeroStart a ZeroBar (<see cref="PipeProtocol.ControlPipe"/>): pregunta dónde anclar el Inicio cuando no lo abre el botón Zero
/// (tecla Windows, atajo). Es pedido y respuesta: ZeroBar contesta una línea (<see cref="PipeProtocol.FormatStartAnchorReply"/>).
/// </summary>
public sealed record GetStartAnchorCommand : PipeCommand;

/// <summary>Respuesta a <see cref="GetStartAnchorCommand"/>: el mismo punto que llevaría un <see cref="ToggleAtCommand"/> del botón Zero.</summary>
public sealed record StartAnchorReply(BarEdge Edge, int X, int Y);

/// <summary>
/// Formato y parseo de los comandos: una línea, palabras separadas por un espacio, números enteros en cultura invariante.
/// <c>toggle-at bottom|top &lt;x&gt; &lt;y&gt;</c> · <c>show-settings</c> · <c>reload-theme</c> · <c>quit</c> · <c>get-start-anchor</c>
/// (respuesta: <c>anchor bottom|top &lt;x&gt; &lt;y&gt;</c> o <c>none</c>).
/// El parseo ignora mayúsculas y espacios de más, y rechaza argumentos sobrantes o faltantes.
/// </summary>
public static class PipeProtocol
{
    /// <summary>Pipe que sirve ZeroBar: <c>show-settings</c>, <c>reload-theme</c>, <c>quit</c>, <c>get-start-anchor</c> (el único con respuesta).</summary>
    public const string ControlPipe = "ZeroBar.Control";

    /// <summary>Pipe que sirve ZeroStart: ZeroBar le manda <c>toggle-at</c>.</summary>
    public const string StartPipe = "ZeroStart.Show";

    public const string ToggleAt = "toggle-at", ShowSettings = "show-settings", ReloadTheme = "reload-theme", Quit = "quit",
        GetStartAnchor = "get-start-anchor", AnchorReply = "anchor", NoAnchorReply = "none";

    public static string Format(PipeCommand command) => command switch
    {
        ToggleAtCommand t => string.Create(CultureInfo.InvariantCulture,
            $"{ToggleAt} {(t.Edge == BarEdge.Top ? "top" : "bottom")} {t.X} {t.Y}"),
        GetStartAnchorCommand => GetStartAnchor,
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
                GetStartAnchor => new GetStartAnchorCommand(),
                _ => null,
            };
            return command is not null;
        }

        if (verb != ToggleAt || parts.Length != 4 || !TryParsePoint(parts, out BarEdge edge, out int x, out int y)) return false;
        command = new ToggleAtCommand(edge, x, y);
        return true;
    }

    /// <summary>La línea de respuesta a <see cref="GetStartAnchorCommand"/>: <c>anchor bottom|top x y</c>, o <c>none</c> si no hay anclaje.</summary>
    public static string FormatStartAnchorReply(StartAnchorReply? reply) => reply is null
        ? NoAnchorReply
        : string.Create(CultureInfo.InvariantCulture, $"{AnchorReply} {(reply.Edge == BarEdge.Top ? "top" : "bottom")} {reply.X} {reply.Y}");

    /// <summary>
    /// Parsea la respuesta a <see cref="GetStartAnchorCommand"/>. True si la línea es válida: <paramref name="reply"/> es el anclaje,
    /// o null si dijo <c>none</c>. False (y null) ante cualquier otra cosa.
    /// </summary>
    public static bool TryParseStartAnchorReply(string? line, out StartAnchorReply? reply)
    {
        reply = null;
        if (string.IsNullOrWhiteSpace(line)) return false;
        string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string verb = parts[0].ToLowerInvariant();
        if (parts.Length == 1) return verb == NoAnchorReply;
        if (verb != AnchorReply || parts.Length != 4 || !TryParsePoint(parts, out BarEdge edge, out int x, out int y)) return false;
        reply = new StartAnchorReply(edge, x, y);
        return true;
    }

    // parts = [verbo, borde, x, y]
    private static bool TryParsePoint(string[] parts, out BarEdge edge, out int x, out int y)
    {
        edge = BarEdge.Bottom;
        x = y = 0;
        switch (parts[1].ToLowerInvariant())
        {
            case "bottom": edge = BarEdge.Bottom; break;
            case "top": edge = BarEdge.Top; break;
            default: return false;
        }
        return int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out x)
            && int.TryParse(parts[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out y);
    }
}
