using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Shell;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// "No molestar" (T15d3): celda de 32 con un glifo de 16 px y sin panel. Apagado = campana (<see cref="DoNotDisturbText.OffGlyph"/>), encendido =
/// luna en el color de acento, sin disponibilidad = campana atenuada. El ancho no cambia. Clic = alternar (<see cref="DoNotDisturbWatcher.ToggleAsync"/>;
/// mientras está en curso se ignoran los clics); si no se puede alternar (API interna caída, regla automática activa, sin lectura) o no se pudo
/// confirmar, abre <c>ms-settings:notifications</c>. Se engancha al vigilante al cargarse y se suelta al descargarse (sin timers).
/// </summary>
internal sealed class DoNotDisturbView : ClickableCellView
{
    private readonly DoNotDisturbWatcher _dnd;
    private readonly TextBlock _glyph;
    private DoNotDisturbState? _shown;
    private bool _busy;

    public DoNotDisturbView(WidgetInstance instance, WidgetContext context)
        : this(instance, context, Cells.Glyph(DoNotDisturbText.OffGlyph, 16)) { }

    private DoNotDisturbView(WidgetInstance instance, WidgetContext context, TextBlock glyph) : base(instance, context, 32, glyph)
    {
        _glyph = glyph;
        _dnd = context.Services.DoNotDisturb;
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => _dnd.Changed -= Apply;
        Cell.MouseEnter += (_, _) => Apply(_dnd.Current);
    }

    private void Attach()
    {
        _dnd.Changed -= Apply;
        _dnd.Changed += Apply;
        Apply(_dnd.Current);
    }

    private void Apply(DoNotDisturbState state)
    {
        if (state != _shown)
        {
            _shown = state;
            string glyph = DoNotDisturbText.Glyph(state);
            if (_glyph.Text != glyph) _glyph.Text = glyph;
            _glyph.SetResourceReference(TextBlock.ForegroundProperty, state.Available && state.IsOn ? BarResources.Accent : BarResources.Text);
            double opacity = DoNotDisturbText.IsDimmed(state) ? 0.4 : 1;
            if (_glyph.Opacity != opacity) _glyph.Opacity = opacity;
        }
        SetTip(DoNotDisturbText.Tooltip(state, L.Current)); // también al pasar el mouse: el idioma pudo cambiar
    }

    protected override void OnClick()
    {
        if (_busy) return;
        _ = RunClickAsync();
    }

    private async Task RunClickAsync()
    {
        _busy = true;
        try
        {
            await ClickAsync(_dnd);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>
    /// El clic de "No molestar", compartido con el Centro de control: alternar (<see cref="DoNotDisturbWatcher.ToggleAsync"/>) si todo lo
    /// permite; si no se puede alternar (API interna caída, regla automática activa, sin lectura) o no se pudo confirmar, abre
    /// <c>ms-settings:notifications</c>. Nunca lanza.
    /// </summary>
    internal static async Task ClickAsync(DoNotDisturbWatcher dnd)
    {
        if (DoNotDisturbText.ClickAction(dnd.Current) == DoNotDisturbAction.OpenSettings)
        {
            ShellLauncher.OpenUri(DoNotDisturbText.SettingsUri);
            return;
        }
        try
        {
            if (!await dnd.ToggleAsync()) ShellLauncher.OpenUri(DoNotDisturbText.SettingsUri);
        }
        catch (Exception ex)
        {
            Log.Warn("no molestar: falló el clic", ex);
        }
    }
}
