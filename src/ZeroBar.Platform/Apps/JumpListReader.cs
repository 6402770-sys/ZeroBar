using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.Shell.PropertiesSystem;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Tasks;
using ZeroBar.Platform.Tray;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// <see cref="IJumpLists"/> sobre los archivos de <c>CustomDestinations</c> (las listas personalizadas: tareas y categorías propias).
/// El recorrido del archivo es de Core (<see cref="JumpListFile"/>); acá cada entrada se arma como objeto COM por su CLSID
/// (<c>IPersistStream.Load</c> desde un <c>SHCreateMemStream</c>) y se leen <c>IShellLinkW</c> e <c>IPropertyStore</c>. Todo lo de COM
/// corre en un hilo STA propio (<see cref="StaWorker"/>, termina solo tras 30 s ocioso). Caché por ruta + fecha de modificación: sin
/// vigilancia de archivos ni timers; se mira la fecha al pedirla (al abrir el menú). Nunca lanza: un error = sin jump list y una
/// advertencia por archivo.
/// <para>El archivo de la app sale del primer AUMID candidato con archivo (<see cref="JumpListAppId.Candidates"/>): explícito de la
/// fijada o ventana, el de la app empaquetada del proceso (<c>GetApplicationUserModelId</c>), el del acceso directo del Inicio que la
/// lanza (índice destino → AUMID armado en segundo plano al primer uso) y el implícito del ejecutable.</para>
/// </summary>
public sealed class JumpListReader : IJumpLists, IDisposable
{
    private const int MaxFileBytes = 4 * 1024 * 1024;

    private readonly StaWorker _sta = new("ZeroBar.JumpLists");
    private readonly object _gate = new();
    private readonly Dictionary<string, Cached> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _warned = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<KnownFolderPrefix>? _folders;

    private sealed record Cached(DateTime WriteTimeUtc, int IconPx, bool Dark, JumpList List);

    // PKEY_AppUserModel_DestListProvidedTitle (propkey.h; no está en los metadatos de CsWin32).
    private static readonly PROPERTYKEY DestListProvidedTitle = new()
    {
        fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        pid = 27,
    };

    // PKEY_AppUserModel_DestListLogoUri (propkey.h; tampoco está): la imagen de una entrada de app empaquetada.
    private static readonly PROPERTYKEY DestListLogoUri = new()
    {
        fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        pid = 29,
    };

    // PKEY_AppUserModel_ActivationContext (propkey.h; tampoco está en los metadatos): los argumentos de una entrada de app empaquetada.
    private static readonly PROPERTYKEY ActivationContext = new()
    {
        fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
        pid = 20,
    };

    /// <summary>Carpeta de las listas personalizadas de todas las apps.</summary>
    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent\CustomDestinations");

    /// <summary>Carpetas que Windows reemplaza por GUID en el AUMID implícito (ver <see cref="JumpListAppId"/>).</summary>
    public IReadOnlyList<KnownFolderPrefix> KnownFolderPrefixes()
    {
        if (_folders is { } known) return known;
        var list = new List<KnownFolderPrefix>();
        foreach (string guid in new[] { JumpListAppId.SystemGuid, JumpListAppId.SystemX86Guid, JumpListAppId.WindowsGuid,
                     JumpListAppId.ProgramFilesX64Guid, JumpListAppId.ProgramFilesX86Guid })
        {
            if (KnownFolders.Resolve(Guid.Parse(guid)) is { Length: > 0 } path) list.Add(new KnownFolderPrefix(path, guid));
        }
        return _folders = list;
    }

    // ---- Qué archivo es de qué app ----

    /// <summary>Tras cuánto un índice de accesos directos que no conoce un ejecutable se vuelve a armar al pedirlo (no hay timer).</summary>
    private static readonly TimeSpan RebuildOnMissAfter = TimeSpan.FromMinutes(1);

    private readonly StaWorker _indexSta = new("ZeroBar.JumpLists.Index");
    private Task<IReadOnlyList<ShortcutAppId>>? _indexBuild;
    private IReadOnlyList<ShortcutAppId>? _shortcuts;
    private DateTime[] _shortcutStamps = [];
    private DateTime _shortcutsBuiltUtc;
    private bool _shortcutsStale;

