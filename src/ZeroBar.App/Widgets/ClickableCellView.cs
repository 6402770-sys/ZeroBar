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
    private readonly NativeTwinClick? _native;
    private bool _pressed;

    protected ClickableCellView(WidgetInstance instance, WidgetContext context, double width, UIElement content, PressStyle press = PressStyle.Icon) : base(instance, context)
    {
        Cell = Cells.Cell(width, context.CellHeight, content, press);
        NativeTwinClick? native = _native = NativeTwinClick.For(instance.Type);
        if (native is not null)
        {
            Cell.PreviewMouseLeftButtonDown += (_, _) => native.NotePress();
            Cell.MouseEnter += (_, _) => native.NoteHover();
            Cell.MouseLeave += (_, _) => native.ForgetHover();
        }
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
            if (_native is not null) { if (!OnNativeClick()) _native.Run(); }
            else OnClick();
        };
        Cell.MouseLeave += (_, _) => _pressed = false;
        Child = Cell;
    }

    protected Border Cell { get; }

    /// <summary>
    /// Es un "X de Windows" (<see cref="ZeroBar.Core.Layout.WidgetTypes.NativeTwinOf"/>): el clic abre la interfaz nativa de Windows
    /// (<see cref="NativeTwinClick"/>) y <see cref="OnClick"/> no se llama, así que la vista no crea su panel ni su <c>FlyoutHost</c>.
    /// </summary>
    protected bool IsNativeTwin => _native is not null;

    /// <summary>En un "X de Windows", antes de abrir lo nativo: true si la vista ya se ocupó del clic (p. ej. Clima sin ciudad abre sus ajustes).</summary>
    protected virtual bool OnNativeClick() => false;

    /// <summary>Clic izquierdo (botón apretado y soltado sobre la celda).</summary>
    protected abstract void OnClick();

    /// <summary>Cambia el tooltip solo si es otro (cada cambio lo reinicia).</summary>
    protected void SetTip(string tip)
    {
        if (Cell.ToolTip as string != tip) Cell.ToolTip = tip;
    }
}
