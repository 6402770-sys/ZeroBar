using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Portada del reproductor lista para pintar: se decodifica al tamaño final (SPEC §Presupuesto: sin guardar el original en memoria) y se
/// congela. El pincel resultante rellena un <c>Border</c> con radio, así el recorte redondeado sale solo.
/// </summary>
internal static class MediaArt
{
    /// <summary>
    /// Decodifica <paramref name="bytes"/> para cubrir una caja de <paramref name="boxWidthPx"/>×<paramref name="boxHeightPx"/> píxeles
    /// físicos con <c>UniformToFill</c> (el lado justo, sin agrandar la imagen). null si no es una imagen válida.
    /// </summary>
    public static ImageBrush? CreateBrush(byte[] bytes, int boxWidthPx, int boxHeightPx)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            // Primero solo las dimensiones (sin decodificar píxeles), para saber a qué ancho decodificar.
            BitmapFrame frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if (width <= 0 || height <= 0) return null;

            double factor = Math.Max(boxWidthPx / (double)width, boxHeightPx / (double)height);
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad; // lee todo ahora: el stream se puede soltar
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (factor < 1) image.DecodePixelWidth = Math.Max(1, (int)Math.Ceiling(width * factor));
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();

            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            return brush;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or IOException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn("multimedia: no se pudo decodificar la portada", ex);
            return null;
        }
    }
}
