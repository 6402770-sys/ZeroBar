using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Presets;

/// <summary>
/// Los presets de fábrica, en el orden en que se muestran. La apariencia es la de <see cref="AppearanceSettings"/> con solo lo que cada
/// preset cambia; los widgets son instancias sin ajustes (id = tipo, como <see cref="ZoneLayout.CreateDefault"/>).
/// </summary>
public static class BuiltInPresets
{
    public static IReadOnlyList<BarPreset> All { get; } =
    [
        new("classic", "Clásica", "Classic", "Como Windows 11", "Like Windows 11",
            new AppearanceSettings { Mode = BarMode.Docked, Height = 48, CornerRadius = 0, SideMargin = 0, EdgeMargin = 0, OutlineWidth = 0 },
            Zones(left: [], center: [WidgetTypes.Start, WidgetTypes.Tasks],
                right: [WidgetTypes.Tray, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Battery, WidgetTypes.Clock])),

        new("floating", "Flotante", "Floating", "La de siempre de ZeroBar", "ZeroBar's default",
            new AppearanceSettings(),
            ZoneLayout.CreateDefault()),

        new("islands", "Islas", "Islands", "Tres islas separadas", "Three separate islands",
            new AppearanceSettings { Mode = BarMode.Islands },
            Zones(left: [WidgetTypes.Start, WidgetTypes.Desktops], center: [WidgetTypes.Tasks],
                right: [WidgetTypes.Tray, WidgetTypes.Media, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Battery, WidgetTypes.Clock])),

        new("minimal", "Minimalista", "Minimal", "Lo justo, compacta", "Just the essentials",
            new AppearanceSettings { Mode = BarMode.Dynamic, Height = 36, CornerRadius = 18, OutlineWidth = 0 },
            Zones(left: [], center: [WidgetTypes.Start, WidgetTypes.Tasks, WidgetTypes.Tray, WidgetTypes.Clock], right: [])),

        new("topbar", "Barra superior", "Top bar", "Fina, arriba", "Thin, at the top",
            new AppearanceSettings
            {
                Mode = BarMode.Docked, Position = BarEdge.Top, Height = 32, CornerRadius = 0, SideMargin = 0, EdgeMargin = 0, OutlineWidth = 0,
            },
            Zones(left: [WidgetTypes.Start, WidgetTypes.Desktops, WidgetTypes.Tasks], center: [WidgetTypes.Clock],
                right: [WidgetTypes.Tray, WidgetTypes.Media, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Battery, WidgetTypes.Notifications])),

        new("gamer", "Gamer", "Gamer", "CPU, GPU, red y micro", "CPU, GPU, network, mic",
            new AppearanceSettings
            {
                Mode = BarMode.Islands, Height = 40, OutlineColor = AppearanceSettings.AccentColor, OutlineOpacity = 60, BackgroundOpacity = 85,
            },
            Zones(left: [WidgetTypes.Start, WidgetTypes.Stats, WidgetTypes.Gpu], center: [WidgetTypes.Tasks],
                right: [WidgetTypes.Tray, WidgetTypes.Traffic, WidgetTypes.Media, WidgetTypes.Mic, WidgetTypes.Volume, WidgetTypes.Clock])),

        // El Clima quedó afuera: sin ciudad elegida solo muestra un ícono atenuado (la ciudad es un ajuste del widget, que Apply pasa
        // si el usuario ya tenía uno; si no, no aporta nada hasta configurarlo).
        new("productivity", "Productividad", "Productivity", "Foco y notas a mano", "Focus and notes at hand",
            new AppearanceSettings { Mode = BarMode.Floating },
            Zones(left: [WidgetTypes.Start, WidgetTypes.WinTitle], center: [WidgetTypes.Tasks],
                right: [WidgetTypes.Pomodoro, WidgetTypes.Notes, WidgetTypes.Tray, WidgetTypes.DoNotDisturb, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Clock])),

        new("developer", "Desarrollo", "Developer", "Proyectos y recursos", "Projects and resources",
            new AppearanceSettings { Mode = BarMode.Floating, Height = 40, CornerRadius = 8 },
            Zones(left: [WidgetTypes.Start, WidgetTypes.Desktops, WidgetTypes.VsCode], center: [WidgetTypes.Tasks],
                right: [WidgetTypes.Stats, WidgetTypes.Disk, WidgetTypes.Tray, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Clock])),

        new("laptop", "Portátil", "Laptop", "Batería y brillo a mano", "Battery and brightness",
            new AppearanceSettings { Mode = BarMode.Floating, AutoHide = AutoHideMode.WhenTouched },
            Zones(left: [], center: [WidgetTypes.Start, WidgetTypes.Tasks],
                right: [WidgetTypes.Tray, WidgetTypes.Brightness, WidgetTypes.Bluetooth, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Battery, WidgetTypes.PowerPlan, WidgetTypes.Clock])),

        new("dynamic", "Dinámica", "Dynamic", "Se adapta al contenido", "Fits its content",
            new AppearanceSettings { Mode = BarMode.Dynamic, CornerRadius = 22 },
            Zones(left: [WidgetTypes.Start], center: [WidgetTypes.Tasks],
                right: [WidgetTypes.Tray, WidgetTypes.Media, WidgetTypes.Network, WidgetTypes.Volume, WidgetTypes.Clock])),
    ];

    private static ZoneSettings Zones(string[] left, string[] center, string[] right) => new()
    {
        Left = left.Select(W).ToList(),
        Center = center.Select(W).ToList(),
        Right = right.Select(W).ToList(),
    };

    private static WidgetInstance W(string type) => new() { Id = type, Type = type };
}
