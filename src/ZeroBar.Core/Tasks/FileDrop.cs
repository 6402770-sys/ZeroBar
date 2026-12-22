using System.Text;

namespace ZeroBar.Core.Tasks;

/// <summary>Abrir <see cref="Files"/> con <see cref="App"/>.</summary>
public sealed record FileOpen(PinnedApp App, IReadOnlyList<string> Files);

/// <summary>
/// Soltar archivos sobre un botón de la barra: con qué se abren y sus argumentos. Puro salvo <c>isDirectory</c>, que lo pasa quien llama.
/// </summary>
public static class FileDrop
{
    /// <summary>Tope de la línea de argumentos (Windows corta en 32 767 con la ruta del programa incluida).</summary>
    public const int MaxArguments = 30_000;

    private static readonly string[] LauncherExtensions = [".exe", ".lnk", ".bat", ".cmd", ".com"];

    /// <summary>
    /// Qué abrir al soltar <paramref name="files"/> en <paramref name="button"/>; vacío = no se acepta. Una app los recibe todos juntos. El
    /// Explorador solo acepta carpetas, una ventana por cada una: con un archivo, <c>explorer.exe</c> lo abriría con su programa.
    /// </summary>
    public static IReadOnlyList<FileOpen> Plan(TaskButton button, IReadOnlyList<string> files, Func<string, bool> isDirectory)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(isDirectory);
        if (files.Count == 0) return [];
        if (IsExplorer(button))
        {
            if (!files.All(isDirectory)) return [];
            var explorer = new PinnedApp
            {
                Name = button.Name,
                Path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            };
            return files.Select(f => new FileOpen(explorer, [f])).ToList();
        }
        if (TaskActions.LaunchTarget(button) is not { } app) return [];
        // Sin ruta solo se le pueden pasar archivos a una app empaquetada (su AUMID es "familia!app").
        if (app.Path.Length == 0 && !app.AppUserModelId.Contains('!')) return [];
        return Arguments(app.Arguments, files) is null ? [] : [new FileOpen(app, files)];
    }

    /// <summary>Los argumentos de la app seguidos de los archivos entre comillas; null si no entran en una línea de comandos.</summary>
    public static string? Arguments(string existing, IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var text = new StringBuilder((existing ?? "").Trim());
        foreach (string file in files)
        {
            if (text.Length > 0) text.Append(' ');
            text.Append('"').Append(file);
            if (file.EndsWith('\\')) text.Append('\\'); // "C:\" cerraría mal: la barra escaparía la comilla
            text.Append('"');
            if (text.Length > MaxArguments) return null;
        }
        return text.ToString();
    }

    /// <summary>La ruta es un programa o un acceso directo, al que se le puede soltar un archivo encima (no un documento).</summary>
    public static bool IsLauncher(string? path) =>
        path is not null && LauncherExtensions.Any(e => path.Trim().EndsWith(e, StringComparison.OrdinalIgnoreCase));

    private static bool IsExplorer(TaskButton button) =>
        button.Pin is { } pin && IsExplorer(pin.AppUserModelId, pin.TargetPath)
        || button.Windows.Any(w => IsExplorer(w.AppUserModelId, w.ExePath));

    private static bool IsExplorer(string aumid, string exe) =>
        string.Equals(AppIdentity.EffectiveAumid(aumid, exe), AppIdentity.ExplorerAumid, StringComparison.OrdinalIgnoreCase);
}
