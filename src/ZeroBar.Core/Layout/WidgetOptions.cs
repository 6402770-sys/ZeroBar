using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Layout;

/// <summary>Cuándo muestra el reloj la fecha (<c>date</c>): según el alto de la barra, siempre o nunca.</summary>
public enum ClockDateMode { Auto, Always, Never }

/// <summary>Qué muestra el widget de CPU y RAM (<c>show</c>).</summary>
public enum StatsShowMode { Both, Cpu, Ram }

/// <summary>
/// Ajustes propios de cada widget (<see cref="WidgetInstance.Settings"/>): claves, valores y lectura con default. Un valor ausente o
/// inválido da el default; se comparan sin distinguir mayúsculas.
/// </summary>
public static class WidgetOptions
{
    public const string VisualizerKey = "visualizer", DateKey = "date", ShowKey = "show", DriveKey = "drive", SystemDriveValue = "system", WidthKey = "width";

    // ---- Multimedia: visualizer ----

    /// <summary>Multimedia: ¿se muestran las barritas del visualizer? Default sí.</summary>
    public static bool MediaVisualizer(WidgetInstance instance) => Read(instance, VisualizerKey) is not "off";

    public static string VisualizerValue(bool on) => on ? "on" : "off";

    // ---- Reloj: fecha ----

    /// <summary>Reloj: cuándo muestra la fecha. Default <see cref="ClockDateMode.Auto"/> (con la barra de 44 px o más).</summary>
    public static ClockDateMode ClockDate(WidgetInstance instance) => Read(instance, DateKey) switch
    {
        "always" => ClockDateMode.Always,
        "never" => ClockDateMode.Never,
        _ => ClockDateMode.Auto,
    };

    public static string ClockDateValue(ClockDateMode mode) => mode switch
    {
        ClockDateMode.Always => "always",
        ClockDateMode.Never => "never",
        _ => "auto",
    };

    // ---- Disco: unidad de la celda ----

    /// <summary>Disco: la unidad de la celda ("C:"), o null para la del sistema (default). Valor ausente o inválido da null.</summary>
    public static string? DiskDrive(WidgetInstance instance) => DiskText.NormalizeDrive(Read(instance, DriveKey));

    /// <summary>Valor guardado: la letra ("D:") o <c>system</c> para la unidad del sistema.</summary>
    public static string DriveValue(string? drive) => DiskText.NormalizeDrive(drive) ?? SystemDriveValue;

    // ---- Título de ventana: ancho de la celda ----

    /// <summary>Título de ventana: ancho fijo de la celda en px (160/240/320). Valor ausente, inválido o fuera de las opciones da 240.</summary>
    public static int TitleWidth(WidgetInstance instance) =>
        int.TryParse(Read(instance, WidthKey), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int w) && WindowTitleText.Widths.Contains(w)
            ? w
            : WindowTitleText.DefaultWidth;

    public static string TitleWidthValue(int width) => (WindowTitleText.Widths.Contains(width) ? width : WindowTitleText.DefaultWidth).ToString(System.Globalization.CultureInfo.InvariantCulture);

    // ---- CPU y RAM: qué mostrar ----

    /// <summary>CPU y RAM: qué se muestra. Default <see cref="StatsShowMode.Both"/>.</summary>
    public static StatsShowMode StatsShow(WidgetInstance instance) => Read(instance, ShowKey) switch
    {
        "cpu" => StatsShowMode.Cpu,
        "ram" => StatsShowMode.Ram,
        _ => StatsShowMode.Both,
    };

    public static string StatsShowValue(StatsShowMode mode) => mode switch
    {
        StatsShowMode.Cpu => "cpu",
        StatsShowMode.Ram => "ram",
        _ => "both",
    };

    /// <summary>El valor de la clave en minúsculas y sin espacios, o null si no está.</summary>
    private static string? Read(WidgetInstance? instance, string key) =>
        instance?.Settings is { } settings && settings.TryGetValue(key, out string? value) ? value?.Trim().ToLowerInvariant() : null;
}