    /// <summary>Las dos carpetas de programas del menú Inicio (del usuario y de todos), donde se buscan accesos directos con AUMID.</summary>
    public static IReadOnlyList<string> StartMenuRoots =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
    ];

    /// <summary>
    /// Ruta del archivo de listas personalizadas de la app del botón: el del primer AUMID candidato (<see cref="JumpListAppId.Candidates"/>)
    /// que tenga archivo; vacío si ninguno. <paramref name="foundShortcut"/> dice si el índice del Inicio conocía algún ejecutable del botón.
    /// </summary>
    public string FileFor(TaskButton button, IReadOnlyList<ShortcutAppId> shortcuts, out bool foundShortcut, out string appId)
    {
        bool found = false;
        string FromShortcuts(string exe)
        {
            string id = JumpListAppId.FromShortcuts(shortcuts, exe);
            found |= id.Length > 0;
            return id;
        }
        IReadOnlyList<string> candidates = JumpListAppId.Candidates(button, KnownFolderPrefixes(), w => PackagedApps.AppUserModelIdOf(w.Handle), FromShortcuts);
        foundShortcut = found;
        foreach (string id in candidates)
        {
            string path = Path.Combine(Folder, JumpListAppId.FileName(id));
            if (File.Exists(path)) { appId = id; return path; }
        }
        appId = "";
        return "";
    }

    /// <summary>Los AUMID candidatos del botón, en orden, esperando el índice del Inicio si hace falta (para diagnóstico).</summary>
    public async Task<IReadOnlyList<string>> CandidatesAsync(TaskButton button)
    {
        IReadOnlyList<ShortcutAppId> shortcuts = CurrentShortcuts() ?? await StartIndexBuild();
        return JumpListAppId.Candidates(button, KnownFolderPrefixes(), w => PackagedApps.AppUserModelIdOf(w.Handle), exe => JumpListAppId.FromShortcuts(shortcuts, exe));
    }

    public Task<JumpList> ReadAsync(TaskButton button, int iconPx, bool darkTheme)
    {
        ArgumentNullException.ThrowIfNull(button);
        try
        {
            return ReadWith(button, iconPx, darkTheme, ShortcutsNow());
        }
        catch (Exception ex)
        {
            WarnOnce(button.Name, $"jump list: no se pudo ubicar la de '{button.Name}'", ex);
            return Task.FromResult(JumpList.Empty);
        }
    }

    private Task<JumpList> ReadWith(TaskButton button, int iconPx, bool darkTheme, IReadOnlyList<ShortcutAppId> shortcuts)
    {
        try
        {
            string path = FileFor(button, shortcuts, out bool foundShortcut, out string appId);
            if (path.Length == 0)
            {
                // "Al no encontrar": si el índice no conocía el ejecutable y ya tiene un rato, se rearma en el próximo pedido.
                if (!foundShortcut)
                    lock (_gate)
                        if (DateTime.UtcNow - _shortcutsBuiltUtc > RebuildOnMissAfter) _shortcutsStale = true;
                return Task.FromResult(JumpList.Empty);
            }
            return ReadFileAsync(path, iconPx, appId, darkTheme);
        }
        catch (Exception ex)
        {
            WarnOnce(button.Name, $"jump list: no se pudo ubicar la de '{button.Name}'", ex);
            return Task.FromResult(JumpList.Empty);
        }
    }

    // El índice para usar ya. Armarlo tarda (~250 ms con ~120 accesos directos), más que lo que espera el menú: si no hay uno vigente
    // se arranca a armar en segundo plano (en su propio hilo STA, para no demorar la lectura de los archivos) y se usa el último
    // conocido, o ninguno la primera vez (solo les falta a las apps que dependen del acceso directo, como Discord, hasta el próximo menú).
    private IReadOnlyList<ShortcutAppId> ShortcutsNow()
    {
        if (CurrentShortcuts() is { } current) return current;
        _ = StartIndexBuild();
        lock (_gate) return _shortcuts ?? [];
    }

    private Task<IReadOnlyList<ShortcutAppId>> StartIndexBuild()
    {
        lock (_gate)
        {
            if (_indexBuild is { IsCompleted: false } running) return running;
            return _indexBuild = _indexSta.RunAsync(BuildShortcutIndex, CancellationToken.None);
        }
    }

    // El índice vigente, o null si todavía no se armó, si cambió la fecha de alguna carpeta raíz o si se marcó tras no encontrar.
    private IReadOnlyList<ShortcutAppId>? CurrentShortcuts()
    {
        DateTime[] stamps = RootStamps();
        lock (_gate)
            return _shortcuts is not null && !_shortcutsStale && stamps.AsSpan().SequenceEqual(_shortcutStamps) ? _shortcuts : null;
    }

    private static DateTime[] RootStamps() =>
        [.. StartMenuRoots.Select(r => r.Length > 0 && Directory.Exists(r) ? Directory.GetLastWriteTimeUtc(r) : default)];

    // En el hilo STA: los .lnk del Inicio (recursivo, sin seguir uniones como "Programas") con AUMID y destino.
    private IReadOnlyList<ShortcutAppId> BuildShortcutIndex()
    {
        DateTime[] stamps = RootStamps();
        var list = new List<ShortcutAppId>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        long start = Environment.TickCount64;
        foreach (string root in StartMenuRoots)
        {
            try
            {
                if (root.Length == 0 || !Directory.Exists(root)) continue;
                foreach (string lnk in Directory.EnumerateFiles(root, "*.lnk", options))
                    if (ShortcutOf(lnk) is { } entry) list.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                WarnOnce(root, $"jump list: no se pudo recorrer {root}", ex);
            }
        }
        lock (_gate)
        {
            _shortcuts = list;
            _shortcutStamps = stamps;
            _shortcutsBuiltUtc = DateTime.UtcNow;
            _shortcutsStale = false;
        }
        Log.Info($"jump list: índice del Inicio con {list.Count} accesos directos con AUMID ({Environment.TickCount64 - start} ms)");
        return list;
    }

    private static unsafe ShortcutAppId? ShortcutOf(string lnk)
    {
        IShellItem2* item = null;
        try
        {
            if (PInvoke.SHCreateItemFromParsingName(lnk, null, out item).Failed || item is null) return null;
            string aumid = ShellStrings.Property(item, PInvoke.PKEY_AppUserModel_ID) ?? "";
            if (aumid.Length == 0) return null;
            string target = ShellStrings.Property(item, PInvoke.PKEY_Link_TargetParsingPath) ?? "";
            return target.Length > 0 ? new ShortcutAppId(target, aumid) : null;
        }
        catch (COMException) { return null; }
        finally { if (item is not null) item->Release(); }
    }

    /// <summary>La jump list de ese archivo (con caché por fecha de modificación). Nunca falla.</summary>
    public Task<JumpList> ReadFileAsync(string path, int iconPx, string appId = "", bool darkTheme = true)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return Task.FromResult(JumpList.Empty);
            DateTime stamp = info.LastWriteTimeUtc;
            lock (_gate)
                if (_cache.TryGetValue(path, out Cached? hit) && hit.WriteTimeUtc == stamp && hit.IconPx == iconPx && hit.Dark == darkTheme)
                    return Task.FromResult(hit.List);
            return _sta.RunAsync(() => Load(path, stamp, iconPx, appId, darkTheme), CancellationToken.None)
                .ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : JumpList.Empty, TaskScheduler.Default);
        }
        catch (Exception ex)
        {
            WarnOnce(path, $"jump list: no se pudo leer {Path.GetFileName(path)}", ex);
            return Task.FromResult(JumpList.Empty);
        }
    }

    public void Launch(JumpListItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsSeparator) return;
        // La barra recibió el clic: le cede el primer plano a lo que se abra.
        PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
        _ = _sta.RunAsync(() =>
        {
            try { LaunchLink(item.Link); }
            catch (Exception ex) { Log.Warn($"jump list: no se pudo ejecutar '{item.Title}'", ex); }
            return true;
        }, CancellationToken.None);
    }

    private void WarnOnce(string key, string message, Exception? ex = null)
    {
        lock (_gate) if (!_warned.Add(key)) return;
        Log.Warn(message, ex);
    }

    // ---- En el hilo STA ----

    private JumpList Load(string path, DateTime stamp, int iconPx, string appId, bool darkTheme)
    {
        string file = Path.GetFileName(path);
        try
        {
            byte[] bytes;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length > MaxFileBytes) { WarnOnce(path, $"jump list: {file} es demasiado grande ({fs.Length} bytes)"); return JumpList.Empty; }
                bytes = new byte[fs.Length];
                fs.ReadExactly(bytes);
            }
            JumpListFileContents contents = JumpListFile.Parse(bytes);
            if (!contents.Complete) WarnOnce(path, $"jump list: {file} leída en parte ({contents.Problem})");

            var categories = new List<JumpListCategory>();
            int failed = 0;
            foreach (JumpListFileCategory category in contents.Categories)
            {
                if (category.Kind == JumpListFileCategoryKind.Known) continue; // recientes/frecuentes: AutomaticDestinations
                var items = new List<JumpListItem>(category.Entries.Count);
                foreach (JumpListFileEntry entry in category.Entries)
                {
                    if (ReadEntry(entry, iconPx, appId, darkTheme) is { } item) items.Add(item);
                    else failed++;
                }
                if (items.Count > 0) categories.Add(new JumpListCategory(category.Kind, category.Name, items));
            }
            if (failed > 0) WarnOnce(path, $"jump list: {file}: {failed} entradas no se pudieron leer");

            var list = new JumpList(categories);
            lock (_gate) _cache[path] = new Cached(stamp, iconPx, darkTheme, list);
            return list;
        }
        catch (Exception ex)
        {
            WarnOnce(path, $"jump list: no se pudo leer {file}", ex);
            return JumpList.Empty;
        }
    }

    private static unsafe JumpListItem? ReadEntry(JumpListFileEntry entry, int iconPx, string appId, bool darkTheme)
    {
        IPersistStream* persist = null;
        IShellLinkW* link = null;
        IPropertyStore* store = null;
        try
        {
            if (!TryLoad(entry, out persist)) return null;
            if (persist->QueryInterface(out link).Failed || link is null) return null;
            persist->QueryInterface(out store);

            bool separator = store is not null && ReadBool(store, PInvoke.PKEY_AppUserModel_IsDestListSeparator);
            if (separator) return new JumpListItem("", true, entry);

            string title = store is not null ? ResolveIndirect(ReadString(store, PInvoke.PKEY_Title)) : "";
            // Las apps empaquetadas (Windows.UI.StartScreen.JumpList) dejan PKEY_Title vacío y ponen el título acá.
            if (title.Length == 0 && store is not null) title = ResolveIndirect(ReadString(store, DestListProvidedTitle));
            if (title.Length == 0) title = ResolveIndirect(Description(link));
            // Un destino que no es un archivo (p. ej. el AUMID de una app empaquetada) no sirve de título: sin título no se muestra.
            if (title.Length == 0 && TargetPath(link) is { Length: > 0 } target && target.Contains('\\')) title = Path.GetFileNameWithoutExtension(target);

            // Las entradas de apps empaquetadas traen su imagen (foto del chat, ícono del perfil) en DestListLogoUri; el ícono del link
            // es uno genérico. Si la imagen no se encuentra, sin ícono: el menú pone el de la app.
            string logo = store is not null ? ReadString(store, DestListLogoUri) : "";
            if (logo.Length > 0)
            {
                string owner = store is not null && ReadString(store, PInvoke.PKEY_AppUserModel_ID) is { Length: > 0 } own ? own : appId;
                return new JumpListItem(title, false, entry) { IconPath = iconPx > 0 ? ResolveLogo(logo, owner, iconPx, darkTheme) : "" };
            }
            return new JumpListItem(title, false, entry) { Icon = iconPx > 0 ? LinkIcon(link, iconPx) : null };
        }
        catch (COMException) { return null; }
        finally
        {
            if (store is not null) store->Release();
            if (link is not null) link->Release();
            if (persist is not null) persist->Release();
        }
    }

    /// <summary>
    /// Archivo de la imagen de <paramref name="uri"/> (<c>ms-appx</c>, <c>ms-appdata</c> o ruta) para la app <paramref name="appId"/>:
    /// el exacto o la variante con calificadores más cercana a <paramref name="sizePx"/> en la misma carpeta. Vacío si no se encuentra.
    /// </summary>
    public static string ResolveLogo(string uri, string appId, int sizePx, bool darkTheme)
    {
        try
        {
            string family = PackageAssets.FamilyNameOf(appId);
            bool needsInstall = uri.StartsWith("ms-appx:", StringComparison.OrdinalIgnoreCase);
            string install = needsInstall ? PackagedApps.InstallPath(family) : "";
            string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            string path = PackageAssets.Resolve(uri, install, family, packages);
            if (path.Length == 0) return "";
            if (File.Exists(path)) return path;
            string? dir = Path.GetDirectoryName(path);
            if (dir is null || !Directory.Exists(dir)) return "";
            string? variant = PackageAssets.PickVariant(Path.GetFileName(path),
                Directory.EnumerateFiles(dir, Path.GetFileNameWithoutExtension(path) + ".*").Select(Path.GetFileName).OfType<string>(), sizePx, darkTheme);
            return variant is null ? "" : Path.Combine(dir, variant);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    // Crea el objeto por su CLSID y le carga los bytes con IPersistStream.Load desde un stream en memoria.
    private static unsafe bool TryLoad(JumpListFileEntry entry, out IPersistStream* persist)
    {
        persist = null;
        IStream* stream = null;
        try
        {
            fixed (byte* data = entry.Data) stream = PInvoke.SHCreateMemStream(data, (uint)entry.Data.Length);
            if (stream is null) return false;
            Guid clsid = entry.Clsid, iid = typeof(IPersistStream).GUID;
            void* obj = null;
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, &obj).Failed || obj is null) return false;
            persist = (IPersistStream*)obj;
            persist->Load(stream); // lanza COMException si los bytes no sirven
            return true;
        }
        catch (COMException)
        {
            if (persist is not null) persist->Release();
            persist = null;
            return false;
        }
        finally { if (stream is not null) stream->Release(); }
    }

    private static unsafe string ReadString(IPropertyStore* store, in PROPERTYKEY key)
    {
        PROPVARIANT value = default;
        try
        {
            fixed (PROPERTYKEY* k = &key) store->GetValue(k, &value);
            return value.vt switch
            {
                VARENUM.VT_LPWSTR => value.pwszVal.ToString() ?? "",
                VARENUM.VT_BSTR => value.bstrVal.ToString() ?? "",
                _ => "",
            };
        }
        catch (COMException) { return ""; }
        finally { PInvoke.PropVariantClear(&value); }
    }

    private static unsafe bool ReadBool(IPropertyStore* store, in PROPERTYKEY key)
    {
        PROPVARIANT value = default;
        try
        {
            fixed (PROPERTYKEY* k = &key) store->GetValue(k, &value);
            return value.vt == VARENUM.VT_BOOL && value.boolVal != 0;
        }
        catch (COMException) { return false; }
        finally { PInvoke.PropVariantClear(&value); }
    }

    // "@archivo.dll,-123" y similares → el texto del recurso; si no se puede, vacío (no se muestra la cadena cruda). Un
    // "ms-resource:" suelto necesita el paquete de la app: tampoco se muestra.
    private static unsafe string ResolveIndirect(string text)
    {
        if (text.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return "";
        if (!text.StartsWith('@')) return text;
        const int Size = 1024;
        char* buffer = stackalloc char[Size];
        fixed (char* source = text)
            if (PInvoke.SHLoadIndirectString(source, buffer, Size, null).Failed) return "";
        return new string(buffer);
    }

    private const int MaxPath = 1024;

    // Los getters de IShellLinkW que CsWin32 genera sin HRESULT lanzan COMException; un fallo = vacío.
    private static unsafe string Description(IShellLinkW* link)
    {
        char* buffer = stackalloc char[MaxPath];
        buffer[0] = '\0';
        try { link->GetDescription(buffer, MaxPath); return new string(buffer); }
        catch (COMException) { return ""; }
    }

    private static unsafe string TargetPath(IShellLinkW* link)
    {
        char* buffer = stackalloc char[MaxPath];
        buffer[0] = '\0';
        // S_FALSE (sin ruta, p. ej. un destino que no es un archivo) deja el buffer vacío.
        return link->GetPath(buffer, MaxPath, null, 0).Succeeded ? new string(buffer) : "";
    }

    private static unsafe string Arguments(IShellLinkW* link)
    {
        char* buffer = stackalloc char[MaxPath * 4];
        buffer[0] = '\0';
        try { link->GetArguments(buffer, MaxPath * 4); return new string(buffer); }
        catch (COMException) { return ""; }
    }

    private static unsafe string WorkingDirectory(IShellLinkW* link)
    {
        char* buffer = stackalloc char[MaxPath];
        buffer[0] = '\0';
        try { link->GetWorkingDirectory(buffer, MaxPath); return new string(buffer); }
        catch (COMException) { return ""; }
    }

    // El ícono del link: su IconLocation (archivo + índice) si tiene; si no, el del destino (como lo dibuja el shell).
    private static unsafe IconPixels? LinkIcon(IShellLinkW* link, int size)
    {
        char* buffer = stackalloc char[MaxPath];
        buffer[0] = '\0';
        int index = 0;
        try { link->GetIconLocation(buffer, MaxPath, &index); }
        catch (COMException) { buffer[0] = '\0'; }
        if (buffer[0] != '\0')
        {
            string file = Environment.ExpandEnvironmentVariables(new string(buffer));
            if (ExtractIcon(file, index, size) is { } fromFile) return fromFile;
        }
        ITEMIDLIST* pidl = null;
        IShellItem* item = null;
        try
        {
            if (link->GetIDList(&pidl).Failed || pidl is null) return null;
            Guid iid = typeof(IShellItem).GUID;
            void* obj = null;
            if (PInvoke.SHCreateItemFromIDList(pidl, &iid, &obj).Failed || obj is null) return null;
            item = (IShellItem*)obj;
            return AppShell.RenderIcon(item, size);
        }
        catch (COMException) { return null; }
        finally
        {
            if (item is not null) item->Release();
            if (pidl is not null) PInvoke.CoTaskMemFree(pidl);
        }
    }

    private static unsafe IconPixels? ExtractIcon(string file, int index, int size)
    {
        HICON icon = default;
        try
        {
            uint sizes = (uint)(size & 0xFFFF) | ((uint)(size & 0xFFFF) << 16);
            fixed (char* f = file)
                if (PInvoke.SHDefExtractIcon(f, index, 0, &icon, null, sizes).Failed || icon.IsNull) return null;
            return IconToPixels(icon);
        }
        catch (COMException) { return null; }
        finally { if (!icon.IsNull) PInvoke.DestroyIcon(icon); }
    }

    // HICON → BGRA premultiplicado. Los íconos con alfa traen el color sin premultiplicar; los viejos (sin alfa) usan la máscara.
    private static unsafe IconPixels? IconToPixels(HICON icon)
    {
        ICONINFO info = default;
        try
        {
            if (!PInvoke.GetIconInfo(icon, &info) || info.hbmColor.IsNull) return null;
            IconPixels? color = AppShell.ReadPixels(info.hbmColor, forceOpaque: false);
            if (color is null) return null;
            byte[] px = color.Bgra;
            bool anyAlpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { anyAlpha = true; break; }
            if (anyAlpha)
            {
                for (int i = 0; i < px.Length; i += 4)
                {
                    int a = px[i + 3];
                    px[i] = (byte)(px[i] * a / 255);
                    px[i + 1] = (byte)(px[i + 1] * a / 255);
                    px[i + 2] = (byte)(px[i + 2] * a / 255);
                }
                return color;
            }
            // Sin alfa: la máscara dice qué es transparente (blanco en la máscara = fondo).
            IconPixels? mask = info.hbmMask.IsNull ? null : AppShell.ReadPixels(info.hbmMask, forceOpaque: true);
            for (int i = 0; i < px.Length; i += 4)
            {
                bool transparent = mask is not null && i < mask.Bgra.Length && mask.Bgra[i] != 0;
                if (transparent) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0; }
                else px[i + 3] = 255;
            }
            return color;
        }
        finally
        {
            if (!info.hbmColor.IsNull) PInvoke.DeleteObject(info.hbmColor);
            if (!info.hbmMask.IsNull) PInvoke.DeleteObject(info.hbmMask);
        }
    }

    /// <summary>
    /// Ejecuta el link como Windows. Una entrada de una app empaquetada (AUMID + contexto de activación en sus propiedades, como las
    /// escribe <c>Windows.UI.StartScreen.JumpList</c>) se activa con <c>IApplicationActivationManager</c> pasándole ese contexto como
    /// argumentos. El resto: <c>ShellExecuteEx</c> sobre el destino (el IDList del link, así andan también los que no apuntan a un
    /// archivo), con sus argumentos, carpeta de trabajo y modo de ventana, y "runas" si el link pide ejecutar como administrador.
    /// </summary>
    private static unsafe void LaunchLink(JumpListFileEntry entry)
    {
        IPersistStream* persist = null;
        IShellLinkW* link = null;
        IShellLinkDataList* data = null;
        IPropertyStore* store = null;
        ITEMIDLIST* pidl = null;
        try
        {
            if (!TryLoad(entry, out persist)) throw new InvalidOperationException("el link no se pudo cargar");
            if (persist->QueryInterface(out link).Failed || link is null) throw new InvalidOperationException("no es un IShellLink");
            if (persist->QueryInterface(out store).Succeeded && store is not null)
            {
                string context = ReadString(store, ActivationContext), aumid = ReadString(store, PInvoke.PKEY_AppUserModel_ID);
                if (context.Length > 0 && aumid.Length > 0 && TryActivatePackaged(aumid, context)) return;
            }
            bool runAs = false;
            if (persist->QueryInterface(out data).Succeeded && data is not null)
            {
                uint flags = 0;
                try { data->GetFlags(&flags); } catch (COMException) { flags = 0; }
                runAs = (flags & (uint)SHELL_LINK_DATA_FLAGS.SLDF_RUNAS_USER) != 0;
            }
            if (link->GetIDList(&pidl).Failed) pidl = null;
            string path = pidl is null ? TargetPath(link) : "";
            if (pidl is null && path.Length == 0) throw new InvalidOperationException("el link no tiene destino");
            string args = Arguments(link);
            string dir = Environment.ExpandEnvironmentVariables(WorkingDirectory(link));
            SHOW_WINDOW_CMD showCmd = 0;
            try { link->GetShowCmd(&showCmd); } catch (COMException) { showCmd = 0; }
            int show = showCmd == 0 ? (int)SHOW_WINDOW_CMD.SW_SHOWNORMAL : (int)showCmd;

            fixed (char* verb = runAs ? "runas" : null)
            fixed (char* file = path.Length > 0 ? path : null)
            fixed (char* parameters = args.Length > 0 ? args : null)
            fixed (char* directory = dir.Length > 0 && Directory.Exists(dir) ? dir : null)
            {
                var sei = new SHELLEXECUTEINFOW
                {
                    cbSize = (uint)sizeof(SHELLEXECUTEINFOW),
                    fMask = PInvoke.SEE_MASK_NOASYNC | (pidl is not null ? PInvoke.SEE_MASK_INVOKEIDLIST : 0),
                    lpVerb = verb,
                    lpFile = file,
                    lpParameters = parameters,
                    lpDirectory = directory,
                    lpIDList = pidl,
                    nShow = show,
                };
                if (!PInvoke.ShellExecuteEx(ref sei))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != 1223) throw new System.ComponentModel.Win32Exception(error); // 1223 = el usuario canceló el UAC
                }
            }
        }
        finally
        {
            if (pidl is not null) PInvoke.CoTaskMemFree(pidl);
            if (store is not null) store->Release();
            if (data is not null) data->Release();
            if (link is not null) link->Release();
            if (persist is not null) persist->Release();
        }
    }

    // Activa una app empaquetada con argumentos. false si no se pudo (entonces se intenta con ShellExecuteEx).
    private static unsafe bool TryActivatePackaged(string aumid, string arguments)
    {
        Guid clsid = typeof(ApplicationActivationManager).GUID, iid = typeof(IApplicationActivationManager).GUID;
        void* obj = null;
        try
        {
            if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_LOCAL_SERVER, &iid, &obj).Failed || obj is null) return false;
            ((IApplicationActivationManager*)obj)->ActivateApplication(aumid, arguments, ACTIVATEOPTIONS.AO_NONE, out _);
            return true;
        }
        catch (COMException ex)
        {
            Log.Warn($"jump list: no se pudo activar {aumid}; se intenta abrir el link", ex);
            return false;
        }
        finally { if (obj is not null) ((IApplicationActivationManager*)obj)->Release(); }
    }

    public void Dispose()
    {
        _sta.Dispose();
        _indexSta.Dispose();
    }
}
