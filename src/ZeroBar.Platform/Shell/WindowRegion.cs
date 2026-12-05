using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using ZeroBar.Core.Geometry;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Región de la ventana (hit-test): la unión de las <see cref="HitRegion"/>, relativas a la ventana y en píxeles físicos
/// (docs/SPIKE-render.md §Técnica elegida). Fuera de ella los clics van a la ventana de abajo. Tras <c>SetWindowRgn</c> la
/// región es del sistema: acá no se borra. Es barato pero no es por cuadro: solo al cambiar la geometría.
/// </summary>
public static class WindowRegion
{
    /// <summary>Aplica la unión de <paramref name="regions"/>; una lista vacía deja la ventana sin superficie clicable.</summary>
    public static void Apply(nint hwnd, IReadOnlyList<HitRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        HRGN union = PInvoke.CreateRectRgn(0, 0, 0, 0);
        if (union.IsNull) throw new InvalidOperationException("CreateRectRgn falló");
        try
        {
            foreach (var r in regions)
            {
                if (r.Rect.IsEmpty) continue;
                HRGN part = r.Radius > 0
                    ? PInvoke.CreateRoundRectRgn(r.Rect.X, r.Rect.Y, r.Rect.Right, r.Rect.Bottom, 2 * r.Radius, 2 * r.Radius)
                    : PInvoke.CreateRectRgn(r.Rect.X, r.Rect.Y, r.Rect.Right, r.Rect.Bottom);
                if (part.IsNull) continue;
                try { PInvoke.CombineRgn(union, union, part, RGN_COMBINE_MODE.RGN_OR); }
                finally { PInvoke.DeleteObject(part); }
            }

            if (PInvoke.SetWindowRgn(new HWND(hwnd), union, true) == 0) throw new InvalidOperationException("SetWindowRgn falló");
            union = HRGN.Null; // el sistema se queda con la región
        }
        finally
        {
            if (!union.IsNull) PInvoke.DeleteObject(union);
        }
    }
}
