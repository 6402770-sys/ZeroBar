using FluentAssertions;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class WeatherParsingTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static readonly WeatherLocation Ba = new("Buenos Aires", -34.6131, -58.3772, "America/Argentina/Buenos_Aires");
    private static readonly DateTimeOffset Fetched = new(2026, 12, 7, 16, 45, 0, TimeSpan.Zero);

    private static WeatherForecast Parse(string file, WeatherUnits units)
    {
        WeatherApi.TryParseForecast(Fixture(file), Ba, units, Fetched, out WeatherForecast? f).Should().BeTrue();
        return f!;
    }

    [Fact]
    public void Real_metric_forecast_is_parsed()
    {
        WeatherForecast f = Parse("open-meteo-forecast-metric.json", WeatherUnits.Metric);
        f.Today.Should().Be(new DateOnly(2026, 12, 7));
        f.Current.Should().Be(new WeatherCurrent(31.9, 33.4, 27, 0, 10.8, true));
        f.Days.Should().HaveCount(7);
        f.Days[0].Should().Be(new WeatherDay(new DateOnly(2026, 12, 7), 51, 32.0, 21.3, 71));
        f.Days[6].Date.Should().Be(new DateOnly(2026, 12, 13));
        f.Days.Select(d => d.Code).Should().Equal(51, 3, 81, 3, 51, 51, 51);
        f.Days.Select(d => d.PrecipitationProbability).Should().Equal(71, 20, 88, 47, 19, 20, 45);
        f.FetchedAt.Should().Be(Fetched);
        f.Units.Should().Be(WeatherUnits.Metric);
    }

    [Fact]
    public void Real_imperial_forecast_is_parsed_with_its_own_values()
    {
        WeatherForecast f = Parse("open-meteo-forecast-imperial.json", WeatherUnits.Imperial);
        f.Current.Temperature.Should().Be(89.4);
        f.Current.Wind.Should().Be(6.7);
        WeatherText.TempUnit(f.Current.Temperature, f.Units).Should().Be("89 °F");
        WeatherText.Wind(f.Current.Wind, f.Units).Should().Be("7 mph");
    }

    [Fact]
    public void Real_forecasts_carry_hourly_data_and_the_utc_offset()
    {
        foreach ((string file, WeatherUnits units, double noon) in new[] { ("open-meteo-forecast-metric.json", WeatherUnits.Metric, 30.3), ("open-meteo-forecast-imperial.json", WeatherUnits.Imperial, 86.5) })
        {
            WeatherForecast f = Parse(file, units);
            f.UtcOffset.Should().Be(TimeSpan.FromHours(-3));
            f.Hours.Should().HaveCount(168);
            f.Hours[0].Time.Should().Be(new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Unspecified));
            f.Hours[12].Should().Be(new WeatherHour(new DateTime(2026, 12, 7, 12, 0, 0), noon, 0, 0, true));
            f.Hours[20].IsDay.Should().BeFalse();
            f.Hours[^1].Time.Should().Be(new DateTime(2026, 12, 13, 23, 0, 0));
        }
    }

    [Fact]
    public void Missing_or_invalid_hourly_still_parses_with_no_hours()
    {
        string raw = Fixture("open-meteo-forecast-metric.json");
        using var doc = System.Text.Json.JsonDocument.Parse(raw);
        string withoutHourly = "{" + string.Join(",", doc.RootElement.EnumerateObject().Where(p => p.Name is not ("hourly" or "hourly_units" or "utc_offset_seconds")).Select(p => $"\"{p.Name}\":{p.Value.GetRawText()}")) + "}";
        WeatherApi.TryParseForecast(withoutHourly, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? old).Should().BeTrue();
        old!.Hours.Should().BeEmpty();
        old.UtcOffset.Should().Be(TimeSpan.Zero);
        old.Days.Should().HaveCount(7);

        // Una caché vieja (sin hourly) se sigue leyendo.
        using var ms = new MemoryStream();
        WeatherCache.Write(ms, Ba, WeatherUnits.Metric, Fetched, withoutHourly);
        WeatherCache.Read(ms.ToArray(), Ba, WeatherUnits.Metric)!.Hours.Should().BeEmpty();

        foreach (string hourly in new[] { "\"hourly\":5", "\"hourly\":{\"time\":\"x\"}", "\"hourly\":[]" })
        {
            string json = withoutHourly[..^1] + "," + hourly + "}";
            WeatherApi.TryParseForecast(json, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? f).Should().BeTrue(hourly);
            f!.Hours.Should().BeEmpty();
        }
    }

    [Fact]
    public void Hours_without_time_or_temperature_are_skipped_and_missing_extras_get_defaults()
    {
        string raw = Fixture("open-meteo-forecast-metric.json");
        string json = raw[..raw.IndexOf(",\"hourly_units\"", StringComparison.Ordinal)]
            + ",\"hourly\":{\"time\":[\"2026-12-07T00:00\",\"bad\",\"2026-12-07T02:00\",\"2026-12-07T03:00\"],\"temperature_2m\":[20.5,21,null,22],\"weather_code\":[3,3,3],\"precipitation_probability\":[null,0,0,55.4]}}";
        WeatherApi.TryParseForecast(json, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? f).Should().BeTrue();
        f!.Hours.Should().Equal(
            new WeatherHour(new DateTime(2026, 12, 7, 0, 0, 0), 20.5, 3, null, true),
            new WeatherHour(new DateTime(2026, 12, 7, 3, 0, 0), 22, 0, 55, true));
    }

    [Fact]
    public void Hours_are_capped_at_sixteen_days()
    {
        var times = Enumerable.Range(0, 20 * 24).Select(i => $"\"{new DateTime(2026, 12, 7).AddHours(i):yyyy-MM-dd'T'HH:mm}\"");
        var temps = Enumerable.Range(0, 20 * 24).Select(_ => "10");
        string raw = Fixture("open-meteo-forecast-metric.json");
        string json = raw[..raw.IndexOf(",\"hourly_units\"", StringComparison.Ordinal)] + $",\"hourly\":{{\"time\":[{string.Join(",", times)}],\"temperature_2m\":[{string.Join(",", temps)}]}}}}";
        WeatherApi.TryParseForecast(json, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? f).Should().BeTrue();
        f!.Hours.Should().HaveCount(16 * 24);
    }

    [Fact]
    public void Garbage_or_incomplete_responses_do_not_parse()
    {
        foreach (string json in new[] { "", "not json", "[]", "{}", """{"current":{},"daily":{}}""",
            """{"current":{"time":"2026-12-07T13:45","temperature_2m":20,"weather_code":0},"daily":{"time":[]}}""" })
            WeatherApi.TryParseForecast(json, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? f).Should().BeFalse(json);
    }

    [Fact]
    public void Days_with_null_temperatures_are_skipped_and_null_precipitation_is_kept_as_null()
    {
        const string json = """
            {"current":{"time":"2026-12-07T23:30","temperature_2m":-0.3,"apparent_temperature":null,"relative_humidity_2m":80,"weather_code":71,"wind_speed_10m":3,"is_day":0},
             "daily":{"time":["2026-12-07","2026-12-08","2026-12-09"],"weather_code":[71,3,null],"temperature_2m_max":[1.0,null,4.5],"temperature_2m_min":[-2.0,-1,0.2],"precipitation_probability_max":[null,10,30]}}
            """;
        WeatherApi.TryParseForecast(json, Ba, WeatherUnits.Metric, Fetched, out WeatherForecast? f).Should().BeTrue();
        f!.Current.Apparent.Should().Be(-0.3); // sin sensación térmica: se usa la temperatura
        f.Current.IsDay.Should().BeFalse();
        f.Days.Should().HaveCount(2);
        f.Days[0].PrecipitationProbability.Should().BeNull();
        f.Days[1].Date.Should().Be(new DateOnly(2026, 12, 9));
        f.Days[1].Code.Should().Be(0);
        f.Days[1].PrecipitationProbability.Should().Be(30);
    }

    [Fact]
    public void Geocoding_results_are_parsed_with_labels()
    {
        IReadOnlyList<GeocodingResult> results = WeatherApi.ParseGeocoding(Fixture("open-meteo-geocoding-cordoba.json"));
        results.Should().NotBeEmpty().And.HaveCountLessOrEqualTo(5);
        results[0].Label.Should().Be("Córdoba, Provincia de Córdoba, Argentina");
        results[0].Location.Should().Be(new WeatherLocation("Córdoba", -31.40648, -64.18853, "America/Argentina/Cordoba"));
        results[0].Detail.Should().Be("Provincia de Córdoba, Argentina");
        results[1].Label.Should().Be("Córdoba, Andalucía, España");
        results[1].Detail.Should().Be("Andalucía, España");
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("ab", false)]
    [InlineData("  ab ", false)]
    [InlineData("abc", true)]
    [InlineData(" abc ", true)]
    [InlineData("Río", true)]
    public void Search_starts_from_three_trimmed_chars(string text, bool expected)
    {
        WeatherSearch.ShouldSearch(text).Should().Be(expected);
        WeatherSearch.MinChars.Should().Be(3);
        WeatherSearch.Debounce.Should().Be(TimeSpan.FromMilliseconds(400));
    }

    [Fact]
    public void Search_with_null_text_does_not_search() => WeatherSearch.ShouldSearch(null).Should().BeFalse();

    [Fact]
    public void Geocoding_without_results_or_with_bad_entries_is_safe()
    {
        WeatherApi.ParseGeocoding("""{"generationtime_ms":0.5}""").Should().BeEmpty();
        WeatherApi.ParseGeocoding("nope").Should().BeEmpty();
        WeatherApi.ParseGeocoding("""{"results":[{"name":"X"},{"latitude":1,"longitude":2},{"name":"Lima","latitude":-12.04,"longitude":-77.03},{"name":"Bad","latitude":95,"longitude":0}]}""")
            .Select(r => r.Label).Should().Equal("Lima");
        // admin1 igual al nombre no se repite.
        WeatherApi.ParseGeocoding("""{"results":[{"name":"Madrid","latitude":40.4,"longitude":-3.7,"admin1":"Madrid","country":"España"}]}""")[0].Label.Should().Be("Madrid, España");
        WeatherApi.ParseGeocoding("""{"results":[{"name":"Madrid","latitude":40.4,"longitude":-3.7,"admin1":"Madrid","country":"España"}]}""")[0].Detail.Should().Be("España");
        WeatherApi.ParseGeocoding("""{"results":[{"name":"Atlantis","latitude":0.5,"longitude":0.5}]}""")[0].Detail.Should().BeEmpty();
    }

    [Fact]
    public void Urls_follow_the_api_contract()
    {
        WeatherApi.ForecastUrl(Ba, WeatherUnits.Metric).Should().Be(
            "https://api.open-meteo.com/v1/forecast?latitude=-34.6131&longitude=-58.3772&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&hourly=temperature_2m,weather_code,precipitation_probability,is_day&timezone=auto&forecast_days=7");
        WeatherApi.ForecastUrl(Ba, WeatherUnits.Imperial).Should().EndWith("&temperature_unit=fahrenheit&wind_speed_unit=mph");
        WeatherApi.GeocodingUrl(" Córdoba ", Lang.Es).Should().Be("https://geocoding-api.open-meteo.com/v1/search?name=C%C3%B3rdoba&count=5&language=es&format=json");
        WeatherApi.GeocodingUrl("Buenos Aires", Lang.En).Should().Be("https://geocoding-api.open-meteo.com/v1/search?name=Buenos%20Aires&count=5&language=en&format=json");
    }

    [Fact]
    public void Cache_round_trips_and_rejects_another_city_or_units()
    {
        string raw = Fixture("open-meteo-forecast-metric.json");
        using var ms = new MemoryStream();
        WeatherCache.Write(ms, Ba, WeatherUnits.Metric, Fetched, raw);
        byte[] bytes = ms.ToArray();

        WeatherForecast? back = WeatherCache.Read(bytes, Ba, WeatherUnits.Metric);
        back.Should().NotBeNull();
        back!.FetchedAt.Should().Be(Fetched);
        back.Current.Temperature.Should().Be(31.9);
        back.Days.Should().HaveCount(7);

        WeatherCache.Read(bytes, Ba, WeatherUnits.Imperial).Should().BeNull();
        WeatherCache.Read(bytes, new WeatherLocation("Córdoba", -31.40648, -64.18853, "x"), WeatherUnits.Metric).Should().BeNull();
        WeatherCache.Read("garbage"u8.ToArray(), Ba, WeatherUnits.Metric).Should().BeNull();
        WeatherCache.Read([], Ba, WeatherUnits.Metric).Should().BeNull();
    }
}

