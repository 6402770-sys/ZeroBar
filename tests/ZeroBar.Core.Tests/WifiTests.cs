using FluentAssertions;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class WifiListTests
{
    private static WifiNetwork Net(string ssid, int bars = 3, bool secured = true, bool enterprise = false) => new(ssid, bars, secured, enterprise);

    [Fact]
    public void Duplicates_keep_the_one_with_more_bars()
    {
        var result = WifiList.Arrange([Net("Casa", 1), Net("Casa", 4), Net("Casa", 2)], null);
        result.Should().ContainSingle().Which.Bars.Should().Be(4);
    }

    [Fact]
    public void Duplicate_with_equal_bars_keeps_the_first()
    {
        var first = Net("Casa", 2, secured: true);
        var result = WifiList.Arrange([first, Net("Casa", 2, secured: false)], null);
        result.Should().ContainSingle().Which.Should().BeSameAs(first);
    }

    [Fact]
    public void Dedupe_is_ordinal_so_case_differences_are_different_networks()
    {
        WifiList.Arrange([Net("casa"), Net("Casa")], null).Should().HaveCount(2);
    }

    [Fact]
    public void Sorts_by_bars_descending_then_by_name()
    {
        var result = WifiList.Arrange([Net("zeta", 2), Net("beta", 4), Net("alfa", 2), Net("Gamma", 4), Net("omega", 0)], null);
        result.Select(n => n.Ssid).Should().Equal("beta", "Gamma", "alfa", "zeta", "omega");
    }

    [Fact]
    public void Name_order_ignores_case()
    {
        WifiList.Arrange([Net("b"), Net("A"), Net("c")], null).Select(n => n.Ssid).Should().Equal("A", "b", "c");
    }

    [Fact]
    public void Connected_network_is_left_out()
    {
        var result = WifiList.Arrange([Net("Casa", 4), Net("Oficina", 3)], "Casa");
        result.Select(n => n.Ssid).Should().Equal("Oficina");
    }

    [Fact]
    public void Connected_match_is_ordinal()
    {
        WifiList.Arrange([Net("Casa")], "casa").Should().ContainSingle();
    }

    [Fact]
    public void Connected_null_leaves_everything()
    {
        WifiList.Arrange([Net("A"), Net("B")], null).Should().HaveCount(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Empty_or_blank_ssids_are_dropped(string ssid)
    {
        WifiList.Arrange([Net(ssid), Net("Casa")], null).Select(n => n.Ssid).Should().Equal("Casa");
    }

    [Fact]
    public void Empty_input_gives_an_empty_list() => WifiList.Arrange([], "x").Should().BeEmpty();

    [Fact]
    public void Flags_are_preserved()
    {
        var result = WifiList.Arrange([Net("Empresa", 3, secured: true, enterprise: true), Net("Abierta", 2, secured: false)], null);
        result[0].Should().Be(Net("Empresa", 3, true, true));
        result[1].Should().Be(Net("Abierta", 2, false, false));
    }
}

public class WifiTextTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(-1, 1)]
    [InlineData(9, 4)]
    public void Glyph_follows_the_bar_widget_ranges(int bars, int step)
    {
        string[] glyphs = ["", "", "", "", ""];
        WifiText.Glyph(bars).Should().Be(glyphs[step]);
    }

    [Fact]
    public void Glyph_matches_the_network_widget_glyph()
    {
        for (int bars = 0; bars <= 4; bars++)
            WifiText.Glyph(bars).Should().Be(NetworkText.Glyph(new NetworkSnapshot(NetworkKind.WiFi, "x", bars, true)));
    }

    [Fact]
    public void Lock_glyph_is_segoe_fluent_lock() => WifiText.LockGlyph.Should().Be("");

    [Theory]
    [InlineData(true, Lang.Es, "Conectado, con Internet")]
    [InlineData(false, Lang.Es, "Conectado, sin Internet")]
    [InlineData(true, Lang.En, "Connected, internet")]
    [InlineData(false, Lang.En, "Connected, no internet")]
    public void Connected_text_by_language(bool internet, Lang lang, string expected) => WifiText.Connected(internet, lang).Should().Be(expected);

    [Fact]
    public void Status_texts_in_both_languages()
    {
        WifiText.Connecting(Lang.Es).Should().Be("Conectando…");
        WifiText.Connecting(Lang.En).Should().Be("Connecting…");
        WifiText.Searching(Lang.Es).Should().Be("Buscando…");
        WifiText.Searching(Lang.En).Should().Be("Searching…");
        WifiText.WrongPassword(Lang.Es).Should().Be("Contraseña incorrecta");
        WifiText.WrongPassword(Lang.En).Should().Be("Wrong password");
        WifiText.Failed(Lang.Es).Should().Be("No se pudo conectar");
        WifiText.Failed(Lang.En).Should().Be("Couldn't connect");
        WifiText.NoAdapter(Lang.Es).Should().Be("No hay adaptador Wi-Fi");
        WifiText.NoAdapter(Lang.En).Should().Be("No Wi-Fi adapter");
        WifiText.RadioOff(Lang.Es).Should().Be("Wi-Fi desactivado");
        WifiText.RadioOff(Lang.En).Should().Be("Wi-Fi is off");
        WifiText.NeedsLocation(Lang.Es).Should().Contain("ubicación");
        WifiText.NeedsLocation(Lang.En).Should().Contain("location");
        WifiText.NoNetworks(Lang.En).Should().NotBeNullOrEmpty();
        WifiText.Connect(Lang.Es).Should().Be("Conectar");
        WifiText.Connect(Lang.En).Should().Be("Connect");
        WifiText.ConnectAutomatically(Lang.Es).Should().Be("Conectar automáticamente");
        WifiText.ConnectAutomatically(Lang.En).Should().Be("Connect automatically");
    }

    [Theory]
    [InlineData(WifiConnectResult.WrongPassword, Lang.Es, "Contraseña incorrecta")]
    [InlineData(WifiConnectResult.Failed, Lang.En, "Couldn't connect")]
    [InlineData(WifiConnectResult.Success, Lang.Es, null)]
    [InlineData(WifiConnectResult.NeedsPassword, Lang.En, null)]
    public void Result_message_only_for_errors(WifiConnectResult result, Lang lang, string? expected) =>
        WifiText.ResultMessage(result, lang).Should().Be(expected);
}
