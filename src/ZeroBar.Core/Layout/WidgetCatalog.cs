using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Layout;

/// <summary>Nombre visible (en el idioma actual) y glifo Segoe Fluent de cada tipo de widget, para la página Widgets de la configuración.</summary>
public static class WidgetCatalog
{
    public static string Name(string type) => type switch
    {
        WidgetTypes.Start => L.T("Botón Zero", "Zero button"),
        WidgetTypes.Tasks => L.T("Tareas", "Tasks"),
        WidgetTypes.Tray => L.T("Bandeja", "Tray"),
        WidgetTypes.Clock => L.T("Reloj", "Clock"),
        WidgetTypes.Volume => L.T("Volumen", "Volume"),
        WidgetTypes.Network => L.T("Red", "Network"),
        WidgetTypes.Battery => L.T("Batería", "Battery"),
        WidgetTypes.Media => L.T("Multimedia", "Media"),
        WidgetTypes.Stats => L.T("CPU y RAM", "CPU and RAM"),
        WidgetTypes.Disk => L.T("Disco", "Disk"),
        WidgetTypes.Gpu => "GPU",
        WidgetTypes.Traffic => L.T("Tráfico de red", "Network traffic"),
        WidgetTypes.Mic => L.T("Micrófono", "Microphone"),
        WidgetTypes.Brightness => L.T("Brillo", "Brightness"),
        WidgetTypes.Bluetooth => "Bluetooth",
        WidgetTypes.PowerPlan => L.T("Plan de energía", "Power plan"),
        WidgetTypes.Language => L.T("Idioma", "Language"),
        WidgetTypes.WinTitle => L.T("Título de ventana", "Window title"),
        WidgetTypes.WinControls => L.T("Controles de ventana", "Window controls"),
        WidgetTypes.RecycleBin => L.T("Papelera", "Recycle Bin"),
        WidgetTypes.Desktops => L.T("Escritorios virtuales", "Virtual desktops"),
        WidgetTypes.Weather => L.T("Clima", "Weather"),
        WidgetTypes.Pomodoro => "Pomodoro",
        WidgetTypes.Notes => L.T("Notas y pendientes", "Notes & to-dos"),
        WidgetTypes.DoNotDisturb => L.T("No molestar", "Do not disturb"),
        WidgetTypes.PowerMenu => L.T("Menú de apagado", "Power menu"),
        WidgetTypes.Switcher => L.T("Selector de ventanas", "Window switcher"),
        WidgetTypes.Apps => L.T("Aplicaciones", "Applications"),
        WidgetTypes.Control => L.T("Centro de control", "Control center"),
        WidgetTypes.Custom => L.T("Comando personalizado", "Custom command"),
        WidgetTypes.Servers => L.T("Monitor de servidores", "Server monitor"),
        WidgetTypes.Notifications => L.T("Notificaciones de Windows", "Windows notifications"),
        WidgetTypes.NotificationCenter => L.T("Notificaciones", "Notifications"),
        WidgetTypes.Updates => L.T("Actualizaciones", "Updates"),
        WidgetTypes.Wallpaper => L.T("Fondos de pantalla", "Wallpapers"),
        WidgetTypes.VsCode => L.T("VS Code", "VS Code"),
        WidgetTypes.Group => L.T("Grupo", "Group"),
        WidgetTypes.Spacer => L.T("Espaciador", "Spacer"),
        WidgetTypes.Separator => L.T("Separador", "Separator"),
        WidgetTypes.ClockWin => L.T("Reloj de Windows", "Windows clock"),
        WidgetTypes.VolumeWin => L.T("Volumen de Windows", "Windows volume"),
        WidgetTypes.NetworkWin => L.T("Red de Windows", "Windows network"),
        WidgetTypes.BluetoothWin => L.T("Bluetooth de Windows", "Windows Bluetooth"),
        WidgetTypes.ControlWin => L.T("Configuración rápida de Windows", "Windows Quick Settings"),
        WidgetTypes.LanguageWin => L.T("Idioma de Windows", "Windows language"),
        WidgetTypes.SwitcherWin => L.T("Vista de tareas de Windows", "Windows Task View"),
        WidgetTypes.WeatherWin => L.T("Clima de Windows", "Windows weather"),
        _ => type,
    };