public class WeatherTextTests
{
    private static WeatherForecast Forecast(double temp = 22.6, double apparent = 25.2, int code = 2, bool isDay = true, WeatherUnits units = WeatherUnits.Metric, DateTimeOffset? fetched = null) =>
        new(new WeatherLocation("Buenos Aires", -34.6, -58.4, "tz"), units, fetched ?? new DateTimeOffset(2026, 12, 7, 17, 5, 0, TimeSpan.Zero), new DateOnly(2026, 12, 7),
            new WeatherCurrent(temp, apparent, 60, code, 12.4, isDay),
            [new WeatherDay(new DateOnly(2026, 12, 7), 2, 27.5, 18.4, 40)], [], TimeSpan.Zero);

    [Fact]
    public void Codes_map_to_descriptions_in_both_languages()
    {
        WeatherCodes.Describe(0, Lang.Es).Should().Be("Despejado");
        WeatherCodes.Describe(0, Lang.En).Should().Be("Clear sky");
        WeatherCodes.Describe(2, Lang.Es).Should().Be("Parcialmente nublado");
        WeatherCodes.Describe(95, Lang.En).Should().Be("Thunderstorm");
        WeatherCodes.Describe(999, Lang.Es).Should().Be("Sin datos");
        foreach (int code in new[] { 0, 1, 2, 3, 45, 48, 51, 53, 55, 56, 57, 61, 63, 65, 66, 67, 71, 73, 75, 77, 80, 81, 82, 85, 86, 95, 96, 99 })
        {
            WeatherCodes.Describe(code, Lang.Es).Should().NotBeNullOrWhiteSpace().And.NotBe("Sin datos");
            WeatherCodes.Describe(code, Lang.En).Should().NotBeNullOrWhiteSpace().And.NotBe("No data");
            WeatherCodes.Glyph(code, true).Should().NotBeNullOrEmpty();
            WeatherCodes.Glyph(code, false).Should().NotBeNullOrEmpty();
        }
    }

