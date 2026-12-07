using System.Globalization;
using System.Text;
using System.Text.Json;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Unidades del Clima: métricas (°C, km/h) o imperiales (°F, mph).</summary>
public enum WeatherUnits { Metric, Imperial }

/// <summary>La ciudad elegida en las opciones. <see cref="Timezone"/> es informativa: el pronóstico se pide con <c>timezone=auto</c>.</summary>
public sealed record WeatherLocation(string Name, double Latitude, double Longitude, string Timezone)
{
    /// <summary>Identidad para el caché y para decidir si hay que volver a pedir: coordenadas en cultura invariante.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Latitude:0.####},{Longitude:0.####}");
}

/// <summary>
/// Un resultado del buscador de ciudades: la ubicación, la etiqueta completa ("Córdoba, Provincia de Córdoba, Argentina") y el detalle sin el
/// nombre ("Provincia de Córdoba, Argentina"; puede ser vacío).
/// </summary>
public sealed record GeocodingResult(WeatherLocation Location, string Label, string Detail);

/// <summary>Reglas del buscador de ciudades del panel del Clima: mínimo de letras y espera tras la última tecla.</summary>
public static class WeatherSearch
{
    public const int MinChars = 3;

    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);

    /// <summary>¿Alcanza el texto (sin espacios a los lados) para buscar?</summary>
    public static bool ShouldSearch(string? text) => text is not null && text.Trim().Length >= MinChars;
}

public sealed record WeatherCurrent(double Temperature, double Apparent, int Humidity, int Code, double Wind, bool IsDay);

public sealed record WeatherDay(DateOnly Date, int Code, double Max, double Min, int? PrecipitationProbability);

/// <summary>Una hora del pronóstico por hora. <see cref="Time"/> es la hora local de la ciudad (Kind sin especificar).</summary>
public sealed record WeatherHour(DateTime Time, double Temperature, int Code, int? PrecipitationProbability, bool IsDay);

/// <param name="Today">La fecha local de la ciudad en el momento de la lectura (la de <c>current.time</c>).</param>
/// <param name="FetchedAt">Cuándo se pidió (UTC); lo que decide si el dato está viejo.</param>
/// <param name="Hours">El pronóstico por hora (hora local de la ciudad); vacío si la respuesta no lo traía (cachés viejos).</param>
/// <param name="UtcOffset">Diferencia de la ciudad con UTC (<c>utc_offset_seconds</c>); con ella se sabe qué hora es allá.</param>
public sealed record WeatherForecast(WeatherLocation Location, WeatherUnits Units, DateTimeOffset FetchedAt, DateOnly Today, WeatherCurrent Current, IReadOnlyList<WeatherDay> Days,
    IReadOnlyList<WeatherHour> Hours, TimeSpan UtcOffset);

public enum WeatherError { None, Offline, Service }

/// <summary>Lo que ve el widget: el último pronóstico bueno (si hay) y si el último intento falló.</summary>
public sealed record WeatherState(WeatherForecast? Data, WeatherError Error)
{
    public static WeatherState Empty { get; } = new(null, WeatherError.None);
}

/// <summary>Direcciones de la API de Open-Meteo (sin clave) y parseo de sus respuestas. Puro: el HTTP está en Platform.</summary>
public static class WeatherApi
{
    public const string AttributionText = "Open-Meteo", AttributionUrl = "https://open-meteo.com";

