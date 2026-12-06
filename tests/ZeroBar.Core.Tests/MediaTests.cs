using FluentAssertions;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class MediaSnapshotTests
{
    private static MediaSnapshot Sample(params MediaSource[] sources) => MediaSnapshot.None with
    {
        HasSession = true,
        Title = "Canción",
        Artist = "Artista",
        AppId = "Spotify.exe",
        AppName = "Spotify",
        IsPlaying = true,
        Sources = sources,
    };

    [Fact]
    public void None_has_no_session_and_no_timeline()
    {
        MediaSnapshot.None.HasSession.Should().BeFalse();
        MediaSnapshot.None.HasTimeline.Should().BeFalse();
        MediaSnapshot.None.Sources.Should().BeEmpty();
    }

    [Fact]
    public void Equality_compares_the_source_lists_by_content()
    {
        var a = Sample(new MediaSource("a", "A"), new MediaSource("b", "B"));
        var b = Sample(new MediaSource("a", "A"), new MediaSource("b", "B"));
        a.Equals(b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        (a with { Sources = [new MediaSource("a", "A")] }).Equals(a).Should().BeFalse();
        (a with { Sources = [new MediaSource("a", "A"), new MediaSource("b", "Otro")] }).Equals(a).Should().BeFalse();
    }

    [Fact]
    public void Equality_notices_every_displayed_field()
    {
        MediaSnapshot a = Sample();
        (a with { Title = "Otra" }).Equals(a).Should().BeFalse();
        (a with { IsPlaying = false }).Equals(a).Should().BeFalse();
        (a with { CanNext = true }).Equals(a).Should().BeFalse();
        (a with { ArtVersion = 1 }).Equals(a).Should().BeFalse();
        (a with { Position = TimeSpan.FromSeconds(3) }).Equals(a).Should().BeFalse();
        (a with { }).Equals(a).Should().BeTrue();
    }

    [Fact]
    public void Timeline_needs_a_positive_duration()
    {
        Sample().HasTimeline.Should().BeFalse();
        (Sample() with { End = TimeSpan.FromMinutes(3) }).HasTimeline.Should().BeTrue();
        (Sample() with { Start = TimeSpan.FromMinutes(3), End = TimeSpan.FromMinutes(3) }).HasTimeline.Should().BeFalse();
    }
}

public class MediaTimelineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    private static MediaSnapshot Playing(double rate = 1) => MediaSnapshot.None with
    {
        HasSession = true,
        IsPlaying = true,
        Start = TimeSpan.Zero,
        End = TimeSpan.FromMinutes(4),
        Position = TimeSpan.FromSeconds(30),
        LastUpdated = Now,
        PlaybackRate = rate,
    };

    [Fact]
    public void Playing_adds_the_time_since_the_last_update()
    {
        MediaTimeline.CurrentPosition(Playing(), Now.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(40));
    }

    [Fact]
    public void Playing_scales_the_elapsed_time_by_the_rate()
    {
        MediaTimeline.CurrentPosition(Playing(rate: 2), Now.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(50));
        MediaTimeline.CurrentPosition(Playing(rate: 0.5), Now.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(35));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void An_unusable_rate_counts_as_one(double rate)
    {
        MediaTimeline.CurrentPosition(Playing(rate), Now.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(40));
    }

    [Fact]
    public void Paused_stays_where_it_was_reported()
    {
        MediaSnapshot paused = Playing() with { IsPlaying = false };
        MediaTimeline.CurrentPosition(paused, Now.AddMinutes(1)).Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void The_position_is_clamped_to_the_end()
    {
        MediaTimeline.CurrentPosition(Playing(), Now.AddMinutes(30)).Should().Be(TimeSpan.FromMinutes(4));
    }

    [Fact]
    public void The_position_is_clamped_to_the_start()
    {
        MediaSnapshot s = Playing() with { Start = TimeSpan.FromSeconds(10), Position = TimeSpan.FromSeconds(2), IsPlaying = false };
        MediaTimeline.CurrentPosition(s, Now).Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_clock_in_the_past_does_not_rewind()
    {
        MediaTimeline.CurrentPosition(Playing(), Now.AddSeconds(-5)).Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void An_app_that_never_reports_a_time_is_not_extrapolated()
    {
        MediaSnapshot s = Playing() with { LastUpdated = default };
        MediaTimeline.CurrentPosition(s, Now).Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Without_a_duration_there_is_no_upper_bound()
    {
        MediaSnapshot s = Playing() with { End = TimeSpan.Zero };
        MediaTimeline.CurrentPosition(s, Now.AddSeconds(90)).Should().Be(TimeSpan.FromSeconds(120));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(5, "0:05")]
    [InlineData(65, "1:05")]
    [InlineData(599, "9:59")]
    [InlineData(600, "10:00")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")]
    [InlineData(3725, "1:02:05")]
    [InlineData(-4, "0:00")]
    public void Format_is_m_ss_or_h_mm_ss(int seconds, string expected)
    {
        MediaTimeline.Format(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
    }

    [Fact]
    public void Format_truncates_the_fraction()
    {
        MediaTimeline.Format(TimeSpan.FromMilliseconds(5999)).Should().Be("0:05");
    }
}

public class VisualizerTests
{
    private static double[] Rest() => Enumerable.Repeat(Visualizer.MinHeight, Visualizer.Bars).ToArray();

    [Theory]
    [InlineData(0f)]
    [InlineData(0.005f)]
    [InlineData(float.NaN)]
    public void Silence_targets_the_minimum_for_every_bar_and_time(float peak)
    {
        for (int bar = 0; bar < Visualizer.Bars; bar++)
            for (double t = 0; t < 5; t += 0.37)
                Visualizer.Target(peak, t, bar).Should().Be(Visualizer.MinHeight);
    }

    [Fact]
    public void Targets_stay_between_the_minimum_and_one()
    {
        for (float peak = 0; peak <= 1.5f; peak += 0.05f)
            for (int bar = 0; bar < Visualizer.Bars; bar++)
                for (double t = 0; t < 4; t += 0.11)
                    Visualizer.Target(peak, t, bar).Should().BeInRange(Visualizer.MinHeight, 1.0);
    }

    [Fact]
    public void A_louder_peak_reaches_a_higher_target()
    {
        for (int bar = 0; bar < Visualizer.Bars; bar++)
        {
            double max(float peak) => Enumerable.Range(0, 200).Max(i => Visualizer.Target(peak, i * 0.01, bar));
            max(0.8f).Should().BeGreaterThan(max(0.1f));
        }
    }

    [Fact]
    public void Bars_are_out_of_phase()
    {
        // En el mismo instante y con el mismo pico, las barras no apuntan todas a lo mismo.
        double[] targets = Enumerable.Range(0, Visualizer.Bars).Select(b => Visualizer.Target(0.6f, 1.0, b)).ToArray();
        targets.Distinct().Count().Should().BeGreaterThan(1);
        // Y cada una se mueve con el tiempo.
        for (int bar = 0; bar < Visualizer.Bars; bar++)
            Enumerable.Range(0, 100).Select(i => Visualizer.Target(0.6f, i * 0.02, bar)).Distinct().Count().Should().BeGreaterThan(10);
    }

    [Fact]
    public void An_out_of_range_bar_is_clamped_instead_of_throwing()
    {
        Visualizer.Target(0.5f, 1, -3).Should().Be(Visualizer.Target(0.5f, 1, 0));
        Visualizer.Target(0.5f, 1, 99).Should().Be(Visualizer.Target(0.5f, 1, Visualizer.Bars - 1));
    }

    [Fact]
    public void Attack_is_faster_than_release()
    {
        const double dt = 0.05;
        double up = Visualizer.Smooth(0.2, 1.0, dt) - 0.2;
        double down = 1.0 - Visualizer.Smooth(1.0, 0.2, dt);
        up.Should().BeGreaterThan(down * 2);
    }

    [Fact]
    public void Smoothing_moves_toward_the_target_without_overshooting()
    {
        double h = 0.3;
        for (int i = 0; i < 200; i++)
        {
            double next = Visualizer.Smooth(h, 0.9, 0.05);
            next.Should().BeInRange(h, 0.9);
            h = next;
        }
        h.Should().BeApproximately(0.9, 0.001);
    }

    [Fact]
    public void Smoothing_without_elapsed_time_changes_nothing()
    {
        Visualizer.Smooth(0.4, 1.0, 0).Should().Be(0.4);
        Visualizer.Smooth(0.4, 1.0, -1).Should().Be(0.4);
    }

    [Fact]
    public void Smoothing_never_drops_below_the_minimum()
    {
        double h = 1.0;
        for (int i = 0; i < 400; i++) h = Visualizer.Smooth(h, Visualizer.MinHeight, 0.05);
        h.Should().BeGreaterThanOrEqualTo(Visualizer.MinHeight);
        h.Should().BeApproximately(Visualizer.MinHeight, 0.001);
    }

    [Fact]
    public void Silence_leaves_a_resting_state_untouched()
    {
        double[] heights = Rest();
        for (int i = 0; i < 100; i++) Visualizer.Step(heights, 0f, i * 0.05, 0.05);
        heights.Should().OnlyContain(h => h == Visualizer.MinHeight);
    }

    [Fact]
    public void Sound_lifts_the_bars_and_silence_brings_them_back()
    {
        double[] heights = Rest();
        for (int i = 0; i < 60; i++) Visualizer.Step(heights, 0.7f, i * 0.05, 0.05);
        heights.Should().OnlyContain(h => h > Visualizer.MinHeight + 0.1 && h <= 1);
        for (int i = 60; i < 260; i++) Visualizer.Step(heights, 0f, i * 0.05, 0.05);
        heights.Should().OnlyContain(h => h < Visualizer.MinHeight + 0.01);
    }

    [Fact]
    public void Step_ignores_extra_state_beyond_the_bars()
    {
        double[] heights = new double[Visualizer.Bars + 2];
        Array.Fill(heights, 0.5);
        Visualizer.Step(heights, 1f, 0.3, 0.05);
        heights[^1].Should().Be(0.5);
        heights[^2].Should().Be(0.5);
    }
}

public class MediaTextTests
{
    private static MediaSnapshot Sample(string title = "Canción", string artist = "Artista", string album = "Álbum") => MediaSnapshot.None with
    {
        HasSession = true,
        Title = title,
        Artist = artist,
        Album = album,
        AppName = "Spotify",
        AppId = "Spotify.exe",
    };

    [Fact]
    public void Button_tooltips_are_bilingual()
    {
        MediaText.Previous(Lang.Es).Should().Be("Anterior");
        MediaText.Previous(Lang.En).Should().Be("Previous");
        MediaText.Play(Lang.Es).Should().Be("Reproducir");
        MediaText.Play(Lang.En).Should().Be("Play");
        MediaText.Pause(Lang.Es).Should().Be("Pausar");
        MediaText.Pause(Lang.En).Should().Be("Pause");
        MediaText.Next(Lang.Es).Should().Be("Siguiente");
        MediaText.Next(Lang.En).Should().Be("Next");
        MediaText.Sources(Lang.Es).Should().Be("Fuentes");
        MediaText.Sources(Lang.En).Should().Be("Sources");
    }

    [Fact]
    public void Playing_on_and_source_count_are_bilingual()
    {
        MediaText.PlayingOn("Spotify", Lang.Es).Should().Be("Reproduciendo en Spotify");
        MediaText.PlayingOn("Spotify", Lang.En).Should().Be("Playing on Spotify");
        MediaText.SourceCount(3, Lang.Es).Should().Be("3 fuentes");
        MediaText.SourceCount(3, Lang.En).Should().Be("3 sources");
    }

    [Fact]
    public void The_title_falls_back_to_the_app_name()
    {
        MediaText.DisplayTitle(Sample()).Should().Be("Canción");
        MediaText.DisplayTitle(Sample(title: "  ")).Should().Be("Spotify");
        MediaText.DisplayTitle(Sample(title: "")).Should().Be("Spotify");
    }

    [Theory]
    [InlineData("A", "B", "A · B")]
    [InlineData("A", "", "A")]
    [InlineData("", "B", "B")]
    [InlineData("", "", "")]
    [InlineData(" A ", "  ", "A")]
    public void Artist_and_album_skip_what_is_missing(string artist, string album, string expected)
    {
        MediaText.ArtistAlbum(Sample(artist: artist, album: album)).Should().Be(expected);
    }

    [Fact]
    public void The_tooltip_has_title_artist_and_the_app_line()
    {
        MediaText.InfoTooltip(Sample(), Lang.Es).Should().Be("Canción — Artista\nReproduciendo en Spotify");
        MediaText.InfoTooltip(Sample(), Lang.En).Should().Be("Canción — Artista\nPlaying on Spotify");
        MediaText.InfoTooltip(Sample(artist: ""), Lang.En).Should().Be("Canción\nPlaying on Spotify");
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("chrome.EXE", "chrome")]
    [InlineData("Chrome", "Chrome")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "SpotifyMusic")]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "ZuneMusic")]
    [InlineData(@"C:\Program Files\VideoLAN\vlc.exe", "vlc")]
    [InlineData("  MSEdge  ", "MSEdge")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void A_raw_AUMID_becomes_a_readable_name(string? aumid, string expected)
    {
        MediaText.CleanAppName(aumid).Should().Be(expected);
    }
}

public class SliderMaxTests
{
    [Fact]
    public void A_larger_scale_maps_positions_to_finer_values()
    {
        SliderMath.ValueFromPosition(9, 118, 9, 1000).Should().Be(0);
        SliderMath.ValueFromPosition(59, 118, 9, 1000).Should().Be(500);
        SliderMath.ValueFromPosition(109, 118, 9, 1000).Should().Be(1000);
        SliderMath.ValueFromPosition(500, 118, 9, 1000).Should().Be(1000);
        SliderMath.ValueFromPosition(-5, 118, 9, 1000).Should().Be(0);
    }

    [Fact]
    public void Position_and_value_round_trip_on_a_larger_scale()
    {
        for (int value = 0; value <= 1000; value += 37)
        {
            double x = SliderMath.PositionFromValue(value, 274, 9, 1000);
            SliderMath.ValueFromPosition(x, 274, 9, 1000).Should().Be(value);
        }
    }

    [Fact]
    public void Clamp_and_step_follow_the_scale()
    {
        SliderMath.Clamp(1500, 1000).Should().Be(1000);
        SliderMath.Clamp(-1, 1000).Should().Be(0);
        SliderMath.Step(990, 50, 1000).Should().Be(1000);
        SliderMath.Step(10, -50, 1000).Should().Be(0);
    }

    [Fact]
    public void The_default_scale_is_still_0_to_100()
    {
        SliderMath.Clamp(150).Should().Be(100);
        SliderMath.Step(99, 5).Should().Be(100);
        SliderMath.PositionFromValue(100, 118, 9).Should().Be(109);
    }
}