    [Fact]
    public void Glyphs_follow_the_code_and_day_or_night()
    {
        WeatherCodes.Glyph(0, true).Should().Be(WeatherCodes.Sunny);
        WeatherCodes.Glyph(0, false).Should().Be(WeatherCodes.ClearNight);
        WeatherCodes.Glyph(1, false).Should().Be(WeatherCodes.ClearNight);
        WeatherCodes.Glyph(2, true).Should().Be(WeatherCodes.PartlyCloudyDay);
        WeatherCodes.Glyph(2, false).Should().Be(WeatherCodes.Cloudy);
        WeatherCodes.Glyph(3, true).Should().Be(WeatherCodes.Cloudy);
        WeatherCodes.Glyph(45, true).Should().Be(WeatherCodes.Fog);
        WeatherCodes.Glyph(63, false).Should().Be(WeatherCodes.Rain);
        WeatherCodes.Glyph(81, true).Should().Be(WeatherCodes.RainShowersDay);
        WeatherCodes.Glyph(81, false).Should().Be(WeatherCodes.Rain);
        WeatherCodes.Glyph(73, true).Should().Be(WeatherCodes.Snow);
        WeatherCodes.Glyph(96, true).Should().Be(WeatherCodes.Thunderstorm);
        WeatherCodes.Glyph(1234, true).Should().Be(WeatherCodes.Unknown);
    }