    public static string ForecastUrl(WeatherLocation location, WeatherUnits units)
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("https://api.open-meteo.com/v1/forecast?latitude=");
        sb.Append(location.Latitude.ToString("0.####", c)).Append("&longitude=").Append(location.Longitude.ToString("0.####", c));
        sb.Append("&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day");
        sb.Append("&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max");
        sb.Append("&hourly=temperature_2m,weather_code,precipitation_probability,is_day");
        sb.Append("&timezone=auto&forecast_days=7");
        if (units == WeatherUnits.Imperial) sb.Append("&temperature_unit=fahrenheit&wind_speed_unit=mph");
        return sb.ToString();
    }

    public static string GeocodingUrl(string query, Lang lang) =>
        "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(query.Trim()) + "&count=5&language=" + (lang == Lang.En ? "en" : "es") + "&format=json";

    /// <summary>Convierte la respuesta del pronóstico. false si falta algo esencial (la ciudad queda con lo que había, sin datos a medias).</summary>
    public static bool TryParseForecast(string json, WeatherLocation location, WeatherUnits units, DateTimeOffset fetchedAt, out WeatherForecast? forecast)
    {
        forecast = null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("current", out JsonElement cur) || cur.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("daily", out JsonElement daily) || daily.ValueKind != JsonValueKind.Object) return false;

            if (Number(cur, "temperature_2m") is not { } temp || Number(cur, "weather_code") is not { } code) return false;
            if (!cur.TryGetProperty("time", out JsonElement timeEl) || timeEl.ValueKind != JsonValueKind.String
                || !DateTime.TryParse(timeEl.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime currentTime)) return false;
            double apparent = Number(cur, "apparent_temperature") ?? temp;
            var current = new WeatherCurrent(
                temp, apparent,
                (int)Math.Clamp(Math.Round(Number(cur, "relative_humidity_2m") ?? 0), 0, 100),
                (int)code, Number(cur, "wind_speed_10m") ?? 0, (Number(cur, "is_day") ?? 1) != 0);

            var days = new List<WeatherDay>();
            if (daily.TryGetProperty("time", out JsonElement times) && times.ValueKind == JsonValueKind.Array)
            {
                int count = times.GetArrayLength();
                for (int i = 0; i < count && i < 16; i++)
                {
                    if (times[i].ValueKind != JsonValueKind.String || !DateOnly.TryParseExact(times[i].GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)) continue;
                    if (At(daily, "temperature_2m_max", i) is not { } max || At(daily, "temperature_2m_min", i) is not { } min) continue;
                    int dayCode = (int)(At(daily, "weather_code", i) ?? 0);
                    int? precip = At(daily, "precipitation_probability_max", i) is { } p ? (int)Math.Clamp(Math.Round(p), 0, 100) : null;
                    days.Add(new WeatherDay(date, dayCode, max, min, precip));
                }
            }
            if (days.Count == 0) return false;
            double offsetSeconds = Number(root, "utc_offset_seconds") ?? 0;
            TimeSpan offset = Math.Abs(offsetSeconds) <= 18 * 3600 ? TimeSpan.FromSeconds(Math.Round(offsetSeconds)) : TimeSpan.Zero;
            forecast = new WeatherForecast(location, units, fetchedAt.ToUniversalTime(), DateOnly.FromDateTime(currentTime), current, days, ParseHours(root), offset);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    /// <summary>El pronóstico por hora, opcional: sin <c>hourly</c> (o ilegible) da una lista vacía; las horas sin fecha o sin temperatura se saltean (hasta 16 días).</summary>
    private static List<WeatherHour> ParseHours(JsonElement root)
    {
        var hours = new List<WeatherHour>();
        if (!root.TryGetProperty("hourly", out JsonElement hourly) || hourly.ValueKind != JsonValueKind.Object
            || !hourly.TryGetProperty("time", out JsonElement times) || times.ValueKind != JsonValueKind.Array) return hours;
        int count = Math.Min(times.GetArrayLength(), 16 * 24);
        for (int i = 0; i < count; i++)
        {
            if (times[i].ValueKind != JsonValueKind.String
                || !DateTime.TryParseExact(times[i].GetString(), "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time)) continue;
            if (At(hourly, "temperature_2m", i) is not { } temp) continue;
            int? precip = At(hourly, "precipitation_probability", i) is { } p ? (int)Math.Clamp(Math.Round(p), 0, 100) : null;
            hours.Add(new WeatherHour(time, temp, (int)(At(hourly, "weather_code", i) ?? 0), precip, (At(hourly, "is_day", i) ?? 1) != 0));
        }
        return hours;
    }

    /// <summary>Resultados del buscador (hasta 5). Una respuesta sin <c>results</c> (nada encontrado) o ilegible da una lista vacía; las entradas sin nombre o coordenadas válidas se saltean.</summary>
    public static IReadOnlyList<GeocodingResult> ParseGeocoding(string json)
    {
        var results = new List<GeocodingResult>();
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("results", out JsonElement list) || list.ValueKind != JsonValueKind.Array) return results;
            foreach (JsonElement item in list.EnumerateArray())
            {
                if (results.Count == 5) break;
                if (item.ValueKind != JsonValueKind.Object) continue;
                string? name = Text(item, "name");
                if (Number(item, "latitude") is not { } lat || Number(item, "longitude") is not { } lon) continue;
                var location = new WeatherLocation(name ?? "", lat, lon, Text(item, "timezone") ?? "");
                if (!WeatherOptionsParser.IsValid(location)) continue;
                var parts = new List<string> { location.Name };
                foreach (string key in new[] { "admin1", "country" })
                    if (Text(item, key) is { } part && !parts.Contains(part, StringComparer.OrdinalIgnoreCase)) parts.Add(part);
                results.Add(new GeocodingResult(location, string.Join(", ", parts), string.Join(", ", parts.Skip(1))));
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        return results;
    }

    private static double? Number(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) && double.IsFinite(d) ? d : null;

    private static double? At(JsonElement obj, string name, int index) =>
        obj.TryGetProperty(name, out JsonElement arr) && arr.ValueKind == JsonValueKind.Array && index < arr.GetArrayLength()
        && arr[index].ValueKind == JsonValueKind.Number && arr[index].TryGetDouble(out double d) && double.IsFinite(d) ? d : null;

    private static string? Text(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: > 0 } s ? s : null;
}

/// <summary>Qué horas muestra la tira "Por hora" del panel (puro).</summary>
public static class WeatherHourly
{
    public const int Slots = 8, StepHours = 3;

    /// <summary>La hora local de la ciudad ahora (sin zona: Kind sin especificar), a partir de UTC y la diferencia del pronóstico.</summary>
    public static DateTime CityNow(WeatherForecast forecast, DateTimeOffset utcNow) =>
        DateTime.SpecifyKind(utcNow.UtcDateTime + forecast.UtcOffset, DateTimeKind.Unspecified);

    /// <summary>
    /// Hasta 8 horas separadas de a 3 h. Hoy (o antes): desde la primera hora que no pasó (puede seguir en el día siguiente); otro día:
    /// 00, 03... 21. Solo salen las horas que existen en los datos.
    /// </summary>
    public static IReadOnlyList<WeatherHour> Pick(WeatherForecast forecast, DateOnly day, DateTime cityNow)
    {
        var result = new List<WeatherHour>();
        if (forecast.Hours.Count == 0) return result;
        DateTime start;
        if (day <= forecast.Today)
        {
            DateTime floor = new(cityNow.Year, cityNow.Month, cityNow.Day, cityNow.Hour, 0, 0, DateTimeKind.Unspecified);
            DateTime? first = null;
            foreach (WeatherHour h in forecast.Hours)
                if (h.Time >= floor && (first is null || h.Time < first)) first = h.Time;
            if (first is null) return result;
            start = first.Value;
        }
        else start = day.ToDateTime(TimeOnly.MinValue);

        var byTime = new Dictionary<DateTime, WeatherHour>();
        foreach (WeatherHour h in forecast.Hours) byTime.TryAdd(h.Time, h);
        for (int i = 0; i < Slots; i++)
            if (byTime.TryGetValue(start.AddHours(i * StepHours), out WeatherHour? hour)) result.Add(hour);
        return result;
    }
}

/// <summary>Validación de la ciudad (sin depender de WidgetOptions).</summary>
public static class WeatherOptionsParser
{
    public static bool IsValid(WeatherLocation location) =>
        !string.IsNullOrWhiteSpace(location.Name) && location.Name.Length <= 100
        && double.IsFinite(location.Latitude) && location.Latitude is >= -90 and <= 90
        && double.IsFinite(location.Longitude) && location.Longitude is >= -180 and <= 180;
}

/// <summary>Caché en disco del último pronóstico bueno: la respuesta cruda más lo necesario para saber de qué ciudad y unidades era y cuándo se pidió.</summary>
public static class WeatherCache
{
    public static void Write(Stream stream, WeatherLocation location, WeatherUnits units, DateTimeOffset fetchedAt, string rawResponse)
    {
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WriteNumber("version", 1);
        writer.WriteString("fetchedAt", fetchedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        writer.WriteString("name", location.Name);
        writer.WriteNumber("lat", location.Latitude);
        writer.WriteNumber("lon", location.Longitude);
        writer.WriteString("tz", location.Timezone);
        writer.WriteString("units", units == WeatherUnits.Imperial ? "imperial" : "metric");
        writer.WritePropertyName("raw");
        writer.WriteRawValue(rawResponse, skipInputValidation: false);
        writer.WriteEndObject();
    }

    /// <summary>El pronóstico guardado, solo si es de la ciudad y las unidades pedidas. Archivo ilegible o de otra ciudad: null.</summary>
    public static WeatherForecast? Read(byte[] bytes, WeatherLocation wanted, WeatherUnits units)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("lat", out JsonElement lat) || !root.TryGetProperty("lon", out JsonElement lon)
                || !lat.TryGetDouble(out double la) || !lon.TryGetDouble(out double lo)) return null;
            var saved = new WeatherLocation(wanted.Name, la, lo, wanted.Timezone);
            if (saved.Key != wanted.Key) return null;
            string savedUnits = root.TryGetProperty("units", out JsonElement u) && u.ValueKind == JsonValueKind.String ? u.GetString() ?? "" : "";
            if (savedUnits != (units == WeatherUnits.Imperial ? "imperial" : "metric")) return null;
            if (!root.TryGetProperty("fetchedAt", out JsonElement f) || f.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(f.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset fetched)) return null;
            if (!root.TryGetProperty("raw", out JsonElement raw)) return null;
            return WeatherApi.TryParseForecast(raw.GetRawText(), wanted, units, fetched, out WeatherForecast? forecast) ? forecast : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }
}

