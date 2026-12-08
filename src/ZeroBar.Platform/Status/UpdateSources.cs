using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.UpdateAgent;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Windows Update por la API del agente (WUA, COM de CsWin32; docs/SPIKE-updates.md §1). <c>Online=false</c> responde desde el almacén local del último
/// escaneo de Windows (unos 0,3 s, sin red); <c>Online=true</c> consulta al servidor (unos 4 s, sin descargar nada) y solo se usa a pedido del panel.
/// Criterio <c>IsInstalled=0 and IsHidden=0</c>; los de tipo driver (<c>Type=2</c>) son opcionales y no cuentan. Nunca descarga ni instala (instalar pide
/// administrador: el panel abre <c>ms-settings:windowsupdate</c>). <c>Search</c> es bloqueante: se llama desde un hilo del pool (MTA) con su plazo.
/// </summary>
public static unsafe class WindowsUpdateSource
{
    private const string Criteria = "IsInstalled=0 and IsHidden=0";
    private const int RegdbClassNotRegistered = unchecked((int)0x80040154);

    /// <summary>Busca actualizaciones pendientes. Nunca lanza: devuelve <see cref="UpdateSourceState.Failed"/> (o NotInstalled si la clase COM no existe) con una línea en el log.</summary>
    public static UpdateSourceResult Check(bool online)
    {
        bool com = PInvoke.CoInitializeEx(COINIT.COINIT_MULTITHREADED).Succeeded;
        IUpdateSession* session = null;
        IUpdateSearcher* searcher = null;
        ISearchResult* result = null;
        IUpdateCollection* updates = null;
        try
        {
            Guid clsid = typeof(UpdateSession).GUID, iid = IUpdateSession.IID_Guid;
            HRESULT hr = PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER | CLSCTX.CLSCTX_LOCAL_SERVER, &iid, (void**)&session);
            if (hr == RegdbClassNotRegistered) return UpdateSourceResult.NotInstalled(UpdateSourceKind.Windows);
            hr.ThrowOnFailure();
            searcher = session->CreateUpdateSearcher();
            searcher->Online = online;
            using (SysFreeStringSafeHandle criteria = PInvoke.SysAllocString(Criteria)) // un BSTR de verdad (con su prefijo de largo); el handle lo libera
                result = searcher->Search(new BSTR((char*)criteria.DangerousGetHandle()));
            updates = result->Updates;
            int count = updates->Count;
            var items = new List<UpdateEntry>(count);
            for (int i = 0; i < count; i++)
            {
                IUpdate* update = updates->get_Item(i);
                try { items.Add(Read(update)); }
                finally { update->Release(); }
            }
            return UpdateSourceResult.Ok(UpdateSourceKind.Windows, items);
        }
        catch (Exception ex)
        {
            Log.Warn($"actualizaciones: falló Windows Update ({(online ? "en línea" : "sin red")}); se omite", ex);
            return UpdateSourceResult.Failed(UpdateSourceKind.Windows);
        }
        finally
        {
            if (updates is not null) updates->Release();
            if (result is not null) result->Release();
            if (searcher is not null) searcher->Release();
            if (session is not null) session->Release();
            if (com) PInvoke.CoUninitialize();
        }
    }

    private static UpdateEntry Read(IUpdate* update)
    {
        string title = TakeString(update->Title);
        bool driver = update->Type == UpdateType.utDriver;
        string? kb = null;
        IStringCollection* kbs = update->KBArticleIDs;
        if (kbs is not null)
        {
            try
            {
                if (kbs->Count > 0) kb = TakeString(kbs->get_Item(0));
            }
            finally { kbs->Release(); }
        }
        long? size = null;
        try
        {
            decimal bytes = (decimal)update->MaxDownloadSize;
            if (bytes > 0 && bytes < long.MaxValue) size = (long)bytes;
        }
        catch (Exception ex) when (ex is OverflowException or InvalidCastException) { /* sin tamaño */ }
        return new UpdateEntry(UpdateSourceKind.Windows, title, title, Kb: string.IsNullOrWhiteSpace(kb) ? null : kb, SizeBytes: size, Optional: driver);
    }

    private static string TakeString(BSTR value)
    {
        try { return value.ToString() ?? ""; }
        finally { PInvoke.SysFreeString(value); }
    }
}

/// <summary>
/// winget por su CLI (docs/SPIKE-updates.md §2): <c>winget upgrade --include-unknown --disable-interactivity</c> con la salida redirigida y sin ventana, y
/// la tabla leída por <see cref="WingetTable"/>. Sin <c>--accept-source-agreements</c> (sería aceptar términos por el usuario). Si <c>winget</c> no existe
/// (<see cref="Win32Exception"/>) la fuente se omite sin avisar; si falla (plazo vencido, código de salida distinto de 0 sin filas) se omite con una línea en el log.
/// </summary>
public static class WingetSource
{
    private const string Arguments = "upgrade --include-unknown --disable-interactivity";

