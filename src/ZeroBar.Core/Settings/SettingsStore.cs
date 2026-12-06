// Origen: ZeroStart/src/ZeroStart.Core/Settings/SettingsStore.cs (sin la lógica de onboarding; normaliza al cargar y guardar)
using System.Text.Json;
using ZeroBar.Core.IO;

namespace ZeroBar.Core.Settings;

/// <summary>
/// Carga/guarda settings.json. Thread-safe. Guardado atómico (temp en la misma carpeta + File.Move overwrite).
/// </summary>
public sealed class SettingsStore
{
    private readonly object _gate = new();
    private BarSettings _current = new();

    public SettingsStore() : this(AppPaths.SettingsFile) { }

    public SettingsStore(string path) => Path = path;

    public string Path { get; }

    /// <summary>Settings vigentes (defaults hasta llamar a <see cref="Load"/>).</summary>
    public BarSettings Current
    {
        get { lock (_gate) return _current; }
    }

    /// <summary>Se dispara tras cada guardado exitoso, fuera del lock, con los nuevos settings.</summary>
    public event Action<BarSettings>? Changed;

    /// <summary>Se dispara tras cada escritura a disco hecha por <see cref="Flush"/> (<see cref="Save"/> y <see cref="Update"/> avisan por <see cref="Changed"/>).</summary>
    public event Action? Persisted;

    private bool _dirty;

    /// <summary>
    /// Lee el archivo. Si falta: defaults (sin escribir). Si está corrupto: lo renombra a
    /// settings.corrupt-&lt;timestamp&gt;.json y usa defaults. Valores fuera de rango o desconocidos se corrigen.
    /// </summary>
    public BarSettings Load()
    {
        lock (_gate)
        {
            _current = ReadOrDefaults().Normalized();
            _dirty = false;
            return _current;
        }
    }

    public void Save(BarSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings = settings.Normalized();
        lock (_gate)
        {
            WriteAtomic(settings);
            _current = settings;
            _dirty = false;
        }
        Changed?.Invoke(settings);
    }

    /// <summary>
    /// Como <see cref="Update"/> pero solo en memoria: avisa por <see cref="Changed"/> y deja el cambio pendiente de
    /// <see cref="Flush"/>. Para ajustes que se mueven muchas veces seguidas (sliders): se aplica al instante y se guarda una vez.
    /// </summary>
    public BarSettings Apply(Func<BarSettings, BarSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        BarSettings next;
        lock (_gate)
        {
            next = (change(_current) ?? throw new InvalidOperationException("Apply devolvió null.")).Normalized();
            _current = next;
            _dirty = true;
        }
        Changed?.Invoke(next);
        return next;
    }

    /// <summary>Escribe a disco lo que dejó <see cref="Apply"/> (no hace nada si no hay nada pendiente). Devuelve true si escribió.</summary>
    public bool Flush()
    {
        lock (_gate)
        {
            if (!_dirty) return false;
            WriteAtomic(_current);
            _dirty = false;
        }
        Persisted?.Invoke();
        return true;
    }

    /// <summary>Aplica <paramref name="change"/> sobre los settings vigentes, guarda y devuelve el resultado.</summary>
    public BarSettings Update(Func<BarSettings, BarSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        BarSettings next;
        lock (_gate)
        {
            next = (change(_current) ?? throw new InvalidOperationException("Update devolvió null.")).Normalized();
            WriteAtomic(next);
            _current = next;
            _dirty = false;
        }
        Changed?.Invoke(next);
        return next;
    }

    private BarSettings ReadOrDefaults()
    {
        if (!File.Exists(Path)) return new BarSettings();
        try
        {
            byte[] bytes = AtomicFile.ReadAllBytesWithoutBom(Path);
            var s = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.BarSettings);
            if (s is not null) return s;
        }
        catch (JsonException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Bloqueado o sin permiso: defaults sin poner en cuarentena (el archivo puede estar bien).
            return new BarSettings();
        }
        QuarantineCorruptFile();
        return new BarSettings();
    }

    private void QuarantineCorruptFile()
    {
        try
        {
            string dir = System.IO.Path.GetDirectoryName(Path) ?? ".";
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            File.Move(Path, System.IO.Path.Combine(dir, $"settings.corrupt-{stamp}.json"), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Si no se puede renombrar seguimos con defaults; el próximo Save lo sobrescribe.
        }
    }

    private void WriteAtomic(BarSettings settings) =>
        AtomicFile.Write(Path, fs => JsonSerializer.Serialize(fs, settings, SettingsJsonContext.Default.BarSettings));
}
