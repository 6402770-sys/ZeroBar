// Origen: ZeroStart/src/ZeroStart.Core/Appearance/AppearancePreview.cs (DesktopGradient)
namespace ZeroBar.Core.Theme;

/// <summary>Colores del "escritorio" de la vista previa de la Configuración cuando no se puede leer el fondo de pantalla del usuario.</summary>
public static class DesktopPreview
{
    /// <summary>Gradiente diagonal: acento oscurecido 45 % hacia negro → acento aclarado 25 % hacia blanco. Opacos.</summary>
    public static (Argb Start, Argb End) Gradient(Argb accent) =>
        (Mix(accent, 0, 0.45), Mix(accent, 255, 0.25));

    private static Argb Mix(Argb c, byte target, double amount) => Argb.Opaque(Step(c.R, target, amount), Step(c.G, target, amount), Step(c.B, target, amount));

    private static byte Step(byte from, byte to, double amount) =>
        (byte)Math.Round(from + (to - from) * Math.Clamp(amount, 0, 1), MidpointRounding.AwayFromZero);
}