    [Fact]
    public void Temperatures_round_away_from_zero_and_never_show_negative_zero()
    {
        WeatherText.Temp(22.6).Should().Be("23°");
        WeatherText.Temp(22.5).Should().Be("23°");
        WeatherText.Temp(-4.5).Should().Be("-5°");
        WeatherText.Temp(-0.3).Should().Be("0°");
        WeatherText.Temp(0).Should().Be("0°");
        WeatherText.TempUnit(22.6, WeatherUnits.Metric).Should().Be("23 °C");
        WeatherText.TempUnit(-0.2, WeatherUnits.Imperial).Should().Be("0 °F");
        WeatherText.Wind(12.4, WeatherUnits.Metric).Should().Be("12 km/h");
        WeatherText.Wind(12.5, WeatherUnits.Imperial).Should().Be("13 mph");
        WeatherText.Percent(60, Lang.Es).Should().Be("60 %");
        WeatherText.Percent(60, Lang.En).Should().Be("60%");
    }

    [Fact]
    public void Cell_text_and_glyph_reflect_the_state()
    {
        WeatherText.CellText(WeatherState.Empty).Should().Be("—");
        WeatherText.CellGlyph(WeatherState.Empty).Should().Be(WeatherCodes.Cloudy);
        var state = new WeatherState(Forecast(), WeatherError.None);
        WeatherText.CellText(state).Should().Be("23°");
        WeatherText.CellGlyph(state).Should().Be(WeatherCodes.PartlyCloudyDay);
        WeatherText.CellGlyph(new WeatherState(Forecast(isDay: false, code: 0), WeatherError.None)).Should().Be(WeatherCodes.ClearNight);
        WeatherText.CellText(state with { Error = WeatherError.Offline }).Should().Be("23°"); // el último dato bueno se sigue mostrando
    }

