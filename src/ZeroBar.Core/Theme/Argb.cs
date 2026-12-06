namespace ZeroBar.Core.Theme;

/// <summary>Color con alfa, sin depender de WPF. <see cref="ToString"/> da <c>#AARRGGBB</c>.</summary>
public readonly record struct Argb(byte A, byte R, byte G, byte B)
{
    public static Argb Opaque(byte r, byte g, byte b) => new(255, r, g, b);

    /// <summary>"#RRGGBB" (cualquier caja) → opaco. Falla con cualquier otra cosa.</summary>
    public static bool TryParseHex(string? value, out Argb color)
    {
        if (ZeroTheme.TryNormalizeHexColor(value, out string hex))
        {
            color = Opaque(Convert.ToByte(hex.Substring(1, 2), 16), Convert.ToByte(hex.Substring(3, 2), 16), Convert.ToByte(hex.Substring(5, 2), 16));
            return true;
        }
        color = default;
        return false;
    }

    /// <summary>Valor DWORD de <c>HKCU\Software\Microsoft\Windows\DWM\AccentColor</c> (<c>0xAABBGGRR</c>); el alfa se ignora (opaco).</summary>
    public static Argb FromAbgr(uint abgr) => Opaque((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));

    /// <summary>Mismo color con el alfa dado (0–255).</summary>
    public Argb WithAlpha(byte alpha) => this with { A = alpha };

    /// <summary>Mismo color con el alfa = <paramref name="percent"/> % (0–100, se acota) de 255.</summary>
    public Argb WithPercent(int percent) => WithAlpha(PercentToAlpha(percent));

    public static byte PercentToAlpha(int percent) =>
        (byte)Math.Round(Math.Clamp(percent, 0, 100) * 255 / 100.0, MidpointRounding.AwayFromZero);

    /// <summary>Luminancia relativa por encima de la cual <see cref="ContrastText"/> da negro (el punto de igual contraste, 0,18, dejaría texto negro sobre el azul de Windows).</summary>
    public const double BlackTextAbove = 0.3;

    /// <summary>Texto legible sobre este color como fondo: blanco o negro opacos según la luminancia relativa (WCAG), sesgado al blanco. El alfa se ignora.</summary>
    public Argb ContrastText()
    {
        double l = 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);
        return l > BlackTextAbove ? Opaque(0, 0, 0) : Opaque(255, 255, 255);
    }

    private static double Linear(byte channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public override string ToString() => $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}