    /// <summary>
    /// Tipos de widget que abren un panel propio (FlyoutHost, o el desplegable de la bandeja y el desborde de tareas): los que tienen opacidad de panel.
    /// Los "X de Windows" (<see cref="WidgetTypes.NativeTwinOf"/>) abren la interfaz de Windows: no.
    /// </summary>
    public static bool HasPanel(string type) => type is WidgetTypes.Tasks or WidgetTypes.Tray or WidgetTypes.Clock or WidgetTypes.Volume
        or WidgetTypes.Network or WidgetTypes.Media or WidgetTypes.Disk or WidgetTypes.Gpu or WidgetTypes.Traffic or WidgetTypes.Mic
        or WidgetTypes.Brightness or WidgetTypes.Bluetooth or WidgetTypes.PowerPlan or WidgetTypes.Language or WidgetTypes.RecycleBin
        or WidgetTypes.Desktops or WidgetTypes.Weather or WidgetTypes.Pomodoro or WidgetTypes.Notes or WidgetTypes.PowerMenu
        or WidgetTypes.Switcher or WidgetTypes.Control or WidgetTypes.Servers or WidgetTypes.NotificationCenter or WidgetTypes.Updates or WidgetTypes.Wallpaper
        or WidgetTypes.VsCode;

    /// <summary>Un carácter de Segoe Fluent Icons (vacío si el tipo no se conoce). Un "X de Windows" lleva el glifo de su widget propio.</summary>
    public static string Glyph(string type) => WidgetTypes.NativeTwinOf(type) is { } own ? Glyph(own) : type switch
    {
        WidgetTypes.Start => "",
        WidgetTypes.Tasks => "",
        WidgetTypes.Tray => "",
        WidgetTypes.Clock => "",
        WidgetTypes.Volume => "",
        WidgetTypes.Network => "",
        WidgetTypes.Battery => "",
        WidgetTypes.Media => "",
        WidgetTypes.Stats => "",
        WidgetTypes.Disk => "",
        WidgetTypes.Gpu => "",
        WidgetTypes.Traffic => "",
        WidgetTypes.Mic => MicText.GlyphOn,
        WidgetTypes.Brightness => BrightnessText.Glyph,
        WidgetTypes.Bluetooth => BluetoothText.Glyph,
        WidgetTypes.PowerPlan => PowerPlanText.Glyph,
        WidgetTypes.Language => LanguageText.Glyph,
        WidgetTypes.WinTitle => "",
        WidgetTypes.WinControls => WindowControlsText.MaximizeGlyph,
        WidgetTypes.RecycleBin => RecycleBinText.Glyph,
        WidgetTypes.Desktops => VirtualDesktopText.Glyph,
        WidgetTypes.Weather => WeatherText.CatalogGlyph,
        WidgetTypes.Pomodoro => PomodoroText.CatalogGlyph,
        WidgetTypes.Notes => NotesText.Glyph,
        WidgetTypes.DoNotDisturb => DoNotDisturbText.CatalogGlyph,
        WidgetTypes.PowerMenu => PowerMenuText.Glyph,
        WidgetTypes.Switcher => WindowSwitcherText.Glyph,
        WidgetTypes.Apps => AppLauncherText.CatalogGlyph,
        WidgetTypes.Control => ControlCenterText.CatalogGlyph,
        WidgetTypes.Custom => CustomCommandText.CatalogGlyph,
        WidgetTypes.Servers => ServerMonitorText.CatalogGlyph,
        WidgetTypes.Notifications or WidgetTypes.NotificationCenter => NotificationText.CatalogGlyph,
        WidgetTypes.Updates => UpdatesText.CatalogGlyph,
        WidgetTypes.Wallpaper => WallpaperText.CatalogGlyph,
        WidgetTypes.VsCode => VsCodeText.CatalogGlyph,
        WidgetTypes.Group => "", // Bullets: una lista de widgets
        WidgetTypes.Spacer => "",
        WidgetTypes.Separator => "",
        _ => "",
    };
}