    [Fact]
    public void Tooltip_has_city_temperature_description_and_feels_like()
    {
        WeatherForecast f = Forecast();
        DateTimeOffset now = f.FetchedAt.AddMinutes(5);
        WeatherText.Tooltip("Buenos Aires", new WeatherState(f, WeatherError.None), now, Lang.Es).Should().Be("Buenos Aires · 23 °C, Parcialmente nublado · Sensación 25 °C");
        WeatherText.Tooltip("Buenos Aires", new WeatherState(f, WeatherError.None), now, Lang.En).Should().Be("Buenos Aires · 23 °C, Partly cloudy · Feels like 25 °C");
        WeatherText.Tooltip(null, new WeatherState(f, WeatherError.None), now, Lang.Es).Should().Be("23 °C, Parcialmente nublado · Sensación 25 °C");
    }

    [Fact]
    public void Tooltip_adds_age_and_error_when_stale_or_failed_and_handles_no_data()
    {
        WeatherForecast f = Forecast();
        WeatherText.Tooltip("BA", new WeatherState(f, WeatherError.Offline), f.FetchedAt.AddHours(2), Lang.Es)
            .Should().Be("BA · 23 °C, Parcialmente nublado · Sensación 25 °C · Sin conexión · Actualizado hace 2 h");
        WeatherText.Tooltip("BA", new WeatherState(f, WeatherError.None), f.FetchedAt.AddHours(3), Lang.En)
            .Should().EndWith(" · Updated 3 h ago");
        WeatherText.Tooltip("BA", WeatherState.Empty, DateTimeOffset.UtcNow, Lang.Es).Should().Be("BA · Cargando…");
        WeatherText.Tooltip("BA", new WeatherState(null, WeatherError.Offline), DateTimeOffset.UtcNow, Lang.Es).Should().Be("BA · Sin conexión");
        WeatherText.Tooltip("BA", new WeatherState(null, WeatherError.Service), DateTimeOffset.UtcNow, Lang.En).Should().Be("BA · Weather service unavailable");
        WeatherText.ChooseCityTip(Lang.Es).Should().Be("Elegí una ciudad");
    }

    [Fact]
    public void Detail_line_and_updated_label_are_localized()
    {
        WeatherForecast f = Forecast();
        WeatherText.DetailLine(f, Lang.Es).Should().Be("Sensación 25° · Humedad 60 % · Viento 12 km/h");
        WeatherText.DetailLine(Forecast(units: WeatherUnits.Imperial), Lang.En).Should().Be("Feels like 25° · Humidity 60% · Wind 12 mph");
        WeatherText.UpdatedAt(f.FetchedAt, Lang.Es, TimeZoneInfo.Utc).Should().Be("Actualizado 17:05");
        WeatherText.UpdatedAt(f.FetchedAt, Lang.En, TimeZoneInfo.Utc).Should().StartWith("Updated 5:05");
        WeatherText.UpdatedAgo(f.FetchedAt, f.FetchedAt.AddSeconds(20), Lang.Es).Should().Be("Actualizado recién");
        WeatherText.UpdatedAgo(f.FetchedAt, f.FetchedAt.AddMinutes(42), Lang.Es).Should().Be("Actualizado hace 42 min");
        WeatherText.UpdatedAgo(f.FetchedAt, f.FetchedAt.AddDays(2), Lang.En).Should().Be("Updated 2 d ago");
    }

    [Fact]
    public void Day_labels_are_today_tomorrow_then_short_weekday()
    {
        var today = new DateOnly(2026, 12, 7); // lunes
        WeatherText.DayLabel(today, today, Lang.Es).Should().Be("Hoy");
        WeatherText.DayLabel(today.AddDays(1), today, Lang.Es).Should().Be("Mañana");
        WeatherText.DayLabel(today, today, Lang.En).Should().Be("Today");
        WeatherText.DayLabel(today.AddDays(1), today, Lang.En).Should().Be("Tomorrow");
        WeatherText.DayLabel(today.AddDays(2), today, Lang.En).Should().Be("Wed");
        WeatherText.DayLabel(today.AddDays(2), today, Lang.Es).Should().StartWith("Mi").And.NotEndWith(".");
        WeatherText.DayLabel(today.AddDays(6), today, Lang.En).Should().Be("Sun");
    }

