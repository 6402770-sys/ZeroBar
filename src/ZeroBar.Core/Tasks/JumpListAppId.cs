using System.Text;

namespace ZeroBar.Core.Tasks;

/// <summary>Carpeta conocida que Windows reemplaza por su GUID al armar el AUMID implícito de un ejecutable.</summary>
public sealed record KnownFolderPrefix(string Path, string Guid);

/// <summary>
/// Qué archivo de <c>CustomDestinations</c> es de qué app. Puro.
/// <para>El nombre es <c>&lt;hash&gt;.customDestinations-ms</c>, con hash = CRC-64 del AppUserModelID en mayúsculas, en UTF-16LE:
/// polinomio reflejado <c>0x92C64265D32139A4</c>, valor inicial todo unos, sin XOR final, en hexadecimal en minúsculas sin ceros a la
/// izquierda (hay archivos de 15 dígitos). Verificado contra los archivos reales (p. ej. <c>Microsoft.Windows.Explorer</c> →
/// <c>f01b4d95cf55d32a</c>).</para>
/// <para>Una app Win32 sin AUMID explícito tiene uno implícito: la ruta de su ejecutable con la carpeta conocida del principio cambiada
/// por su GUID (System, SystemX86, Windows, ProgramFiles x64 y x86); fuera de esas carpetas, la ruta tal cual (como lo lista
/// <c>Get-StartApps</c>).</para>
/// </summary>
public static class JumpListAppId
{
    public const string Extension = ".customDestinations-ms";

    // FOLDERID_* de KnownFolders.h.
    public const string SystemGuid = "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}";
    public const string SystemX86Guid = "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}";
    public const string WindowsGuid = "{F38BF404-1D43-42F2-9305-67DE0B28FC23}";
    public const string ProgramFilesX64Guid = "{6D809377-6AF0-444B-8957-A3773F02200E}";
    public const string ProgramFilesX86Guid = "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}";

    private const ulong Polynomial = 0x92C64265D32139A4;
    private static readonly ulong[] Table = BuildTable();

    private static ulong[] BuildTable()
    {
        var table = new ulong[256];
        for (uint i = 0; i < 256; i++)
        {
            ulong c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ Polynomial : c >> 1;
            table[i] = c;
        }
        return table;
    }

    /// <summary>El hash del nombre de archivo (sin extensión) para ese AppUserModelID; vacío si no hay AUMID.</summary>
    public static string Hash(string? appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "";
        ulong crc = ulong.MaxValue;
        foreach (byte b in Encoding.Unicode.GetBytes(appId.Trim().ToUpperInvariant()))
            crc = Table[(byte)(crc ^ b)] ^ (crc >> 8);
        return crc.ToString("x");
    }

    /// <summary>Nombre del archivo de listas personalizadas de ese AUMID (<c>&lt;hash&gt;.customDestinations-ms</c>); vacío si no hay.</summary>
    public static string FileName(string? appId) => Hash(appId) is { Length: > 0 } h ? h + Extension : "";

