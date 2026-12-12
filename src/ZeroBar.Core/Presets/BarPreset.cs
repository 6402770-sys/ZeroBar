using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Presets;

/// <summary>
/// Preset de fábrica (ver <see cref="BuiltInPresets"/>): apariencia y widgets de la barra. Los textos van en los dos idiomas porque Core
/// no resuelve el idioma de la interfaz: la página elige con <c>L.T(NameEs, NameEn)</c>. No lleva ajustes de widgets (cada widget se
/// crea con los defaults; <see cref="PresetApplier.Apply"/> le pasa los del usuario al aplicarlo).
/// </summary>
public sealed record BarPreset(
    string Id,
    string NameEs,
    string NameEn,
    string DescriptionEs,
    string DescriptionEn,
    AppearanceSettings Appearance,
    ZoneSettings Zones);

/// <summary>
/// Preset que guardó el usuario con la barra que tenía en ese momento (apariencia y zonas, con los ajustes de cada widget).
/// Se persiste en <see cref="BarSettings.Presets"/>. Usa set y no init por lo mismo que <see cref="BarSettings"/>.
/// </summary>
public sealed record UserPreset
{
    /// <summary>Identificador único dentro de la lista (un guid).</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = PresetApplier.DefaultName;

    public DateTimeOffset SavedAt { get; set; }

    public AppearanceSettings Appearance { get; set; } = new();

    public ZoneSettings Zones { get; set; } = new();
}

/// <summary>
/// La barra que había antes de aplicar un preset: el único nivel de deshacer (<see cref="BarSettings.PresetBackup"/>).
/// <see cref="AppliedName"/> es el nombre del preset que la reemplazó.
/// </summary>
public sealed record PresetSnapshot
{
    public AppearanceSettings Appearance { get; set; } = new();

    public ZoneSettings Zones { get; set; } = new();

    public string AppliedName { get; set; } = PresetApplier.DefaultName;
}
