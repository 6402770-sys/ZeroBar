using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class VirtualDesktopRulesTests
{
    private static readonly Guid A = new("70330d42-676f-4efd-8a09-49bc53744a46");
    private static readonly Guid B = new("82d00663-0a0c-46ae-96be-42fdd512a283");
    private static readonly Guid C = new("0216b557-80f2-4d05-84df-68a6c995fa28");

    private static byte[] Blob(params Guid[] ids) => [.. ids.SelectMany(g => g.ToByteArray())];

    private static string? NoNames(Guid _) => null;

    // ---- Registro ----

    [Fact]
    public void Ids_blob_is_split_in_16_byte_guids_in_order() =>
        VirtualDesktopRules.ParseIds(Blob(A, B, C)).Should().Equal(A, B, C);

    [Fact]
    public void Ids_blob_ignores_a_trailing_partial_guid() =>
        VirtualDesktopRules.ParseIds([.. Blob(A, B), 1, 2, 3]).Should().Equal(A, B);

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void Missing_or_short_ids_blob_is_empty(int length) =>
        VirtualDesktopRules.ParseIds(length == 0 ? null : new byte[length]).Should().BeEmpty();

    [Fact]
    public void Current_value_parses_only_a_16_byte_non_empty_guid()
    {
        VirtualDesktopRules.ParseGuid(B.ToByteArray()).Should().Be(B);
        VirtualDesktopRules.ParseGuid(new byte[16]).Should().BeNull();
        VirtualDesktopRules.ParseGuid(new byte[8]).Should().BeNull();
        VirtualDesktopRules.ParseGuid("text").Should().BeNull();
        VirtualDesktopRules.ParseGuid(null).Should().BeNull();
    }

    [Fact]
    public void Current_index_is_the_position_of_the_current_id()
    {
        VirtualDesktopRules.CurrentIndex(new([A, B, C], C)).Should().Be(2);
        VirtualDesktopRules.CurrentIndex(new([A, B, C], B)).Should().Be(1);
    }

    [Fact]
    public void Unknown_or_missing_current_resolves_to_the_first()
    {
        VirtualDesktopRules.CurrentIndex(new([A, B], null)).Should().Be(0);
        VirtualDesktopRules.CurrentIndex(new([A, B], C)).Should().Be(0);
    }

    [Fact]
    public void Without_ids_there_is_a_single_desktop()
    {
        VirtualDesktopSnapshot s = VirtualDesktopRules.Resolve(VirtualDesktopRegistryState.Empty, NoNames, VirtualDesktopControl.Full);
        s.Count.Should().Be(1);
        s.CurrentIndex.Should().Be(0);
        s.Desktops[0].Id.Should().Be(Guid.Empty);
    }

    [Fact]
    public void Without_ids_the_single_desktop_takes_the_known_current_and_its_name()
    {
        VirtualDesktopSnapshot s = VirtualDesktopRules.Resolve(new([], A), id => id == A ? "Trabajo" : null, VirtualDesktopControl.ReadOnly);
        s.Desktops.Should().Equal(new VirtualDesktopEntry(A, "Trabajo"));
    }

    [Fact]
    public void Resolve_keeps_order_names_current_and_control()
    {
        VirtualDesktopSnapshot s = VirtualDesktopRules.Resolve(new([A, B, C], B), id => id == C ? "  Juegos " : id == A ? "   " : null, VirtualDesktopControl.Full);
        s.Desktops.Should().Equal(new VirtualDesktopEntry(A, null), new VirtualDesktopEntry(B, null), new VirtualDesktopEntry(C, "Juegos"));
        s.CurrentIndex.Should().Be(1);
        s.CanControl.Should().BeTrue();
    }

    [Fact]
    public void Snapshots_compare_by_content()
    {
        VirtualDesktopSnapshot one = VirtualDesktopRules.Resolve(new([A, B], B), NoNames, VirtualDesktopControl.Full);
        VirtualDesktopSnapshot two = VirtualDesktopRules.Resolve(new([A, B], B), NoNames, VirtualDesktopControl.Full);
        one.Should().Be(two);
        one.Should().NotBe(VirtualDesktopRules.Resolve(new([A, B], A), NoNames, VirtualDesktopControl.Full));
        one.Should().NotBe(one.WithControl(VirtualDesktopControl.ReadOnly));
        one.Should().NotBe(VirtualDesktopRules.Resolve(new([A, B], B), id => id == A ? "x" : null, VirtualDesktopControl.Full));
    }

    // ---- Nombres ----

    [Fact]
    public void Default_names_are_bilingual_and_one_based()
    {
        VirtualDesktopText.DefaultName(1, Lang.Es).Should().Be("Escritorio 2");
        VirtualDesktopText.DefaultName(0, Lang.En).Should().Be("Desktop 1");
        VirtualDesktopText.Number(2).Should().Be("3");
    }

    [Fact]
    public void Display_name_prefers_the_user_name()
    {
        VirtualDesktopText.DisplayName(new(A, "Trabajo"), 0, Lang.Es).Should().Be("Trabajo");
        VirtualDesktopText.DisplayName(new(A, null), 2, Lang.Es).Should().Be("Escritorio 3");
        VirtualDesktopText.DisplayName(new(A, " "), 0, Lang.En).Should().Be("Desktop 1");
    }

    [Fact]
    public void New_names_are_trimmed_and_empty_means_default()
    {
        VirtualDesktopRules.CleanNewName("  Trabajo ").Should().Be("Trabajo");
        VirtualDesktopRules.CleanNewName(null).Should().BeEmpty();
    }

    // ---- Rueda y eliminar ----

    [Theory]
    [InlineData(1, 3, 1, 0)]   // arriba = anterior
    [InlineData(1, 3, -1, 2)]  // abajo = siguiente
    [InlineData(0, 3, 1, 0)]   // sin dar la vuelta al principio
    [InlineData(2, 3, -1, 2)]  // ni al final
    [InlineData(1, 4, -5, 3)]  // varias muescas se recortan
    [InlineData(0, 1, -1, 0)]
    [InlineData(0, 0, 1, 0)]
    public void Wheel_target_is_clamped(int current, int count, int notches, int expected) =>
        VirtualDesktopRules.WheelTarget(current, count, notches).Should().Be(expected);

    [Theory]
    [InlineData(0, 1, -1)]  // el único no se elimina
    [InlineData(0, 3, 1)]   // el primero cae al de la derecha
    [InlineData(2, 3, 1)]   // los demás, al de la izquierda
    [InlineData(1, 2, 0)]
    [InlineData(3, 3, -1)]  // índice fuera de rango
    [InlineData(-1, 3, -1)]
    public void Remove_fallback_is_the_neighbour(int index, int count, int expected) =>
        VirtualDesktopRules.RemoveFallbackIndex(index, count).Should().Be(expected);

    [Fact]
    public void Only_more_than_one_desktop_can_be_removed()
    {
        VirtualDesktopRules.CanRemove(1).Should().BeFalse();
        VirtualDesktopRules.CanRemove(2).Should().BeTrue();
    }

    // ---- Prueba de la API y solo lectura ----

    [Fact]
    public void Com_agrees_when_ids_and_current_match_the_registry() =>
        VirtualDesktopRules.ComAgrees(new([A, B], B), 2, [A, B], B).Should().BeTrue();

    [Fact]
    public void Com_agrees_with_a_registry_without_ids_only_for_a_single_desktop()
    {
        VirtualDesktopRules.ComAgrees(VirtualDesktopRegistryState.Empty, 1, [A], A).Should().BeTrue();
        VirtualDesktopRules.ComAgrees(VirtualDesktopRegistryState.Empty, 2, [A, B], A).Should().BeFalse();
    }

    [Fact]
    public void Com_disagrees_on_order_count_or_current()
    {
        VirtualDesktopRules.ComAgrees(new([A, B], A), 2, [B, A], A).Should().BeFalse();
        VirtualDesktopRules.ComAgrees(new([A, B], A), 3, [A, B], A).Should().BeFalse();
        VirtualDesktopRules.ComAgrees(new([A, B], A), 2, [A, B], B).Should().BeFalse();
    }

    [Fact]
    public void Com_answers_must_be_self_consistent()
    {
        VirtualDesktopRules.ComAgrees(new([A, B], null), 2, [A, B], C).Should().BeFalse(); // actual fuera de la lista
        VirtualDesktopRules.ComAgrees(new([A], null), 1, [A], Guid.Empty).Should().BeFalse();
        VirtualDesktopRules.ComAgrees(new([A, B], null), 2, [A, B], A).Should().BeTrue(); // el registro no sabe el actual
    }

    [Fact]
    public void Only_a_successful_probe_gives_control()
    {
        VirtualDesktopRules.ControlFor(VirtualDesktopProbeFailure.None).Should().Be(VirtualDesktopControl.Full);
        foreach (VirtualDesktopProbeFailure f in Enum.GetValues<VirtualDesktopProbeFailure>().Where(f => f != VirtualDesktopProbeFailure.None))
        {
            VirtualDesktopRules.ControlFor(f).Should().Be(VirtualDesktopControl.ReadOnly);
            VirtualDesktopRules.Describe(f).Should().NotBeNullOrWhiteSpace();
        }
    }

    [Theory]
    [InlineData(VirtualDesktopProbeFailure.ShellUnavailable, true)]
    [InlineData(VirtualDesktopProbeFailure.TimedOut, true)]
    [InlineData(VirtualDesktopProbeFailure.Disagrees, true)]
    [InlineData(VirtualDesktopProbeFailure.CallFailed, true)]
    [InlineData(VirtualDesktopProbeFailure.NoLayoutForBuild, false)]
    [InlineData(VirtualDesktopProbeFailure.InterfaceMissing, false)]
    public void Transient_failures_are_retried_later(VirtualDesktopProbeFailure failure, bool transient) =>
        VirtualDesktopRules.IsTransient(failure).Should().Be(transient);

    // ---- Registro del widget ----

    [Fact]
    public void Desktops_widget_is_registered()
    {
        WidgetTypes.IsKnown(WidgetTypes.Desktops).Should().BeTrue();
        WidgetCatalog.Glyph(WidgetTypes.Desktops).Should().Be(VirtualDesktopText.Glyph);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Desktops, 48).Should().BeGreaterThan(0);
    }
}
