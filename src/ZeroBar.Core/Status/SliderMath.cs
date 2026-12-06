namespace ZeroBar.Core.Status;

/// <summary>
/// Cálculo valor (0-100 por defecto; otro <c>max</c> para la barra de progreso del panel de multimedia) ↔ posición del slider (puro).
/// El centro del pulgar recorre la pista dejando <c>inset</c> (su radio) a cada lado, así el pulgar nunca se sale de la pista.
/// </summary>
public static class SliderMath
{
    public const int Min = 0, Max = 100;

    public static int Clamp(int value, int max = Max) => Math.Clamp(value, Min, Math.Max(Min, max));

    /// <summary>Valor de un clic o arrastre en <paramref name="x"/> (px desde el borde izquierdo) de una pista de <paramref name="width"/> px: redondeado y acotado. Sin recorrido útil, 0.</summary>
    public static int ValueFromPosition(double x, double width, double inset, int max = Max)
    {
        double travel = width - 2 * inset;
        if (double.IsNaN(x) || double.IsNaN(travel) || travel <= 0) return Min;
        return Clamp((int)Math.Round((x - inset) / travel * (max - Min), MidpointRounding.AwayFromZero) + Min, max);
    }

    /// <summary>Centro del pulgar (px desde el borde izquierdo) para <paramref name="value"/>; sin recorrido útil, el centro de la pista.</summary>
    public static double PositionFromValue(int value, double width, double inset, int max = Max)
    {
        double travel = width - 2 * inset;
        if (double.IsNaN(travel) || travel <= 0) return width / 2;
        return inset + (Clamp(value, max) - Min) / (double)Math.Max(1, max - Min) * travel;
    }

    /// <summary>Valor tras sumar <paramref name="delta"/> (teclado y rueda), acotado.</summary>
    public static int Step(int value, int delta, int max = Max) => Clamp(value + delta, max);
}
