using System.Text.Json;
using ZeroBar.Core.IO;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Theme;

public enum ThemeMode { System, Light, Dark }

/// <summary>Transparente = sin backdrop del sistema: la barra se ve a través y solo lleva un tinte (SPEC §Tema compartido Zero).</summary>
public enum Backdrop { Transparent, Solid, Acrylic, Mica }

/// <summary>
/// Tema compartido por ZeroBar y ZeroStart: <c>%LOCALAPPDATA%\Zero\theme.json</c> (SPEC §Tema compartido Zero),
/// <c>{ "version": 1, "mode": "System|Light|Dark", "accent": "#RRGGBB|System", "backdrop": "Transparent|Solid|Acrylic|Mica" }</c>.
/// Lectura tolerante campo por campo: archivo ausente, corrupto o con valores desconocidos da los defaults de lo que falle
/// (nunca lanza ni renombra el archivo, que es de las dos apps). Escritura atómica que conserva las propiedades que esta
/// versión no conoce (las puede haber agregado la otra app).
/// </summary>
public sealed record ZeroTheme
{
    public const int CurrentVersion = 1;

    /// <summary>Valor de <see cref="Accent"/> que usa el acento de Windows.</summary>
    public const string SystemAccent = "System";

    public static ZeroTheme Default { get; } = new();

    public ThemeMode Mode { get; init; } = ThemeMode.System;

    /// <summary>"#RRGGBB" (mayúsculas) o <see cref="SystemAccent"/>.</summary>
    public string Accent { get; init; } = SystemAccent;

    public Backdrop Backdrop { get; init; } = Backdrop.Transparent;

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ZeroTheme Load() => Load(AppPaths.ThemeFile);

    public static ZeroTheme Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return Default;
            using var doc = JsonDocument.Parse(AtomicFile.ReadAllBytesWithoutBom(path), DocOptions);
            return FromJson(doc.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Default;
        }
    }

    public void Save() => Save(AppPaths.ThemeFile);

    public void Save(string path)
    {
        var extra = ReadUnknownProperties(path);
        AtomicFile.Write(path, fs =>
        {
            using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });
            w.WriteStartObject();
            w.WriteNumber("version", CurrentVersion);
            w.WriteString("mode", Mode.ToString());
            w.WriteString("accent", TryNormalizeHexColor(Accent, out string hex) ? hex : SystemAccent);
            w.WriteString("backdrop", Backdrop.ToString());
            foreach (var (name, value) in extra)
            {
                w.WritePropertyName(name);
                value.WriteTo(w);
            }
            w.WriteEndObject();
        });
    }

    /// <summary>Acepta "#RRGGBB" (cualquier caja, con espacios alrededor) y lo devuelve en mayúsculas.</summary>
    public static bool TryNormalizeHexColor(string? value, out string hex)
    {
        string s = value?.Trim() ?? "";
        if (s.Length == 7 && s[0] == '#' && s.Skip(1).All(char.IsAsciiHexDigit))
        {
            hex = s.ToUpperInvariant();
            return true;
        }
        hex = "";
        return false;
    }

    private static ZeroTheme FromJson(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Default;
        return new ZeroTheme
        {
            Mode = EnumText.Parse(GetString(root, "mode"), ThemeMode.System),
            Accent = TryNormalizeHexColor(GetString(root, "accent"), out string hex) ? hex : SystemAccent,
            Backdrop = EnumText.Parse(GetString(root, "backdrop"), Backdrop.Transparent),
        };
    }

    private static string? GetString(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null;
        return null;
    }

    private static readonly string[] KnownProperties = ["version", "mode", "accent", "backdrop"];

    private static List<(string Name, JsonElement Value)> ReadUnknownProperties(string path)
    {
        var result = new List<(string, JsonElement)>();
        try
        {
            if (!File.Exists(path)) return result;
            using var doc = JsonDocument.Parse(AtomicFile.ReadAllBytesWithoutBom(path), DocOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var p in doc.RootElement.EnumerateObject())
                if (!KnownProperties.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                    result.Add((p.Name, p.Value.Clone()));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        return result;
    }
}
