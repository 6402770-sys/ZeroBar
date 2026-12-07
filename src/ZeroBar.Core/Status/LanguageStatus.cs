using System.Globalization;
using System.Text;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Una distribución de teclado instalada: <paramref name="Hkl"/> (el HKL como número, sin signo extendido), el idioma (nombre nativo
/// completo, p. ej. "español (Argentina)") y el nombre de la distribución ("Latinoamericano").
/// </summary>
public sealed record InputLayout(long Hkl, string LanguageName, string LayoutName);

/// <summary>
/// El idioma de entrada activo. <paramref name="Code"/> son las 3 letras de la celda; <paramref name="LayoutTag"/> la etiqueta corta de la
/// distribución (segunda línea); <paramref name="MultipleLayouts"/> = ese idioma tiene más de una distribución instalada.
/// </summary>
public sealed record LanguageSnapshot(long Hkl, string Code, string LanguageName, string LayoutName, string LayoutTag, bool MultipleLayouts)
{
    public static LanguageSnapshot None { get; } = new(0, "", "", "", "", false);
}

/// <summary>Un idioma con sus distribuciones instaladas, en el orden en que Windows las lista.</summary>
public sealed record InputLanguageGroup(string LanguageName, IReadOnlyList<InputLayout> Layouts);

/// <summary>Abreviaturas, etiquetas, tooltip y agrupación del widget de Idioma (puros).</summary>
public static class LanguageText
{
    /// <summary>Segoe Fluent Icons: E774 Globe (marcador del catálogo y de la ayuda; la celda muestra texto).</summary>
    public const string Glyph = "";

    /// <summary>Con el alto de barra mínimo para dos líneas y más de una distribución, la celda lleva la etiqueta gris.</summary>
    public const int TwoLinesMinBarHeight = 44;

    public static bool ShowsTag(LanguageSnapshot snapshot, int barHeight) =>
        barHeight >= TwoLinesMinBarHeight && snapshot.MultipleLayouts && snapshot.LayoutTag.Length > 0;

    /// <summary>
    /// Tres letras como el indicador de Windows: las 3 primeras letras del nombre nativo del idioma (sin el país entre paréntesis ni
    /// coma), sin diacríticos y en mayúsculas: español → ESP, Português → POR, Deutsch → DEU. Con menos de 3 letras, las que haya.
    /// </summary>
    public static string Abbreviation(string nativeName)
    {
        var sb = new StringBuilder(3);
        foreach (char c in Letters(LanguagePart(nativeName)))
        {
            sb.Append(char.ToUpperInvariant(c));
            if (sb.Length == 3) break;
        }
        return sb.ToString();
    }

    /// <summary>"español (Argentina)" → "Español (Argentina)" (el nombre nativo de .NET viene en minúscula).</summary>
    public static string Display(string nativeName)
    {
        string name = nativeName.Trim();
        return name.Length == 0 ? name : char.ToUpper(name[0], CultureInfo.InvariantCulture) + name[1..];
    }

    /// <summary>
    /// Etiqueta corta de una distribución (máx. 4 caracteres): con 2 o más palabras, sus iniciales en mayúsculas ("Latinoamericano" es una
    /// sola; "Estados Unidos-Internacional" → "EUI"); con una, sus 4 primeras letras ("Dvorak" → "DVOR"). Sin diacríticos.
    /// </summary>
    public static string LayoutTag(string layoutName)
    {
        string[] words = RemoveDiacritics(layoutName)
            .Split([' ', '-', '(', ')', ',', '.', '/', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()))
            .Where(w => w.Length > 0)
            .ToArray();
        if (words.Length == 0) return "";
        if (words.Length == 1) return words[0][..Math.Min(4, words[0].Length)].ToUpperInvariant();
        return string.Concat(words.Take(4).Select(w => char.ToUpperInvariant(w[0])));
    }

    public static string Tooltip(LanguageSnapshot snapshot, Lang lang)
    {
        if (snapshot.Hkl == 0 && snapshot.LanguageName.Length == 0) return lang == Lang.En ? "Input language" : "Idioma de entrada";
        string language = Display(snapshot.LanguageName);
        if (snapshot.LayoutName.Length == 0) return language;
        return $"{language} · {(lang == Lang.En ? "Keyboard" : "Teclado")}: {snapshot.LayoutName}";
    }

    /// <summary>Agrupa por idioma conservando el orden de la lista de Windows (el de las preferencias del usuario).</summary>
    public static IReadOnlyList<InputLanguageGroup> Group(IEnumerable<InputLayout> layouts) =>
        layouts
            .GroupBy(l => Display(l.LanguageName), StringComparer.OrdinalIgnoreCase)
            .Select(g => new InputLanguageGroup(g.Key, g.ToList()))
            .ToList();

    // El nombre del idioma sin el país: corta en "(" o ",".
    private static string LanguagePart(string nativeName)
    {
        int cut = nativeName.IndexOfAny(['(', ',']);
        return (cut >= 0 ? nativeName[..cut] : nativeName).Trim();
    }

    private static IEnumerable<char> Letters(string text) => RemoveDiacritics(text).Where(char.IsLetter);

    internal static string RemoveDiacritics(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
