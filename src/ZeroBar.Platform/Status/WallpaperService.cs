using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>Lo que hay en la carpeta de fondos: su estado y las imágenes (ordenadas por nombre, hasta <see cref="WallpaperText.MaxImages"/>).</summary>
public sealed record WallpaperFolderListing(WallpaperFolderState State, IReadOnlyList<string> Images);

/// <summary>
/// Fondo de pantalla (T17g) con <c>IDesktopWallpaper</c> (CsWin32). <see cref="SetAsync"/> lo cambia en todos los monitores
/// (<c>SetWallpaper(null, ruta)</c>; la posición —relleno, ajustar— no se toca) y <see cref="GetCurrentAsync"/> lee la ruta actual
/// (<c>GetWallpaper(null)</c>; con monitores con fondos distintos puede fallar: se toma como desconocida). Las llamadas COM corren en un hilo STA
/// propio (<see cref="ComThread"/>) con plazo de <see cref="CallTimeout"/>; el objeto se crea y se suelta en cada llamada. La carpeta se lee en
/// un hilo del pool (sin recursión), y es lo que se vuelve a pedir en cada apertura del panel y antes de cada cambio.
/// </summary>
public sealed unsafe class WallpaperService : IDisposable
{
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private ComThread? _thread;

    /// <summary>Ruta del fondo actual; null si es desconocida (monitores distintos, sin fondo, plazo vencido o error).</summary>
    public Task<string?> GetCurrentAsync() => RunAsync<string?>("leer el fondo", GetNow, null, null);

    /// <summary>Pone <paramref name="path"/> como fondo de todos los monitores. false si falló o venció el plazo.</summary>
    public Task<bool> SetAsync(string path) => RunAsync("cambiar el fondo", () => SetNow(path), false, false);

    /// <summary>Las imágenes de primer nivel de <paramref name="folder"/> (fuera del hilo de UI).</summary>
    public static Task<WallpaperFolderListing> ListAsync(string folder) => Task.Run(() =>
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return new WallpaperFolderListing(WallpaperFolderState.Missing, []);
            IReadOnlyList<string> images = WallpaperText.FilterImages(Directory.EnumerateFiles(folder));
            return new WallpaperFolderListing(images.Count == 0 ? WallpaperFolderState.Empty : WallpaperFolderState.Ok, images);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"fondos: no se pudo leer la carpeta '{folder}'", ex);
            return new WallpaperFolderListing(WallpaperFolderState.Missing, []);
        }
    });

    public void Dispose()
    {
        _thread?.Complete();
        _thread = null;
    }

    private Task<T> RunAsync<T>(string what, Func<T> work, T timedOut, T failed) =>
        (_thread ??= new ComThread("ZeroBar.Wallpaper", "fondos", "el escritorio", () => { }))
            .RunAsync(what, work, timedOut, failed, CallTimeout);

    // ---- Hilo COM ----

    private static IDesktopWallpaper* Create(out HRESULT hr)
    {
        Guid clsid = typeof(DesktopWallpaper).GUID, iid = IDesktopWallpaper.IID_Guid;
        IDesktopWallpaper* wallpaper = null;
        hr = PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_LOCAL_SERVER | CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&wallpaper);
        return hr.Failed ? null : wallpaper;
    }

    private static string? GetNow()
    {
        IDesktopWallpaper* wallpaper = Create(out HRESULT hr);
        if (wallpaper is null)
        {
            Log.Warn($"fondos: CoCreateInstance devolvió 0x{hr.Value:X8}");
            return null;
        }
        try
        {
            PWSTR text = default;
            try { wallpaper->GetWallpaper(default, &text); }
            catch (System.Runtime.InteropServices.COMException) { return null; } // monitores con fondos distintos: desconocido
            if (text.Value is null) return null;
            string path = text.ToString();
            PInvoke.CoTaskMemFree(text.Value);
            return path.Length == 0 ? null : path;
        }
        finally { wallpaper->Release(); }
    }

    private static bool SetNow(string path)
    {
        IDesktopWallpaper* wallpaper = Create(out HRESULT hr);
        if (wallpaper is null)
        {
            Log.Warn($"fondos: CoCreateInstance devolvió 0x{hr.Value:X8}");
            return false;
        }
        try
        {
            try
            {
                fixed (char* p = path) wallpaper->SetWallpaper(default, new PCWSTR(p));
                return true;
            }
            catch (System.Runtime.InteropServices.COMException ex)
            {
                Log.Warn($"fondos: SetWallpaper falló (0x{ex.HResult:X8}) para '{path}'");
                return false;
            }
        }
        finally { wallpaper->Release(); }
    }
}
