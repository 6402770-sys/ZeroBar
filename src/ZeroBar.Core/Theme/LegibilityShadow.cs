namespace ZeroBar.Core.Theme;

/// <summary>
/// Sombra suave del contenido (íconos y texto de los widgets) con el fondo Transparente, para que se lea sobre cualquier fondo de
/// pantalla: negra en el tema oscuro, blanca en el claro. <see cref="Opacity"/> es 0–1; <see cref="Direction"/> en grados como
/// <c>DropShadowEffect.Direction</c> (270 = hacia abajo).
/// </summary>
public sealed record LegibilityShadow(Argb Color, double Opacity, double BlurRadius, double ShadowDepth, double Direction)
{
    public static LegibilityShadow For(bool dark) => dark
        ? new LegibilityShadow(Argb.Opaque(0, 0, 0), 0.75, BlurRadiusValue, ShadowDepthValue, DirectionValue)
        : new LegibilityShadow(Argb.Opaque(255, 255, 255), 0.8, BlurRadiusValue, ShadowDepthValue, DirectionValue);

    private const double BlurRadiusValue = 4, ShadowDepthValue = 1, DirectionValue = 270;
}
