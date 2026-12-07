using System.Text;
using FluentAssertions;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;

namespace ZeroBar.Core.Tests;

public class NotesDocumentTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 14, 5, 0, TimeSpan.Zero);

    private static NotesDocument Doc(params string[] todos)
    {
        NotesDocument d = NotesDocument.Empty;
        for (int i = 0; i < todos.Length; i++) d = d.AddTodo(todos[i], T0.AddMinutes(i), $"t{i}");
        return d;
    }

    [Fact]
    public void AddTodo_trims_and_ignores_empty()
    {
        NotesDocument d = NotesDocument.Empty.AddTodo("  leche  ", T0, "a");
        d.Todos.Should().ContainSingle().Which.Should().Be(new TodoItem("a", "leche", false, T0));
        d.AddTodo("   ", T0, "b").Should().BeSameAs(d);
        d.AddTodo("", T0, "b").Should().BeSameAs(d);
    }

    [Fact]
    public void Text_is_truncated_to_the_limits()
    {
        NotesDocument d = NotesDocument.Empty.AddTodo(new string('x', 900), T0, "a").AddNote(new string('y', 9000), T0, "n");
        d.Todos[0].Text.Should().HaveLength(500);
        d.Notes[0].Text.Should().HaveLength(4000);
    }

    [Fact]
    public void Toggle_remove_and_clear_done()
    {
        NotesDocument d = Doc("a", "b", "c").ToggleTodo("t0").ToggleTodo("t2");
        d.PendingCount.Should().Be(1);
        d.ToggleTodo("t0").PendingCount.Should().Be(2);
        d.ToggleTodo("nope").Should().BeSameAs(d);
        d.RemoveTodo("t1").Todos.Select(t => t.Id).Should().Equal("t0", "t2");
        d.RemoveTodo("nope").Should().BeSameAs(d);
        d.ClearDone().Todos.Select(t => t.Id).Should().Equal("t1");
        d.ClearDone().ClearDone().Todos.Should().HaveCount(1);
        Doc("a").ClearDone().Todos.Should().HaveCount(1);
    }

    [Fact]
    public void Notes_add_and_remove()
    {
        NotesDocument d = NotesDocument.Empty.AddNote(" hola\nmundo ", T0, "n1").AddNote("  ", T0, "n2");
        d.Notes.Should().ContainSingle().Which.Text.Should().Be("hola\nmundo");
        d.RemoveNote("n1").Notes.Should().BeEmpty();
        d.RemoveNote("zz").Should().BeSameAs(d);
    }

    [Fact]
    public void Todo_limit_drops_the_oldest_done_one_or_refuses_when_all_pending()
    {
        NotesDocument d = NotesDocument.Empty;
        for (int i = 0; i < 200; i++) d = d.AddTodo($"t{i}", T0.AddMinutes(i), $"id{i}");
        d.AddTodo("extra", T0.AddDays(1), "x").Should().BeSameAs(d);
        NotesDocument done = d.ToggleTodo("id5").ToggleTodo("id9");
        NotesDocument added = done.AddTodo("extra", T0.AddDays(1), "x");
        added.Todos.Should().HaveCount(200);
        added.Todos.Select(t => t.Id).Should().Contain("x").And.NotContain("id5").And.Contain("id9");
    }

    [Fact]
    public void Note_limit_drops_the_oldest_note()
    {
        NotesDocument d = NotesDocument.Empty;
        for (int i = 0; i < 200; i++) d = d.AddNote($"n{i}", T0.AddMinutes(i), $"id{i}");
        NotesDocument added = d.AddNote("extra", T0.AddDays(1), "x");
        added.Notes.Should().HaveCount(200);
        added.Notes.Select(n => n.Id).Should().Contain("x").And.NotContain("id0").And.Contain("id1");
    }

    [Fact]
    public void Ordering_is_pending_first_oldest_first_then_done_and_notes_newest_first()
    {
        NotesDocument d = Doc("a", "b", "c", "d").ToggleTodo("t0").ToggleTodo("t2");
        d.OrderedTodos().Select(t => t.Id).Should().Equal("t1", "t3", "t0", "t2");
        NotesDocument n = NotesDocument.Empty.AddNote("1", T0, "a").AddNote("2", T0.AddMinutes(2), "b").AddNote("3", T0.AddMinutes(1), "c");
        n.OrderedNotes().Select(x => x.Id).Should().Equal("b", "c", "a");
    }
}

