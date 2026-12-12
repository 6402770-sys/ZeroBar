using FluentAssertions;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

/// <summary>La celda del Idioma como el indicador de Windows (código y etiqueta de Windows) y el reconocimiento del indicador nativo por UI Automation.</summary>
public class LanguageIndicatorTests
{
    // Las tres distribuciones del equipo donde se verificó (26300): lo que da KeyboardLayouts.Describe y lo que muestra Windows.
    private static readonly InputLayout SpanishMexico = new(0x080A080A, "español (México)", "Latinoamericano", "ESP", 0x0000080A);
    private static readonly InputLayout SpanishArgentina = new(0x080A2C0A, "español (Argentina)", "Latinoamericano", "ESP", 0x0000080A);
    private static readonly InputLayout EnglishUs = new(0x04090409, "English (United States)", "Estados Unidos", "ENG", 0x00000409);

    [Fact]
    public void Cell_matches_the_windows_indicator_for_the_verified_layouts()
    {
        LanguageText.Code(SpanishMexico).Should().Be("ESP");
        LanguageText.LayoutTag(SpanishMexico).Should().Be("LAA");
        LanguageText.Code(SpanishArgentina).Should().Be("ESP");
        LanguageText.LayoutTag(SpanishArgentina).Should().Be("LAA");
        LanguageText.Code(EnglishUs).Should().Be("ENG");
        LanguageText.LayoutTag(EnglishUs).Should().Be("US");
    }

    [Theory]
    [InlineData(0x0000080Au, "LAA")]
    [InlineData(0x00000409u, "US")]
    [InlineData(0x00010409u, "DV")]
    [InlineData(0x00020409u, "INTL")]
    [InlineData(0x0000040Au, "ES")]
    [InlineData(0x00000809u, "UK")]
    [InlineData(0x00000416u, "PTB")]
    [InlineData(0x00004009u, "IN")]
    public void Windows_layout_abbreviations_by_klid(uint klid, string expected) =>
        KeyboardLayoutAbbreviations.For(klid).Should().Be(expected);

    [Theory]
    [InlineData(0u)]
    [InlineData(0xA0000409u)] // distribución propia (MSKLC)
    [InlineData(0xE0010411u)] // IME
    public void Unknown_layouts_have_no_windows_abbreviation(uint klid) => KeyboardLayoutAbbreviations.For(klid).Should().BeNull();

    [Fact]
    public void Without_windows_data_falls_back_to_the_heuristics()
    {
        var unknown = new InputLayout(0xF0C00409, "English (United States)", "Mi teclado");
        LanguageText.Code(unknown).Should().Be("ENG");
        LanguageText.LayoutTag(unknown).Should().Be("MT");
    }

    private static LanguageSnapshot Snapshot(bool multiple, string tag = "LAA") => new(0x080A080A, "ESP", "español (México)", "Latinoamericano", tag, multiple);

    [Fact]
    public void Native_twin_always_shows_the_second_line_when_it_fits()
    {
        LanguageText.ShowsTag(Snapshot(false), 44, nativeTwin: true).Should().BeTrue();
        LanguageText.ShowsTag(Snapshot(true), 48, nativeTwin: true).Should().BeTrue();
        LanguageText.ShowsTag(Snapshot(false), 40, nativeTwin: true).Should().BeFalse();
        LanguageText.ShowsTag(Snapshot(false, tag: ""), 48, nativeTwin: true).Should().BeFalse();
        LanguageText.ShowsTag(Snapshot(false), 48).Should().BeFalse(); // el propio sigue pidiendo más de una distribución
    }

    [Fact]
    public void Recognizes_the_native_input_indicator_by_its_layout_line()
    {
        string[] layouts = ["Latinoamericano", "Latinoamericano", "Estados Unidos"];
        const string Spanish = "Indicador de entrada de bandeja Español (México)\nLatinoamericano\n\nPara cambiar entre métodos de entrada, presiona la tecla Windows + Espacio.";
        const string English = "Tray Input Indicator English (United States)\r\nUS\r\n\r\nTo switch input methods, press Windows key + Space.";
        LanguageText.IsInputIndicatorName(Spanish, layouts).Should().BeTrue();
        LanguageText.IsInputIndicatorName(English, ["US"]).Should().BeTrue();
        LanguageText.IsInputIndicatorName("Mostrar iconos ocultos", layouts).Should().BeFalse();
        LanguageText.IsInputIndicatorName("Volumen Altavoces (Logitech PRO X): 32%", layouts).Should().BeFalse();
        LanguageText.IsInputIndicatorName("Red Estados Unidos 5G\nAcceso a Internet", layouts).Should().BeFalse(); // solo como línea entera
        LanguageText.IsInputIndicatorName(Spanish, []).Should().BeFalse();
        LanguageText.IsInputIndicatorName(Spanish, ["", "  "]).Should().BeFalse();
    }
}
