using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class PomodoroStateTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly PomodoroDurations D = new(25, 5, 15, 4);

    private static PomodoroState Finish(PomodoroState s, ref DateTimeOffset now)
    {
        s = s.Start(now);
        now = s.EndsAt!.Value;
        PomodoroTickResult t = s.Tick(now);
        t.Finished.Should().BeTrue();
        return t.State;
    }

    [Fact]
    public void Initial_state_is_idle_focus_one_with_full_length()
    {
        var s = PomodoroState.Initial(D);
        (s.Phase, s.Session, s.Run).Should().Be((PomodoroPhase.Focus, 1, PomodoroRun.Idle));
        s.Remaining(T0).Should().Be(TimeSpan.FromMinutes(25));
    }

    [Fact]
    public void Full_cycle_goes_focus_short_focus_short_focus_short_focus_long_then_back_to_focus_one()
    {
        var s = PomodoroState.Initial(D);
        DateTimeOffset now = T0;
        var seen = new List<(PomodoroPhase, int)>();
        for (int i = 0; i < 8; i++)
        {
            seen.Add((s.Phase, s.Session));
            s = Finish(s, ref now);
        }
        seen.Should().Equal(
            (PomodoroPhase.Focus, 1), (PomodoroPhase.ShortBreak, 1),
            (PomodoroPhase.Focus, 2), (PomodoroPhase.ShortBreak, 2),
            (PomodoroPhase.Focus, 3), (PomodoroPhase.ShortBreak, 3),
            (PomodoroPhase.Focus, 4), (PomodoroPhase.LongBreak, 4));
        (s.Phase, s.Session).Should().Be((PomodoroPhase.Focus, 1));
    }

    [Fact]
    public void Long_break_comes_after_the_configured_number_of_focus()
    {
        var s = PomodoroState.Initial(new PomodoroDurations(25, 5, 15, 2));
        DateTimeOffset now = T0;
        s = Finish(s, ref now); // F1 -> corto
        s.Phase.Should().Be(PomodoroPhase.ShortBreak);
        s = Finish(s, ref now); // -> F2
        s = Finish(s, ref now); // F2 -> largo
        (s.Phase, s.Session).Should().Be((PomodoroPhase.LongBreak, 2));
    }

    [Fact]
    public void A_finished_phase_does_not_autostart_the_next_one()
    {
        DateTimeOffset now = T0;
        PomodoroState s = Finish(PomodoroState.Initial(D), ref now);
        s.Run.Should().Be(PomodoroRun.Idle);
        s.EndsAt.Should().BeNull();
        s.Remaining(now).Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void Tick_before_the_end_changes_nothing_and_after_it_finishes()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0);
        PomodoroTickResult early = s.Tick(T0.AddMinutes(25).AddMilliseconds(-1));
        early.Finished.Should().BeFalse();
        early.State.Should().BeSameAs(s);
        PomodoroTickResult late = s.Tick(T0.AddMinutes(26));
        late.Finished.Should().BeTrue();
        late.FinishedPhase.Should().Be(PomodoroPhase.Focus);
        late.State.Phase.Should().Be(PomodoroPhase.ShortBreak);
    }

    [Fact]
    public void Tick_when_not_running_never_finishes()
    {
        PomodoroState idle = PomodoroState.Initial(D);
        idle.Tick(T0.AddHours(5)).Finished.Should().BeFalse();
        idle.Start(T0).Pause(T0.AddMinutes(1)).Tick(T0.AddHours(5)).Finished.Should().BeFalse();
    }

    [Fact]
    public void Pause_and_resume_keep_the_remaining_time()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0).Pause(T0.AddMinutes(10));
        s.Run.Should().Be(PomodoroRun.Paused);
        s.Remaining(T0.AddHours(3)).Should().Be(TimeSpan.FromMinutes(15)); // en pausa no corre
        PomodoroState r = s.Resume(T0.AddHours(3));
        r.Run.Should().Be(PomodoroRun.Running);
        r.EndsAt.Should().Be(T0.AddHours(3).AddMinutes(15));
        r.Remaining(T0.AddHours(3).AddMinutes(5)).Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Transitions_from_the_wrong_run_state_are_ignored()
    {
        PomodoroState idle = PomodoroState.Initial(D);
        idle.Pause(T0).Should().BeSameAs(idle);
        idle.Resume(T0).Should().BeSameAs(idle);
        PomodoroState running = idle.Start(T0);
        running.Start(T0.AddMinutes(1)).Should().BeSameAs(running);
        running.Resume(T0).Should().BeSameAs(running);
    }

    [Fact]
    public void Remaining_is_clamped_at_zero()
    {
        PomodoroState.Initial(D).Start(T0).Remaining(T0.AddHours(2)).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Reset_returns_the_current_phase_to_full_and_idle()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0).Pause(T0.AddMinutes(7)).Reset();
        (s.Phase, s.Run).Should().Be((PomodoroPhase.Focus, PomodoroRun.Idle));
        s.Remaining(T0).Should().Be(TimeSpan.FromMinutes(25));
        s.IsAtFullLength.Should().BeTrue();
    }

    [Fact]
    public void Reset_in_a_break_keeps_the_break()
    {
        DateTimeOffset now = T0;
        PomodoroState s = Finish(PomodoroState.Initial(D), ref now).Start(now).Reset();
        s.Phase.Should().Be(PomodoroPhase.ShortBreak);
        s.Remaining(now).Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void Skip_goes_to_the_next_phase_idle_even_while_running()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0).Skip();
        (s.Phase, s.Session, s.Run).Should().Be((PomodoroPhase.ShortBreak, 1, PomodoroRun.Idle));
        s.Remaining(T0).Should().Be(TimeSpan.FromMinutes(5));
        s.Skip().Should().Match<PomodoroState>(x => x.Phase == PomodoroPhase.Focus && x.Session == 2);
    }

    [Fact]
    public void Duration_change_while_idle_applies_at_once()
    {
        PomodoroState s = PomodoroState.Initial(D).WithDurations(new PomodoroDurations(50, 10, 30, 4));
        s.Remaining(T0).Should().Be(TimeSpan.FromMinutes(50));
    }

    [Fact]
    public void Duration_change_while_running_or_paused_waits_for_the_next_phase()
    {
        var other = new PomodoroDurations(50, 10, 30, 4);
        PomodoroState running = PomodoroState.Initial(D).Start(T0).WithDurations(other);
        running.EndsAt.Should().Be(T0.AddMinutes(25));
        running.Remaining(T0).Should().Be(TimeSpan.FromMinutes(25));
        running.Skip().Remaining(T0).Should().Be(TimeSpan.FromMinutes(10));

        PomodoroState paused = PomodoroState.Initial(D).Start(T0).Pause(T0.AddMinutes(5)).WithDurations(other);
        paused.Remaining(T0).Should().Be(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public void Same_durations_return_the_same_instance_and_fewer_sessions_clamp_the_session()
    {
        PomodoroState s = PomodoroState.Initial(D);
        s.WithDurations(new PomodoroDurations()).Should().BeSameAs(s);
        DateTimeOffset now = T0;
        for (int i = 0; i < 4; i++) s = Finish(s, ref now); // F3
        s.Session.Should().Be(3);
        s.WithDurations(new PomodoroDurations(25, 5, 15, 2)).Session.Should().Be(2);
    }

    [Fact]
    public void Progress_goes_from_zero_to_one()
    {
        PomodoroState s = PomodoroState.Initial(D);
        s.Progress(T0).Should().Be(0);
        s = s.Start(T0);
        s.Progress(T0.AddMinutes(5)).Should().BeApproximately(0.2, 1e-9);
        s.Progress(T0.AddHours(1)).Should().Be(1);
    }

    [Fact]
    public void Tick_delay_is_aligned_to_the_next_whole_second_of_the_remaining_time()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0);
        TimeSpan margin = TimeSpan.FromMilliseconds(PomodoroState.TickMarginMs);
        s.NextTickDelay(T0, aligned: true).Should().Be(TimeSpan.FromSeconds(1) + margin); // 25:00 exacto -> pasa a 24:59 en 1 s
        s.NextTickDelay(T0.AddMilliseconds(300), aligned: true).Should().Be(TimeSpan.FromMilliseconds(700) + margin);
    }

    [Fact]
    public void Tick_delay_never_overshoots_the_end_and_unaligned_goes_straight_to_it()
    {
        PomodoroState s = PomodoroState.Initial(D).Start(T0);
        TimeSpan margin = TimeSpan.FromMilliseconds(PomodoroState.TickMarginMs);
        s.NextTickDelay(T0.AddMinutes(25).AddMilliseconds(-200), aligned: true).Should().Be(TimeSpan.FromMilliseconds(200) + margin);
        s.NextTickDelay(T0.AddSeconds(10), aligned: false).Should().Be(TimeSpan.FromMinutes(25) - TimeSpan.FromSeconds(10) + margin);
    }
}

