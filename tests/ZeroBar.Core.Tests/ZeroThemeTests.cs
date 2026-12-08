using System.Text;
using System.Text.Json;
using FluentAssertions;
using ZeroBar.Core.Theme;

namespace ZeroBar.Core.Tests;

public sealed class ZeroThemeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ZeroBarTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "Zero", "theme.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private void Write(string json, bool bom = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var bytes = Encoding.UTF8.GetBytes(json);
        File.WriteAllBytes(FilePath, bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
    }

    [Fact]
    public void Missing_file_gives_defaults() =>
        ZeroTheme.Load(FilePath).Should().Be(new ZeroTheme { Mode = ThemeMode.System, Accent = "System", Backdrop = Backdrop.Transparent });

    [Fact]
    public void Default_backdrop_is_transparent() => ZeroTheme.Default.Backdrop.Should().Be(Backdrop.Transparent);

    [Theory]
    [InlineData("Transparent", Backdrop.Transparent)]
    [InlineData("transparent", Backdrop.Transparent)]
    [InlineData(" Transparent ", Backdrop.Transparent)]
    [InlineData("Solid", Backdrop.Solid)]       // un theme.json existente se respeta
    [InlineData("Acrylic", Backdrop.Acrylic)]
    [InlineData("Mica", Backdrop.Mica)]
    [InlineData("Glass", Backdrop.Transparent)] // desconocido: el default nuevo
    [InlineData("", Backdrop.Transparent)]
    [InlineData("1", Backdrop.Transparent)]
    public void Backdrop_text_is_parsed_and_unknown_gives_transparent(string text, Backdrop expected)
    {
        Write($$"""{ "backdrop": "{{text}}" }""");
        ZeroTheme.Load(FilePath).Backdrop.Should().Be(expected);
    }

    [Fact]
    public void Absent_or_non_string_backdrop_gives_transparent()
    {
        Write("""{ "mode": "Dark" }""");
        ZeroTheme.Load(FilePath).Backdrop.Should().Be(Backdrop.Transparent);

        Write("""{ "backdrop": 2 }""");
        ZeroTheme.Load(FilePath).Backdrop.Should().Be(Backdrop.Transparent);
    }

    [Theory]
    [InlineData(Backdrop.Transparent, "Transparent")]
    [InlineData(Backdrop.Solid, "Solid")]
    [InlineData(Backdrop.Acrylic, "Acrylic")]
    [InlineData(Backdrop.Mica, "Mica")]
    public void Save_writes_the_backdrop_name_and_round_trips(Backdrop backdrop, string text)
    {
        new ZeroTheme { Backdrop = backdrop }.Save(FilePath);

        using (var doc = JsonDocument.Parse(File.ReadAllText(FilePath)))
            doc.RootElement.GetProperty("backdrop").GetString().Should().Be(text);
        ZeroTheme.Load(FilePath).Backdrop.Should().Be(backdrop);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("42")]
    [InlineData("")]
    public void Corrupt_file_gives_defaults_and_is_left_alone(string json)
    {
        Write(json);
        ZeroTheme.Load(FilePath).Should().Be(ZeroTheme.Default);
        File.ReadAllText(FilePath).Should().Be(json, "el archivo es compartido: no se renombra");
    }

    [Fact]
    public void Each_field_falls_back_on_its_own()
    {
        Write("""{ "version": 7, "mode": "dark", "accent": "red", "backdrop": "Glass" }""", bom: true);
        ZeroTheme.Load(FilePath).Should().Be(new ZeroTheme { Mode = ThemeMode.Dark, Accent = "System", Backdrop = Backdrop.Transparent });

        Write("""{ "accent": " #1a2b3c ", "backdrop": "Mica", "mode": 2 }""");
        ZeroTheme.Load(FilePath).Should().Be(new ZeroTheme { Mode = ThemeMode.System, Accent = "#1A2B3C", Backdrop = Backdrop.Mica });
    }

    [Fact]
    public void Save_round_trips_and_creates_the_folder()
    {
        var theme = new ZeroTheme { Mode = ThemeMode.Light, Accent = "#00ff88", Backdrop = Backdrop.Acrylic };
        theme.Save(FilePath);

        ZeroTheme.Load(FilePath).Should().Be(theme with { Accent = "#00FF88" });
        using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
        doc.RootElement.GetProperty("version").GetInt32().Should().Be(1);
        doc.RootElement.GetProperty("mode").GetString().Should().Be("Light");
        Directory.GetFiles(Path.GetDirectoryName(FilePath)!).Should().ContainSingle("no quedan temporales");
    }

    [Fact]
    public void Save_keeps_properties_written_by_the_other_app()
    {
        Write("""{ "version": 1, "mode": "Dark", "fontScale": 1.25, "extra": { "a": [1, 2] } }""");

        new ZeroTheme { Mode = ThemeMode.Light }.Save(FilePath);

        using var doc = JsonDocument.Parse(File.ReadAllText(FilePath));
        doc.RootElement.GetProperty("mode").GetString().Should().Be("Light");
        doc.RootElement.GetProperty("fontScale").GetDouble().Should().Be(1.25);
        doc.RootElement.GetProperty("extra").GetProperty("a").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public void Invalid_accent_is_saved_as_System()
    {
        new ZeroTheme { Accent = "blue" }.Save(FilePath);
        ZeroTheme.Load(FilePath).Accent.Should().Be("System");
    }
}
