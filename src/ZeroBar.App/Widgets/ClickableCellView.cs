using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Base de los widgets de estado (reloj, volumen, red, batería): una celda con hover y apretado (<see cref="Cells.Cell"/>), un tooltip y un clic
/// izquierdo (<see cref="OnClick"/>). Ni el clic derecho ni la rueda se tocan acá: el derecho sube al menú de la barra.
/// </summary>
internal abstract class ClickableCellView : WidgetView
{
    private bool _pressed;

    protected ClickableCellView(WidgetInstance instance, WidgetContext context, double width, UIElement content, PressStyle press = PressStyle.Icon) : base(instance, context)
    {
        Cell = Cells.Cell(width, context.CellHeight, content, press);
        Cell.MouseLeftButtonDown += (_, e) =>
        {
            _pressed = true;
            e.Handled = true;
        };
        Cell.MouseLeftButtonUp += (_, e) =>
        {
            if (!_pressed) return;
            _pressed = false;
            e.Handled = true;
            OnClick();
        };
        Cell.MouseLeave += (_, _) => _pressed = false;
        Child = Cell;
    }

    protected Border Cell { get; }

    /// <summary>Clic izquierdo (botón apretado y soltado sobre la celda).</summary>
    protected abstract void OnClick();

    /// <summary>Cambia el tooltip solo si es otro (cada cambio lo reinicia).</summary>
    protected void SetTip(string tip)
    {
        if (Cell.ToolTip as string != tip) Cell.ToolTip = tip;
    }
}