/// <summary>Cuándo pedir de nuevo: cada 30 minutos, con retroceso exponencial (1, 2, 4... hasta 30 min) tras fallar.</summary>
public static class WeatherRefreshPolicy
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(30), PanelMaxAge = TimeSpan.FromMinutes(10), MinRetry = TimeSpan.FromSeconds(10);

    /// <summary>Espera tras el fallo número <paramref name="failures"/> (1 = un minuto, luego 2, 4, 8, 16 y 30).</summary>
    public static TimeSpan Backoff(int failures)
    {
        if (failures < 1) return TimeSpan.Zero;
        double minutes = Math.Pow(2, Math.Min(failures - 1, 5));
        return TimeSpan.FromMinutes(Math.Min(minutes, Interval.TotalMinutes));
    }

    /// <summary>Cuánto falta para el próximo pedido (cero = ya). Sin ningún dato todavía, ya.</summary>
    public static TimeSpan NextDelay(DateTimeOffset now, DateTimeOffset? lastSuccess, DateTimeOffset? lastAttempt, int failures)
    {
        DateTimeOffset? due = failures > 0 && lastAttempt is { } attempt ? attempt + Backoff(failures)
            : lastSuccess is { } success ? success + Interval
            : null;
        if (due is null) return TimeSpan.Zero;
        TimeSpan wait = due.Value - now;
        return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    public static bool IsStale(DateTimeOffset? fetchedAt, DateTimeOffset now, TimeSpan maxAge) => fetchedAt is null || now - fetchedAt.Value > maxAge;

    /// <summary>¿El tooltip y el panel avisan "Actualizado hace…"? Si el último intento falló o el dato pasó de un intervalo y medio.</summary>
    public static bool ShowAge(WeatherState state, DateTimeOffset now) =>
        state.Data is { } data && (state.Error != WeatherError.None || now - data.FetchedAt > Interval + TimeSpan.FromMinutes(15));
}

