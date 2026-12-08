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
        WidgetTypes.Notifications => L.T("Notificaciones", "Notifications"),
        WidgetTypes.Updates => L.T("Actualizaciones", "Updates"),
        WidgetTypes.Spacer => L.T("Espaciador", "Spacer"),
        WidgetTypes.Separator => L.T("Separador", "Separator"),
        _ => type,
    };

    /// <summary>Un carácter de Segoe Fluent Icons (vacío si el tipo no se conoce).</summary>
    public static string Glyph(string type) => type switch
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
        WidgetTypes.Notifications => NotificationText.CatalogGlyph,
        WidgetTypes.Updates => UpdatesText.CatalogGlyph,
        WidgetTypes.Spacer => "",
        WidgetTypes.Separator => "",
        _ => "",
    };
}
