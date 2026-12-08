using System.Diagnostics;
using System.Globalization;
using System.Text;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.App;

/// <summary>
/// Marcas de tiempo del arranque (diagnóstico del presupuesto de SPEC: ≤ 500 ms al primer render). Cada <see cref="Mark"/> guarda la
/// hora; <see cref="Flush"/> escribe una sola línea al log con los ms de cada marca desde el inicio del proceso y se apaga. Sin costo
/// después del arranque. Solo hilo de UI (y <c>Main</c>, antes de que exista).
/// </summary>
internal static class StartupTrace
{
    private static List<(string Name, DateTime At)>? s_marks = new(16);

    public static void Mark(string name) => s_marks?.Add((name, DateTime.Now));

    /// <summary>Escribe la línea y deja de marcar.</summary>
    public static void Flush()
    {
        List<(string Name, DateTime At)>? marks = s_marks;
        s_marks = null;
        if (marks is null || marks.Count == 0) return;
        DateTime start;
        try { start = Process.GetCurrentProcess().StartTime; }
        catch { return; }
        var line = new StringBuilder("arranque (ms desde el inicio del proceso):");
        foreach ((string name, DateTime at) in marks)
            line.Append(' ').Append(name).Append(' ').Append(((at - start).TotalMilliseconds).ToString("0", CultureInfo.InvariantCulture)).Append(" ·");
        line.Length -= 2;
        Log.Info(line.ToString());
    }
}
