// Origen: ZeroStart/src/ZeroStart.App/Settings/DesktopBrush.cs (gradiente del acento) + fondo de pantalla real del usuario si se puede leer
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Theme;

namespace ZeroBar.App.Settings;

/// <summary>
/// "Escritorio" de la vista previa de Apariencia: el fondo de pantalla del usuario (<c>HKCU\Control Panel\Desktop\WallPaper</c> o el
/// <c>TranscodedWallpaper</c> de las presentaciones), decodificado a poco más de la mitad de un FullHD, o, si no hay imagen legible
/// (color sólido, archivo ausente o ilegible), el gradiente del acento de ZeroStart. Sin caché estático: lo toma cada página y lo suelta con ella.
/// </summary>
public static class DesktopBrush
{
    private const int DecodeWidth = 960;

    public static Brush Create(Argb accent)
    {
        if (TryWallpaper() is { } wallpaper) return wallpaper;

        var (start, end) = DesktopPreview.Gradient(accent);
        var gradient = new LinearGradientBrush(
            Color.FromRgb(start.R, start.G, start.B), Color.FromRgb(end.R, end.G, end.B), new Point(0, 0), new Point(1, 1));
        gradient.Freeze();
        return gradient;
    }

    private static Brush? TryWallpaper()
    {
        foreach (string path in Candidates())
        {
            try
            {
                if (!File.Exists(path)) continue;
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.DecodePixelWidth = DecodeWidth;
                image.CacheOption = BitmapCacheOption.OnLoad; // no deja el archivo abierto
                image.EndInit();
                image.Freeze();
                var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
                brush.Freeze();
                return brush;
            }
            catch (Exception ex) // formato no soportado, archivo bloqueado o ruta rara: se prueba el siguiente
            {
                Log.Warn($"vista previa: no se pudo leer el fondo de pantalla {Path.GetFileName(path)}", ex);
            }
        }
        return null;
    }

    private static IEnumerable<string> Candidates()
    {
        string? registry = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            registry = key?.GetValue("WallPaper") as string;
        }
        catch { /* sin acceso al registro: queda el transcodificado */ }
        if (!string.IsNullOrWhiteSpace(registry)) yield return registry;

        string themes = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes");
        yield return Path.Combine(themes, "TranscodedWallpaper");
    }
}
