using System.Text;

namespace ZeroBar.Core.Diagnostics;

/// <summary>
/// Log mínimo a <c>%LOCALAPPDATA%\ZeroBar\zerobar.log</c>: una línea por evento con hora y PID, thread-safe, rota a
/// <c>.old</c> al pasar 1 MB y nunca lanza (se usa desde los caminos de emergencia).
/// </summary>
public static class Log
{
    public const long MaxBytes = 1024 * 1024;

    private static readonly object Gate = new();
    private static string _path = AppPaths.LogFile;

    /// <summary>Archivo de destino; solo cambia en tests.</summary>
    public static string Path
    {
        get { lock (Gate) return _path; }
        set { lock (Gate) _path = value; }
    }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Warn(string message, Exception? error = null) => Write("WARN", message, error);

    public static void Error(string message, Exception? error = null) => Write("ERROR", message, error);

    private static void Write(string level, string message, Exception? error)
    {
        try
        {
            var line = new StringBuilder()
                .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
                .Append(" [").Append(Environment.ProcessId).Append("] ")
                .Append(level).Append(' ').Append(message);
            if (error is not null) line.Append(" | ").Append(error);
            line.AppendLine();

            lock (Gate)
            {
                string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_path)) ?? ".";
                Directory.CreateDirectory(dir);
                Rotate();
                File.AppendAllText(_path, line.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // El log nunca puede romper nada.
        }
    }

    private static void Rotate()
    {
        var info = new FileInfo(_path);
        if (!info.Exists || info.Length < MaxBytes) return;
        File.Move(_path, _path + ".old", overwrite: true);
    }
}
