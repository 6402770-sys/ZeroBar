// Origen: ZeroStart/src/ZeroStart.Core/Localization/L.cs
using System.Globalization;

namespace ZeroBar.Core.Localization;

public enum Lang { Es, En }

/// <summary>
/// Idioma de la interfaz: español (por defecto) o inglés. Cada texto visible va con sus dos versiones juntas,
/// <c>L.T("Abrir", "Open")</c>; sin recursos ni ensamblados satélite. Se fija una vez al arrancar, antes de crear proveedores
/// o ventanas (cambiar de idioma pide reiniciar), así que los catálogos estáticos pueden usar <see cref="T"/> al inicializarse.
/// </summary>
public static class L
{
    /// <summary>Valores de <c>GeneralSettings.Language</c>.</summary>
    public const string System = "System", Spanish = "es", English = "en";

    private static readonly CultureInfo EsCulture = CultureInfo.GetCultureInfo("es-AR");
    private static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-US");

    public static Lang Current { get; private set; } = Lang.Es;

    public static bool IsEnglish => Current == Lang.En;

    /// <summary>Cultura para números, tamaños y fechas del idioma actual ("1,2 MB" / "1.2 MB").</summary>
    public static CultureInfo Culture => IsEnglish ? EnCulture : EsCulture;

    /// <summary>El texto en el idioma actual.</summary>
    public static string T(string es, string en) => IsEnglish ? en : es;

    /// <summary>"System" sigue el idioma de Windows: español si la UI es español, inglés en cualquier otro caso.</summary>
    public static Lang Resolve(string? setting, CultureInfo windowsUi) => setting switch
    {
        Spanish => Lang.Es,
        English => Lang.En,
        _ => windowsUi.TwoLetterISOLanguageName == "es" ? Lang.Es : Lang.En,
    };

    /// <summary>Al arrancar (una sola vez) y en tests.</summary>
    public static void Set(Lang lang) => Current = lang;
}
