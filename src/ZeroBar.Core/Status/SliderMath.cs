namespace ZeroBar.Core.Status;

/// <summary>
/// Cálculo valor (0-100) ↔ posición del slider del panel de volumen (puro). El centro del pulgar recorre la pista dejando
/// <c>inset</c> (su radio) a cada lado, así el pulgar nunca se sale de la pista.
/// </summary>
public static class SliderMath
{
    public const int Min = 0, Max = 100;

    public static int Clamp(int value) => Math.Clamp(value, Min, Max);

    /// <summary>Valor de un clic o arrastre en <paramref name="x"/> (px desde el borde izquierdo) de una pista de <paramref name="width"/> px: redondeado y acotado. Sin recorrido útil, 0.</summary>
    public static int ValueFromPosition(double x, double width, double inset)
    {
        double travel = width - 2 * inset;
        if (double.IsNaN(x) || double.IsNaN(travel) || travel <= 0) return Min;
        return Clamp((int)Math.Round((x - inset) / travel * (Max - Min), MidpointRounding.AwayFromZero) + Min);
    }

    /// <summary>Centro del pulgar (px desde el borde izquierdo) para <paramref name="value"/>; sin recorrido útil, el centro de la pista.</summary>
    public static double PositionFromValue(int value, double width, double inset)
    {
        double travel = width - 2 * inset;
        if (double.IsNaN(travel) || travel <= 0) return width / 2;
        return inset + (Clamp(value) - Min) / (double)(Max - Min) * travel;
    }

    /// <summary>Valor tras sumar <paramref name="delta"/> (teclado y rueda), acotado.</summary>
    public static int Step(int value, int delta) => Clamp(value + delta);
}
