using Microsoft.Data.Sqlite;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Dónde está VS Code: el ejecutable (<c>Code.exe</c>) y su carpeta de datos (<c>%APPDATA%\Code</c>). <see cref="Insiders"/> solo si no hay estable.
/// </summary>
public sealed record VsCodeInstall(string ExePath, string DataDir, bool Insiders);

/// <summary>Lo que devolvió leer los recientes: <see cref="Ok"/> en false = no se pudo leer (el panel muestra un mensaje).</summary>
public sealed record VsCodeRecentsResult(bool Ok, IReadOnlyList<VsCodeRecent> Items);

/// <summary>
/// Recientes de VS Code (T17g). Se leen de <c>%APPDATA%\Code\User\globalStorage\state.vscdb</c> (SQLite, tabla <c>ItemTable</c>, clave
/// <c>history.recentlyOpenedPathsList</c>) en solo lectura, sin pool y con espera corta. VS Code puede tener la base abierta: ante
/// <c>SQLITE_BUSY</c>/<c>LOCKED</c> se reintenta una vez a los 200 ms y, si sigue, se lee una copia temporal (que se borra). Toda la lectura corre
/// fuera del hilo de UI con tope de <see cref="ReadTimeout"/>; un fallo se escribe una sola vez en el log. Sin watcher ni timer: se lee al abrir el panel.
/// </summary>
public static class VsCodeRecents
{
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(2);

    private const int SqliteBusy = 5, SqliteLocked = 6;
    private static int _logged;

    /// <summary>VS Code estable (usuario, luego sistema); Insiders solo si no hay estable. null si no está instalado.</summary>
    public static VsCodeInstall? Locate()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (string exe in new[] { Path.Combine(local, "Programs", "Microsoft VS Code", "Code.exe"), Path.Combine(programs, "Microsoft VS Code", "Code.exe") })
            if (File.Exists(exe)) return new VsCodeInstall(exe, Path.Combine(roaming, "Code"), false);
        foreach (string exe in new[] { Path.Combine(local, "Programs", "Microsoft VS Code Insiders", "Code - Insiders.exe"), Path.Combine(programs, "Microsoft VS Code Insiders", "Code - Insiders.exe") })
            if (File.Exists(exe)) return new VsCodeInstall(exe, Path.Combine(roaming, "Code - Insiders"), true);
        return null;
    }

    /// <summary>Los recientes (hasta <paramref name="max"/>), leídos fuera del hilo de UI en menos de <see cref="ReadTimeout"/>. Nunca lanza.</summary>
    public static async Task<VsCodeRecentsResult> ReadAsync(VsCodeInstall install, int max)
    {
        try
        {
            string? json = await Task.Run(() => ReadJson(Path.Combine(install.DataDir, "User", "globalStorage", "state.vscdb"))).WaitAsync(ReadTimeout).ConfigureAwait(false);
            return new VsCodeRecentsResult(true, VsCodeText.Parse(json, max));
        }
        catch (Exception ex)
        {
            if (Interlocked.Exchange(ref _logged, 1) == 0) Log.Warn("vscode: no se pudo leer la lista de recientes", ex);
            return new VsCodeRecentsResult(false, []);
        }
    }

    /// <summary>Lanza <c>Code.exe</c> con los argumentos como lista (nunca una línea concatenada), sin ventana propia.</summary>
    public static void Launch(VsCodeInstall install, IEnumerable<string> arguments)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(install.ExePath) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in arguments) psi.ArgumentList.Add(a);
        System.Diagnostics.Process.Start(psi)?.Dispose();
    }

    private static string? ReadJson(string db)
    {
        if (!File.Exists(db)) return null; // VS Code instalado pero nunca abierto: sin recientes
        try
        {
            return Query(db);
        }
        catch (SqliteException ex) when (IsBusy(ex))
        {
            Thread.Sleep(200);
        }
        try
        {
            return Query(db);
        }
        catch (SqliteException ex) when (IsBusy(ex))
        {
            string copy = Path.Combine(Path.GetTempPath(), $"zerobar-state-{Environment.ProcessId}-{Guid.NewGuid():N}.vscdb");
            try
            {
                File.Copy(db, copy, overwrite: true);
                return Query(copy);
            }
            finally
            {
                try { File.Delete(copy); } catch (IOException) { /* queda en %TEMP% */ }
            }
        }
    }

    private static bool IsBusy(SqliteException ex) => ex.SqliteErrorCode is SqliteBusy or SqliteLocked;

    private static string? Query(string db)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 1 };
        using var connection = new SqliteConnection(builder.ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM ItemTable WHERE key = $key";
        command.Parameters.AddWithValue("$key", VsCodeText.RecentsKey);
        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.Read() || reader.IsDBNull(0)) return null;
        return reader.GetValue(0) switch
        {
            string s => s,
            byte[] b => System.Text.Encoding.UTF8.GetString(b),
            _ => null,
        };
    }
}