    [Fact]
    public void Precipitation_shows_only_from_twenty_percent()
    {
        WeatherDay Day(int? p) => new(new DateOnly(2026, 12, 8), 3, 20, 10, p);
        WeatherText.Precipitation(Day(null), Lang.Es).Should().BeEmpty();
        WeatherText.Precipitation(Day(19), Lang.Es).Should().BeEmpty();
        WeatherText.Precipitation(Day(20), Lang.Es).Should().Be("20 %");
        WeatherText.Precipitation(Day(40), Lang.En).Should().Be("40%");
    }
}

public class WeatherHourlyTests
{
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static WeatherForecast Forecast(IEnumerable<DateTime> times, TimeSpan? offset = null) =>
        new(new WeatherLocation("x", 0, 0, ""), WeatherUnits.Metric, DateTimeOffset.UtcNow, Today, new WeatherCurrent(1, 1, 1, 0, 1, true), [],
            times.Select(t => new WeatherHour(t, t.Hour, 0, null, true)).ToList(), offset ?? TimeSpan.Zero);

    private static IEnumerable<DateTime> Range(DateTime from, int hours) => Enumerable.Range(0, hours).Select(i => from.AddHours(i));

    private static string[] Times(IReadOnlyList<WeatherHour> hours) => hours.Select(h => h.Time.ToString("dd HH")).ToArray();

    [Fact]
    public void Today_starts_at_the_current_hour_and_steps_three_hours()
    {
        WeatherForecast f = Forecast(Range(new DateTime(2026, 12, 7), 24 * 3));
        WeatherHourly.Pick(f, Today, new DateTime(2026, 12, 7, 13, 45, 0)).Select(h => h.Time.Hour).Should().Equal(13, 16, 19, 22, 1, 4, 7, 10);
        Times(WeatherHourly.Pick(f, Today, new DateTime(2026, 12, 7, 13, 45, 0))).Should().Equal("07 13", "07 16", "07 19", "07 22", "08 01", "08 04", "08 07", "08 10");
        WeatherHourly.Pick(f, Today, new DateTime(2026, 12, 7, 0, 5, 0)).First().Time.Hour.Should().Be(0);
    }

    [Fact]
    public void Other_days_show_midnight_to_nine_pm()
    {
        WeatherForecast f = Forecast(Range(new DateTime(2026, 12, 7), 24 * 3));
        WeatherHourly.Pick(f, Today.AddDays(1), new DateTime(2026, 12, 7, 13, 0, 0)).Select(h => h.Time).Should().Equal(
            Enumerable.Range(0, 8).Select(i => new DateTime(2026, 12, 8, i * 3, 0, 0)));
    }

    [Fact]
    public void Only_hours_that_exist_are_returned()
    {
        // Hoy a las 22 solo queda lo que haya en los datos (sin día siguiente): 22.
        WeatherForecast f = Forecast(Range(new DateTime(2026, 12, 7), 24));
        Times(WeatherHourly.Pick(f, Today, new DateTime(2026, 12, 7, 22, 30, 0))).Should().Equal("07 22");
        // Con huecos en el medio se saltean.
        WeatherForecast gaps = Forecast(Range(new DateTime(2026, 12, 8), 24).Where(t => t.Hour is not (6 or 12)));
        WeatherHourly.Pick(gaps, Today.AddDays(1), new DateTime(2026, 12, 7, 9, 0, 0)).Select(h => h.Time.Hour).Should().Equal(0, 3, 9, 15, 18, 21);
        // Día sin datos y pronóstico sin horas.
        WeatherHourly.Pick(f, Today.AddDays(3), new DateTime(2026, 12, 7, 9, 0, 0)).Should().BeEmpty();
        WeatherHourly.Pick(Forecast([]), Today, new DateTime(2026, 12, 7, 9, 0, 0)).Should().BeEmpty();
        // Ahora pasó el último dato: nada.
        WeatherHourly.Pick(f, Today, new DateTime(2026, 12, 8, 1, 0, 0)).Should().BeEmpty();
    }

    [Fact]
    public void An_earlier_day_than_today_behaves_like_today()
    {
        WeatherForecast f = Forecast(Range(new DateTime(2026, 12, 7), 48));
        WeatherHourly.Pick(f, Today.AddDays(-1), new DateTime(2026, 12, 7, 5, 0, 0)).First().Time.Hour.Should().Be(5);
    }

    [Fact]
    public void City_now_applies_the_utc_offset()
    {
        WeatherForecast f = Forecast([], TimeSpan.FromHours(-3));
        DateTime now = WeatherHourly.CityNow(f, new DateTimeOffset(2026, 12, 7, 2, 30, 0, TimeSpan.Zero));
        now.Should().Be(new DateTime(2026, 12, 6, 23, 30, 0));
        now.Kind.Should().Be(DateTimeKind.Unspecified);
        WeatherHourly.CityNow(f, new DateTimeOffset(2026, 12, 7, 5, 0, 0, TimeSpan.FromHours(2))).Should().Be(new DateTime(2026, 12, 7, 0, 0, 0));
    }

