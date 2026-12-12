using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>Tipo de widget → vista (todas reales). Los "X de Windows" usan la vista de su widget propio: la vista sabe por su tipo que el clic va a Windows (<see cref="NativeTwinClick"/>).</summary>
public static class WidgetFactory
{
    /// <summary>La vista del widget, o null si el tipo no se conoce (no debería pasar: las zonas se normalizan al cargar).</summary>
    public static WidgetView? Create(WidgetInstance instance, WidgetContext context) => instance.Type switch
    {
        WidgetTypes.Start => new StartView(instance, context),
        WidgetTypes.Tasks => new TasksView(instance, context),
        WidgetTypes.Tray => new TrayView(instance, context),
        WidgetTypes.Network => new NetworkView(instance, context),
        WidgetTypes.NetworkWin => new NetworkView(instance, context),
        WidgetTypes.Volume => new VolumeView(instance, context),
        WidgetTypes.VolumeWin => new VolumeView(instance, context),
        WidgetTypes.Battery => new BatteryView(instance, context),
        WidgetTypes.Clock => new ClockView(instance, context),
        WidgetTypes.ClockWin => new ClockView(instance, context),
        WidgetTypes.Spacer => new SpacerFillerView(instance, context),
        WidgetTypes.Separator => new SeparatorFillerView(instance, context),
        WidgetTypes.Media => new MediaView(instance, context),
        WidgetTypes.Stats => new StatsView(instance, context),
        WidgetTypes.Disk => new DiskView(instance, context),
        WidgetTypes.Gpu => new GpuView(instance, context),
        WidgetTypes.Traffic => new TrafficView(instance, context),
        WidgetTypes.Mic => new MicView(instance, context),
        WidgetTypes.Brightness => new BrightnessView(instance, context),
        WidgetTypes.Bluetooth => new BluetoothView(instance, context),
        WidgetTypes.BluetoothWin => new BluetoothView(instance, context),
        WidgetTypes.PowerPlan => new PowerPlanView(instance, context),
        WidgetTypes.Language => new LanguageView(instance, context),
        WidgetTypes.LanguageWin => new LanguageView(instance, context),
        WidgetTypes.WinTitle => new WindowTitleView(instance, context),
        WidgetTypes.WinControls => new WindowControlsView(instance, context),
        WidgetTypes.RecycleBin => new RecycleBinView(instance, context),
        WidgetTypes.Desktops => new VirtualDesktopsView(instance, context),
        WidgetTypes.Weather => new WeatherView(instance, context),
        WidgetTypes.WeatherWin => new WeatherView(instance, context),
        WidgetTypes.Pomodoro => new PomodoroView(instance, context),
        WidgetTypes.Notes => new NotesView(instance, context),
        WidgetTypes.DoNotDisturb => new DoNotDisturbView(instance, context),
        WidgetTypes.PowerMenu => new PowerMenuView(instance, context),
        WidgetTypes.Switcher => new WindowSwitcherView(instance, context),
        WidgetTypes.SwitcherWin => new WindowSwitcherView(instance, context),
        WidgetTypes.Apps => new AppLauncherView(instance, context),
        WidgetTypes.Control => new ControlCenterView(instance, context),
        WidgetTypes.ControlWin => new ControlCenterView(instance, context),
        WidgetTypes.Custom => new CustomCommandView(instance, context),
        WidgetTypes.Servers => new ServerMonitorView(instance, context),
        WidgetTypes.Notifications => new NotificationsView(instance, context),
        WidgetTypes.NotificationCenter => new NotificationCenterView(instance, context),
        WidgetTypes.Updates => new UpdatesView(instance, context),
        WidgetTypes.Wallpaper => new WallpaperView(instance, context),
        WidgetTypes.VsCode => new VsCodeView(instance, context),
        WidgetTypes.Group => new GroupView(instance, context),
        _ => null,
    };
}