public class PomodoroTextTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(1500, "25:00")]
    [InlineData(1499.4, "25:00")]
    [InlineData(1498.9, "24:59")]
    [InlineData(59.01, "01:00")]
    [InlineData(0.2, "00:01")]
    [InlineData(0, "00:00")]
    [InlineData(-5, "00:00")]
    [InlineData(3600, "60:00")]
    public void Clock_rounds_up_to_whole_seconds(double seconds, string expected) =>
        PomodoroText.Clock(TimeSpan.FromSeconds(seconds)).Should().Be(expected);

    [Fact]
    public void Names_and_session_labels_are_bilingual()
    {
        PomodoroText.PhaseName(PomodoroPhase.Focus, Lang.Es).Should().Be("Enfoque");
        PomodoroText.PhaseName(PomodoroPhase.Focus, Lang.En).Should().Be("Focus");
        PomodoroText.PhaseName(PomodoroPhase.ShortBreak, Lang.Es).Should().Be("Descanso corto");
        PomodoroText.PhaseName(PomodoroPhase.ShortBreak, Lang.En).Should().Be("Short break");
        PomodoroText.PhaseName(PomodoroPhase.LongBreak, Lang.Es).Should().Be("Descanso largo");
        PomodoroText.PhaseName(PomodoroPhase.LongBreak, Lang.En).Should().Be("Long break");
        PomodoroText.SessionLabel(2, 4, Lang.Es).Should().Be("Sesión 2 de 4");
        PomodoroText.SessionLabel(2, 4, Lang.En).Should().Be("Session 2 of 4");
    }

    [Fact]
    public void Tooltip_covers_idle_running_and_paused_in_both_languages()
    {
        PomodoroState idle = PomodoroState.Initial();
        PomodoroState running = idle.Start(T0);
        PomodoroText.Tooltip(idle, T0, Lang.Es).Should().Be("Pomodoro · Enfoque · listo");
        PomodoroText.Tooltip(idle, T0, Lang.En).Should().Be("Pomodoro · Focus · ready");
        PomodoroText.Tooltip(running, T0.AddMilliseconds(500), Lang.Es).Should().Be("Pomodoro · Enfoque · quedan 25:00");
        PomodoroText.Tooltip(running, T0.AddSeconds(1), Lang.Es).Should().Be("Pomodoro · Enfoque · quedan 24:59");
        PomodoroText.Tooltip(running, T0.AddSeconds(1), Lang.En).Should().Be("Pomodoro · Focus · 24:59 left");
        PomodoroState paused = running.Pause(T0.AddSeconds(1));
        PomodoroText.Tooltip(paused, T0.AddHours(1), Lang.Es).Should().Be("Pomodoro · Enfoque · en pausa (24:59)");
        PomodoroText.Tooltip(paused, T0.AddHours(1), Lang.En).Should().Be("Pomodoro · Focus · paused (24:59)");
    }

    [Fact]
    public void Primary_button_label_follows_the_run_state()
    {
        PomodoroText.StartLabel(PomodoroRun.Idle, Lang.Es).Should().Be("Iniciar");
        PomodoroText.StartLabel(PomodoroRun.Running, Lang.Es).Should().Be("Pausar");
        PomodoroText.StartLabel(PomodoroRun.Paused, Lang.Es).Should().Be("Reanudar");
        PomodoroText.StartLabel(PomodoroRun.Idle, Lang.En).Should().Be("Start");
        PomodoroText.StartLabel(PomodoroRun.Running, Lang.En).Should().Be("Pause");
        PomodoroText.StartLabel(PomodoroRun.Paused, Lang.En).Should().Be("Resume");
    }
}