public class NotesFileTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 14, 5, 0, TimeSpan.FromHours(-3));

    private static byte[] Bytes(string json) => Encoding.UTF8.GetBytes(json);

    [Fact]
    public void Round_trip_keeps_everything_including_newlines_and_offsets()
    {
        NotesDocument doc = NotesDocument.Empty.AddTodo("leche \"entera\"", T0, "a").AddTodo("pan", T0.AddMinutes(1), "b").ToggleTodo("b")
            .AddNote("línea 1\nlínea 2 ñ 😀", T0.AddHours(1), "n");
        using var ms = new MemoryStream();
        NotesFile.Write(ms, doc);
        NotesDocument back = NotesFile.Read(ms.ToArray());
        back.Todos.Should().Equal(doc.Todos);
        back.Notes.Should().Equal(doc.Notes);
        back.Todos[0].Created.Offset.Should().Be(TimeSpan.FromHours(-3));
        Encoding.UTF8.GetString(ms.ToArray()).Should().Contain("\"version\": 1");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"todos\": 3, \"notes\": {}}")]
    public void Unreadable_file_gives_an_empty_document(string json)
    {
        NotesDocument d = NotesFile.Read(Bytes(json));
        d.Todos.Should().BeEmpty();
        d.Notes.Should().BeEmpty();
    }

    [Fact]
    public void Bad_entries_are_skipped_and_good_ones_kept()
    {
        const string json = """
            { "version": 1,
              "todos": [
                { "id": "a", "text": "ok", "done": true, "created": "2026-12-07T14:05:00-03:00" },
                { "text": "no id", "created": "2026-12-07T14:05:00Z" },
                { "id": "b", "text": "   ", "created": "2026-12-07T14:05:00Z" },
                { "id": "c", "text": "bad date", "created": "mañana" },
                { "id": "a", "text": "dup", "created": "2026-12-07T14:05:00Z" },
                5,
                { "id": "d", "text": "sin done", "created": "2026-12-07T14:06:00Z" }
              ],
              "notes": [ { "id": "n", "text": "nota", "created": "2026-12-07T14:05:00Z" }, { "id": "m" } ] }
            """;
        NotesDocument d = NotesFile.Read(Bytes(json));
        d.Todos.Select(t => (t.Id, t.Done)).Should().Equal(("a", true), ("d", false));
        d.Notes.Should().ContainSingle().Which.Id.Should().Be("n");
    }

    [Fact]
    public void Reader_caps_each_list_and_truncates_text()
    {
        var sb = new StringBuilder("{\"todos\":[");
        for (int i = 0; i < 250; i++) sb.Append(i > 0 ? "," : "").Append($"{{\"id\":\"i{i}\",\"text\":\"{new string('x', 600)}\",\"created\":\"2026-12-07T14:05:00Z\"}}");
        sb.Append("]}");
        NotesDocument d = NotesFile.Read(Bytes(sb.ToString()));
        d.Todos.Should().HaveCount(200);
        d.Todos.Should().OnlyContain(t => t.Text.Length == 500);
    }

    [Fact]
    public void Path_is_notes_json_under_the_app_folder()
    {
        AppPaths.NotesFile.Should().EndWith("notes.json").And.StartWith(AppPaths.Root);
    }
}

public class NotesTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 20, 0, 0, TimeSpan.FromHours(-3));

    [Theory]
    [InlineData(3, "Notas · 3 pendientes")]
    [InlineData(1, "Notas · 1 pendiente")]
    [InlineData(0, "Notas · sin pendientes")]
    public void Tooltip_es(int n, string expected) => NotesText.Tooltip(n, Lang.Es).Should().Be(expected);

    [Theory]
    [InlineData(3, "Notes · 3 to-dos")]
    [InlineData(1, "Notes · 1 to-do")]
    [InlineData(0, "Notes · no to-dos")]
    public void Tooltip_en(int n, string expected) => NotesText.Tooltip(n, Lang.En).Should().Be(expected);

    [Fact]
    public void Tabs_show_the_count_only_when_positive()
    {
        NotesText.TodosTab(3, Lang.Es).Should().Be("Pendientes (3)");
        NotesText.TodosTab(0, Lang.Es).Should().Be("Pendientes");
        NotesText.TodosTab(2, Lang.En).Should().Be("To-dos (2)");
        NotesText.NotesTab(Lang.Es).Should().Be("Notas");
        NotesText.NotesTab(Lang.En).Should().Be("Notes");
    }

    [Fact]
    public void NoteDate_today_this_year_and_other_year()
    {
        var today = new DateTimeOffset(2026, 12, 7, 14, 5, 0, TimeSpan.FromHours(-3));
        var thisYear = new DateTimeOffset(2026, 3, 7, 14, 5, 0, TimeSpan.FromHours(-3));
        var older = new DateTimeOffset(2025, 12, 7, 14, 5, 0, TimeSpan.FromHours(-3));
        NotesText.NoteDate(today, Lang.Es, Now).Should().Be("14:05");
        NotesText.NoteDate(today, Lang.En, Now).Should().Be("2:05 PM");
        NotesText.NoteDate(thisYear, Lang.Es, Now).Should().Be("7 mar 14:05");
        NotesText.NoteDate(thisYear, Lang.En, Now).Should().Be("Mar 7 2:05 PM");
        NotesText.NoteDate(older, Lang.Es, Now).Should().Be("7 dic 2025 14:05");
        NotesText.NoteDate(older, Lang.En, Now).Should().Be("Dec 7 2025 2:05 PM");
    }

    [Fact]
    public void Widget_is_registered()
    {
        WidgetTypes.IsKnown(WidgetTypes.Notes).Should().BeTrue();
        WidgetCatalog.Glyph(WidgetTypes.Notes).Should().Be(NotesText.Glyph);
        WidgetCatalog.Name(WidgetTypes.Notes).Should().NotBe(WidgetTypes.Notes);
        BarPreviewLayout.ApproxWidth(WidgetTypes.Notes, 48).Should().BeGreaterThan(0);
    }
}

public class NotesFileTryReadTests
{
    [Theory]
    [InlineData("{ roto")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    public void Archivo_ilegible_da_false_para_no_pisarlo(string json)
    {
        NotesFile.TryRead(Encoding.UTF8.GetBytes(json), out NotesDocument doc).Should().BeFalse();
        doc.Todos.Should().BeEmpty();
        NotesFile.Read(Encoding.UTF8.GetBytes(json)).Notes.Should().BeEmpty();
    }

    [Fact]
    public void Objeto_valido_aunque_vacio_da_true()
    {
        NotesFile.TryRead(Encoding.UTF8.GetBytes("{\"version\":1}"), out NotesDocument doc).Should().BeTrue();
        doc.PendingCount.Should().Be(0);
    }
}
