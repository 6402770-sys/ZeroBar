using System.Text.Json;

namespace ZeroBar.Core.Status;

public enum VsCodeKind { Folder, File, Workspace }

/// <summary>Una entrada de "abiertos recientemente" de VS Code. <paramref name="Uri"/> es lo que se le pasa a <c>Code.exe</c>.</summary>
/// <param name="Name">Último segmento de la ruta (de un workspace, sin <c>.code-workspace</c>).</param>
/// <param name="Detail">Ruta local decodificada (<c>C:\proj\x</c>) o <c>autoridad · /ruta</c> si es remota.</param>
public sealed record VsCodeRecent(VsCodeKind Kind, string Uri, string Name, string Detail, bool Remote);

/// <summary>Lectura de la lista de recientes de VS Code, argumentos de lanzamiento y textos del widget "VS Code" (T17g). Todo puro.</summary>
public static class VsCodeText
{
    /// <summary>Segoe Fluent Icons: E70F Edit (catálogo y celda si VS Code no está instalado).</summary>
    public const string CatalogGlyph = "\uE70F";

    public const string MaxKey = "max";

    /// <summary>Cantidad máxima de recientes: 10 / 15 / 25 / 50 (default 15).</summary>
    public static IReadOnlyList<int> MaxChoices { get; } = [10, 15, 25, 50];

    public const int DefaultMax = 15;

    /// <summary>Clave de <c>ItemTable</c> en <c>state.vscdb</c>.</summary>
    public const string RecentsKey = "history.recentlyOpenedPathsList";

    public const string WorkspaceExtension = ".code-workspace";

    public static int ParseMax(string? value) =>
        int.TryParse(value?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && MaxChoices.Contains(n) ? n : DefaultMax;

    public static string FolderGlyph => "\uE8B7";
    public static string FileGlyph => "\uE8A5";
    public static string WorkspaceGlyph => "\uE8F1";
    public static string RemoteGlyph => "\uE774";

    public static string Glyph(VsCodeRecent recent) => recent.Remote ? RemoteGlyph : recent.Kind switch
    {
        VsCodeKind.Folder => FolderGlyph,
        VsCodeKind.Workspace => WorkspaceGlyph,
        _ => FileGlyph,
    };

    /// <summary>
    /// Lee el JSON del valor (<c>{"entries":[{"folderUri":..},{"fileUri":..},{"workspace":{"id":..,"configPath":..}}]}</c>), en el orden en que
    /// viene, hasta <paramref name="max"/>. Las entradas mal formadas se saltean; un JSON inválido da una lista vacía.
    /// </summary>
    public static IReadOnlyList<VsCodeRecent> Parse(string? json, int max)
    {
        var list = new List<VsCodeRecent>();
        if (string.IsNullOrWhiteSpace(json) || max <= 0) return list;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array)
                return list;
            foreach (JsonElement entry in entries.EnumerateArray())
            {
                if (list.Count >= max) break;
                if (ParseEntry(entry) is { } recent) list.Add(recent);
            }
        }
        catch (JsonException) { /* valor corrupto: sin recientes */ }
        return list;
    }

    private static VsCodeRecent? ParseEntry(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object) return null;
        string? authority = Str(entry, "remoteAuthority");
        if (Str(entry, "folderUri") is { } folder) return Make(VsCodeKind.Folder, folder, authority);
        if (Str(entry, "fileUri") is { } file) return Make(VsCodeKind.File, file, authority);
        if (entry.TryGetProperty("workspace", out JsonElement ws) && ws.ValueKind == JsonValueKind.Object && Str(ws, "configPath") is { } config)
            return Make(VsCodeKind.Workspace, config, authority);
        return null;
    }

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s && !string.IsNullOrWhiteSpace(s) ? s : null;

    private static VsCodeRecent? Make(VsCodeKind kind, string uri, string? remoteAuthority)
    {
        int colon = uri.IndexOf("://", StringComparison.Ordinal);
        if (colon <= 0) return null;
        string scheme = uri[..colon].ToLowerInvariant();
        string rest = uri[(colon + 3)..];
        int slash = rest.IndexOf('/');
        string authority = Decode(slash < 0 ? rest : rest[..slash]);
        string path = Decode(slash < 0 ? "" : rest[slash..]);
        int cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];

        bool remote = scheme != "file";
        string detail;
        if (!remote)
        {
            string p = path;
            if (p.Length >= 3 && p[0] == '/' && char.IsAsciiLetter(p[1]) && p[2] == ':') p = char.ToUpperInvariant(p[1]) + p[2..]; // /c:/x -> C:/x
            p = p.Replace('/', '\\');
            detail = authority.Length > 0 && authority != "localhost" ? @"\\" + authority + p : p;
        }
        else
        {
            string who = !string.IsNullOrEmpty(remoteAuthority) ? Decode(remoteAuthority) : authority;
            detail = who.Length > 0 ? $"{who} · {path}" : path;
        }

        string name = path.TrimEnd('/', '\\');
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        if (kind == VsCodeKind.Workspace && name.EndsWith(WorkspaceExtension, StringComparison.OrdinalIgnoreCase)) name = name[..^WorkspaceExtension.Length];
        if (name.Length == 0) name = remote && authority.Length > 0 ? authority : (path.Length > 0 ? path : uri);
        return new VsCodeRecent(kind, uri, name, detail, remote);
    }

    private static string Decode(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch (UriFormatException) { return s; }
    }

    /// <summary>Argumentos para <c>Code.exe</c> (uno por elemento: nunca se concatenan en una línea).</summary>
    public static IReadOnlyList<string> LaunchArguments(VsCodeRecent recent) =>
        recent.Kind == VsCodeKind.Folder ? ["--folder-uri", recent.Uri] : ["--file-uri", recent.Uri];

    /// <summary>Argumentos de "Nueva ventana".</summary>
    public static IReadOnlyList<string> NewWindowArguments { get; } = ["--new-window"];

    public static string CellTip(Localization.Lang lang) => lang == Localization.Lang.En ? "VS Code: recent" : "VS Code: recientes";

    public static string NotFoundTip(Localization.Lang lang) => lang == Localization.Lang.En ? "VS Code was not found" : "No se encontró VS Code";

    public static string EmptyText(Localization.Lang lang) => lang == Localization.Lang.En ? "No recent items" : "Sin recientes";

    public static string ReadFailedText(Localization.Lang lang) => lang == Localization.Lang.En ? "Couldn't read the recent list" : "No se pudo leer la lista de recientes";
}
