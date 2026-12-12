using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class NotificationListTests
{
    // "Ahora" fijo, con desfase de -03:00 (el de Buenos Aires): las horas relativas no dependen de la zona de la máquina.
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 15, 0, 0, TimeSpan.FromHours(-3));

    private static NotificationItem Item(uint id, string appId, string appName, DateTimeOffset time, string title = "T", string body = "")
        => new(id, appId, appName, title, body, time);

    // ---- Agrupación ----

    [Fact]
    public void Group_collects_by_app_and_orders_groups_and_items_by_newest()
    {
        var items = new[]
        {
            Item(1, "app.a", "A", Now.AddMinutes(-30)),
            Item(2, "app.b", "B", Now.AddMinutes(-5)),
            Item(3, "app.a", "A", Now.AddMinutes(-10)),
            Item(4, "app.c", "C", Now.AddMinutes(-60)),
        };

        IReadOnlyList<NotificationGroup> groups = NotificationListText.Group(items);

        groups.Select(g => g.AppId).Should().Equal("app.b", "app.a", "app.c");
        groups[1].Items.Select(i => i.Id).Should().Equal(3u, 1u); // la más nueva primero
        groups[1].Newest.Should().Be(Now.AddMinutes(-10));
        groups[1].AppName.Should().Be("A");
    }

    [Fact]
    public void Group_orders_a_group_by_its_newest_item_even_if_older_items_come_first()
    {
        var items = new[]
        {
            Item(1, "app.a", "A", Now.AddHours(-5)),
            Item(2, "app.b", "B", Now.AddHours(-2)),
            Item(3, "app.a", "A", Now.AddMinutes(-1)),
        };

        NotificationListText.Group(items).Select(g => g.AppId).Should().Equal("app.a", "app.b");
    }

    [Fact]
    public void Group_breaks_time_ties_by_id_and_by_key_so_the_order_is_stable()
    {
        var items = new[]
        {
            Item(1, "app.b", "B", Now),
            Item(2, "app.a", "A", Now),
            Item(3, "app.a", "A", Now),
        };

        IReadOnlyList<NotificationGroup> groups = NotificationListText.Group(items);

        groups.Select(g => g.AppId).Should().Equal("app.a", "app.b"); // misma hora: por clave
        groups[0].Items.Select(i => i.Id).Should().Equal(3u, 2u);     // misma hora: el id mayor primero
    }

    [Fact]
    public void Group_ignores_case_of_the_app_id_and_falls_back_to_the_name_without_it()
    {
        var items = new[]
        {
            Item(1, "App.A", "A", Now.AddMinutes(-3)),
            Item(2, "app.a", "A", Now.AddMinutes(-2)),
            Item(3, "", "Sin id", Now.AddMinutes(-9)),
            Item(4, "", "sin ID", Now.AddMinutes(-8)),
            Item(5, "", "", Now.AddMinutes(-20)),
            Item(6, "  ", "", Now.AddMinutes(-21)),
        };

        IReadOnlyList<NotificationGroup> groups = NotificationListText.Group(items);

        groups.Should().HaveCount(3);
        groups[0].Items.Should().HaveCount(2);                  // app.a / App.A juntas
        groups[1].Items.Select(i => i.Id).Should().Equal(4u, 3u); // por nombre, sin distinguir mayúsculas
        groups[1].AppId.Should().BeEmpty();
        groups[2].Items.Should().HaveCount(2);                  // sin id ni nombre: un grupo "sin app"
    }

    [Fact]
    public void Group_of_nothing_is_empty_and_skips_null_items()
    {
        NotificationListText.Group([]).Should().BeEmpty();
        NotificationListText.Group([null, Item(1, "a", "A", Now), null]).Should().ContainSingle();
    }

    [Fact]
    public void Group_takes_the_first_non_empty_name_of_the_group()
    {
        var items = new[]
        {
            Item(1, "app.a", "", Now.AddMinutes(-1)),
            Item(2, "app.a", "  Mi app ", Now.AddMinutes(-2)),
        };

        NotificationListText.Group(items).Single().AppName.Should().Be("Mi app");
    }

    // ---- Textos ----

    [Fact]
    public void Clean_trims_and_drops_blank_lines()
    {
        NotificationListText.Clean(null).Should().BeEmpty();
        NotificationListText.Clean("   ").Should().BeEmpty();
        NotificationListText.Clean("  hola  ").Should().Be("hola");
        NotificationListText.Clean("uno\r\n\r\n  dos \r tres\n").Should().Be("uno\ndos\ntres");
    }

    [Fact]
    public void Display_title_falls_back_to_app_name_then_app_id()
    {
        NotificationListText.DisplayTitle(Item(1, "id", "App", Now, title: "  Hola  ")).Should().Be("Hola");
        NotificationListText.DisplayTitle(Item(1, "id", "App", Now, title: "   ")).Should().Be("App");
        NotificationListText.DisplayTitle(Item(1, "id", " App ", Now, title: "")).Should().Be("App");
        NotificationListText.DisplayTitle(Item(1, "id", "", Now, title: "")).Should().Be("id");
        NotificationListText.DisplayTitle(Item(1, "", "", Now, title: "")).Should().BeEmpty();
        NotificationListText.DisplayTitle(Item(1, "id", "App", Now, title: "uno\ndos")).Should().Be("uno dos"); // una sola línea
    }

    [Fact]
    public void Display_body_is_cleaned()
    {
        NotificationListText.DisplayBody(Item(1, "a", "A", Now, body: "  línea 1 \n\n línea 2  ")).Should().Be("línea 1\nlínea 2");
        NotificationListText.DisplayBody(Item(1, "a", "A", Now, body: "")).Should().BeEmpty();
    }

    [Fact]
    public void App_label_uses_name_then_id_then_other()
    {
        NotificationListText.AppLabel(new NotificationGroup("k", "id", "Nombre", []), Lang.Es).Should().Be("Nombre");
        NotificationListText.AppLabel(new NotificationGroup("k", "id", "", []), Lang.Es).Should().Be("id");
        NotificationListText.AppLabel(new NotificationGroup("", "", "", []), Lang.Es).Should().Be("Otras");
        NotificationListText.AppLabel(new NotificationGroup("", "", "", []), Lang.En).Should().Be("Other");
    }

    // ---- Hora relativa ----

    [Theory]
    [InlineData(0, "ahora", "now")]
    [InlineData(-30, "ahora", "now")]     // 30 s antes
    [InlineData(20, "ahora", "now")]      // un reloj adelantado: en el futuro también es "ahora"
    public void Relative_time_is_now_under_a_minute(int secondsOffset, string es, string en)
    {
        DateTimeOffset time = Now.AddSeconds(secondsOffset);
        NotificationListText.RelativeTime(time, Now, Lang.Es).Should().Be(es);
        NotificationListText.RelativeTime(time, Now, Lang.En).Should().Be(en);
    }

    [Fact]
    public void Relative_time_counts_minutes_up_to_an_hour()
    {
        NotificationListText.RelativeTime(Now.AddSeconds(-60), Now, Lang.Es).Should().Be("hace 1 min");
        NotificationListText.RelativeTime(Now.AddMinutes(-5), Now, Lang.Es).Should().Be("hace 5 min");
        NotificationListText.RelativeTime(Now.AddMinutes(-5), Now, Lang.En).Should().Be("5 min ago");
        NotificationListText.RelativeTime(Now.AddMinutes(-59).AddSeconds(-30), Now, Lang.Es).Should().Be("hace 59 min");
    }

    [Fact]
    public void Relative_time_shows_the_clock_for_today_and_yesterday_as_a_word()
    {
        NotificationListText.RelativeTime(Now.AddMinutes(-60), Now, Lang.Es).Should().Be("14:00");
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 11, 9, 5, 0, Now.Offset), Now, Lang.En).Should().Be("09:05");
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 10, 23, 59, 0, Now.Offset), Now, Lang.Es).Should().Be("ayer");
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 10, 8, 0, 0, Now.Offset), Now, Lang.En).Should().Be("yesterday");
    }

    [Fact]
    public void Relative_time_compares_days_in_the_offset_of_now_not_the_offset_of_the_item()
    {
        var nowLate = new DateTimeOffset(2026, 12, 11, 23, 50, 0, TimeSpan.FromHours(-3));
        // 01:30 UTC del 11 = 22:30 del 10 en -03:00: ayer (en UTC sería "hoy").
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 11, 1, 30, 0, TimeSpan.Zero), nowLate, Lang.Es).Should().Be("ayer");
        // 23:30 UTC del 11 = 20:30 del 11 en -03:00: hoy, con la hora del desfase de "ahora".
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 11, 23, 30, 0, TimeSpan.Zero), nowLate, Lang.Es).Should().Be("20:30");
    }

    [Fact]
    public void Relative_time_crossing_midnight_under_an_hour_still_counts_minutes()
    {
        var now = new DateTimeOffset(2026, 12, 11, 0, 10, 0, Now.Offset);
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 10, 23, 50, 0, Now.Offset), now, Lang.Es).Should().Be("hace 20 min");
    }

    [Fact]
    public void Relative_time_uses_a_short_date_for_older_ones_with_the_year_only_if_different()
    {
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 9, 10, 0, 0, Now.Offset), Now, Lang.Es).Should().Be("9 dic");
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 12, 9, 10, 0, 0, Now.Offset), Now, Lang.En).Should().Be("Dec 9");
        NotificationListText.RelativeTime(new DateTimeOffset(2026, 1, 2, 10, 0, 0, Now.Offset), Now, Lang.Es).Should().Be("2 ene");
        NotificationListText.RelativeTime(new DateTimeOffset(2025, 12, 31, 10, 0, 0, Now.Offset), Now, Lang.En).Should().Be("Dec 31 2025");
        NotificationListText.RelativeTime(new DateTimeOffset(2025, 4, 3, 10, 0, 0, Now.Offset), Now, Lang.Es).Should().Be("3 abr 2025");
    }

    // ---- Etiquetas ----

    [Fact]
    public void Labels_exist_in_both_languages_and_differ()
    {
        Func<Lang, string>[] labels =
        [
            NotificationListText.Title, NotificationListText.ClearAll, NotificationListText.ClearApp, NotificationListText.Dismiss,
            NotificationListText.Empty, NotificationListText.DeniedMessage, NotificationListText.OpenPrivacy, NotificationListText.UnavailableMessage,
            NotificationListText.OpenWindowsCenter, NotificationListText.WindowsCenter, NotificationListText.DoNotDisturb,
        ];
        foreach (Func<Lang, string> label in labels)
        {
            label(Lang.Es).Should().NotBeNullOrWhiteSpace();
            label(Lang.En).Should().NotBeNullOrWhiteSpace().And.NotBe(label(Lang.Es));
        }
        NotificationListText.Empty(Lang.Es).Should().Be("No hay notificaciones nuevas");
        NotificationListText.Empty(Lang.En).Should().Be("No new notifications");
        NotificationListText.PrivacyUri.Should().Be("ms-settings:privacy-notifications");
    }

    // ---- Widget ----

    [Fact]
    public void Notification_center_widget_is_registered_next_to_the_windows_one_with_its_own_names()
    {
        WidgetTypes.NotificationCenter.Should().Be("notifcenter");
        WidgetTypes.IsKnown("notifcenter").Should().BeTrue();
        WidgetTypes.All.Should().Contain(WidgetTypes.NotificationCenter);
        WidgetTypes.IsRepeatable(WidgetTypes.NotificationCenter).Should().BeFalse();
        WidgetCatalog.HasPanel(WidgetTypes.NotificationCenter).Should().BeTrue();
        WidgetCatalog.HasPanel(WidgetTypes.Notifications).Should().BeFalse(); // el de Windows abre el centro de Windows: sin panel propio
        WidgetCatalog.Glyph(WidgetTypes.NotificationCenter).Should().Be(WidgetCatalog.Glyph(WidgetTypes.Notifications)).And.Be(NotificationText.CatalogGlyph);
        BarPreviewLayout.ApproxWidth(WidgetTypes.NotificationCenter, 48).Should().BeGreaterThan(0);

        var before = L.Current;
        try
        {
            L.Set(Lang.Es);
            WidgetCatalog.Name(WidgetTypes.Notifications).Should().Be("Notificaciones de Windows");
            WidgetCatalog.Name(WidgetTypes.NotificationCenter).Should().Be("Notificaciones");
            L.Set(Lang.En);
            WidgetCatalog.Name(WidgetTypes.Notifications).Should().Be("Windows notifications");
            WidgetCatalog.Name(WidgetTypes.NotificationCenter).Should().Be("Notifications");
        }
        finally { L.Set(before); }
    }

    [Fact]
    public void Only_one_notification_center_per_zone()
    {
        var zones = new ZeroBar.Core.Settings.ZoneSettings
        {
            Right =
            [
                new() { Id = "a", Type = WidgetTypes.NotificationCenter },
                new() { Id = "b", Type = WidgetTypes.NotificationCenter },
                new() { Id = "c", Type = WidgetTypes.Notifications },
            ],
        };

        ZoneLayout.Normalize(zones).Right.Select(w => w.Type).Should().Equal(WidgetTypes.NotificationCenter, WidgetTypes.Notifications);
    }
}
