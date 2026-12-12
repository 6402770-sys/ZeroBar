using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Presets;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Core.Settings;

/// <summary>
/// Árbol de configuración de ZeroBar (<c>%LOCALAPPDATA%\ZeroBar\settings.json</c>). Todas las propiedades tienen default, así
/// un settings.json viejo o parcial se completa solo. Se trata como inmutable: se modifica con <c>with</c> vía
/// <see cref="SettingsStore.Update"/>. Usa set y no init: el source generator de System.Text.Json asigna null a los init
/// faltantes en vez de conservar el default. Lo común con ZeroStart (tema, acento, tipo de fondo) va en
/// <see cref="Theme.ZeroTheme"/>, no acá.
/// </summary>
public sealed record BarSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public GeneralSettings General { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public ZoneSettings Zones { get; set; } = ZoneLayout.CreateDefault();

    /// <summary>
    /// Apps fijadas del widget de tareas, en orden. null = nunca se tocaron: se muestran las fijadas de la barra de Windows (sin escribir
    /// nada) hasta que el usuario fija, desfija o reordena; desde ahí se guarda la lista entera.
    /// </summary>
    public IReadOnlyList<PinnedApp>? Pinned { get; set; }

    /// <summary>Qué íconos de la bandeja arrastró el usuario a la barra o al desplegable (ver <see cref="TraySettings"/>).</summary>
    public TraySettings Tray { get; set; } = new();

    /// <summary>Presets que guardó el usuario (ver <see cref="PresetApplier"/>); los de fábrica están en <see cref="BuiltInPresets"/>. Un settings.json sin esto carga con la lista vacía.</summary>
    public IReadOnlyList<UserPreset> Presets { get; set; } = [];

    /// <summary>La barra que había antes de aplicar el último preset (para deshacer); null si no hay o ya se deshizo.</summary>
    public PresetSnapshot? PresetBackup { get; set; }

    /// <summary>Copia con nulls reemplazados por defaults, números dentro de rango y zonas válidas (ver <see cref="ZoneLayout.Normalize"/>).</summary>
    public BarSettings Normalized() => this with
    {
        Version = CurrentVersion,
        General = (General ?? new()).Normalized(),
        Appearance = (Appearance ?? new()).Normalized(),
        Zones = ZoneLayout.Normalize(Zones),
        Pinned = Pinned is null ? null : PinList.Normalize(Pinned),
        Tray = (Tray ?? new()).Normalized(),
        Presets = PresetApplier.NormalizePresets(Presets),
        PresetBackup = PresetBackup is null ? null : PresetApplier.NormalizeSnapshot(PresetBackup),
    };
}

/// <summary>
/// Reparto de los íconos de la bandeja que decidió el usuario arrastrándolos (SPEC §Diseño → Bandeja). Las claves son las de
/// <see cref="ZeroBar.Core.Tray.TrayPlacement.Key"/>. Lo que el usuario nunca arrastró sigue el registro de Windows (los "promovidos").
/// Una clave nunca está en Shown y a la vez en Hidden o FlyoutOrder: si lo estuviera, gana <see cref="Shown"/>.
/// </summary>
public sealed record TraySettings
{
    /// <summary>Claves de los íconos que el usuario puso en la barra, en el orden de la barra.</summary>
    public IReadOnlyList<string> Shown { get; set; } = [];

    /// <summary>Claves de los íconos que el usuario sacó de la barra (van al desplegable aunque Windows los tenga promovidos).</summary>
    public IReadOnlyList<string> Hidden { get; set; } = [];

    /// <summary>Claves de los íconos del desplegable que el usuario ordenó, en su orden (los demás van después, en el orden de Windows).</summary>
    public IReadOnlyList<string> FlyoutOrder { get; set; } = [];

    /// <summary>Sin nulls, recortadas, sin vacías ni repetidas (sin distinguir mayúsculas) y sin claves de Shown en Hidden ni en FlyoutOrder.</summary>
    public TraySettings Normalized()
    {
        IReadOnlyList<string> shown = CleanKeys(Shown);
        var inShown = new HashSet<string>(shown, StringComparer.OrdinalIgnoreCase);
        return this with
        {
            Shown = shown,
            Hidden = CleanKeys(Hidden).Where(k => !inShown.Contains(k)).ToList(),
            FlyoutOrder = CleanKeys(FlyoutOrder).Where(k => !inShown.Contains(k)).ToList(),
        };
    }

