using System.Globalization;
using System.Text;
using ZeroBar.Core.IO;

namespace ZeroBar.Core.Shell;

/// <summary>
/// Estado original de la barra nativa (el entero de <c>ABM_GETSTATE</c>: 1 = auto-ocultar, 2 = siempre visible) guardado en
/// disco antes de ocultarla, para restaurarlo aunque ZeroBar muera sin ejecutar código (SPEC §Invariante de seguridad).
/// <list type="bullet">
/// <item>Se escribe solo si no existe: si existe, un arranque anterior murió sin restaurar y el estado en vivo ya es
/// auto-ocultar, así que leerlo de nuevo guardaría un valor equivocado.</item>
/// <item>Se borra solo tras una restauración completa; los caminos de emergencia no lo borran.</item>
/// </list>
/// </summary>
public sealed class TaskbarStateFile
{
    public const int AutoHide = 1, AlwaysOnTop = 2;

    public TaskbarStateFile() : this(AppPaths.TaskbarStateFile) { }

    public TaskbarStateFile(string path) => Path = path;

    public string Path { get; }

    public bool Exists => File.Exists(Path);

    /// <summary>Escribe <paramref name="state"/> si el archivo no existe (aunque esté corrupto). Devuelve si escribió.</summary>
    public bool WriteIfAbsent(int state)
    {
        if (Exists) return false;
        byte[] bytes = Encoding.ASCII.GetBytes(state.ToString(CultureInfo.InvariantCulture));
        AtomicFile.Write(Path, s => s.Write(bytes));
        return true;
    }

    /// <summary>El estado guardado; null si falta, no se puede leer o no es un valor válido (0 a 3).</summary>
    public int? TryRead()
    {
        try
        {
            string text = Encoding.UTF8.GetString(AtomicFile.ReadAllBytesWithoutBom(Path)).Trim();
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v is >= 0 and <= 3 ? v : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Borra el archivo (no falla si no existe).</summary>
    public void Delete()
    {
        try { File.Delete(Path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