    [Fact]
    public void Hour_labels_are_24h_in_spanish_and_am_pm_in_english()
    {
        WeatherText.HourLabel(new DateTime(2026, 12, 7, 15, 0, 0), Lang.Es).Should().Be("15");
        WeatherText.HourLabel(new DateTime(2026, 12, 7, 3, 0, 0), Lang.Es).Should().Be("03");
        WeatherText.HourLabel(new DateTime(2026, 12, 7, 15, 0, 0), Lang.En).Should().Be("3 PM");
        WeatherText.HourLabel(new DateTime(2026, 12, 7, 0, 0, 0), Lang.En).Should().Be("12 AM");
        WeatherText.HourLabel(new DateTime(2026, 12, 7, 12, 0, 0), Lang.En).Should().Be("12 PM");
        WeatherText.NowLabel(Lang.Es).Should().Be("Ahora");
        WeatherText.NowLabel(Lang.En).Should().Be("Now");
        WeatherText.Precipitation(new WeatherHour(new DateTime(2026, 12, 7, 3, 0, 0), 1, 1, 19, true), Lang.Es).Should().BeEmpty();
        WeatherText.Precipitation(new WeatherHour(new DateTime(2026, 12, 7, 3, 0, 0), 1, 1, 30, true), Lang.En).Should().Be("30%");
    }
}

public class WeatherRefreshPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Backoff_doubles_from_one_minute_up_to_thirty()
    {
        WeatherRefreshPolicy.Backoff(0).Should().Be(TimeSpan.Zero);
        new[] { 1, 2, 3, 4, 5, 6, 7, 20 }.Select(n => WeatherRefreshPolicy.Backoff(n).TotalMinutes).Should().Equal(1, 2, 4, 8, 16, 30, 30, 30);
    }

    [Fact]
    public void Next_delay_is_zero_without_data_and_thirty_minutes_after_a_success()
    {
        WeatherRefreshPolicy.NextDelay(Now, null, null, 0).Should().Be(TimeSpan.Zero);
        WeatherRefreshPolicy.NextDelay(Now, Now, Now, 0).Should().Be(TimeSpan.FromMinutes(30));
        WeatherRefreshPolicy.NextDelay(Now, Now.AddMinutes(-10), Now.AddMinutes(-10), 0).Should().Be(TimeSpan.FromMinutes(20));
        WeatherRefreshPolicy.NextDelay(Now, Now.AddMinutes(-31), Now.AddMinutes(-31), 0).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Next_delay_after_failures_follows_the_backoff_from_the_last_attempt()
    {
        WeatherRefreshPolicy.NextDelay(Now, Now.AddHours(-2), Now, 1).Should().Be(TimeSpan.FromMinutes(1));
        WeatherRefreshPolicy.NextDelay(Now, Now.AddHours(-2), Now.AddMinutes(-1), 3).Should().Be(TimeSpan.FromMinutes(3));
        WeatherRefreshPolicy.NextDelay(Now, null, Now.AddMinutes(-5), 1).Should().Be(TimeSpan.Zero);
        WeatherRefreshPolicy.NextDelay(Now, null, Now, 2).Should().Be(TimeSpan.FromMinutes(2)); // sin ningún dato también retrocede
    }

    [Fact]
    public void Staleness_is_decided_by_age()
    {
        WeatherRefreshPolicy.IsStale(null, Now, WeatherRefreshPolicy.PanelMaxAge).Should().BeTrue();
        WeatherRefreshPolicy.IsStale(Now.AddMinutes(-9), Now, WeatherRefreshPolicy.PanelMaxAge).Should().BeFalse();
        WeatherRefreshPolicy.IsStale(Now.AddMinutes(-11), Now, WeatherRefreshPolicy.PanelMaxAge).Should().BeTrue();
    }

    [Fact]
    public void Age_is_shown_after_a_failure_or_when_clearly_old()
    {
        var f = new WeatherForecast(new WeatherLocation("x", 0, 0, ""), WeatherUnits.Metric, Now.AddMinutes(-5), new DateOnly(2026, 12, 7),
            new WeatherCurrent(1, 1, 1, 0, 1, true), [], [], TimeSpan.Zero);
        WeatherRefreshPolicy.ShowAge(new WeatherState(f, WeatherError.None), Now).Should().BeFalse();
        WeatherRefreshPolicy.ShowAge(new WeatherState(f, WeatherError.Offline), Now).Should().BeTrue();
        WeatherRefreshPolicy.ShowAge(new WeatherState(f with { FetchedAt = Now.AddMinutes(-44) }, WeatherError.None), Now).Should().BeFalse();
        WeatherRefreshPolicy.ShowAge(new WeatherState(f with { FetchedAt = Now.AddMinutes(-46) }, WeatherError.None), Now).Should().BeTrue();
        WeatherRefreshPolicy.ShowAge(WeatherState.Empty, Now).Should().BeFalse();
    }
}

