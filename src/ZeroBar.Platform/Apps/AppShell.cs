using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Tasks;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// <see cref="IAppShell"/> con el shell de Windows: las fijadas de la barra nativa (accesos directos de <c>User Pinned\TaskBar</c>),
/// AUMID y destino de un .lnk (<c>IShellItem2</c>), íconos (<c>IShellItemImageFactory</c>) y lanzar apps. Todo lo de COM corre en un
/// único hilo STA con cola (<see cref="StaWorker"/>, que termina solo tras 30 s ocioso).
/// </summary>
public sealed class AppShell : IAppShell, IDisposable
{
    private readonly StaWorker _sta = new("ZeroBar.Shell");

    /// <summary>Carpeta de los accesos directos fijados en la barra de Windows.</summary>
    public static string SystemPinsFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    public Task<IReadOnlyList<PinnedApp>> ReadSystemPinsAsync() => _sta.RunAsync<IReadOnlyList<PinnedApp>>(() =>
    {
        var result = new List<PinnedApp>();
        try
        {
            if (!Directory.Exists(SystemPinsFolder)) return result;
            // El orden real de la barra nativa vive en un blob binario del registro (Taskband\Favorites); se usa el alfabético.
            foreach (string lnk in Directory.EnumerateFiles(SystemPinsFolder, "*.lnk").Order(StringComparer.CurrentCultureIgnoreCase))
                result.Add(new PinnedApp { Name = DisplayName(lnk) ?? Path.GetFileNameWithoutExtension(lnk), Path = lnk });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("tareas: no se pudieron leer las fijadas de Windows", ex);
        }
        return result;
    }, CancellationToken.None);

