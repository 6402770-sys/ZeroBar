namespace ZeroBar.Core.Theme;

/// <summary>El fondo que se dibuja de verdad y, si no es el pedido, por qué (null = es el pedido).</summary>
public sealed record BackdropDecision(Backdrop Effective, string? FallbackReason)
{
    public bool FellBack => FallbackReason is not null;
}

/// <summary>
/// Fondo efectivo de la barra (docs/SPIKE-render.md §Fondos). Función pura: Transparente, Acrílico y Mica caen a Sólido si el
/// sistema tiene la transparencia apagada (la barra saldría opaca o el backdrop del host también) y, solo Mica, si no está disponible
/// (Windows 10 o el compositor no da el pincel). Transparente no depende de Mica.
/// </summary>
public static class BackdropResolver
{
    public static BackdropDecision Resolve(Backdrop requested, bool systemTransparencyEnabled, bool micaAvailable)
    {
        if (requested == Backdrop.Solid) return new BackdropDecision(Backdrop.Solid, null);
        if (!systemTransparencyEnabled)
            return new BackdropDecision(Backdrop.Solid, "la transparencia del sistema está desactivada");
        if (requested == Backdrop.Mica && !micaAvailable)
            return new BackdropDecision(Backdrop.Solid, "Mica no está disponible en este Windows");
        return new BackdropDecision(requested, null);
    }

    /// <summary>
    /// Valor de <c>EnableTransparency</c> (DWORD de <c>HKCU\...\Themes\Personalize</c>, ausente o ilegible = null) como "transparencia
    /// activada": solo 0 la apaga.
    /// </summary>
    public static bool TransparencyFromRegistry(int? enableTransparency) => enableTransparency != 0;
}
