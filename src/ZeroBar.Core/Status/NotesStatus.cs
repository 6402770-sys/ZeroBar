using System.Globalization;
using System.Text.Json;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una nota de texto libre (T15d2b).</summary>
public sealed record NoteItem(string Id, string Text, DateTimeOffset Created);

/// <summary>Un pendiente (T15d2b): texto de una línea con casilla.</summary>
public sealed record TodoItem(string Id, string Text, bool Done, DateTimeOffset Created);

/// <summary>
/// Documento de Notas y pendientes (T15d2b), inmutable: cada operación devuelve uno nuevo (o el mismo si no cambia nada). Texto recortado y
/// truncado a <see cref="MaxTodoText"/> / <see cref="MaxNoteText"/>; vacío = no hace nada. Hasta <see cref="MaxItems"/> por lista: al
/// agregar pasado el límite se descarta el pendiente hecho más viejo (o la nota más vieja); si todos los pendientes están sin hacer, se
/// rechaza el nuevo. La lista se guarda en orden de inserción; la vista usa <see cref="OrderedTodos"/> y <see cref="OrderedNotes"/>.
/// </summary>
public sealed record NotesDocument(IReadOnlyList<TodoItem> Todos, IReadOnlyList<NoteItem> Notes)
{
    public const int MaxItems = 200, MaxTodoText = 500, MaxNoteText = 4000;

    public static NotesDocument Empty { get; } = new([], []);

    /// <summary>Pendientes sin hacer.</summary>
    public int PendingCount => Todos.Count(t => !t.Done);

    public NotesDocument AddTodo(string text, DateTimeOffset now, string id)
    {
        string clean = Normalize(text, MaxTodoText);
        if (clean.Length == 0) return this;
        List<TodoItem> list = [.. Todos];
        if (list.Count >= MaxItems)
        {
            int oldest = -1;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Done && (oldest < 0 || list[i].Created < list[oldest].Created)) oldest = i;
            if (oldest < 0) return this; // todos pendientes: se rechaza
            list.RemoveAt(oldest);
        }
        list.Add(new TodoItem(id, clean, false, now));
        return this with { Todos = list };
    }

    public NotesDocument ToggleTodo(string id) =>
        Todos.Any(t => t.Id == id) ? this with { Todos = [.. Todos.Select(t => t.Id == id ? t with { Done = !t.Done } : t)] } : this;

    public NotesDocument RemoveTodo(string id) =>
        Todos.Any(t => t.Id == id) ? this with { Todos = [.. Todos.Where(t => t.Id != id)] } : this;

    /// <summary>Quita todos los pendientes hechos.</summary>
    public NotesDocument ClearDone() => Todos.Any(t => t.Done) ? this with { Todos = [.. Todos.Where(t => !t.Done)] } : this;

    public NotesDocument AddNote(string text, DateTimeOffset now, string id)
    {
        string clean = Normalize(text, MaxNoteText);
        if (clean.Length == 0) return this;
        List<NoteItem> list = [.. Notes];
        if (list.Count >= MaxItems)
        {
            int oldest = 0;
            for (int i = 1; i < list.Count; i++)
                if (list[i].Created < list[oldest].Created) oldest = i;
            list.RemoveAt(oldest);
        }
        list.Add(new NoteItem(id, clean, now));
        return this with { Notes = list };
    }

    public NotesDocument RemoveNote(string id) =>
        Notes.Any(n => n.Id == id) ? this with { Notes = [.. Notes.Where(n => n.Id != id)] } : this;

    /// <summary>Sin hacer primero y hechos después, cada grupo del más viejo al más nuevo.</summary>
    public IReadOnlyList<TodoItem> OrderedTodos() => [.. Todos.OrderBy(t => t.Done).ThenBy(t => t.Created)];

    /// <summary>Las más nuevas primero.</summary>
    public IReadOnlyList<NoteItem> OrderedNotes() => [.. Notes.OrderByDescending(n => n.Created)];

    /// <summary>Texto recortado y truncado a <paramref name="max"/> (sin partir un par sustituto).</summary>
    internal static string Normalize(string? text, int max)
    {
        string t = (text ?? "").Trim();
        if (t.Length <= max) return t;
        if (char.IsHighSurrogate(t[max - 1])) max--;
        return t[..max].TrimEnd();
    }
}

