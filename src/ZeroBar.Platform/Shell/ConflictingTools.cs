using System.Diagnostics;

namespace ZeroBar.Platform.Shell;

/// <summary>Otras herramientas que también ocultan o restilizan la barra nativa y chocan con ZeroBar. Solo se detectan, no se cierran.</summary>
public static class ConflictingTools
{
    private static readonly string[] ProcessNames = ["RoundedTB", "TranslucentTB"];

    /// <summary>Nombres de las herramientas en conflicto que están corriendo.</summary>
    public static IReadOnlyList<string> DetectRunning()
    {
        var found = new List<string>();
        foreach (string name in ProcessNames)
        {
            Process[] processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Length > 0) found.Add(name);
            }
            finally
            {
                foreach (var p in processes) p.Dispose();
            }
        }
        return found;
    }
}
