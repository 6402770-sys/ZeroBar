using System.Text.RegularExpressions;

namespace ZeroBar.Core.Tasks;

/// <summary>
/// Ejecutables en una carpeta por versión, como los instala Squirrel (Discord, Slack…): <c>Discord\app-1.0.9273\Discord.exe</c>, con un
/// lanzador fijo al lado de las carpetas (<c>Discord\Discord.exe</c>). Cada actualización crea una carpeta nueva y borra las viejas, así que
/// esa ruta no sirve ni para reconocer la app ni para abrirla más adelante. Discord
/// también instala en <c>phoenix-2.0.101321</c>. Solo esos dos prefijos: con cualquiera se mezclarían copias portables (<c>python-3.12.1</c>).
/// Puro: quien llama dice qué archivos existen.
/// </summary>
public static partial class VersionedExe
{
    [GeneratedRegex(@"^(?<root>.+)\\(app|phoenix)-(?<version>\d+(\.\d+)*)[^\\]*\\(?<name>[^\\]+\.exe)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>La ruta sin la carpeta de la versión (la del lanzador: <c>Discord\Discord.exe</c>); la misma ruta si no tiene una.</summary>
    public static string LauncherOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Match m = Pattern().Match(path);
        return m.Success ? m.Groups["root"].Value + @"\" + m.Groups["name"].Value : path;
    }

    /// <summary>
    /// El archivo con el que abrir hoy la app: el lanzador si está; si no, la ruta guardada; si tampoco está, el de la versión más nueva
    /// instalada. Si no hay ninguno (o la ruta no lleva versión), la ruta tal cual.
    /// </summary>
    /// <param name="exists">Si el archivo existe.</param>
    /// <param name="folders">Carpetas (rutas completas) dentro de una carpeta.</param>
    public static string Current(string path, Func<string, bool> exists, Func<string, IEnumerable<string>> folders)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(exists);
        ArgumentNullException.ThrowIfNull(folders);
        Match m = Pattern().Match(path);
        if (!m.Success) return path;
        string launcher = LauncherOf(path);
        if (exists(launcher)) return launcher;
        if (exists(path)) return path;

        string name = m.Groups["name"].Value, best = path;
        Version? newest = null;
        foreach (string folder in folders(m.Groups["root"].Value))
        {
            string candidate = folder.TrimEnd('\\') + @"\" + name;
            Match c = Pattern().Match(candidate);
            if (!c.Success || !exists(candidate)) continue;
            Version version = Version.TryParse(c.Groups["version"].Value, out Version? v) ? v : new Version(0, 0);
            if (newest is not null && version <= newest) continue;
            (newest, best) = (version, candidate);
        }
        return best;
    }
}