public class WeatherOptionsTests
{
    private static WidgetInstance With(params (string, string)[] values) =>
        new() { Id = "w", Type = WidgetTypes.Weather, Settings = values.ToDictionary(v => v.Item1, v => v.Item2) };

    [Fact]
    public void City_is_read_with_case_and_invariant_coordinates()
    {
        WeatherLocation? city = WidgetOptions.WeatherCity(With(("city", " Córdoba "), ("lat", "-31.4065"), ("lon", "-64.1885"), ("tz", "America/Argentina/Cordoba")));
        city.Should().Be(new WeatherLocation("Córdoba", -31.4065, -64.1885, "America/Argentina/Cordoba"));
    }

    [Fact]
    public void Missing_or_invalid_city_gives_null()
    {
        WidgetOptions.WeatherCity(new WidgetInstance { Id = "w", Type = "weather" }).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"), ("lat", "abc"), ("lon", "1"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"), ("lat", "91"), ("lon", "1"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"), ("lat", "1"), ("lon", "181"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "  "), ("lat", "1"), ("lon", "1"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"), ("lat", "NaN"), ("lon", "1"))).Should().BeNull();
        WidgetOptions.WeatherCity(With(("city", "X"), ("lat", "1"), ("lon", "1"))).Should().Be(new WeatherLocation("X", 1, 1, ""));
    }

    [Fact]
    public void City_values_round_trip_through_the_zone_layout()
    {
        var city = new WeatherLocation("São Paulo", -23.5475, -46.6361, "America/Sao_Paulo");
        ZoneSettings zones = ZoneLayout.Add(new ZoneSettings(), BarZone.Right, WidgetTypes.Weather);
        string id = zones[BarZone.Right].Single(w => w.Type == WidgetTypes.Weather).Id;
        ZoneSettings set = WidgetOptions.WeatherCityValues(city).Aggregate(zones, (z, kv) => ZoneLayout.SetWidgetSetting(z, id, kv.Key, kv.Value));
        WidgetOptions.WeatherCity(set[BarZone.Right].Single(w => w.Id == id)).Should().Be(city);

        ZoneSettings cleared = WidgetOptions.WeatherCityValues(null).Aggregate(set, (z, kv) => ZoneLayout.SetWidgetSetting(z, id, kv.Key, kv.Value));
        WidgetOptions.WeatherCity(cleared[BarZone.Right].Single(w => w.Id == id)).Should().BeNull();
        cleared[BarZone.Right].Single(w => w.Id == id).Settings.Should().BeEmpty();
    }

    [Fact]
    public void Units_default_to_metric()
    {
        WidgetOptions.WeatherUnitsOf(With()).Should().Be(WeatherUnits.Metric);
        WidgetOptions.WeatherUnitsOf(With(("units", "banana"))).Should().Be(WeatherUnits.Metric);
        WidgetOptions.WeatherUnitsOf(With(("units", " Imperial "))).Should().Be(WeatherUnits.Imperial);
        WidgetOptions.WeatherUnitsValue(WeatherUnits.Imperial).Should().Be("imperial");
        WidgetOptions.WeatherUnitsValue(WeatherUnits.Metric).Should().Be("metric");
    }

    [Fact]
    public void Weather_is_registered_end_to_end()
    {
        WidgetTypes.IsKnown("weather").Should().BeTrue();
        WidgetCatalog.Name(WidgetTypes.Weather).Should().NotBe("weather");
        WidgetCatalog.Glyph(WidgetTypes.Weather).Should().Be("");
        Geometry.BarPreviewLayout.ApproxWidth(WidgetTypes.Weather, 48).Should().BeGreaterThan(0);
        new WeatherLocation("a", 1.00001, 2, "").Key.Should().Be(new WeatherLocation("b", 1.00002, 2, "").Key);
    }
}
