using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace ZeroBar.Platform.Tray;

/// <summary>Carpetas conocidas de Windows por GUID (<c>SHGetKnownFolderPath</c>), con caché: no cambian mientras corre la app.</summary>
public static class KnownFolders
{
    private static readonly Dictionary<Guid, string?> Cache = [];
    private static readonly object Gate = new();

    /// <summary>La ruta de la carpeta, o null si el GUID no es una carpeta conocida de este equipo.</summary>
    public static string? Resolve(Guid folderId)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(folderId, out string? known)) return known;
            string? path = null;
            try
            {
                // El handle seguro libera el buffer con CoTaskMemFree.
                if (PInvoke.SHGetKnownFolderPath(folderId, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, null, out var buffer).Succeeded)
                {
                    using (buffer) path = Marshal.PtrToStringUni(buffer.DangerousGetHandle());
                }
            }
            catch (Exception) { path = null; }
            Cache[folderId] = path;
            return path;
        }
    }
}
