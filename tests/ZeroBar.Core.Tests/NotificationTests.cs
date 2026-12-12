using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class NotificationTests
{
    private static NotificationSnapshot Snap(int total, int unseen = 0) => new(true, total, unseen);

    [Fact]
    public void Count_text_is_empty_without_count_or_at_zero_and_caps_at_99()
    {
        NotificationText.CountText(NotificationSnapshot.Unavailable).Should().BeEmpty();
        NotificationText.CountText(Snap(0)).Should().BeEmpty();
        NotificationText.CountText(Snap(-3)).Should().BeEmpty();
        NotificationText.CountText(Snap(1)).Should().Be("1");
        NotificationText.CountText(Snap(99)).Should().Be("99");
        NotificationText.CountText(Snap(100)).Should().Be("99+");
        NotificationText.CountText(new NotificationSnapshot(false, 12, 3)).Should().BeEmpty(); // sin conteo no se muestra nada aunque haya valores
    }

    [Fact]
    public void Tooltip_says_total_and_new_in_both_languages()
    {
        NotificationText.Tooltip(Snap(3, 1), Lang.Es).Should().Be("3 notificaciones (1 nueva)");
        NotificationText.Tooltip(Snap(3, 1), Lang.En).Should().Be("3 notifications (1 new)");
        NotificationText.Tooltip(Snap(5, 2), Lang.Es).Should().Be("5 notificaciones (2 nuevas)");
        NotificationText.Tooltip(Snap(5, 2), Lang.En).Should().Be("5 notifications (2 new)");
        NotificationText.Tooltip(Snap(3), Lang.Es).Should().Be("3 notificaciones");
        NotificationText.Tooltip(Snap(1), Lang.Es).Should().Be("1 notificación");
        NotificationText.Tooltip(Snap(1), Lang.En).Should().Be("1 notification");
    }

    [Fact]
    public void Tooltip_for_zero_and_unavailable()
    {
        NotificationText.Tooltip(Snap(0), Lang.Es).Should().Be("Sin notificaciones");
        NotificationText.Tooltip(Snap(0), Lang.En).Should().Be("No notifications");
        NotificationText.Tooltip(NotificationSnapshot.Unavailable, Lang.Es).Should().Be("Abrir el centro de notificaciones");
        NotificationText.Tooltip(NotificationSnapshot.Unavailable, Lang.En).Should().Be("Open the notification center");
    }

    [Fact]
    public void Unseen_never_exceeds_total_in_the_tooltip_and_total_zero_hides_it()
    {
        NotificationText.Tooltip(Snap(2, 5), Lang.En).Should().Be("2 notifications (2 new)");
        NotificationText.Tooltip(Snap(0, 4), Lang.En).Should().Be("No notifications");
    }

    [Fact]
    public void HasUnseen_needs_availability_and_a_positive_count()
    {
        Snap(3, 1).HasUnseen.Should().BeTrue();
        Snap(3, 0).HasUnseen.Should().BeFalse();
        new NotificationSnapshot(false, 3, 1).HasUnseen.Should().BeFalse();
    }

    [Fact]
    public void Snapshots_compare_by_value()
    {
        Snap(3, 1).Should().Be(Snap(3, 1));
        Snap(3, 1).Should().NotBe(Snap(3, 2));
    }

    [Fact]
    public void Widget_is_registered_with_name_unique_glyph_and_preview_width()
    {
        WidgetTypes.IsKnown("notifications").Should().BeTrue();
        WidgetTypes.All.Should().Contain(WidgetTypes.Notifications);
        WidgetCatalog.Name(WidgetTypes.Notifications).Should().NotBe(WidgetTypes.Notifications);
        WidgetCatalog.Glyph(WidgetTypes.Notifications).Should().Be(NotificationText.CatalogGlyph).And.NotBeEmpty();
        // El widget "Notificaciones" (panel propio, T17d2) comparte la campana a propósito: es la única repetición de glifo del catálogo.
        WidgetTypes.All.Where(t => WidgetCatalog.Glyph(t) == NotificationText.CatalogGlyph).Should().Equal(WidgetTypes.Notifications, WidgetTypes.NotificationCenter);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Notifications, 48).Should().BeGreaterThan(0);
    }
}
