using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace ZeroBar.App.Settings;

/// <summary>
/// Slider entero con su valor numérico a la derecha (para las <see cref="SettingCard"/>). <see cref="ValueChanged"/> solo avisa los
/// cambios del usuario: asignar <see cref="Value"/> desde el código (al abrir la página) no dispara nada.
/// </summary>
public sealed class SettingSlider : StackPanel
{
    private readonly Slider _slider = new()
    {
        Width = 200,
        VerticalAlignment = VerticalAlignment.Center,
        IsSnapToTickEnabled = true,
        TickFrequency = 1,
        SmallChange = 1,
        LargeChange = 4,
    };

    private readonly TextBlock _text = new()
    {
        Width = 52,
        TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(12, 0, 0, 0),
    };

    private string _suffix = "";
    private bool _silent;

    public SettingSlider()
    {
        Orientation = Orientation.Horizontal;
        _text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        Children.Add(_slider);
        Children.Add(_text);
        _slider.ValueChanged += (_, e) =>
        {
            Refresh();
            if (!_silent) ValueChanged?.Invoke(this, (int)Math.Round(e.NewValue));
        };
        Refresh();
    }

    /// <summary>El usuario movió el slider (valor entero).</summary>
    public event EventHandler<int>? ValueChanged;

    public double Minimum { get => _slider.Minimum; set => _slider.Minimum = value; }
    public double Maximum { get => _slider.Maximum; set => _slider.Maximum = value; }

    /// <summary>Texto después del número (" px", " %").</summary>
    public string Suffix { get => _suffix; set { _suffix = value; Refresh(); } }

    /// <summary>Nombre para los lectores de pantalla.</summary>
    public string AutomationName { get => AutomationProperties.GetName(_slider); set => AutomationProperties.SetName(_slider, value); }

    public int Value
    {
        get => (int)Math.Round(_slider.Value);
        set
        {
            _silent = true;
            try { _slider.Value = value; }
            finally { _silent = false; }
            Refresh();
        }
    }

    private void Refresh() => _text.Text = $"{(int)Math.Round(_slider.Value)}{_suffix}";
}