    /// <summary>Mismas claves en el mismo orden en las tres listas.</summary>
    public bool SameAs(TraySettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return (Shown ?? []).SequenceEqual(other.Shown ?? [], StringComparer.OrdinalIgnoreCase)
            && (Hidden ?? []).SequenceEqual(other.Hidden ?? [], StringComparer.OrdinalIgnoreCase)
            && (FlyoutOrder ?? []).SequenceEqual(other.FlyoutOrder ?? [], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Sin nulls, recortadas, sin vacías y sin repetidas (sin distinguir mayúsculas; queda la primera).</summary>
    public static IReadOnlyList<string> CleanKeys(IEnumerable<string?>? keys)
    {
        var result = new List<string>();
        if (keys is null) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? key in keys)
        {
            string clean = key?.Trim() ?? "";
            if (clean.Length > 0 && seen.Add(clean)) result.Add(clean);
        }
        return result;
    }
}

public sealed record GeneralSettings
{
    public bool LaunchAtStartup { get; set; } = true;

    /// <summary>true cuando el usuario ya vio (y cerró) el diálogo de bienvenida del primer arranque.</summary>
    public bool OnboardingShown { get; set; }

    /// <summary>"System" (el de Windows), "es" o "en" (ver <see cref="L"/>). Cambiarlo pide reiniciar.</summary>
    public string Language { get; set; } = L.System;

    /// <summary>Qué hace el botón Zero si ZeroStart está instalado pero cerrado: lanzarlo (y abrirlo) o abrir el Inicio de Windows.</summary>
    public ZeroStartClosedAction WhenZeroStartClosed { get; set; } = ZeroStartClosedAction.LaunchZeroStart;

    internal GeneralSettings Normalized() => this with
    {
        Language = Language is L.Spanish or L.English ? Language : L.System,
    };
}

/// <summary>Ajustes de SPEC §Bordes dinámicos. Medidas en píxeles lógicos (96 DPI); opacidades en %.</summary>
public sealed record AppearanceSettings
{
    public const int MinHeight = 32, MaxHeight = 64;
    public const int MaxCornerRadius = 24, MaxMargin = 24;
    public const int MinIslandGap = 4, MaxIslandGap = 24;
    public const int MaxOutlineWidth = 2;
    public const int MinBackgroundOpacity = 40;
    public const int MaxTransparentOpacity = 80;

    /// <summary>Rango (%) de la opacidad de los paneles de los widgets: por debajo el texto no se lee aunque lleve sombra.</summary>
    public const int MinFlyoutOpacity = 30, MaxFlyoutOpacity = 100;

    /// <summary>Valor de <see cref="OutlineColor"/> que usa el acento del tema.</summary>
    public const string AccentColor = "Accent";

    public BarMode Mode { get; set; } = BarMode.Floating;
    public BarEdge Position { get; set; } = BarEdge.Bottom;
    public int Height { get; set; } = 44;
    public int CornerRadius { get; set; } = 12;

    /// <summary>Margen a los costados de la pantalla.</summary>
    public int SideMargin { get; set; } = 8;

    /// <summary>Margen al borde de la pantalla (abajo o arriba según <see cref="Position"/>); también separa la barra de las ventanas maximizadas.</summary>
    public int EdgeMargin { get; set; } = 8;

    public int IslandGap { get; set; } = 8;
    public int OutlineWidth { get; set; } = 1;

    /// <summary>"#RRGGBB" o <see cref="AccentColor"/>.</summary>
    public string OutlineColor { get; set; } = "#FFFFFF";

    public int OutlineOpacity { get; set; } = 8;

    /// <summary>Opacidad del relleno (Solid) o del tinte (Acrylic/Mica). El tipo de fondo está en el tema compartido.</summary>
    public int BackgroundOpacity { get; set; } = 92;

    /// <summary>Opacidad del tinte del fondo Transparente (0–<see cref="MaxTransparentOpacity"/> %): 0 = se ve todo a través.</summary>
    public int TransparentOpacity { get; set; } = 20;

    /// <summary>Opacidad (%, <see cref="MinFlyoutOpacity"/>–<see cref="MaxFlyoutOpacity"/>) del fondo de los paneles de los widgets con el fondo Transparente.</summary>
    public int FlyoutOpacity { get; set; } = 80;

    /// <summary>true: todos los paneles usan <see cref="FlyoutOpacity"/>. false: cada tipo de widget con valor en <see cref="FlyoutOpacityByWidget"/> usa el suyo.</summary>
    public bool FlyoutOpacitySame { get; set; } = true;