    public static async Task<UpdateSourceResult> CheckAsync(CancellationToken ct)
    {
        var psi = new ProcessStartInfo("winget", Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (Win32Exception) // el ejecutable no existe: no hay winget
        {
            return UpdateSourceResult.NotInstalled(UpdateSourceKind.Winget);
        }
        catch (Exception ex)
        {
            Log.Warn("actualizaciones: no se pudo iniciar winget; se omite", ex);
            return UpdateSourceResult.Failed(UpdateSourceKind.Winget);
        }
        if (process is null) return UpdateSourceResult.Failed(UpdateSourceKind.Winget);
        using (process)
        {
            try { process.StandardInput.Close(); } // sin entrada: nada puede quedar esperando una respuesta
            catch (IOException) { }
            Task<string> stdout = process.StandardOutput.ReadToEndAsync(ct), stderr = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                string output = await stdout.ConfigureAwait(false);
                IReadOnlyList<WingetPackage> rows = WingetTable.Parse(output);
                if (rows.Count == 0 && process.ExitCode != 0)
                {
                    string error = (await stderr.ConfigureAwait(false)).Trim();
                    Log.Warn($"actualizaciones: winget terminó con 0x{process.ExitCode:X8} y sin filas{(error.Length > 0 ? ": " + error[..Math.Min(error.Length, 200)] : "")}; se omite");
                    return UpdateSourceResult.Failed(UpdateSourceKind.Winget);
                }
                return UpdateSourceResult.Ok(UpdateSourceKind.Winget,
                    [.. rows.Select(r => new UpdateEntry(UpdateSourceKind.Winget, r.Id, r.Name, r.Version, r.Available))]);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                throw;
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                Log.Warn("actualizaciones: falló la lectura de winget; se omite", ex);
                return UpdateSourceResult.Failed(UpdateSourceKind.Winget);
            }
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* ya terminó */ }
    }
}

/// <summary>
/// Scoop leyendo archivos (docs/SPIKE-updates.md §3; sin red, sin PowerShell): por cada <c>apps\&lt;app&gt;\current</c> la versión de <c>manifest.json</c>, el bucket y
/// <c>hold</c> de <c>install.json</c>, comparadas con <c>buckets\&lt;bucket&gt;\bucket\&lt;app&gt;.json</c> (o la raíz del bucket). La frescura es la del último
/// <c>scoop update</c>. Sin <c>apps\scoop\current</c> en la raíz de usuario no hay Scoop: la fuente se omite sin avisar. Las retenidas, las instaladas desde
/// una URL (sin bucket) y las <c>nightly</c> no cuentan. No verificado en vivo (Scoop no está instalado en la máquina de pruebas).
/// </summary>
public static class ScoopSource
{
    private const long MaxManifestBytes = 4 * 1024 * 1024;

    public static UpdateSourceResult Check(CancellationToken ct)
    {
        try
        {
            string userRoot = Environment.GetEnvironmentVariable("SCOOP") is { Length: > 0 } s
                ? s
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop");
            if (!Directory.Exists(Path.Combine(userRoot, "apps", "scoop", "current"))) return UpdateSourceResult.NotInstalled(UpdateSourceKind.Scoop);
            string globalRoot = Environment.GetEnvironmentVariable("SCOOP_GLOBAL") is { Length: > 0 } g
                ? g
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "scoop");

            var items = new List<UpdateEntry>();
            foreach (string root in new[] { userRoot, globalRoot }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = Path.Combine(root, "apps");
                if (!Directory.Exists(apps)) continue;
                foreach (string dir in Directory.EnumerateDirectories(apps))
                {
                    ct.ThrowIfCancellationRequested();
                    string app = Path.GetFileName(dir);
                    if (app.Equals("scoop", StringComparison.OrdinalIgnoreCase) || !ScoopVersions.IsSafePathPart(app)) continue;
                    if (CheckApp(userRoot, dir, app) is { } entry) items.Add(entry);
                }
            }
            items.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            return UpdateSourceResult.Ok(UpdateSourceKind.Scoop, items);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warn("actualizaciones: falló la lectura de Scoop; se omite", ex);
            return UpdateSourceResult.Failed(UpdateSourceKind.Scoop);
        }
    }

    private static UpdateEntry? CheckApp(string userRoot, string appDir, string app)
    {
        try
        {
            string current = Path.Combine(appDir, "current");
            string? installed = ScoopVersions.ReadVersion(ReadSmall(Path.Combine(current, "manifest.json")));
            (string? bucket, bool hold) = ScoopVersions.ReadInstall(ReadSmall(Path.Combine(current, "install.json")));
            if (installed is null || hold || bucket is null || !ScoopVersions.IsSafePathPart(bucket)) return null;
            string buckets = Path.Combine(userRoot, "buckets", bucket);
            string? latest = ScoopVersions.ReadVersion(ReadSmall(Path.Combine(buckets, "bucket", app + ".json")))
                ?? ScoopVersions.ReadVersion(ReadSmall(Path.Combine(buckets, app + ".json")));
            return ScoopVersions.IsOutdated(installed, latest) ? new UpdateEntry(UpdateSourceKind.Scoop, app, app, installed, latest) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // una app a medio instalar o sin permiso: no tumba al resto
        }
    }

    private static string? ReadSmall(string path)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length <= MaxManifestBytes ? File.ReadAllText(path) : null;
    }
}
