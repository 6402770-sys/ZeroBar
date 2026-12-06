using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>Tipo de widget → vista. Los que todavía no tienen vista real usan las de relleno; cada tarea T6-T10 cambia su línea por la vista real.</summary>
public static class WidgetFactory
{
    /// <summary>La vista del widget, o null si el tipo no se conoce (no debería pasar: las zonas se normalizan al cargar).</summary>
    public static WidgetView? Create(WidgetInstance instance, WidgetContext context) => instance.Type switch
    {
        WidgetTypes.Start => new StartView(instance, context),
        WidgetTypes.Tasks => new TasksView(instance, context),
        WidgetTypes.Tray => new TrayView(instance, context),
        WidgetTypes.Network => new GlyphFillerView(instance, context, FillerWidgets.WifiGlyph),
        WidgetTypes.Volume => new GlyphFillerView(instance, context, FillerWidgets.VolumeGlyph),
        WidgetTypes.Battery => new GlyphFillerView(instance, context, FillerWidgets.BatteryGlyph),
        WidgetTypes.Clock => new ClockFillerView(instance, context),
        WidgetTypes.Spacer => new SpacerFillerView(instance, context),
        WidgetTypes.Separator => new SeparatorFillerView(instance, context),
        WidgetTypes.Media or WidgetTypes.Stats => new CollapsedFillerView(instance, context),
        _ => null,
    };
}
