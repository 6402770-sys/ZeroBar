using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Apps;

/// <summary>
/// El ícono pequeño de una ventana ajena (T15c, widget de Título de ventana): <c>WM_GETICON</c> (pequeño, pequeño 2, grande; con tope de espera
/// y sin colgarse con una ventana colgada) y, si no responde, el ícono de su clase. Se decodifica al tamaño final y se congela. No destruye
/// el <c>HICON</c>: es de la ventana o de su clase.
/// </summary>
public static class WindowIcons
{
    private const uint IconSmall = 0, IconBig = 1, IconSmall2 = 2;
    private const uint TimeoutMs = 100;

    /// <summary>El ícono de la ventana a <paramref name="pixels"/> px de lado; null si no tiene ninguno o falló. Hilo de UI.</summary>
    public static unsafe ImageSource? Read(long hwnd, int pixels)
    {
        try
        {
            HWND window = new((nint)hwnd);
            if (hwnd == 0 || !PInvoke.IsWindow(window)) return null;
            nint handle = 0;
            foreach (uint kind in new[] { IconSmall2, IconSmall, IconBig })
            {
                nuint result = 0;
                PInvoke.SendMessageTimeout(window, PInvoke.WM_GETICON, kind, 0, SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG | SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_BLOCK, TimeoutMs, &result);
                if (result != 0)
                {
                    handle = (nint)result;
                    break;
                }
            }
            if (handle == 0) handle = (nint)PInvoke.GetClassLongPtr(window, GET_CLASS_LONG_INDEX.GCL_HICONSM);
            if (handle == 0) handle = (nint)PInvoke.GetClassLongPtr(window, GET_CLASS_LONG_INDEX.GCL_HICON);
            if (handle == 0) return null;
            BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(pixels, pixels));
            source.Freeze();
            return source;
        }
        catch (Exception ex)
        {
            Log.Warn($"ventana activa: no se pudo leer el ícono de 0x{hwnd:X}", ex);
            return null;
        }
    }
}