/// <summary>Códigos WMO de Open-Meteo: descripción bilingüe y glifo. Los glifos son de Segoe UI Symbol (Segoe Fluent Icons no trae íconos de clima).</summary>
public static class WeatherCodes
{
    /// <summary>Fuente de los glifos del clima (monocromática, viene con Windows).</summary>
    public const string SymbolFont = "Segoe UI Symbol";

    public const string Sunny = "☀", ClearNight = "\U0001F319", PartlyCloudyDay = "⛅", Cloudy = "☁", Fog = "\U0001F32B", Rain = "\U0001F327",
        RainShowersDay = "\U0001F326", Snow = "\U0001F328", Thunderstorm = "⛈", Unknown = "☁";

    /// <summary>Glifo del código WMO; de noche, el cielo despejado es una luna y los chubascos pierden el sol.</summary>
    public static string Glyph(int code, bool isDay) => code switch
    {
        0 => isDay ? Sunny : ClearNight,
        1 => isDay ? Sunny : ClearNight,
        2 => isDay ? PartlyCloudyDay : Cloudy,
        3 => Cloudy,
        45 or 48 => Fog,
        51 or 53 or 55 or 56 or 57 => Rain,
        61 or 63 or 65 or 66 or 67 => Rain,
        80 or 81 or 82 => isDay ? RainShowersDay : Rain,
        71 or 73 or 75 or 77 or 85 or 86 => Snow,
        95 or 96 or 99 => Thunderstorm,
        _ => Unknown,
    };

