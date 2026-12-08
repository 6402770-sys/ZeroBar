using System.Text;
using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Settings;

namespace ZeroBar.Core.Tests;

/// <summary>T17h: el widget Grupo (cápsula con widgets adentro, un solo nivel). Modelo de zonas, serialización y vista previa.</summary>
public sealed class GroupTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ZeroBarTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public GroupTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static WidgetInstance W(string id, string type, params WidgetInstance[] children) =>
        new() { Id = id, Type = type, Children = children };

    private static WidgetInstance G(string id, params WidgetInstance[] children) => W(id, WidgetTypes.Group, children);

    private static IEnumerable<string> Ids(IReadOnlyList<WidgetInstance> list) => list.Select(w => w.Id);

    private static ZoneSettings Zones(IReadOnlyList<WidgetInstance>? left = null, IReadOnlyList<WidgetInstance>? center = null,
        IReadOnlyList<WidgetInstance>? right = null) =>
        new() { Left = left ?? [], Center = center ?? [], Right = right ?? [] };

    // ---- Catálogo y tipo ----

    [Fact]
    public void Group_is_a_known_repeatable_type_before_spacer_with_name_and_glyph()
    {
        WidgetTypes.IsKnown("group").Should().BeTrue();
        WidgetTypes.IsRepeatable(WidgetTypes.Group).Should().BeTrue();
        WidgetTypes.All.ToList().IndexOf(WidgetTypes.Group).Should().Be(WidgetTypes.All.ToList().IndexOf(WidgetTypes.Spacer) - 1);
        WidgetCatalog.Name(WidgetTypes.Group).Should().NotBe("group").And.NotBeEmpty();
        WidgetCatalog.Glyph(WidgetTypes.Group).Should().NotBeEmpty();
    }

    // ---- Serialización ----

    [Fact]
    public void Old_settings_json_without_children_loads_with_empty_children()
    {
        File.WriteAllText(FilePath, """
            { "version": 1, "zones": { "left": [ { "id": "clock", "type": "clock", "settings": { "date": "Hidden" } } ], "center": [], "right": [] } }
            """, new UTF8Encoding(false));

        var s = new SettingsStore(FilePath).Load();

        s.Zones.Left.Should().ContainSingle().Which.Id.Should().Be("clock");
        s.Zones.Left[0].Children.Should().BeEmpty();
        s.Zones.Left[0].Settings.Should().ContainKey("date");
    }

    [Fact]
    public void Group_with_children_round_trips_through_save_and_load()
    {
        var store = new SettingsStore(FilePath);
        var zones = Zones(right: [G("group", W("clock", WidgetTypes.Clock), W("volume", WidgetTypes.Volume)), W("tray", WidgetTypes.Tray)]);

        var saved = store.Update(s => s with { Zones = zones });
        File.ReadAllText(FilePath).Should().Contain("\"children\"");

        var reloaded = new SettingsStore(FilePath).Load();
        var group = reloaded.Zones.Right[0];
        group.Type.Should().Be("group");
        Ids(group.Children).Should().Equal("clock", "volume");
        Ids(reloaded.Zones.Right).Should().Equal("group", "tray");
        ZoneLayout.SameWidgets(reloaded.Zones.Right, saved.Zones.Right).Should().BeTrue();
    }

    [Fact]
    public void Null_children_in_json_load_as_empty()
    {
        File.WriteAllText(FilePath, """
            { "zones": { "left": [ { "id": "g", "type": "group", "children": null } ], "center": [], "right": [] } }
            """, new UTF8Encoding(false));

        var s = new SettingsStore(FilePath).Load();

        s.Zones.Left.Should().ContainSingle().Which.Children.Should().BeEmpty();
    }

    // ---- Normalize ----

    [Fact]
    public void Normalize_keeps_children_only_in_groups_and_keeps_empty_groups()
    {
        var z = Zones(left: [W("clock", WidgetTypes.Clock, W("x", WidgetTypes.Volume)), G("empty")],
            right: [G("g", W("v", WidgetTypes.Volume))]);

        var n = ZoneLayout.Normalize(z);

        n.Left[0].Type.Should().Be("clock");
        n.Left[0].Children.Should().BeEmpty();
        n.Left[1].Type.Should().Be("group");
        n.Left[1].Children.Should().BeEmpty();
        Ids(n.Right[0].Children).Should().Equal("v");
    }

    [Fact]
    public void Normalize_flattens_a_group_inside_a_group_in_place()
    {
        var z = Zones(center: [G("outer", W("a", WidgetTypes.Clock), G("inner", W("b", WidgetTypes.Volume), G("deep", W("c", WidgetTypes.Network))), W("d", WidgetTypes.Battery))]);

        var n = ZoneLayout.Normalize(z);

        n.Center.Should().ContainSingle();
        Ids(n.Center[0].Children).Should().Equal("a", "b", "c", "d");
        n.Center[0].Children.Should().OnlyContain(c => c.Type != "group" && c.Children.Count == 0);
    }

    [Fact]
    public void Normalize_lifts_tasks_out_of_a_group_right_after_it()
    {
        var z = Zones(center: [W("start", WidgetTypes.Start), G("g", W("clock", WidgetTypes.Clock), W("tasks", WidgetTypes.Tasks), W("vol", WidgetTypes.Volume)), W("tray", WidgetTypes.Tray)]);

        var n = ZoneLayout.Normalize(z);

        Ids(n.Center).Should().Equal("start", "g", "tasks", "tray");
        Ids(n.Center[1].Children).Should().Equal("clock", "vol");
    }

    [Fact]
    public void Normalize_lifts_tasks_from_a_nested_group_too()
    {
        var z = Zones(center: [G("g", G("inner", W("tasks", WidgetTypes.Tasks)))]);

        var n = ZoneLayout.Normalize(z);

        Ids(n.Center).Should().Equal("g", "tasks");
        n.Center[0].Children.Should().BeEmpty();
    }

    [Fact]
    public void Normalize_drops_unknown_types_inside_a_group()
    {
        var z = Zones(left: [G("g", W("a", "hologram"), W("b", WidgetTypes.Clock), null!)]);

        var n = ZoneLayout.Normalize(z);

        Ids(n.Left[0].Children).Should().Equal("b");
    }

    [Fact]
    public void Normalize_deduplicates_non_repeatable_types_across_a_zone_including_groups()
    {
        var z = Zones(
            left: [W("c1", WidgetTypes.Clock), G("g", W("c2", WidgetTypes.Clock), W("v", WidgetTypes.Volume)), W("v2", WidgetTypes.Volume)],
            right: [G("g2", W("c3", WidgetTypes.Clock), W("sp1", WidgetTypes.Spacer), W("sp2", WidgetTypes.Spacer))]);

        var n = ZoneLayout.Normalize(z);

        Ids(n.Left).Should().Equal("c1", "g");
        Ids(n.Left[1].Children).Should().Equal("v");
        Ids(n.Right[0].Children).Should().Equal(new[] { "c3", "sp1", "sp2" }, "otra zona: el reloj va; los espaciadores se repiten");
    }

    [Fact]
    public void Normalize_makes_ids_unique_across_the_whole_bar_including_children()
    {
        var z = Zones(left: [G("x", W("x", WidgetTypes.Clock), W("", WidgetTypes.Volume))], right: [W("x", WidgetTypes.Tray), G("", W("x", WidgetTypes.Network))]);

        var n = ZoneLayout.Normalize(z);

        var ids = ZoneLayout.Flatten(n).Select(w => w.Id).ToList();
        ids.Should().OnlyHaveUniqueItems().And.NotContain("");
        ids.Should().HaveCount(6);
    }

    [Fact]
    public void Normalize_is_idempotent_for_groups()
    {
        var z = ZoneLayout.Normalize(Zones(center: [G("g", W("tasks", WidgetTypes.Tasks), W("a", WidgetTypes.Clock))]));

        var again = ZoneLayout.Normalize(z);

        ZoneLayout.SameWidgets(again.Center, z.Center).Should().BeTrue();
        ZoneLayout.SameWidgets(again.Left, z.Left).Should().BeTrue();
    }

    // ---- Helpers de lectura ----

    [Fact]
    public void Flatten_lists_groups_then_their_children_in_order()
    {
        var z = Zones(left: [W("a", WidgetTypes.Start), G("g", W("b", WidgetTypes.Clock), W("c", WidgetTypes.Volume))], right: [W("d", WidgetTypes.Tray)]);

        ZoneLayout.Flatten(z).Select(w => w.Id).Should().Equal("a", "g", "b", "c", "d");
    }

    [Fact]
    public void IsPresent_and_CanAdd_see_inside_groups()
    {
        var z = Zones(left: [G("g", W("c", WidgetTypes.Clock))]);

        ZoneLayout.IsPresent(z, WidgetTypes.Clock).Should().BeTrue();
        ZoneLayout.CanAdd(z, BarZone.Left, WidgetTypes.Clock).Should().BeFalse();
        ZoneLayout.CanAdd(z, BarZone.Right, WidgetTypes.Clock).Should().BeTrue("otra zona");
        ZoneLayout.CanAdd(z, BarZone.Left, WidgetTypes.Group).Should().BeTrue("los grupos se repiten");
        ZoneLayout.Add(z, BarZone.Left, WidgetTypes.Clock).Should().BeSameAs(z);
    }

    [Fact]
    public void Add_generates_ids_unique_against_children()
    {
        var z = Zones(left: [G("g", W("spacer", WidgetTypes.Spacer))]);

        var added = ZoneLayout.Add(z, BarZone.Right, WidgetTypes.Spacer);

        added.Right.Should().ContainSingle().Which.Id.Should().Be("spacer-2");
    }

    // ---- Remove (desagrupar) ----

    [Fact]
    public void Remove_a_child_takes_it_out_of_its_group()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume))]);

        var r = ZoneLayout.Remove(z, "a");

        Ids(r.Left[0].Children).Should().Equal("b");
        ZoneLayout.IsPresent(r, WidgetTypes.Clock).Should().BeFalse();
    }

    [Fact]
    public void Remove_a_group_moves_its_children_into_the_zone_at_its_position()
    {
        var z = Zones(center: [W("s", WidgetTypes.Start), G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume)), W("t", WidgetTypes.Tray)]);

        var r = ZoneLayout.Remove(z, "g");

        Ids(r.Center).Should().Equal("s", "a", "b", "t");
        r.Center.Should().OnlyContain(w => w.Children.Count == 0);
    }

    [Fact]
    public void Remove_an_empty_group_just_removes_it()
    {
        ZoneLayout.Remove(Zones(left: [G("g")]), "g").Left.Should().BeEmpty();
    }

    [Fact]
    public void Remove_unknown_id_returns_the_same_instance_of_each_zone()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock))]);

        ZoneLayout.Remove(z, "nope").Should().BeSameAs(z);
    }

    // ---- SetWidgetSetting ----

    [Fact]
    public void SetWidgetSetting_reaches_a_nested_widget_and_only_it()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume))]);

        var r = ZoneLayout.SetWidgetSetting(z, "b", "k", "v");

        r.Left[0].Children[1].Settings.Should().Contain("k", "v");
        r.Left[0].Children[0].Settings.Should().BeEmpty();
        ZoneLayout.SetWidgetSetting(r, "b", "k", "v").Should().BeSameAs(r, "mismo valor: sin cambios");
        ZoneLayout.SetWidgetSetting(r, "b", "k", null).Left[0].Children[1].Settings.Should().BeEmpty();
        ZoneLayout.SetWidgetSetting(z, "zzz", "k", "v").Should().BeSameAs(z);
    }

    // ---- Move / MoveToSlot ----

    [Fact]
    public void Move_a_nested_widget_to_a_zone_takes_it_out_of_its_group()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume))], right: [W("t", WidgetTypes.Tray)]);

        var r = ZoneLayout.Move(z, "a", BarZone.Right, 0);

        Ids(r.Left[0].Children).Should().Equal("b");
        Ids(r.Right).Should().Equal("a", "t");
    }

    [Fact]
    public void MoveToSlot_a_nested_widget_into_its_own_zone_leaves_the_group()
    {
        var z = Zones(left: [W("s", WidgetTypes.Start), G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume))]);

        var r = ZoneLayout.MoveToSlot(z, "b", BarZone.Left, 0);

        Ids(r.Left).Should().Equal("b", "s", "g");
        Ids(r.Left[2].Children).Should().Equal("a");
    }

    [Fact]
    public void Move_a_nested_widget_refuses_when_the_target_zone_already_has_that_type()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock))], right: [W("c2", WidgetTypes.Clock)]);

        ZoneLayout.Move(z, "a", BarZone.Right, 0).Should().BeSameAs(z);
    }

    [Fact]
    public void Move_a_group_carries_its_children_and_checks_their_types_in_the_target_zone()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock))], right: [W("c2", WidgetTypes.Clock)], center: [W("t", WidgetTypes.Tray)]);

        ZoneLayout.Move(z, "g", BarZone.Right, 0).Should().BeSameAs(z, "el reloj de adentro ya está en la derecha");

        var moved = ZoneLayout.Move(z, "g", BarZone.Center, 1);
        Ids(moved.Center).Should().Equal("t", "g");
        Ids(moved.Center[1].Children).Should().Equal("a");
        moved.Left.Should().BeEmpty();
    }

    // ---- MoveIntoGroup / AddToGroup ----

    [Fact]
    public void MoveIntoGroup_moves_a_zone_widget_into_the_group_at_the_index()
    {
        var z = Zones(left: [W("s", WidgetTypes.Start), G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume))]);

        var r = ZoneLayout.MoveIntoGroup(z, "s", "g", 1);

        Ids(r.Left).Should().Equal("g");
        Ids(r.Left[0].Children).Should().Equal("a", "s", "b");
    }

    [Fact]
    public void MoveIntoGroup_from_another_group_or_zone_and_reordering_within_the_group()
    {
        var z = Zones(left: [G("g1", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume)), G("g2")], right: [W("t", WidgetTypes.Tray)]);

        var fromGroup = ZoneLayout.MoveIntoGroup(z, "a", "g2", 0);
        Ids(fromGroup.Left[0].Children).Should().Equal("b");
        Ids(fromGroup.Left[1].Children).Should().Equal("a");

        var fromZone = ZoneLayout.MoveIntoGroup(z, "t", "g2", 0);
        fromZone.Right.Should().BeEmpty();
        Ids(fromZone.Left[1].Children).Should().Equal("t");

        var reorder = ZoneLayout.MoveIntoGroup(z, "a", "g1", 1);
        Ids(reorder.Left[0].Children).Should().Equal("b", "a");
    }

    [Fact]
    public void MoveIntoGroupToSlot_counts_the_slot_before_removing_the_widget()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock), W("b", WidgetTypes.Volume), W("c", WidgetTypes.Network))]);

        Ids(ZoneLayout.MoveIntoGroupToSlot(z, "a", "g", 3).Left[0].Children).Should().Equal("b", "c", "a");
        Ids(ZoneLayout.MoveIntoGroupToSlot(z, "a", "g", 1).Left[0].Children).Should().Equal("a", "b", "c");
        Ids(ZoneLayout.MoveIntoGroupToSlot(z, "c", "g", 0).Left[0].Children).Should().Equal("c", "a", "b");
    }

    [Fact]
    public void MoveIntoGroup_refuses_invalid_requests()
    {
        var z = Zones(left: [G("g1", W("a", WidgetTypes.Clock)), G("g2"), W("t", WidgetTypes.Tasks), W("v", WidgetTypes.Volume)],
            right: [W("c2", WidgetTypes.Clock), W("v2", WidgetTypes.Volume)]);

        ZoneLayout.MoveIntoGroup(z, "g1", "g2", 0).Should().BeSameAs(z, "un grupo en un grupo");
        ZoneLayout.MoveIntoGroup(z, "g1", "g1", 0).Should().BeSameAs(z, "un grupo en sí mismo");
        ZoneLayout.MoveIntoGroup(z, "t", "g2", 0).Should().BeSameAs(z, "tasks no entra en grupos");
        ZoneLayout.MoveIntoGroup(z, "v", "t", 0).Should().BeSameAs(z, "el destino no es un grupo");
        ZoneLayout.MoveIntoGroup(z, "v", "nope", 0).Should().BeSameAs(z);
        ZoneLayout.MoveIntoGroup(z, "nope", "g2", 0).Should().BeSameAs(z);
        ZoneLayout.MoveIntoGroup(z, "c2", "g1", 0).Should().BeSameAs(z, "la zona del grupo ya tiene un reloj");
    }

    [Fact]
    public void AddToGroup_adds_with_a_fresh_id_and_refuses_invalid_requests()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock)), W("v", WidgetTypes.Volume), W("t", WidgetTypes.Tray)], right: [G("g2")]);

        var r = ZoneLayout.AddToGroup(z, "g", WidgetTypes.Spacer, 0);
        Ids(r.Left[0].Children).Should().Equal("spacer", "a");
        Ids(ZoneLayout.AddToGroup(r, "g", WidgetTypes.Spacer).Left[0].Children).Should().Equal("spacer", "a", "spacer-2");
        Ids(ZoneLayout.AddToGroup(z, "g2", WidgetTypes.Clock).Right[0].Children).Should().Equal(new[] { "clock" }, "el reloj de la izquierda no cuenta en la derecha");

        ZoneLayout.AddToGroup(z, "g", WidgetTypes.Clock).Should().BeSameAs(z, "ya hay uno en la zona (en el grupo)");
        ZoneLayout.AddToGroup(z, "g", WidgetTypes.Volume).Should().BeSameAs(z, "ya hay uno en la zona (fuera del grupo)");
        ZoneLayout.AddToGroup(z, "g", WidgetTypes.Tasks).Should().BeSameAs(z);
        ZoneLayout.AddToGroup(z, "g", WidgetTypes.Group).Should().BeSameAs(z);
        ZoneLayout.AddToGroup(z, "g", "hologram").Should().BeSameAs(z);
        ZoneLayout.AddToGroup(z, "t", WidgetTypes.Spacer).Should().BeSameAs(z, "t no es un grupo");
        ZoneLayout.AddToGroup(z, "nope", WidgetTypes.Spacer).Should().BeSameAs(z);
    }

    [Fact]
    public void CanAddToGroup_mirrors_AddToGroup()
    {
        var z = Zones(left: [G("g", W("a", WidgetTypes.Clock)), W("t", WidgetTypes.Tray)]);

        ZoneLayout.CanAddToGroup(z, "g", WidgetTypes.Spacer).Should().BeTrue();
        ZoneLayout.CanAddToGroup(z, "g", WidgetTypes.Clock).Should().BeFalse();
        ZoneLayout.CanAddToGroup(z, "g", WidgetTypes.Tasks).Should().BeFalse();
        ZoneLayout.CanAddToGroup(z, "g", WidgetTypes.Group).Should().BeFalse();
        ZoneLayout.CanAddToGroup(z, "t", WidgetTypes.Spacer).Should().BeFalse();
        ZoneLayout.CanAddToGroup(z, "zz", WidgetTypes.Spacer).Should().BeFalse();
    }

    // ---- SameWidgets ----

    [Fact]
    public void SameWidgets_compares_children_by_content()
    {
        var a = new[] { G("g", W("x", WidgetTypes.Clock)) };
        var same = new[] { G("g", W("x", WidgetTypes.Clock)) };
        var otherOrder = new[] { G("g", W("y", WidgetTypes.Volume), W("x", WidgetTypes.Clock)) };
        var withSetting = new[] { G("g", W("x", WidgetTypes.Clock) with { Settings = new Dictionary<string, string> { ["k"] = "v" } }) };

        ZoneLayout.SameWidgets(a, same).Should().BeTrue();
        ZoneLayout.SameWidgets(a, otherOrder).Should().BeFalse();
        ZoneLayout.SameWidgets(a, withSetting).Should().BeFalse("cambió un ajuste de un hijo");
        ZoneLayout.SameWidgets(a, new[] { G("g") }).Should().BeFalse("cambió el contenido del grupo");
    }

    // ---- Vista previa ----

    [Fact]
    public void Preview_group_shows_children_inline_with_4px_padding_each_side_and_empty_group_adds_nothing()
    {
        var monitor = new PixelRect(0, 0, 1920, 1080);
        var appearance = new AppearanceSettings { Mode = BarMode.Islands, Height = 44 };

        BarPreview Compute(ZoneSettings z) => BarPreviewLayout.Compute(monitor, 1.0, appearance, z, previewScale: 1);

        var plain = Compute(Zones(left: [W("a", WidgetTypes.Volume), W("b", WidgetTypes.Network)]));
        var grouped = Compute(Zones(left: [G("g", W("a", WidgetTypes.Volume), W("b", WidgetTypes.Network))]));
        var emptyGroup = Compute(Zones(left: [G("g"), W("a", WidgetTypes.Volume), W("b", WidgetTypes.Network)]));

        grouped.Markers.Select(m => m.Type).Should().Equal(plain.Markers.Select(m => m.Type));
        grouped.Markers[0].Rect.X.Should().BeApproximately(plain.Markers[0].Rect.X + 4, 0.001, "relleno de 4 px antes del primero");
        grouped.Markers[1].Rect.X.Should().BeApproximately(plain.Markers[1].Rect.X + 4, 0.001, "los hijos van en línea, sin huecos");
        emptyGroup.Markers.Select(m => m.Rect).Should().Equal(plain.Markers.Select(m => m.Rect), "un grupo vacío no aporta nada");
    }

    [Fact]
    public void Preview_group_widens_the_zone_by_8px()
    {
        var monitor = new PixelRect(0, 0, 1920, 1080);
        var appearance = new AppearanceSettings { Mode = BarMode.Islands, Height = 44 };

        double Width(ZoneSettings z) => BarPreviewLayout.Compute(monitor, 1.0, appearance, z, 1).Surfaces[0].Rect.Width;

        double plain = Width(Zones(left: [W("a", WidgetTypes.Volume)]));
        double grouped = Width(Zones(left: [G("g", W("a", WidgetTypes.Volume))]));
        double empty = Width(Zones(left: [G("g"), W("a", WidgetTypes.Volume)]));

        (grouped - plain).Should().BeApproximately(8, 0.001);
        empty.Should().BeApproximately(plain, 0.001);
    }
}
