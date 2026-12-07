using System.Globalization;
using System.Text.Json;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Cómo terminó una ejecución del comando del widget "Comando personalizado" (T17e).</summary>
/// <param name="ExitCode">Código de salida; null si no llegó a salir (tiempo agotado, cancelado o no arrancó).</param>
/// <param name="TimedOut">Se pasó del tiempo máximo y se mató el árbol de procesos.</param>
/// <param name="Stdout">Salida estándar (recortada por quien la lee).</param>
/// <param name="Stderr">Salida de error (recortada por quien la lee).</param>
/// <param name="StartError">Por qué no arrancó el proceso, si no arrancó.</param>
public sealed record CommandOutcome(int? ExitCode, bool TimedOut, string Stdout, string Stderr, string? StartError = null);

/// <summary>Lo que muestra el widget tras una ejecución: valor para la celda, si es un error y el texto del tooltip.</summary>
public sealed record CustomCommandResult(bool IsError, string Value, string Tooltip);

/// <summary>Opciones, extracción de valores y textos del widget "Comando personalizado" (T17e). Todo puro.</summary>
public static class CustomCommandText
{
    /// <summary>Segoe Fluent Icons: E943 Code (catálogo y celda sin comando).</summary>
    public const string CatalogGlyph = "";

    /// <summary>E7BA Warning: la celda en estado de error.</summary>
    public const string ErrorGlyph = "";

    public const string CommandKey = "command", IntervalKey = "interval", JsonKey = "json", PrefixKey = "prefix", WidthKey = "width";

    public const int MaxCommand = 1024, MaxJson = 200, MaxPrefix = 40, TooltipLines = 20, TooltipChars = 1500;

    /// <summary>Tiempo máximo de una ejecución.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Intervalos elegibles, en segundos: 10 s, 30 s, 1 min, 5 min, 15 min, 1 h.</summary>
    public static IReadOnlyList<int> Intervals { get; } = [10, 30, 60, 300, 900, 3600];

    public const int DefaultInterval = 60;

    /// <summary>Anchos máximos elegibles de la celda, en px.</summary>
    public static IReadOnlyList<int> Widths { get; } = [100, 150, 200, 300];

    public const int DefaultWidth = 150;

    /// <summary>Intervalo guardado (segundos): ausente, inválido o fuera de las opciones da <see cref="DefaultInterval"/>.</summary>
    public static int ParseInterval(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int s) && Intervals.Contains(s) ? s : DefaultInterval;

    /// <summary>Ancho máximo guardado (px): ausente, inválido o fuera de las opciones da <see cref="DefaultWidth"/>.</summary>
    public static int ParseWidth(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int w) && Widths.Contains(w) ? w : DefaultWidth;

    /// <summary>Etiqueta de un intervalo ("10 s", "1 min", "1 h").</summary>
    public static string IntervalLabel(int seconds) => seconds switch
    {
        < 60 => $"{seconds} s",
        < 3600 => $"{seconds / 60} min",
        _ => $"{seconds / 3600} h",
    };

    public static string EmptyTip(Lang lang) =>
        lang == Lang.En ? "Set a command in Settings → Widgets" : "Configurá un comando en Configuración → Widgets";

    public static string RunningTip(Lang lang) => lang == Lang.En ? "Running…" : "Ejecutando…";

    public static string NoOutput(Lang lang) => lang == Lang.En ? "(no output)" : "(sin salida)";

    // ---- JSON ----