    public static string Describe(int code, Lang lang)
    {
        (string es, string en) = code switch
        {
            0 => ("Despejado", "Clear sky"),
            1 => ("Mayormente despejado", "Mainly clear"),
            2 => ("Parcialmente nublado", "Partly cloudy"),
            3 => ("Nublado", "Overcast"),
            45 => ("Niebla", "Fog"),
            48 => ("Niebla con escarcha", "Rime fog"),
            51 => ("Llovizna leve", "Light drizzle"),
            53 => ("Llovizna", "Drizzle"),
            55 => ("Llovizna intensa", "Heavy drizzle"),
            56 or 57 => ("Llovizna helada", "Freezing drizzle"),
            61 => ("Lluvia leve", "Light rain"),
            63 => ("Lluvia", "Rain"),
            65 => ("Lluvia intensa", "Heavy rain"),
            66 or 67 => ("Lluvia helada", "Freezing rain"),
            71 => ("Nevada leve", "Light snow"),
            73 => ("Nevada", "Snow"),
            75 => ("Nevada intensa", "Heavy snow"),
            77 => ("Granizo fino", "Snow grains"),
            80 => ("Chubascos leves", "Light showers"),
            81 => ("Chubascos", "Showers"),
            82 => ("Chubascos fuertes", "Violent showers"),
            85 => ("Chubascos de nieve", "Snow showers"),
            86 => ("Chubascos de nieve fuertes", "Heavy snow showers"),
            95 => ("Tormenta", "Thunderstorm"),
            96 or 99 => ("Tormenta con granizo", "Thunderstorm with hail"),
            _ => ("Sin datos", "No data"),
        };
        return lang == Lang.En ? en : es;
    }
}

/// <summary>Textos y formatos del widget Clima (puros).</summary>
public static class WeatherText
{
    /// <summary>Glifo del catálogo y de la vista previa (Segoe Fluent Icons E753, Cloud).</summary>
    public const string CatalogGlyph = "";

    private static readonly CultureInfo EsCulture = CultureInfo.GetCultureInfo("es-AR"), EnCulture = CultureInfo.GetCultureInfo("en-US");

    public static CultureInfo Culture(Lang lang) => lang == Lang.En ? EnCulture : EsCulture;

    /// <summary>Temperatura entera ("23°", "-4°"); nunca "-0°".</summary>
    public static string Temp(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (rounded == 0) rounded = 0;
        return rounded.ToString("0", CultureInfo.InvariantCulture) + "°";
    }

    /// <summary>"23 °C" / "73 °F".</summary>
    public static string TempUnit(double value, WeatherUnits units) => Temp(value)[..^1] + " °" + (units == WeatherUnits.Imperial ? "F" : "C");

    public static string Wind(double value, WeatherUnits units) =>
        Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + (units == WeatherUnits.Imperial ? " mph" : " km/h");

    public static string Percent(int value, Lang lang) => value.ToString(CultureInfo.InvariantCulture) + (lang == Lang.En ? "%" : " %");

    /// <summary>Texto de la celda: la temperatura actual, o "—" sin datos.</summary>
    public static string CellText(WeatherState state) => state.Data is { } d ? Temp(d.Current.Temperature) : "—";

    /// <summary>Glifo de la celda: el del clima actual, o el neutro sin datos.</summary>
    public static string CellGlyph(WeatherState state) => state.Data is { } d ? WeatherCodes.Glyph(d.Current.Code, d.Current.IsDay) : WeatherCodes.Cloudy;

    public static string ChooseCityTip(Lang lang) => lang == Lang.En ? "Choose a city" : "Elegí una ciudad";

    public static string ErrorLabel(WeatherError error, Lang lang) => (error, lang) switch
    {
        (WeatherError.None, _) => "",
        (WeatherError.Offline, Lang.En) => "No connection",
        (WeatherError.Offline, _) => "Sin conexión",
        (_, Lang.En) => "Weather service unavailable",
        _ => "Servicio del clima no disponible",
    };

