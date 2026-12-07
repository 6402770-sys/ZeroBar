using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Threading;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// Datos de apps empaquetadas (MSIX/Store) que no dan las ventanas: el AUMID del proceso dueño de una ventana y la carpeta de
/// instalación de un paquete. Llamadas de kernel32 (appmodel.h), baratas; la carpeta se guarda por familia. Cualquier hilo; nunca lanza.
/// </summary>
public static class PackagedApps
{
    private static readonly Dictionary<string, string> InstallPaths = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();

    /// <summary>AUMID de la app empaquetada dueña de la ventana (<c>GetApplicationUserModelId</c>); vacío si no es empaquetada.</summary>
    public static unsafe string AppUserModelIdOf(long hwnd)
    {
        try
        {
            uint pid = 0;
            _ = PInvoke.GetWindowThreadProcessId(new HWND((nint)hwnd), &pid);
            if (pid == 0) return "";
            using var process = PInvoke.OpenProcess_SafeHandle(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (process.IsInvalid) return "";
            const int Size = 256; // APPLICATION_USER_MODEL_ID_MAX_LENGTH = 130
            char* buffer = stackalloc char[Size];
            uint length = Size;
            return PInvoke.GetApplicationUserModelId((HANDLE)process.DangerousGetHandle(), &length, buffer) == WIN32_ERROR.ERROR_SUCCESS
                ? new string(buffer)
                : "";
        }
        catch (Exception) { return ""; }
    }

    /// <summary>Carpeta de instalación del paquete de esa familia para el usuario actual; vacío si no está instalado.</summary>
    public static string InstallPath(string familyName)
    {
        if (string.IsNullOrWhiteSpace(familyName)) return "";
        lock (Gate)
            if (InstallPaths.TryGetValue(familyName, out string? known)) return known;
        string path = "";
        try
        {
            foreach (string fullName in FullNames(familyName))
                if (PathOf(fullName) is { Length: > 0 } p && Directory.Exists(p)) { path = p; break; }
        }
        catch (Exception) { path = ""; }
        lock (Gate) InstallPaths[familyName] = path;
        return path;
    }

    private static unsafe List<string> FullNames(string familyName)
    {
        uint count = 0, chars = 0;
        WIN32_ERROR first;
        fixed (char* family = familyName) first = PInvoke.GetPackagesByPackageFamily(family, &count, null, &chars, default);
        if (first != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER || count == 0 || chars == 0) return [];
        var names = new PWSTR[count];
        var buffer = new char[chars];
        fixed (char* family = familyName)
        fixed (PWSTR* n = names)
        fixed (char* b = buffer)
        {
            if (PInvoke.GetPackagesByPackageFamily(family, &count, n, &chars, b) != WIN32_ERROR.ERROR_SUCCESS) return [];
            var list = new List<string>((int)count);
            for (int i = 0; i < count; i++) if (n[i].Value is not null) list.Add(n[i].ToString());
            return list;
        }
    }

    private static unsafe string PathOf(string fullName)
    {
        uint length = 0;
        fixed (char* name = fullName)
        {
            if (PInvoke.GetPackagePathByFullName(name, &length, default) != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER || length == 0) return "";
            char* buffer = stackalloc char[(int)length];
            return PInvoke.GetPackagePathByFullName(name, &length, buffer) == WIN32_ERROR.ERROR_SUCCESS ? new string(buffer) : "";
        }
    }
}
