using System.IO;
using ZeroBar.Core;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.IO;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Notas y pendientes (T15d2b): un almacén por proceso para la celda y su panel. Solo hilo de UI (salvo la escritura). Lee
/// <c>notes.json</c> al primer uso (<see cref="Document"/>); cada cambio avisa por <see cref="Changed"/> y se guarda en una tarea de fondo
/// que nunca corre dos veces a la vez sobre el archivo: si llegan cambios mientras escribe, solo se escribe el último. Al soltarlo
/// (<see cref="Dispose"/>) lo pendiente se escribe en el acto. Sin timers.
/// </summary>
public sealed class NotesStore : IDisposable
{
    private readonly string _path;
    private readonly object _state = new(), _io = new();
    private NotesDocument? _doc;
    private NotesDocument? _pending;
    private bool _writing, _disposed, _readOnly;

    public NotesStore(string? path = null) => _path = path ?? AppPaths.NotesFile;

    /// <summary>Cambió el documento (el nuevo).</summary>
    public event Action<NotesDocument>? Changed;

    /// <summary>El documento actual; se lee del disco la primera vez.</summary>
    public NotesDocument Document => _doc ??= Load();

    public void AddTodo(string text) => Apply(d => d.AddTodo(text, DateTimeOffset.Now, NewId()));

    public void ToggleTodo(string id) => Apply(d => d.ToggleTodo(id));

    public void RemoveTodo(string id) => Apply(d => d.RemoveTodo(id));

    public void ClearDone() => Apply(d => d.ClearDone());

    public void AddNote(string text) => Apply(d => d.AddNote(text, DateTimeOffset.Now, NewId()));

    public void RemoveNote(string id) => Apply(d => d.RemoveNote(id));

    private static string NewId() => Guid.NewGuid().ToString("N");

    private void Apply(Func<NotesDocument, NotesDocument> change)
    {
        NotesDocument before = Document, after = change(before);
        if (ReferenceEquals(before, after)) return;
        _doc = after;
        Save(after);
        Changed?.Invoke(after);
    }

    /// <summary>
    /// Lee notes.json. Si existe pero no se puede leer o está roto, se copia a <c>notes.json.bak-AAAAMMDD-HHMMSS</c> antes de seguir vacío; si
    /// ni eso se puede, no se guarda nada en esta sesión: un archivo que no se pudo leer nunca se pisa con un documento vacío.
    /// </summary>
    private NotesDocument Load()
    {
        if (!File.Exists(_path)) return NotesDocument.Empty;
        try
        {
            if (NotesFile.TryRead(AtomicFile.ReadAllBytesWithoutBom(_path), out NotesDocument doc)) return doc;
            Log.Warn("notas: notes.json está roto; se guarda una copia y se empieza vacío");
        }
        catch (Exception ex)
        {
            Log.Warn("notas: no se pudo leer notes.json; se guarda una copia y se empieza vacío", ex);
        }
        try
        {
            File.Copy(_path, _path + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), overwrite: false);
        }
        catch (Exception ex)
        {
            Log.Warn("notas: no se pudo copiar notes.json; no se guarda nada en esta sesión para no pisarlo", ex);
            lock (_state) _readOnly = true;
        }
        return NotesDocument.Empty;
    }

    // ---- Escritura ----

    private void Save(NotesDocument doc)
    {
        bool start;
        lock (_state)
        {
            if (_readOnly) return;
            _pending = doc;
            start = !_writing && !_disposed;
            if (start) _writing = true;
        }
        if (start) Task.Run(WriteLoop);
        else if (_disposed) FlushNow(); // ya soltado: no hay tarea que lo vaya a escribir
    }

    private void WriteLoop()
    {
        while (true)
        {
            lock (_io) // tomar lo pendiente y escribirlo van juntos: una escritura vieja nunca pisa a una nueva
            {
                NotesDocument? doc;
                lock (_state)
                {
                    doc = _pending;
                    _pending = null;
                    if (doc is null) _writing = false;
                }
                if (doc is null) return;
                Write(doc);
            }
        }
    }

    private void FlushNow()
    {
        lock (_io)
        {
            NotesDocument? doc;
            lock (_state)
            {
                doc = _pending;
                _pending = null;
            }
            if (doc is not null) Write(doc);
        }
    }

    private void Write(NotesDocument doc)
    {
        try { AtomicFile.Write(_path, stream => NotesFile.Write(stream, doc)); }
        catch (Exception ex) { Log.Warn("notas: no se pudo guardar notes.json", ex); }
    }

    public void Dispose()
    {
        lock (_state) _disposed = true;
        FlushNow(); // si la tarea está escribiendo, espera su turno (_io) y escribe lo último que quede
    }
}