    /// <summary>"Buenos Aires · 23 °C, Parcialmente nublado · Sensación 25 °C" (+ " · Actualizado hace 2 h" si está viejo o falló).</summary>
    public static string Tooltip(string? cityName, WeatherState state, DateTimeOffset now, Lang lang)
    {
        string city = string.IsNullOrWhiteSpace(cityName) ? "" : cityName.Trim();
        if (state.Data is not { } d)
        {
            string status = state.Error == WeatherError.None ? (lang == Lang.En ? "Loading…" : "Cargando…") : ErrorLabel(state.Error, lang);
            return city.Length == 0 ? status : $"{city} · {status}";
        }
        var parts = new List<string>();
        if (city.Length > 0) parts.Add(city);
        parts.Add($"{TempUnit(d.Current.Temperature, d.Units)}, {WeatherCodes.Describe(d.Current.Code, lang)}");
        parts.Add($"{(lang == Lang.En ? "Feels like" : "Sensación")} {TempUnit(d.Current.Apparent, d.Units)}");
        if (state.Error != WeatherError.None) parts.Add(ErrorLabel(state.Error, lang));
        if (WeatherRefreshPolicy.ShowAge(state, now)) parts.Add(UpdatedAgo(d.FetchedAt, now, lang));
        return string.Join(" · ", parts);
    }

    /// <summary>"Sensación 25° · Humedad 60 % · Viento 12 km/h".</summary>
    public static string DetailLine(WeatherForecast f, Lang lang) =>
        lang == Lang.En
            ? $"Feels like {Temp(f.Current.Apparent)} · Humidity {Percent(f.Current.Humidity, lang)} · Wind {Wind(f.Current.Wind, f.Units)}"
            : $"Sensación {Temp(f.Current.Apparent)} · Humedad {Percent(f.Current.Humidity, lang)} · Viento {Wind(f.Current.Wind, f.Units)}";

    /// <summary>"Hoy", "Mañana" y el día de la semana abreviado ("Mié") para el resto.</summary>
    public static string DayLabel(DateOnly date, DateOnly today, Lang lang)
    {
        int diff = date.DayNumber - today.DayNumber;
        if (diff == 0) return lang == Lang.En ? "Today" : "Hoy";
        if (diff == 1) return lang == Lang.En ? "Tomorrow" : "Mañana";
        string name = Culture(lang).DateTimeFormat.GetAbbreviatedDayName(date.DayOfWeek).TrimEnd('.');
        return name.Length == 0 ? name : char.ToUpper(name[0], Culture(lang)) + name[1..];
    }

    /// <summary>La hora de la tira: "15" en español, "3 PM" en inglés.</summary>
    public static string HourLabel(DateTime time, Lang lang) =>
        lang == Lang.En ? time.ToString("h tt", CultureInfo.InvariantCulture) : time.ToString("HH", CultureInfo.InvariantCulture);

    /// <summary>"Ahora" / "Now": la primera hora de la tira de hoy.</summary>
    public static string NowLabel(Lang lang) => lang == Lang.En ? "Now" : "Ahora";

    /// <summary>La probabilidad de la hora (20 % o más), como la de un día; si no, vacío.</summary>
    public static string Precipitation(WeatherHour hour, Lang lang) => hour.PrecipitationProbability is >= 20 and { } p ? Percent(p, lang) : "";

    /// <summary>La probabilidad de precipitación solo si es de 20 % o más ("40 %"); si no, vacío.</summary>
    public static string Precipitation(WeatherDay day, Lang lang) => day.PrecipitationProbability is >= 20 and { } p ? Percent(p, lang) : "";

    /// <summary>"Actualizado 14:05" en la hora local.</summary>
    public static string UpdatedAt(DateTimeOffset fetchedAt, Lang lang, TimeZoneInfo? zone = null)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(fetchedAt, zone ?? TimeZoneInfo.Local);
        string time = local.ToString("t", Culture(lang));
        return (lang == Lang.En ? "Updated " : "Actualizado ") + time;
    }

    /// <summary>"Actualizado hace 2 h" / "Updated 2 h ago".</summary>
    public static string UpdatedAgo(DateTimeOffset fetchedAt, DateTimeOffset now, Lang lang)
    {
        TimeSpan age = now - fetchedAt;
        string span = age.TotalMinutes < 1 ? "" : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min" : age.TotalDays < 1 ? $"{(int)age.TotalHours} h" : $"{(int)age.TotalDays} d";
        if (span.Length == 0) return lang == Lang.En ? "Updated just now" : "Actualizado recién";
        return lang == Lang.En ? $"Updated {span} ago" : $"Actualizado hace {span}";
    }
}
