using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel del brillo (T15b): una fila por pantalla ajustable (nombre y, debajo, ícono + <see cref="FlatSlider"/> + valor). Mientras se arrastra,
/// cada cambio va a <see cref="BrightnessService.SetPercent"/>, que coalesce las escrituras (una en vuelo por pantalla, solo la última
/// pendiente). Sin pantallas ajustables muestra un texto gris corto; el pie a Configuración de pantalla está siempre. Al abrirse pide una
/// lectura nueva (no hay avisos de los monitores externos); mientras está abierto escucha <c>Changed</c> y al cerrarse se desuscribe.
/// </summary>
internal sealed class BrightnessPanel : FlyoutContent
{
    private readonly BrightnessService _service;
    private readonly StackPanel _rows = new();
    private readonly List<Row> _shownRows = [];
    private string _shownKey = "\0";
    private bool _subscribed;

    public BrightnessPanel(BrightnessService service) => _service = service;

    private sealed record Row(string Id, FlatSlider Slider, TextBlock Level);

    public override UIElement Build(FlyoutHost host)
    {
        var root = new StackPanel();
        root.Children.Add(_rows);
        root.Children.Add(host.CreateFooter(L.T("Configuración de pantalla", "Display settings"), ShellLauncher.DisplaySettingsUri));
        Apply(_service.Current);
        return root;
    }

    public override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _service.Changed += Apply;
        }
        Apply(_service.Current);
        _service.Refresh(); // las pantallas pudieron cambiar (se conectaron, se desconectaron) y un monitor externo no avisa
    }

    public override void OnClosed()
    {
        if (!_subscribed) return;
        _subscribed = false;
        _service.Changed -= Apply;
    }

    private void Apply(BrightnessSnapshot snapshot)
    {
        IReadOnlyList<string> names = BrightnessText.MonitorNames(snapshot.Monitors, L.Current);
        string key = snapshot.Scanned + "|" + string.Join("\n", snapshot.Monitors.Select((m, i) => m.Id + "=" + names[i]));
        if (key != _shownKey)
        {
            _shownKey = key;
            Rebuild(snapshot, names);
        }
        // Valores: un arrastre en curso manda sobre el eco del sistema.
        foreach (Row row in _shownRows)
        {
            BrightnessMonitor? monitor = snapshot.Monitors.FirstOrDefault(m => m.Id == row.Id);
            if (monitor is null || row.Slider.IsDragging) continue;
            row.Slider.Value = monitor.Percent;
            SetLevelText(row.Level, monitor.Percent);
        }
    }

    private void Rebuild(BrightnessSnapshot snapshot, IReadOnlyList<string> names)
    {
        _rows.Children.Clear();
        _shownRows.Clear();
        if (!snapshot.Scanned) return; // todavía leyendo: sin filas ni mensaje

        if (snapshot.Monitors.Count == 0)
        {
            TextBlock none = Cells.Label(BrightnessText.UnavailableMessage(L.Current), 13);
            none.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            none.TextWrapping = TextWrapping.Wrap;
            none.Margin = new Thickness(8, 4, 8, 4);
            _rows.Children.Add(none);
            return;
        }

        for (int i = 0; i < snapshot.Monitors.Count; i++)
        {
            BrightnessMonitor monitor = snapshot.Monitors[i];
            TextBlock name = Cells.Label(names[i], 12);
            name.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Margin = new Thickness(8, i == 0 ? 0 : 8, 8, 0);
            _rows.Children.Add(name);

            // Fila (40): [ícono 28] [slider] [valor 32].
            var grid = new Grid { Height = 40 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock icon = Cells.Glyph(BrightnessText.Glyph, 14);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var slider = new FlatSlider { Margin = new Thickness(8, 0, 8, 0), WheelStep = BrightnessMath.WheelStep };
            TextBlock level = Cells.Label("", 13, TextAlignment.Right);
            level.Width = 32;
            Grid.SetColumn(slider, 1);
            Grid.SetColumn(level, 2);
            grid.Children.Add(icon);
            grid.Children.Add(slider);
            grid.Children.Add(level);
            _rows.Children.Add(grid);

            string id = monitor.Id;
            slider.ValueChanged += value =>
            {
                SetLevelText(level, value);
                _service.SetPercent(id, value);
            };
            _shownRows.Add(new Row(id, slider, level));
        }
    }

    private static void SetLevelText(TextBlock label, int percent)
    {
        string text = percent.ToString(CultureInfo.CurrentCulture);
        if (label.Text != text) label.Text = text;
    }
}