    /// <summary>
    /// AUMID implícito de un ejecutable: la carpeta conocida más larga que lo contiene cambiada por su GUID, o la ruta tal cual. Vacío
    /// si no hay ruta.
    /// </summary>
    public static string ImplicitAppId(string? exePath, IReadOnlyList<KnownFolderPrefix> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        if (string.IsNullOrWhiteSpace(exePath)) return "";
        string exe = Environment.ExpandEnvironmentVariables(exePath.Trim().Trim('"')).Replace('/', '\\');
        KnownFolderPrefix? best = null;
        foreach (KnownFolderPrefix f in folders)
        {
            string prefix = f.Path.TrimEnd('\\');
            if (prefix.Length == 0 || exe.Length <= prefix.Length + 1 || exe[prefix.Length] != '\\') continue;
            if (!exe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            if (best is null || prefix.Length > best.Path.TrimEnd('\\').Length) best = f;
        }
        return best is null ? exe : best.Guid + exe[best.Path.TrimEnd('\\').Length..];
    }

    /// <summary>
    /// Los AppUserModelID con los que la app del botón puede haber escrito su jump list, del más al menos seguro y sin repetidos (quien
    /// llama usa el primero que tenga archivo):
    /// <list type="number">
    /// <item>El explícito de la fijada o de una ventana (el Explorador tiene el suyo conocido).</item>
    /// <item>El de la app empaquetada del proceso de una ventana (<paramref name="processAumid"/>: Platform lo lee del proceso; las apps
    /// de escritorio empaquetadas, como Terminal o WhatsApp, no se lo ponen a la ventana).</item>
    /// <item>El del acceso directo del Inicio que apunta al ejecutable (<paramref name="shortcutAumid"/>): las apps que lo fijan solo para
    /// su proceso (<c>SetCurrentProcessExplicitAppUserModelID</c>, p. ej. Electron/Squirrel como Discord) no lo exponen en la ventana.</item>
    /// <item>El implícito del ejecutable.</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<string> Candidates(TaskButton button, IReadOnlyList<KnownFolderPrefix> folders,
        Func<TaskWindow, string>? processAumid = null, Func<string, string>? shortcutAumid = null)
    {
        ArgumentNullException.ThrowIfNull(button);
        ArgumentNullException.ThrowIfNull(folders);
        var result = new List<string>(4);
        void Add(string? id)
        {
            if (!string.IsNullOrWhiteSpace(id) && !result.Contains(id.Trim(), StringComparer.OrdinalIgnoreCase)) result.Add(id.Trim());
        }

        if (button.Pin is { } pin) Add(AppIdentity.EffectiveAumid(pin.AppUserModelId, pin.TargetPath));
        foreach (TaskWindow w in button.Windows) Add(AppIdentity.EffectiveAumid(w.AppUserModelId, w.ExePath));
        if (processAumid is not null)
            foreach (TaskWindow w in button.Windows)
                if (w.AppUserModelId.Length == 0) Add(processAumid(w));

        // Ejecutables del botón: el destino de la fijada (o la fijada si es un .exe) y los de sus ventanas.
        var exes = new List<string>();
        if (button.Pin is { TargetPath.Length: > 0 } target) exes.Add(target.TargetPath);
        else if (button.Pin is { } p && p.App.Path.Length > 0 && !AppIdentity.IsShortcut(p.App.Path)) exes.Add(p.App.Path);
        foreach (TaskWindow w in button.Windows) if (w.ExePath.Length > 0) exes.Add(w.ExePath);
        if (shortcutAumid is not null) foreach (string exe in exes) Add(shortcutAumid(exe));
        foreach (string exe in exes) Add(ImplicitAppId(exe, folders));
        return result;
    }

    /// <summary>
    /// El AUMID del acceso directo que lanza ese ejecutable: el que apunta exactamente a él o, si no hay, el que apunta a un ejecutable
    /// con el mismo nombre en una carpeta que lo contiene (el lanzador de Squirrel: <c>Discord\Discord.exe</c> abre
    /// <c>Discord\app-1.0.9271\Discord.exe</c>); entre esos, el de la carpeta más profunda. Vacío si ninguno.
    /// </summary>
    public static string FromShortcuts(IReadOnlyList<ShortcutAppId> shortcuts, string? exePath)
    {
        ArgumentNullException.ThrowIfNull(shortcuts);
        string exe = AppIdentity.NormalizePath(exePath);
        if (exe.Length == 0) return "";
        string name = FileNameOf(exe), dir = DirectoryOf(exe);
        string best = "";
        int bestDepth = -1;
        foreach (ShortcutAppId s in shortcuts)
        {
            if (s.AppUserModelId.Length == 0) continue;
            string target = AppIdentity.NormalizePath(s.TargetPath);
            if (target == exe) return s.AppUserModelId;
            string targetDir = DirectoryOf(target);
            if (FileNameOf(target) != name || targetDir.Length == 0 || !dir.StartsWith(targetDir + "\\", StringComparison.Ordinal)) continue;
            if (targetDir.Length > bestDepth) { best = s.AppUserModelId; bestDepth = targetDir.Length; }
        }
        return best;
    }

    private static string FileNameOf(string path) => path[(path.LastIndexOf('\\') + 1)..];
    private static string DirectoryOf(string path) => path.LastIndexOf('\\') is var i and > 0 ? path[..i] : "";
}

/// <summary>Un acceso directo del Inicio con AUMID: su destino y el AUMID (los lee Platform).</summary>
public sealed record ShortcutAppId(string TargetPath, string AppUserModelId);
