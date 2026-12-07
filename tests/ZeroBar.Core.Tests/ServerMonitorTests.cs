using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class ServerMonitorTests
{
    [Fact]
    public void Parse_accepts_urls_hosts_and_ips()
    {
        ServerParseResult r = ServerMonitorText.Parse("https://example.com/\n  http://10.0.0.1:8080/health  \nmi-servidor\n192.168.1.1\n::1\n\n");
        r.Targets.Select(t => t.Name).Should().Equal("example.com", "10.0.0.1:8080/health", "mi-servidor", "192.168.1.1", "::1");
        r.Targets.Select(t => t.IsUrl).Should().Equal(true, true, false, false, false);
        r.Targets[0].IsHttps.Should().BeTrue();
        r.Targets[1].IsHttps.Should().BeFalse();
        r.Targets[2].Host.Should().Be("mi-servidor");
        r.Skipped.Should().BeEmpty();
        r.Overflow.Should().Be(0);
    }

    [Fact]
    public void Parse_skips_invalid_lines_and_reports_them()
    {
        ServerParseResult r = ServerMonitorText.Parse("ftp://x.com\nhola mundo\nhttp://\nbien.com\n-malo\nhost:80");
        r.Targets.Select(t => t.Name).Should().Equal("bien.com");
        r.Skipped.Should().Equal("ftp://x.com", "hola mundo", "http://", "-malo", "host:80");
    }

    [Fact]
    public void Parse_dedupes_ignoring_case_and_trailing_slash()
    {
        ServerParseResult r = ServerMonitorText.Parse("https://Example.com\nhttps://example.com/\nEXAMPLE.org\nexample.org");
        r.Targets.Should().HaveCount(2);
    }

    [Fact]
    public void Parse_caps_at_ten()
    {
        ServerParseResult r = ServerMonitorText.Parse(string.Join('\n', Enumerable.Range(1, 13).Select(i => $"h{i}.com")));
        r.Targets.Should().HaveCount(10);
        r.Overflow.Should().Be(3);
        r.Normalized.Split('\n').Should().HaveCount(10);
        ServerMonitorText.Parse(r.Normalized).Targets.Should().HaveCount(10);
        ServerMonitorText.Parse(null).Targets.Should().BeEmpty();
    }

    [Theory]
    [InlineData("30", 30)]
    [InlineData("900", 900)]
    [InlineData("10", 60)]
    [InlineData(null, 60)]
    public void Interval_parses_with_default(string? value, int expected) => ServerMonitorText.ParseInterval(value).Should().Be(expected);

    [Fact]
    public void Interval_labels() => ServerMonitorText.Intervals.Select(ServerMonitorText.IntervalLabel).Should().Equal("30 s", "1 min", "5 min", "15 min");

    private static ServerSnapshot Snap(params ServerCheck[] checks)
    {
        IReadOnlyList<ServerTarget> targets = [.. ServerMonitorText.Parse(string.Join('\n', checks.Select((_, i) => $"s{i}.com"))).Targets];
        return new ServerSnapshot(targets, checks, DateTimeOffset.Now, false);
    }

    private static readonly ServerCheck Up = new(ServerState.Up, 42), Down = new(ServerState.Down, Failure: ServerFailure.NoResponse);

    [Fact]
    public void Summary_and_count()
    {
        ServerSnapshot all = Snap(Up, Up, Up), some = Snap(Up, Down, Up);
        ServerMonitorText.CountText(all).Should().Be("3/3");
        ServerMonitorText.CountText(some).Should().Be("2/3");
        some.Down.Should().Be(1);
        ServerMonitorText.Tooltip(all, Lang.Es).Should().Be("3 de 3 en línea");
        ServerMonitorText.Tooltip(all, Lang.En).Should().Be("3 of 3 up");
        ServerMonitorText.Tooltip(some, Lang.Es).Should().Be("2 de 3 en línea\nCaídos: s1.com");
        ServerMonitorText.Tooltip(some, Lang.En).Should().EndWith("Down: s1.com");
        ServerSnapshot fresh = ServerSnapshot.For(some.Targets);
        ServerMonitorText.CountText(fresh).Should().Be("–/3");
    }

    [Fact]
    public void Detail_texts()
    {
        ServerMonitorText.Detail(Up, Lang.Es).Should().Be("42 ms");
        ServerMonitorText.Detail(Down, Lang.Es).Should().Be("Sin respuesta");
        ServerMonitorText.Detail(Down, Lang.En).Should().Be("No response");
        ServerMonitorText.Detail(new ServerCheck(ServerState.Down, 10, ServerFailure.Http, 503), Lang.Es).Should().Be("HTTP 503");
        ServerMonitorText.Detail(new ServerCheck(ServerState.Down, Failure: ServerFailure.Certificate), Lang.Es).Should().Be("Certificado inválido");
        ServerMonitorText.Detail(new ServerCheck(ServerState.Down, Failure: ServerFailure.Certificate), Lang.En).Should().Be("Invalid certificate");
        ServerMonitorText.Detail(ServerCheck.Unchecked, Lang.Es).Should().BeEmpty();
    }

    [Fact]
    public void Certificate_line_and_criticality()
    {
        DateTimeOffset now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
        ServerMonitorText.CertLine(null, now, Lang.Es).Should().BeNull();
        ServerMonitorText.CertLine(now.AddDays(23).AddHours(2), now, Lang.Es).Should().Be("Certificado: vence en 23 días");
        ServerMonitorText.CertLine(now.AddDays(1).AddHours(1), now, Lang.En).Should().Be("Certificate: expires in 1 day");
        ServerMonitorText.CertLine(now.AddHours(5), now, Lang.Es).Should().Be("Certificado: vence hoy");
        ServerMonitorText.CertLine(now.AddDays(-1), now, Lang.Es).Should().Be("Certificado: venció");
        ServerMonitorText.CertLine(now.AddDays(-1), now, Lang.En).Should().Be("Certificate: expired");
        ServerMonitorText.CertCritical(now.AddDays(14), now).Should().BeTrue();
        ServerMonitorText.CertCritical(now.AddDays(15), now).Should().BeFalse();
        ServerMonitorText.CertCritical(now.AddDays(-3), now).Should().BeTrue();
        ServerMonitorText.CertCritical(null, now).Should().BeFalse();
    }

    [Fact]
    public void Checked_text_is_localized()
    {
        var at = new DateTimeOffset(2026, 12, 7, 14, 5, 0, TimeSpan.Zero);
        ServerMonitorText.CheckedText(at, Lang.Es).Should().Be("Comprobado 14:05");
        ServerMonitorText.CheckedText(at, Lang.En).Should().Be("Checked 2:05 PM");
        ServerMonitorText.CheckedText(null, Lang.Es).Should().Be("Comprobando…");
    }

    [Fact]
    public void Widget_is_registered_with_options()
    {
        WidgetTypes.All.Should().Contain(WidgetTypes.Servers);
        WidgetCatalog.Name(WidgetTypes.Servers).Should().NotBe(WidgetTypes.Servers);
        WidgetCatalog.Glyph(WidgetTypes.Servers).Should().Be(ServerMonitorText.CatalogGlyph);
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == ServerMonitorText.CatalogGlyph).Should().Equal(WidgetTypes.Servers);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Servers, 48).Should().BeGreaterThan(0);

        var w = new WidgetInstance { Id = "s", Type = WidgetTypes.Servers, Settings = new Dictionary<string, string> { ["hosts"] = "a.com\nhttps://b.com", ["interval"] = "300" } };
        WidgetOptions.ServerHosts(w).Targets.Should().HaveCount(2);
        WidgetOptions.ServerInterval(w).Should().Be(300);
        WidgetOptions.ServerHosts(new WidgetInstance { Id = "e", Type = WidgetTypes.Servers }).Targets.Should().BeEmpty();
    }
}