public class PomodoroOptionsTests
{
    private static WidgetInstance Widget(params (string, string)[] values) =>
        new() { Id = "p", Type = WidgetTypes.Pomodoro, Settings = values.ToDictionary(v => v.Item1, v => v.Item2) };

    [Fact]
    public void Defaults_apply_without_settings() =>
        WidgetOptions.PomodoroDurationsOf(Widget()).Should().Be(new PomodoroDurations(25, 5, 15, 4));

    [Fact]
    public void Valid_values_are_read()
    {
        var w = Widget(("focus", "50"), ("short", "10"), ("long", "30"), ("sessions", "6"));
        WidgetOptions.PomodoroDurationsOf(w).Should().Be(new PomodoroDurations(50, 10, 30, 6));
    }

    [Theory]
    [InlineData("17")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("-25")]
    [InlineData("25.0")]
    public void Invalid_values_fall_back_to_the_default(string value)
    {
        var w = Widget(("focus", value), ("short", value), ("long", value), ("sessions", value));
        WidgetOptions.PomodoroDurationsOf(w).Should().Be(new PomodoroDurations(25, 5, 15, 4));
    }

    [Fact]
    public void Sound_is_on_unless_off()
    {
        WidgetOptions.PomodoroSound(Widget()).Should().BeTrue();
        WidgetOptions.PomodoroSound(Widget(("sound", "off"))).Should().BeFalse();
        WidgetOptions.PomodoroSound(Widget(("sound", "OFF"))).Should().BeFalse();
        WidgetOptions.PomodoroSound(Widget(("sound", "maybe"))).Should().BeTrue();
        WidgetOptions.SoundValue(true).Should().Be("on");
        WidgetOptions.SoundValue(false).Should().Be("off");
    }

    [Fact]
    public void Every_choice_round_trips_and_defaults_are_choices()
    {
        PomodoroOptions.FocusChoices.Should().Contain(25);
        PomodoroOptions.ShortChoices.Should().Contain(5);
        PomodoroOptions.LongChoices.Should().Contain(15);
        PomodoroOptions.SessionChoices.Should().Contain(4);
        foreach (int c in PomodoroOptions.FocusChoices)
            PomodoroOptions.Parse(PomodoroOptions.Value(c), PomodoroOptions.FocusChoices, 25).Should().Be(c);
    }

    [Fact]
    public void Widget_type_is_registered()
    {
        WidgetTypes.IsKnown(WidgetTypes.Pomodoro).Should().BeTrue();
        WidgetCatalog.Name(WidgetTypes.Pomodoro).Should().Be("Pomodoro");
        WidgetCatalog.Glyph(WidgetTypes.Pomodoro).Should().Be(PomodoroText.CatalogGlyph).And.NotBe(PomodoroText.Glyph);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Pomodoro, 48).Should().BeGreaterThan(0);
    }
}
