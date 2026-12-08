using ZeroBar.Core.Geometry;

namespace ZeroBar.Core.Tasks;

/// <summary>
/// Cuentas puras de la vista previa de ventanas (T18): tarjetas o lista, cómo entra la miniatura en su hueco y dónde va el panel.
/// Los tamaños de las constantes son lógicos (96 DPI); <see cref="FitThumbnail"/> y <see cref="Place"/> trabajan en píxeles físicos.
/// </summary>
public static class PreviewLayout
{
    /// <summary>Más ventanas que esto: lista en vez de tarjetas con miniatura.</summary>
    public const int MaxCards = 6;

    /// <summary>Tarjeta: ancho 196, encabezado de 28 y miniatura de 184 × 104.</summary>
    public const double CardWidth = 196, CardHeaderHeight = 28, ThumbWidth = 184, ThumbHeight = 104;

    /// <summary>Lista: filas de 32 y ancho 260.</summary>
    public const double ListWidth = 260, ListRowHeight = 32;

    /// <summary>Relleno interno del panel y espacio entre tarjetas.</summary>
    public const double PanelPadding = 6, CardSpacing = 4;

    /// <summary>Espacio entre el panel y el borde de la barra (el de los flyouts).</summary>
    public const int Gap = 8;

    /// <summary>¿Con tantas ventanas va en lista (sin miniaturas)?</summary>
    public static bool UseList(int windowCount) => windowCount > MaxCards;

    /// <summary>
    /// Rect (relativo al hueco, en píxeles físicos) donde dibujar una ventana de <paramref name="sourceWidth"/> × <paramref name="sourceHeight"/>
    /// para que entre entera en el hueco de <paramref name="slotWidth"/> × <paramref name="slotHeight"/>, con su proporción y centrada. Nunca
    /// se pasa del hueco (si la ventana es chica se agranda hasta llenar el lado limitante). Cualquier tamaño en 0 o negativo da un rect vacío.
    /// </summary>
    public static PixelRect FitThumbnail(int sourceWidth, int sourceHeight, int slotWidth, int slotHeight)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0 || slotWidth <= 0 || slotHeight <= 0) return new PixelRect(0, 0, 0, 0);
        double scale = Math.Min((double)slotWidth / sourceWidth, (double)slotHeight / sourceHeight);
        int w = Math.Clamp((int)Math.Round(sourceWidth * scale), 1, slotWidth);
        int h = Math.Clamp((int)Math.Round(sourceHeight * scale), 1, slotHeight);
        return new PixelRect((slotWidth - w) / 2, (slotHeight - h) / 2, w, h);
    }

    /// <summary>
    /// Dónde va el panel (píxeles físicos de pantalla): centrado en horizontal sobre <paramref name="anchorCenterX"/> (el centro del botón)
    /// y pegado a la barra (<paramref name="bar"/>) con <paramref name="gap"/> de por medio: arriba de ella si la barra está abajo
    /// (<paramref name="above"/>), debajo si está arriba. Se corre para quedar dentro de <paramref name="workArea"/>; si no cabe, queda
    /// pegado a su esquina superior izquierda.
    /// </summary>
    public static PixelRect Place(int anchorCenterX, PixelRect bar, int panelWidth, int panelHeight, PixelRect workArea, bool above, int gap = Gap)
    {
        int x = anchorCenterX - panelWidth / 2;
        x = Math.Max(Math.Min(x, workArea.Right - panelWidth), workArea.X);
        int y = above ? bar.Y - gap - panelHeight : bar.Bottom + gap;
        y = Math.Max(Math.Min(y, workArea.Bottom - panelHeight), workArea.Y);
        return new PixelRect(x, y, panelWidth, panelHeight);
    }
}