/// <summary>Archivo <c>notes.json</c>: <c>{ "version":1, "todos":[{id,text,done,created}], "notes":[{id,text,created}] }</c>. Lectura tolerante.</summary>
public static class NotesFile
{
    public static void Write(Stream stream, NotesDocument doc)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteNumber("version", 1);
        writer.WriteStartArray("todos");
        foreach (TodoItem t in doc.Todos)
        {
            writer.WriteStartObject();
            writer.WriteString("id", t.Id);
            writer.WriteString("text", t.Text);
            writer.WriteBoolean("done", t.Done);
            writer.WriteString("created", t.Created.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("notes");
        foreach (NoteItem n in doc.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("id", n.Id);
            writer.WriteString("text", n.Text);
            writer.WriteString("created", n.Created.ToString("O", CultureInfo.InvariantCulture));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>El documento guardado. Entradas malas (sin id, texto vacío, fecha ilegible, id repetido) se saltan; archivo ilegible: vacío.</summary>
    public static NotesDocument Read(byte[] bytes) => TryRead(bytes, out NotesDocument doc) ? doc : NotesDocument.Empty;

    /// <summary>
    /// Como <see cref="Read"/>, pero false si el archivo entero es ilegible (JSON roto o la raíz no es un objeto): quien lo lee debe
    /// guardarlo aparte antes de escribir encima, para no perder las notas del usuario.
    /// </summary>
    public static bool TryRead(byte[] bytes, out NotesDocument doc)
    {
        doc = NotesDocument.Empty;
        try
        {
            using JsonDocument json = JsonDocument.Parse(bytes);
            JsonElement root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            HashSet<string> seen = [];
            List<TodoItem> todos = [];
            List<NoteItem> notes = [];
            if (root.TryGetProperty("todos", out JsonElement ta) && ta.ValueKind == JsonValueKind.Array)
                foreach (JsonElement e in ta.EnumerateArray())
                {
                    if (todos.Count >= NotesDocument.MaxItems) break;
                    if (!TryCommon(e, NotesDocument.MaxTodoText, out string id, out string text, out DateTimeOffset created) || !seen.Add(id)) continue;
                    bool done = e.TryGetProperty("done", out JsonElement d) && d.ValueKind == JsonValueKind.True;
                    todos.Add(new TodoItem(id, text, done, created));
                }
            if (root.TryGetProperty("notes", out JsonElement na) && na.ValueKind == JsonValueKind.Array)
                foreach (JsonElement e in na.EnumerateArray())
                {
                    if (notes.Count >= NotesDocument.MaxItems) break;
                    if (!TryCommon(e, NotesDocument.MaxNoteText, out string id, out string text, out DateTimeOffset created) || !seen.Add(id)) continue;
                    notes.Add(new NoteItem(id, text, created));
                }
            doc = new NotesDocument(todos, notes);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return false; }
    }

    private static bool TryCommon(JsonElement e, int max, out string id, out string text, out DateTimeOffset created)
    {
        id = text = "";
        created = default;
        if (e.ValueKind != JsonValueKind.Object) return false;
        if (!e.TryGetProperty("id", out JsonElement i) || i.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(i.GetString())) return false;
        if (!e.TryGetProperty("text", out JsonElement t) || t.ValueKind != JsonValueKind.String) return false;
        if (!e.TryGetProperty("created", out JsonElement c) || c.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(c.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out created)) return false;
        id = i.GetString()!;
        text = NotesDocument.Normalize(t.GetString(), max);
        return text.Length > 0;
    }
}

/// <summary>Textos de Notas y pendientes (puros).</summary>
public static class NotesText
{
    /// <summary>Segoe Fluent Icons: E70B QuickNote (celda y catálogo).</summary>
    public const string Glyph = "";

    private static readonly string[] EsMonths = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
    private static readonly string[] EnMonths = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>"Notas · 3 pendientes" / "Notas · 1 pendiente" / "Notas · sin pendientes" (en: "Notes · 3 to-dos" / "1 to-do" / "no to-dos").</summary>
    public static string Tooltip(int pending, Lang lang) => lang == Lang.En
        ? $"Notes · {(pending <= 0 ? "no to-dos" : pending == 1 ? "1 to-do" : $"{pending} to-dos")}"
        : $"Notas · {(pending <= 0 ? "sin pendientes" : pending == 1 ? "1 pendiente" : $"{pending} pendientes")}";

    /// <summary>Texto de la pestaña de pendientes: el número solo si hay alguno.</summary>
    public static string TodosTab(int pending, Lang lang) =>
        (lang == Lang.En ? "To-dos" : "Pendientes") + (pending > 0 ? $" ({pending})" : "");

    public static string NotesTab(Lang lang) => lang == Lang.En ? "Notes" : "Notas";

    /// <summary>Fecha de una nota: hoy "14:05"; este año "7 dic 14:05" / "Dec 7 2:05 PM"; otro año con el año ("7 dic 2025 14:05").</summary>
    public static string NoteDate(DateTimeOffset created, Lang lang, DateTimeOffset now)
    {
        DateTimeOffset c = created.ToOffset(now.Offset);
        bool en = lang == Lang.En;
        string time = en ? c.ToString("h:mm tt", CultureInfo.InvariantCulture) : c.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (c.Date == now.Date) return time;
        string month = (en ? EnMonths : EsMonths)[c.Month - 1];
        string year = c.Year == now.Year ? "" : $" {c.Year}";
        return en ? $"{month} {c.Day}{year} {time}" : $"{c.Day} {month}{year} {time}";
    }
}
