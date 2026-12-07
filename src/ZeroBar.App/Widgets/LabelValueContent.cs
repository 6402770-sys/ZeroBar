using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ZeroBar.App.Theming;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Contenido de las celdas "etiqueta + valor" (Disco, GPU), con el mismo aspecto que CPU y RAM: con 44 px o más de barra, una columna con la
/// etiqueta gris de 11 px sobre el valor de 12 px SemiBold; con menos, una línea "C: 45 %". El ancho se reserva de los peores casos medidos con la fuente
/// real, así el texto nunca hace temblar la celda. Los textos se cambian solo si cambiaron.
/// </summary>
internal sealed class LabelValueContent
{
    private readonly TextBlock? _label, _value;      // dos líneas
    private readonly Run? _labelRun, _valueRun;      // una línea
    private string _labelText = "", _valueText = "";

    public LabelValueContent(bool twoLines, string worstLabel, string worstValue)
    {
        Host = new Border { Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        if (twoLines)
        {
            _label = Cells.Label("", 11, TextAlignment.Center);
            _label.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            _value = Cells.Label("", 12, TextAlignment.Center);
            _value.FontWeight = FontWeights.SemiBold;
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            column.Width = Math.Ceiling(Math.Max(Measure(worstLabel, 11, FontWeights.Normal), Measure(worstValue, 12, FontWeights.SemiBold)));
            column.Children.Add(_label);
            column.Children.Add(_value);
            Host.Child = column;
        }
        else
        {
            var line = Cells.Label("", 12, TextAlignment.Center);
            _labelRun = new Run();
            _labelRun.SetResourceReference(TextElement.ForegroundProperty, BarResources.Gray);
            _valueRun = new Run();
            line.Inlines.Add(_labelRun);
            line.Inlines.Add(_valueRun);
            line.MinWidth = Math.Ceiling(Measure(worstLabel + " " + worstValue, 12, FontWeights.Normal));
            Host.Child = line;
        }
    }

    public Border Host { get; }

    public void Set(string label, string value)
    {
        if (label != _labelText)
        {
            _labelText = label;
            if (_label is not null) _label.Text = label;
            if (_labelRun is not null) _labelRun.Text = label + " ";
        }
        if (value != _valueText)
        {
            _valueText = value;
            if (_value is not null) _value.Text = value;
            if (_valueRun is not null) _valueRun.Text = value;
        }
    }

    internal static double Measure(string text, double size, FontWeight weight)
    {
        TextBlock probe = Cells.Label(text, size);
        probe.FontWeight = weight;
        probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return probe.DesiredSize.Width;
    }
}
