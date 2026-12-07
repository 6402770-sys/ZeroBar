using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// "No molestar" (T15d3). <paramref name="Available"/>: Windows dejó leer el modo. <paramref name="IsOn"/>: el modo efectivo no es
/// "sin restricciones". <paramref name="ByRule"/>: está encendido pero el perfil que eligió el usuario es "sin restricciones", o sea lo
/// encendió una regla automática (horario, pantalla completa, juego, duplicar pantalla) y no se puede prometer apagarlo.
/// <paramref name="CanToggle"/>: la API interna que cambia el perfil pasó la prueba (si no, el clic abre Configuración).
/// </summary>
public sealed record DoNotDisturbState(bool Available, bool IsOn, bool ByRule, bool CanToggle)
{
    /// <summary>Sin lectura (la API pública falló): la celda se atenúa y el clic abre Configuración.</summary>
    public static DoNotDisturbState Unavailable { get; } = new(false, false, false, false);
}

/// <summary>Lo que hace el clic en la celda.</summary>
public enum DoNotDisturbAction
{
    Toggle,
    OpenSettings,
}

/// <summary>Perfiles de horas tranquilas de Windows (los ids que usa <c>IQuietHoursSettings</c>) y reglas puras sobre ellos.</summary>
public static class QuietHoursProfiles
{
    public const string Prefix = "Microsoft.QuietHoursProfile.";
    public const string Unrestricted = Prefix + "Unrestricted";
    public const string PriorityOnly = Prefix + "PriorityOnly";

    /// <summary>La prueba de la API interna: solo vale una cadena que parece un id de perfil.</summary>
    public static bool IsValid(string? profile) => profile is not null && profile.Length > Prefix.Length && profile.StartsWith(Prefix, StringComparison.Ordinal);
}

/// <summary>Glifo, textos y decisiones del widget de "No molestar" (puros).</summary>
public static class DoNotDisturbText
{
    /// <summary>Segoe Fluent Icons: E708 QuietHours (luna), encendido (en el color de acento).</summary>
    public const string OnGlyph = "";

    /// <summary>Segoe Fluent Icons: EA8F Ringer (campana), apagado y sin disponibilidad (atenuado).</summary>
    public const string OffGlyph = "";

    /// <summary>Configuración de notificaciones: la página con el interruptor "No molestar" (plan B del clic).</summary>
    public const string SettingsUri = "ms-settings:notifications";

    /// <summary>El del catálogo de widgets.</summary>
    public const string CatalogGlyph = OnGlyph;

    /// <summary>Encendido por una regla automática: ByRule solo cuenta si de verdad está encendido.</summary>
    public static DoNotDisturbState Resolve(bool available, bool isOn, string? userProfile, bool canToggle) =>
        !available ? DoNotDisturbState.Unavailable : new(true, isOn, isOn && userProfile == QuietHoursProfiles.Unrestricted, canToggle);

    public static string Glyph(DoNotDisturbState state) => state.Available && state.IsOn ? OnGlyph : OffGlyph;

    /// <summary>Sin disponibilidad el glifo va atenuado.</summary>
    public static bool IsDimmed(DoNotDisturbState state) => !state.Available;

    /// <summary>Alternar solo si todo lo permite; si no (no disponible, regla automática, API interna caída) se abre Configuración.</summary>
    public static DoNotDisturbAction ClickAction(DoNotDisturbState state) =>
        !state.Available || state.ByRule || !state.CanToggle ? DoNotDisturbAction.OpenSettings : DoNotDisturbAction.Toggle;

    public static string Tooltip(DoNotDisturbState state, Lang lang)
    {
        bool en = lang == Lang.En;
        string text = !state.Available
            ? (en ? "Do not disturb is unavailable" : "No molestar no está disponible")
            : state.IsOn && state.ByRule
                ? (en ? "Do not disturb: on (automatic rule)" : "No molestar: activado por una regla automática")
                : state.IsOn
                    ? (en ? "Do not disturb: on" : "No molestar: activado")
                    : (en ? "Do not disturb: off" : "No molestar: desactivado");
        return ClickAction(state) == DoNotDisturbAction.OpenSettings
            ? text + (en ? " · click to open Settings" : " · clic para abrir Configuración")
            : text;
    }
}