    public Task<ResolvedPin> ResolveAsync(PinnedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!AppIdentity.IsShortcut(app.Path)) return Task.FromResult(ResolvedPin.Unresolved(app));
        return _sta.RunAsync(() => ResolveShortcut(app), CancellationToken.None);
    }

    public Task<IconPixels?> LoadIconAsync(PinnedApp app, int sizePx)
    {
        ArgumentNullException.ThrowIfNull(app);
        string? parsing = ParsingName(app);
        if (parsing is null || sizePx <= 0) return Task.FromResult<IconPixels?>(null);
        return _sta.RunAsync(() => RenderIcon(parsing, sizePx), CancellationToken.None);
    }

    /// <summary>Nombre para mostrar de la app con ese AUMID (el que muestra el shell en <c>shell:AppsFolder</c>); null si el shell no la conoce.</summary>
    public Task<string?> ResolveAppNameAsync(string appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return Task.FromResult<string?>(null);
        return _sta.RunAsync(() => DisplayName(@"shell:AppsFolder\" + appUserModelId), CancellationToken.None);
    }

    public void Launch(PinnedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // La barra recibió el clic: le cede el primer plano a lo que se abra.
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        _ = Task.Run(() =>
        {
            try
            {
                if (app.Path.Length > 0)
                {
                    string path = CurrentPath(app.Path);
                    var psi = new ProcessStartInfo(path) { UseShellExecute = true, Arguments = app.Arguments };
                    if (!AppIdentity.IsShortcut(path) && Path.GetDirectoryName(path) is { Length: > 0 } dir && Directory.Exists(dir))
                        psi.WorkingDirectory = dir;
                    Process.Start(psi)?.Dispose();
                }
                else if (app.AppUserModelId.Length > 0)
                {
                    StartAumid(app.AppUserModelId);
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* el usuario canceló el UAC */ }
            catch (Exception ex)
            {
                Log.Warn($"tareas: no se pudo abrir '{app.Name}' ({app.Path}{app.AppUserModelId})", ex);
            }
        });
    }

    public void OpenFiles(PinnedApp app, IReadOnlyList<string> files)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0) return;
        if (app.Path.Length > 0)
        {
            // A un acceso directo el shell le suma estos argumentos a los suyos.
            if (FileDrop.Arguments(app.Arguments, files) is { } arguments) Launch(app with { Arguments = arguments });
            else Log.Warn($"tareas: demasiados archivos para abrir con '{app.Name}' ({files.Count})");
            return;
        }
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        _ = _sta.RunAsync(() =>
        {
            try { OpenWithPackaged(app.AppUserModelId, files); }
            catch (Exception ex) { Log.Warn($"tareas: '{app.Name}' ({app.AppUserModelId}) no abrió los archivos", ex); }
            return true;
        }, CancellationToken.None);
    }

    /// <summary>
    /// Abre una app por su AUMID (Store o escritorio) igual que las fijadas sin ruta de <see cref="Launch"/>: cede el primer plano y lanza en el
    /// pool. Lo usa el panel de Notificaciones. No lanza; un AUMID que el shell no conoce no hace nada visible.
    /// </summary>
    public static void LaunchAumid(string appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return;
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY); // el panel recibió el clic: le cede el primer plano a lo que se abra
        _ = Task.Run(() =>
        {
            try { StartAumid(appUserModelId); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* el usuario canceló el UAC */ }
            catch (Exception ex) { Log.Warn($"no se pudo abrir la app {appUserModelId}", ex); }
        });
    }

    // Como el Inicio: explorer resuelve el AUMID (Store o escritorio) con sus argumentos y UAC.
    private static void StartAumid(string appUserModelId) =>
        Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + appUserModelId) { UseShellExecute = false })?.Dispose();

    // La ruta guardada puede ser de una versión que la app ya borró al actualizarse (Discord y otras de Squirrel).
    private static string CurrentPath(string path) => VersionedExe.Current(path, File.Exists, root =>
    {
        try { return Directory.Exists(root) ? Directory.GetDirectories(root) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    });

    private static string? ParsingName(PinnedApp app) =>
        app.Path.Length > 0 ? CurrentPath(app.Path)
        : app.AppUserModelId.Length > 0 ? @"shell:AppsFolder\" + app.AppUserModelId
        : null;

    // ---- En el hilo STA ----

    // Una app empaquetada no recibe rutas por la línea de comandos: se la abre como el menú "Abrir con", por el manejador que registró para
    // cada extensión (IAssocHandler con su AUMID). ActivateForFile no sirve: las de escritorio empaquetadas (Paint) dan 0x80270254.
    private static unsafe void OpenWithPackaged(string appUserModelId, IReadOnlyList<string> files)
    {
        foreach (var group in files.GroupBy(Path.GetExtension, StringComparer.OrdinalIgnoreCase))
        {
            IAssocHandler* handler = FindHandler(group.Key ?? "", appUserModelId);
            if (handler is null)
            {
                Log.Info($"tareas: {appUserModelId} no abre archivos '{group.Key}'");
                continue;
            }
            Windows.Win32.System.Com.IDataObject* data = null;
            try
            {
                data = DataObjectFor([.. group]);
                handler->Invoke(data);
            }
            finally
            {
                if (data is not null) data->Release();
                handler->Release();
            }
        }
    }

    // El manejador de esa app para la extensión (con una referencia tomada); null si no la abre.
    private static unsafe IAssocHandler* FindHandler(string extension, string appUserModelId)
    {
        if (extension.Length == 0) return null;
        IEnumAssocHandlers* handlers = null;
        try
        {
            if (PInvoke.SHAssocEnumHandlers(extension, ASSOC_FILTER.ASSOC_FILTER_NONE, &handlers).Failed || handlers is null) return null;
            while (true)
            {
                IAssocHandler* handler = null;
                uint fetched = 0;
                handlers->Next(1, &handler, &fetched);
                if (fetched == 0 || handler is null) return null;
                if (string.Equals(AppIdOf(handler), appUserModelId, StringComparison.OrdinalIgnoreCase)) return handler;
                handler->Release();
            }
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally { if (handlers is not null) handlers->Release(); }
    }

    private static unsafe string? AppIdOf(IAssocHandler* handler)
    {
        IObjectWithAppUserModelID* identity = null;
        PWSTR text = default;
        try
        {
            if (handler->QueryInterface(out identity).Failed || identity is null) return null;
            identity->GetAppID(&text);
            return text.ToString();
        }
        catch (System.Runtime.InteropServices.COMException) { return null; } // un programa sin AUMID
        finally
        {
            if (text.Value is not null) PInvoke.CoTaskMemFree(text.Value);
            if (identity is not null) identity->Release();
        }
    }

    private static unsafe Windows.Win32.System.Com.IDataObject* DataObjectFor(IReadOnlyList<string> files)
    {
        var pidls = new nint[files.Count];
        IShellItemArray* items = null;
        try
        {
            for (int i = 0; i < pidls.Length; i++)
            {
                ITEMIDLIST* pidl;
                PInvoke.SHParseDisplayName(files[i], null, out pidl, 0, out _).ThrowOnFailure();
                pidls[i] = (nint)pidl;
            }
            fixed (nint* list = pidls)
                PInvoke.SHCreateShellItemArrayFromIDLists((uint)pidls.Length, (ITEMIDLIST**)list, &items).ThrowOnFailure();
            Guid handlerId = PInvoke.BHID_DataObject, iid = typeof(Windows.Win32.System.Com.IDataObject).GUID;
            void* data = null;
            items->BindToHandler(null, &handlerId, &iid, &data);
            return (Windows.Win32.System.Com.IDataObject*)data;
        }
        finally
        {
            if (items is not null) items->Release();
            foreach (nint pidl in pidls) if (pidl != 0) PInvoke.CoTaskMemFree((void*)pidl);
        }
    }

    private static unsafe string? DisplayName(string path)
    {
        IShellItem* item = null;
        try
        {
            if (PInvoke.SHCreateItemFromParsingName(path, null, out item).Failed || item is null) return null;
            return ShellStrings.DisplayName(item, SIGDN.SIGDN_NORMALDISPLAY);
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally { if (item is not null) item->Release(); }
    }

    private static unsafe ResolvedPin ResolveShortcut(PinnedApp app)
    {
        IShellItem2* item = null;
        try
        {
            if (PInvoke.SHCreateItemFromParsingName(app.Path, null, out item).Failed || item is null) return ResolvedPin.Unresolved(app);
            string aumid = ShellStrings.Property(item, PInvoke.PKEY_AppUserModel_ID) ?? "";
            string target = ShellStrings.Property(item, PInvoke.PKEY_Link_TargetParsingPath) ?? "";
            // Un destino que no es un archivo (p. ej. "::{…}" del Explorador) no sirve para emparejar por exe.
            if (!target.Contains(':') || target.StartsWith("::", StringComparison.Ordinal)) target = "";
            return new ResolvedPin(app, aumid.Length > 0 ? aumid : app.AppUserModelId, target);
        }
        catch (System.Runtime.InteropServices.COMException) { return ResolvedPin.Unresolved(app); }
        finally { if (item is not null) item->Release(); }
    }

    private static unsafe IconPixels? RenderIcon(string parsingName, int size)
    {
        IShellItem* item = null;
        try
        {
            if (PInvoke.SHCreateItemFromParsingName(parsingName, null, out item).Failed || item is null) return null;
            return RenderIcon(item, size);
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally { if (item is not null) item->Release(); }
    }

    // Origen: ZeroStart/src/ZeroStart.Platform/Shell/IconService.cs (Render/SavePng; acá devuelve los píxeles en vez de un PNG)
    /// <summary>Ícono de un ítem del shell, en píxeles (BGRA premultiplicado), cerca de <paramref name="size"/> de lado. Hilo STA.</summary>
    internal static unsafe IconPixels? RenderIcon(IShellItem* item, int size)
    {
        IShellItemImageFactory* factory = null;
        HBITMAP hbm = default;
        try
        {
            if (item->QueryInterface(out factory).Failed || factory is null) return null;
            factory->GetImage(new SIZE { cx = size, cy = size }, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, &hbm);
            // El shell devuelve alfa directo (medido: color > alfa en los bordes); WPF lo dibuja como Pbgra32, así que se premultiplica.
            return hbm.IsNull ? null : Premultiply(ReadPixels(hbm));
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally
        {
            if (!hbm.IsNull) PInvoke.DeleteObject(hbm);
            if (factory is not null) factory->Release();
        }
    }

    /// <summary>Pasa de alfa directo a premultiplicado (en el mismo arreglo).</summary>
    internal static IconPixels? Premultiply(IconPixels? pixels)
    {
        if (pixels is null) return null;
        byte[] px = pixels.Bgra;
        for (int i = 0; i + 3 < px.Length; i += 4)
        {
            int a = px[i + 3];
            if (a == 255) continue;
            px[i] = (byte)(px[i] * a / 255);
            px[i + 1] = (byte)(px[i + 1] * a / 255);
            px[i + 2] = (byte)(px[i + 2] * a / 255);
        }
        return pixels;
    }

    internal static unsafe IconPixels? ReadPixels(HBITMAP hbm, bool forceOpaque = true)
    {
        BITMAP bm;
        if (PInvoke.GetObject(hbm, sizeof(BITMAP), &bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0) return null;
        int w = bm.bmWidth, h = bm.bmHeight;

        var bmi = new BITMAPINFO();
        bmi.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
        bmi.bmiHeader.biWidth = w;
        bmi.bmiHeader.biHeight = -h; // de arriba hacia abajo
        bmi.bmiHeader.biPlanes = 1;
        bmi.bmiHeader.biBitCount = 32;
        bmi.bmiHeader.biCompression = 0; // BI_RGB

        byte[] pixels = new byte[w * h * 4];
        HDC dc = PInvoke.GetDC(HWND.Null);
        try
        {
            fixed (byte* p = pixels)
                if (PInvoke.GetDIBits(dc, hbm, 0, (uint)h, p, &bmi, DIB_USAGE.DIB_RGB_COLORS) == 0) return null;
        }
        finally { PInvoke.ReleaseDC(HWND.Null, dc); }

        // Si el bitmap no trae canal alfa (todo cero), se lo hace opaco (salvo que quien llama use la máscara de un ícono).
        bool anyAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha && forceOpaque) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        return new IconPixels(w, h, pixels);
    }

    public void Dispose() => _sta.Dispose();
}
