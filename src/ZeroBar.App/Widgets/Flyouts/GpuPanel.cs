using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de GPU: nombre del adaptador, uso (20 px SemiBold), memoria de video dedicada (medidor y "3,1 / 8,0 GB") y el pie al Administrador de tareas.
/// La celda lo mantiene al día con <see cref="Update"/> en cada muestreo mientras está abierto. La temperatura no se muestra: Windows solo la da por
/// D3DKMT, que no está en los metadatos de CsWin32.
/// </summary>
internal sealed class GpuPanel : FlyoutContent
{
    private readonly TextBlock _name = Cells.Label("", 13), _usage = Cells.Label("", 20), _vram = Cells.Label("", 12);
    private readonly MeterBar _meter = new() { Margin = new Thickness(0, 6, 0, 6) };
    private GpuSnapshot _snapshot = GpuSnapshot.Empty;
    private bool _available = true;


    public override UIElement Build(FlyoutHost host)
    {
        _name.FontWeight = FontWeights.SemiBold;
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        _usage.FontWeight = FontWeights.SemiBold;
        _vram.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);

        var root = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
        root.Children.Add(_name);
        root.Children.Add(Caption(L.T("Uso de GPU", "GPU usage"), 8));
        root.Children.Add(_usage);
        root.Children.Add(Caption(L.T("Memoria de video dedicada", "Dedicated video memory"), 12));
        root.Children.Add(_meter);
        root.Children.Add(_vram);

        // El pie va fuera del margen de 8 px (como en los otros paneles, donde las filas ya se separan solas).
        var outer = new StackPanel();
        outer.Children.Add(root);
        outer.Children.Add(host.CreateFooter(L.T("Administrador de tareas", "Task Manager"), ShellLauncher.TaskManagerExe));
        Apply();
        return outer;
    }

    public override void OnOpening() => Apply();

    /// <summary>La última lectura; <paramref name="available"/> false si la máquina no tiene contadores de GPU.</summary>
    public void Update(GpuSnapshot snapshot, bool available)
    {
        _snapshot = snapshot;
        _available = available;
        Apply();
    }

    private void Apply()
    {
        string name = !_available ? L.T("Sin contadores de GPU", "No GPU counters") : string.IsNullOrWhiteSpace(_snapshot.Name) ? "GPU" : _snapshot.Name!;
        SetText(_name, name);
        SetText(_usage, GpuText.Value(_available ? _snapshot.Percent : null));
        string vram = GpuText.Vram(_snapshot, L.Current);
        SetText(_vram, vram.Length > 0 ? vram : GpuText.Missing);
        _meter.Set(GpuText.VramFraction(_snapshot), false);
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    private static TextBlock Caption(string text, double top)
    {
        TextBlock caption = Cells.Label(text, 12);
        caption.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        caption.Margin = new Thickness(0, top, 0, 0);
        return caption;
    }
}