    /// <summary>Opacidad propia (%) de los paneles de cada tipo de widget (clave = tipo, p. ej. "clock"); solo cuenta con <see cref="FlyoutOpacitySame"/> apagado. Se reemplaza entera, no se muta.</summary>
    public IReadOnlyDictionary<string, int> FlyoutOpacityByWidget { get; set; } = new Dictionary<string, int>();

    /// <summary>true: las ventanas maximizadas paran antes del margen. false: se reserva solo hasta el borde interno de la barra.</summary>
    public bool ReserveMargin { get; set; } = true;

    public AutoHideMode AutoHide { get; set; } = AutoHideMode.Never;

    /// <summary>Animaciones de ancho y aparición (además respetan "Efectos de animación" de Windows).</summary>
    public bool Animations { get; set; } = true;

    public AppearanceSettings Normalized() => this with
    {
        Mode = Enum.IsDefined(Mode) ? Mode : BarMode.Floating,
        Position = Enum.IsDefined(Position) ? Position : BarEdge.Bottom,
        AutoHide = Enum.IsDefined(AutoHide) ? AutoHide : AutoHideMode.Never,
        Height = Math.Clamp(Height, MinHeight, MaxHeight),
        CornerRadius = Math.Clamp(CornerRadius, 0, MaxCornerRadius),
        SideMargin = Math.Clamp(SideMargin, 0, MaxMargin),
        EdgeMargin = Math.Clamp(EdgeMargin, 0, MaxMargin),
        IslandGap = Math.Clamp(IslandGap, MinIslandGap, MaxIslandGap),
        OutlineWidth = Math.Clamp(OutlineWidth, 0, MaxOutlineWidth),
        OutlineColor = NormalizeColor(OutlineColor, fallback: "#FFFFFF"),
        OutlineOpacity = Math.Clamp(OutlineOpacity, 0, 100),
        BackgroundOpacity = Math.Clamp(BackgroundOpacity, MinBackgroundOpacity, 100),
        TransparentOpacity = Math.Clamp(TransparentOpacity, 0, MaxTransparentOpacity),
        FlyoutOpacity = Math.Clamp(FlyoutOpacity, MinFlyoutOpacity, MaxFlyoutOpacity),
        FlyoutOpacityByWidget = NormalizeFlyoutOpacities(FlyoutOpacityByWidget),
    };

    private static Dictionary<string, int> NormalizeFlyoutOpacities(IReadOnlyDictionary<string, int>? values)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (values is null) return result;
        foreach (var (key, value) in values)
        {
            string clean = key?.Trim() ?? "";
            if (clean.Length > 0) result[clean] = Math.Clamp(value, MinFlyoutOpacity, MaxFlyoutOpacity);
        }
        return result;
    }

    private static string NormalizeColor(string? value, string fallback)
    {
        if (string.Equals(value, AccentColor, StringComparison.OrdinalIgnoreCase)) return AccentColor;
        return Theme.ZeroTheme.TryNormalizeHexColor(value, out string hex) ? hex : fallback;
    }
}

/// <summary>Widgets de cada zona, en orden (SPEC §Modelo de la barra).</summary>
public sealed record ZoneSettings
{
    public IReadOnlyList<WidgetInstance> Left { get; set; } = [];
    public IReadOnlyList<WidgetInstance> Center { get; set; } = [];
    public IReadOnlyList<WidgetInstance> Right { get; set; } = [];

    public IReadOnlyList<WidgetInstance> this[BarZone zone] => zone switch
    {
        BarZone.Left => Left,
        BarZone.Right => Right,
        _ => Center,
    };

    public ZoneSettings With(BarZone zone, IReadOnlyList<WidgetInstance> widgets) => zone switch
    {
        BarZone.Left => this with { Left = widgets },
        BarZone.Right => this with { Right = widgets },
        _ => this with { Center = widgets },
    };
}

/// <summary>
/// Instancia de un widget en una zona. <see cref="Settings"/> son los ajustes propios del tipo (clave → valor).
/// <see cref="Children"/> solo lo usa el tipo <c>group</c> (una cápsula con widgets adentro, un solo nivel); en los demás tipos queda vacío.
/// Un settings.json sin <c>children</c> carga igual (lista vacía).
/// </summary>
public sealed record WidgetInstance
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public IReadOnlyDictionary<string, string> Settings { get; set; } = new Dictionary<string, string>();
    public IReadOnlyList<WidgetInstance> Children { get; set; } = [];
}
