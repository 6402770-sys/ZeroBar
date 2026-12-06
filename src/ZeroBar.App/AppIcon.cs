// Origen: ZeroStart/src/ZeroStart.App/AppIcon.cs
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ZeroBar.App;

/// <summary>Ícono de la app (Assets/zerostart.ico embebido como Resource): elige el frame más cercano al tamaño pedido.</summary>
public static class AppIcon
{
    public static readonly Uri Uri = new("pack://application:,,,/Assets/zerostart.ico");

    public static ImageSource Load(int size)
    {
        var decoder = new IconBitmapDecoder(Uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapFrame best = decoder.Frames[0];
        foreach (var f in decoder.Frames)
            if (f.PixelWidth >= size && (best.PixelWidth < size || f.PixelWidth < best.PixelWidth)) best = f;
        best.Freeze();
        return best;
    }
}