    /// <summary>
    /// Extrae el valor de una ruta con puntos: objetos por nombre, arreglos por índice (<c>data.temp</c>, <c>items.0.name</c>). Cadenas tal cual,
    /// números y booleanos en su texto JSON, <c>null</c> como vacío, objetos y arreglos como su JSON compacto. Devuelve (valor, null), o
    /// (null, mensaje) si la salida no es JSON o la ruta no existe.
    /// </summary>
    public static (string? Value, string? Error) ExtractJson(string json, string path, Lang lang = Lang.Es)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return (null, lang == Lang.En ? "the output is not valid JSON" : "la salida no es JSON válido"); }
        using (doc)
        {
            JsonElement node = doc.RootElement;
            foreach (string part in path.Trim().Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                JsonElement next = default;
                bool found = node.ValueKind switch
                {
                    JsonValueKind.Object => node.TryGetProperty(part, out next),
                    JsonValueKind.Array => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int i) && i < node.GetArrayLength() && Pick(node, i, out next),
                    _ => false,
                };
                if (!found) return (null, NotFound(path, lang));
                node = next;
            }
            string value = node.ValueKind switch
            {
                JsonValueKind.String => node.GetString() ?? "",
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                _ => node.GetRawText(),
            };
            return (value, null);
        }

        static bool Pick(JsonElement array, int index, out JsonElement item)
        {
            item = array[index];
            return true;
        }
    }

    /// <summary>"no se encontró «ruta»" / "«path» not found".</summary>
    public static string NotFound(string path, Lang lang) => lang == Lang.En ? $"«{path}» not found" : $"no se encontró «{path}»";

    // ---- Salida ----

    /// <summary>La primera línea no vacía, sin espacios en los bordes; vacío si no hay.</summary>
    public static string FirstLine(string? text)
    {
        foreach (string line in (text ?? "").Split('\n'))
            if (line.Trim() is { Length: > 0 } trimmed) return trimmed;
        return "";
    }

    /// <summary>El prefijo y el valor separados por un espacio; las partes vacías no cuentan.</summary>
    public static string Compose(string? prefix, string? value) =>
        string.Join(' ', new[] { prefix?.Trim() ?? "", value ?? "" }.Where(p => p.Length > 0));

    /// <summary>El texto del tooltip con la salida completa: hasta <see cref="TooltipLines"/> líneas y <see cref="TooltipChars"/> caracteres, con "…" si se recortó.</summary>
    public static string TooltipOutput(string? output, Lang lang)
    {
        string[] lines = (output ?? "").Replace("\r", "").TrimEnd().TrimStart('\n').Split('\n');
        if (lines.Length == 1 && lines[0].Trim().Length == 0) return NoOutput(lang);
        bool cut = lines.Length > TooltipLines;
        string text = string.Join('\n', lines.Take(TooltipLines));
        if (text.Length > TooltipChars)
        {
            text = text[..TooltipChars];
            cut = true;
        }
        return cut ? text + "…" : text;
    }

    /// <summary>
    /// Interpreta una ejecución: tiempo agotado, no arrancó o código de salida distinto de cero son errores (tooltip con el motivo y la primera línea de
    /// stderr); si no, el valor es la primera línea no vacía de la salida o, con <paramref name="jsonPath"/>, el valor de esa ruta del JSON, y el tooltip es la salida completa.
    /// </summary>
    public static CustomCommandResult Evaluate(CommandOutcome outcome, string? jsonPath, Lang lang)
    {
        if (outcome.TimedOut)
            return Fail(lang == Lang.En ? $"Timed out after {(int)Timeout.TotalSeconds} s" : $"Tiempo agotado ({(int)Timeout.TotalSeconds} s)");
        if (outcome.StartError is { } start)
            return Fail(lang == Lang.En ? $"Could not start: {start}" : $"No se pudo ejecutar: {start}");
        if (outcome.ExitCode is not 0)
        {
            string code = lang == Lang.En ? $"Exit code {outcome.ExitCode}" : $"Código de salida {outcome.ExitCode}";
            string stderr = FirstLine(outcome.Stderr);
            return Fail(stderr.Length == 0 ? code : $"{code}: {stderr}");
        }
        if (jsonPath is { } path && path.Trim().Length > 0)
        {
            (string? value, string? error) = ExtractJson(outcome.Stdout, path, lang);
            if (error is not null) return Fail(error);
            return new CustomCommandResult(false, FirstLine(value), TooltipOutput(outcome.Stdout, lang));
        }
        return new CustomCommandResult(false, FirstLine(outcome.Stdout), TooltipOutput(outcome.Stdout, lang));

        static CustomCommandResult Fail(string message) => new(true, "", message);
    }
}
