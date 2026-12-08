using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Comando personalizado (T17e): ejecuta <c>cmd.exe /c</c> con el comando del ajuste <c>command</c> cada <c>interval</c> y muestra el prefijo y la primera
/// línea no vacía de la salida (o el valor de la ruta <c>json</c>), a 12 px y con puntos suspensivos al pasar el ancho máximo. Sin comando: glifo del
/// catálogo atenuado y el clic abre Configuración → Widgets. Con error (código de salida distinto de cero, tiempo agotado, JSON sin la ruta): glifo de
/// advertencia y el tooltip con el motivo. El tooltip normal es la salida completa (hasta 20 líneas); el clic ejecuta ya. Corre solo con la vista cargada
/// y la barra visible (<see cref="SampledCellView"/>), fuera del hilo de UI y nunca dos a la vez; solo se pide redibujar la barra si cambia el texto.
/// </summary>
internal sealed class CustomCommandView : SampledCellView
{
    private static readonly TimeSpan MinGap = TimeSpan.FromSeconds(5); // al volver a verse la barra no se repite si acaba de correr

    private readonly string? _command, _json, _prefix;
    private readonly TextBlock _glyph, _text;
    private bool _running;
    private DateTime _lastStart = DateTime.MinValue;
    private CancellationTokenSource _cts = new();

    public CustomCommandView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Glyph(CustomCommandText.CatalogGlyph, 16), Cells.Label("", 12)) { }

    private CustomCommandView(WidgetInstance instance, WidgetContext context, TextBlock glyph, TextBlock text)
        : base(instance, context, Row(glyph, text, WidgetOptions.CustomWidth(instance)), TimeSpan.FromSeconds(WidgetOptions.CustomInterval(instance)))
    {
        _glyph = glyph;
        _text = text;
        _command = WidgetOptions.CustomCommand(instance);
        _json = WidgetOptions.CustomJsonPath(instance);
        _prefix = WidgetOptions.CustomPrefix(instance);
        if (_command is null) ShowGlyph(CustomCommandText.CatalogGlyph, 0.5, CustomCommandText.EmptyTip(L.Current), notifyWidth: false);
        else ShowGlyph(CustomCommandText.CatalogGlyph, 0.5, CustomCommandText.RunningTip(L.Current), notifyWidth: false);
    }

    private static StackPanel Row(TextBlock glyph, TextBlock text, int maxWidth)
    {
        text.MaxWidth = maxWidth;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Visibility = Visibility.Collapsed;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        glyph.Margin = new Thickness(4, 0, 4, 0);
        row.Children.Add(glyph);
        row.Children.Add(text);
        return row;
    }

    protected override bool ShouldRun => _command is not null;

    protected override void OnResumed()
    {
        if (_cts.IsCancellationRequested)
        {
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }
    }

    protected override void OnUnloaded() => _cts.Cancel();

    protected override void Tick()
    {
        if (DateTime.UtcNow - _lastStart < MinGap) return;
        Run();
    }

    protected override void OnClick()
    {
        if (_command is null) Context.Services.OpenWidgetSettings(Instance.Id);
        else Run();
    }

    private async void Run()
    {
        if (_running || _command is not { } command || !IsAttached) return;
        _running = true;
        _lastStart = DateTime.UtcNow;
        CancellationToken ct = _cts.Token;
        CommandOutcome outcome;
        try { outcome = await Task.Run(() => CustomCommandRunner.RunAsync(command, ct)); }
        catch (Exception ex)
        {
            outcome = new CommandOutcome(null, false, "", "", ex.Message);
        }
        _running = false;
        if (!IsAttached || ct.IsCancellationRequested) return;
        Show(CustomCommandText.Evaluate(outcome, _json, L.Current));
    }

    private void Show(CustomCommandResult result)
    {
        if (result.IsError)
        {
            ShowGlyph(CustomCommandText.ErrorGlyph, 1, result.Tooltip, notifyWidth: true);
            return;
        }
        string text = CustomCommandText.Compose(_prefix, result.Value);
        if (text.Length == 0)
        {
            ShowGlyph(CustomCommandText.CatalogGlyph, 0.5, result.Tooltip, notifyWidth: true);
            return;
        }
        bool changed = _text.Text != text || _text.Visibility != Visibility.Visible || _glyph.Visibility != Visibility.Collapsed;
        _text.Text = text;
        _text.Visibility = Visibility.Visible;
        _glyph.Visibility = Visibility.Collapsed;
        SetTip(result.Tooltip);
        if (changed) Context.Services.RequestRender();
    }

    private void ShowGlyph(string glyph, double opacity, string tip, bool notifyWidth)
    {
        bool changed = _glyph.Text != glyph || _glyph.Visibility != Visibility.Visible || _text.Visibility != Visibility.Collapsed;
        _glyph.Text = glyph;
        _glyph.Opacity = opacity;
        _glyph.Visibility = Visibility.Visible;
        _text.Text = "";
        _text.Visibility = Visibility.Collapsed;
        SetTip(tip);
        if (changed && notifyWidth) Context.Services.RequestRender();
    }
}
