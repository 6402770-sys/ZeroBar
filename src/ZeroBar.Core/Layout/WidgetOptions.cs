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

    // ---- Tareas: vista previa de ventanas ----

    public const string PreviewKey = "preview";

    /// <summary>Tareas: ¿se muestra la vista previa con miniaturas al pasar el mouse por una app abierta? Default sí; apagada, el botón muestra el tooltip de siempre.</summary>
    public static bool TaskPreview(WidgetInstance instance) => Read(instance, PreviewKey) is not "off";

    public static string PreviewValue(bool on) => on ? "on" : "off";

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

    /// <summary>Reloj: los otros relojes del panel (ajuste <c>zones</c>; las zonas desconocidas se descartan, hasta 3).</summary>
    public static IReadOnlyList<ClockZone> ClockZonesOf(WidgetInstance instance) =>
        ClockZones.Parse(instance?.Settings is { } s && s.TryGetValue(ClockZones.Key, out string? text) ? text : null);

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

    // ---- Pomodoro: duraciones y sonido ----

    public const string FocusKey = "focus", ShortKey = "short", LongKey = "long", SessionsKey = "sessions", SoundKey = "sound";

    /// <summary>Pomodoro: duraciones del ciclo. Cada valor ausente o fuera de las opciones da su default (25/5/15/4).</summary>
    public static PomodoroDurations PomodoroDurationsOf(WidgetInstance instance)
    {
        var d = new PomodoroDurations();
        return new PomodoroDurations(
            PomodoroOptions.Parse(Read(instance, FocusKey), PomodoroOptions.FocusChoices, d.FocusMin),
            PomodoroOptions.Parse(Read(instance, ShortKey), PomodoroOptions.ShortChoices, d.ShortMin),
            PomodoroOptions.Parse(Read(instance, LongKey), PomodoroOptions.LongChoices, d.LongMin),
            PomodoroOptions.Parse(Read(instance, SessionsKey), PomodoroOptions.SessionChoices, d.SessionsBeforeLong));
    }

    /// <summary>Pomodoro: ¿suena al terminar una fase? Default sí.</summary>
    public static bool PomodoroSound(WidgetInstance instance) => Read(instance, SoundKey) is not "off";

    public static string SoundValue(bool on) => on ? "on" : "off";

    // ---- Menú de apagado: confirmación ----

    /// <summary>Menú de apagado: ¿pide confirmación (segundo clic) para cerrar sesión, reiniciar y apagar? Default sí.</summary>
    public static bool PowerConfirm(WidgetInstance instance) => Read(instance, PowerMenuText.ConfirmKey) is not "off";

    // ---- Aplicaciones: lista de botones ----

    /// <summary>Aplicaciones (T17b): la lista guardada en el ajuste <c>items</c> (JSON). Ausente o inválido da una lista vacía.</summary>
    public static IReadOnlyList<LauncherItem> LauncherItems(WidgetInstance instance) =>
        AppLauncherText.Parse(instance?.Settings is { } s && s.TryGetValue(AppLauncherText.ItemsKey, out string? json) ? json : null);

    /// <summary>El valor a guardar en <c>items</c> para esta lista.</summary>
    public static string LauncherItemsValue(IEnumerable<LauncherItem> items) => AppLauncherText.Serialize(items);

    // ---- Comando personalizado y Monitor de servidores (T17e) ----

    /// <summary>Comando personalizado: el comando (sin espacios en los bordes, con sus mayúsculas); null si no hay.</summary>
    public static string? CustomCommand(WidgetInstance instance) => ReadRaw(instance, CustomCommandText.CommandKey);

    /// <summary>Comando personalizado: segundos entre ejecuciones. Default 60.</summary>
    public static int CustomInterval(WidgetInstance instance) => CustomCommandText.ParseInterval(ReadRaw(instance, CustomCommandText.IntervalKey));

    /// <summary>Comando personalizado: ruta con puntos dentro del JSON de la salida; null si no hay.</summary>
    public static string? CustomJsonPath(WidgetInstance instance) => ReadRaw(instance, CustomCommandText.JsonKey);

    /// <summary>Comando personalizado: texto antes del valor; null si no hay.</summary>
    public static string? CustomPrefix(WidgetInstance instance) => ReadRaw(instance, CustomCommandText.PrefixKey);

    /// <summary>Comando personalizado: ancho máximo de la celda en px. Default 150.</summary>
    public static int CustomWidth(WidgetInstance instance) => CustomCommandText.ParseWidth(ReadRaw(instance, CustomCommandText.WidthKey));

    /// <summary>Monitor de servidores: los destinos guardados en <c>hosts</c> (los inválidos y los que pasan de 10 se descartan).</summary>
    public static ServerParseResult ServerHosts(WidgetInstance instance) => ServerMonitorText.Parse(instance?.Settings is { } s && s.TryGetValue(ServerMonitorText.HostsKey, out string? text) ? text : null);

    /// <summary>Monitor de servidores: segundos entre comprobaciones. Default 60.</summary>
    public static int ServerInterval(WidgetInstance instance) => ServerMonitorText.ParseInterval(ReadRaw(instance, ServerMonitorText.IntervalKey));

    // ---- Fondos de pantalla y VS Code (T17g) ----

    /// <summary>Fondos de pantalla: la carpeta de imágenes (default: Imágenes del usuario).</summary>
    public static string WallpaperFolder(WidgetInstance instance) => ReadRaw(instance, WallpaperText.FolderKey) ?? WallpaperText.DefaultFolder();

    /// <summary>Fondos de pantalla: minutos entre cambios automáticos (0 = nunca, default).</summary>
    public static int WallpaperInterval(WidgetInstance instance) => WallpaperText.ParseInterval(ReadRaw(instance, WallpaperText.IntervalKey));

    /// <summary>Fondos de pantalla: aleatorio (default) o en orden.</summary>
    public static WallpaperOrder WallpaperOrderOf(WidgetInstance instance) => WallpaperText.ParseOrder(ReadRaw(instance, WallpaperText.OrderKey));

    /// <summary>VS Code: cantidad máxima de recientes (default 15).</summary>
    public static int VsCodeMax(WidgetInstance instance) => VsCodeText.ParseMax(ReadRaw(instance, VsCodeText.MaxKey));

    // ---- Clima: ciudad y unidades ----

    public const string CityKey = "city", LatKey = "lat", LonKey = "lon", TzKey = "tz", UnitsKey = "units";

    /// <summary>Clima: la ciudad elegida (nombre, latitud, longitud, zona horaria) o null si no hay una válida. Las coordenadas se guardan como texto en cultura invariante.</summary>
    public static WeatherLocation? WeatherCity(WidgetInstance instance)
    {
        string? name = ReadRaw(instance, CityKey);
        var c = System.Globalization.CultureInfo.InvariantCulture;
        if (name is null
            || !double.TryParse(ReadRaw(instance, LatKey), System.Globalization.NumberStyles.Float, c, out double lat)
            || !double.TryParse(ReadRaw(instance, LonKey), System.Globalization.NumberStyles.Float, c, out double lon)) return null;
        var location = new WeatherLocation(name, lat, lon, ReadRaw(instance, TzKey) ?? "");
        return WeatherOptionsParser.IsValid(location) ? location : null;
    }

    /// <summary>Los cuatro ajustes de la ciudad, para guardarlos juntos (null = quitar la ciudad).</summary>
    public static IReadOnlyList<(string Key, string? Value)> WeatherCityValues(WeatherLocation? location)
    {
        var c = System.Globalization.CultureInfo.InvariantCulture;
        return
        [
            (CityKey, location?.Name),
            (LatKey, location?.Latitude.ToString("0.####", c)),
            (LonKey, location?.Longitude.ToString("0.####", c)),
            (TzKey, location is null || location.Timezone.Length == 0 ? null : location.Timezone),
        ];
    }

    /// <summary>Clima: unidades. Default métricas (°C, km/h).</summary>
    public static WeatherUnits WeatherUnitsOf(WidgetInstance instance) => Read(instance, UnitsKey) == "imperial" ? WeatherUnits.Imperial : WeatherUnits.Metric;

    public static string WeatherUnitsValue(WeatherUnits units) => units == WeatherUnits.Imperial ? "imperial" : "metric";

    /// <summary>El valor tal cual está guardado (con sus mayúsculas), sin espacios en los bordes; null si falta o está vacío.</summary>
    private static string? ReadRaw(WidgetInstance? instance, string key) =>
        instance?.Settings is { } settings && settings.TryGetValue(key, out string? value) && value?.Trim() is { Length: > 0 } text ? text : null;

    /// <summary>El valor de la clave en minúsculas y sin espacios, o null si no está.</summary>
    private static string? Read(WidgetInstance? instance, string key) =>
        instance?.Settings is { } settings && settings.TryGetValue(key, out string? value) ? value?.Trim().ToLowerInvariant() : null;
}
