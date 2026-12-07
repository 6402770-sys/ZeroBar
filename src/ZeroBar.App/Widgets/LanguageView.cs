using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Idioma (T15b), como el indicador de entrada de Windows: 3 letras del idioma activo (ESP, ENG, POR...) en 12 px SemiBold. Con 44 px o más de barra
/// y más de una distribución instalada para ese idioma, una segunda línea gris de 11 px con la etiqueta corta de la distribución
/// (<see cref="LanguageText.LayoutTag"/>: iniciales o 4 letras, p. ej. "EU", "LATI"); si no, una sola línea. El ancho se reserva con el peor caso
/// ("WWW" y, con 44 px o más, "WWWW"), así la celda no cambia de tamaño. Tooltip: "Español (Argentina) · Teclado: Latinoamericano". Clic = <see cref="LanguagePanel"/>.
/// <para>
/// El idioma es el del hilo de la ventana en primer plano: se actualiza por el cambio de ventana (<see cref="InputLanguageWatcher"/>) y, como
/// el aviso de cambio de idioma del shell no llega en todas las versiones de Windows, también al pasar el mouse por la celda (una lectura barata).
/// </para>
/// </summary>
internal sealed class LanguageView : ClickableCellView
{
    private readonly InputLanguageWatcher _language;
    private readonly FlyoutHost _flyout;
    private readonly TextBlock _code, _tag;
    private readonly int _barHeight;
    private LanguageSnapshot? _shown;

    public LanguageView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Label("", 12, TextAlignment.Center), Cells.Label("", 11, TextAlignment.Center)) { }

    private LanguageView(WidgetInstance instance, WidgetContext context, TextBlock code, TextBlock tag)
        : base(instance, context, double.NaN, Column(code, tag, context.BarHeight >= LanguageText.TwoLinesMinBarHeight))
    {
        _code = code;
        _tag = tag;
        _barHeight = (int)context.BarHeight;
        _language = context.Services.Language;
        _flyout = new FlyoutHost(context, Cell, new LanguagePanel(_language));
        Apply(_language.Current);
        Cell.MouseEnter += (_, _) => _language.Refresh();
        Loaded += (_, _) =>
        {
            _language.Changed -= Apply;
            _language.Changed += Apply;
            Apply(_language.Current);
        };
        Unloaded += (_, _) => _language.Changed -= Apply;
    }

    private static Border Column(TextBlock code, TextBlock tag, bool twoLines)
    {
        code.FontWeight = FontWeights.SemiBold;
        tag.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        tag.Visibility = Visibility.Collapsed;
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        double width = LabelValueContent.Measure("WWW", 12, FontWeights.SemiBold);
        if (twoLines) width = Math.Max(width, LabelValueContent.Measure("WWWW", 11, FontWeights.Normal));
        column.Width = Math.Ceiling(width);
        column.Children.Add(code);
        column.Children.Add(tag);
        return new Border { Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = column };
    }

    private void Apply(LanguageSnapshot snapshot)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        string code = snapshot.Code.Length == 0 ? "—" : snapshot.Code;
        if (_code.Text != code) _code.Text = code;
        bool showTag = LanguageText.ShowsTag(snapshot, _barHeight);
        if (showTag && _tag.Text != snapshot.LayoutTag) _tag.Text = snapshot.LayoutTag;
        Visibility tagVisibility = showTag ? Visibility.Visible : Visibility.Collapsed;
        if (_tag.Visibility != tagVisibility) _tag.Visibility = tagVisibility;
        SetTip(LanguageText.Tooltip(snapshot, L.Current));
    }

    protected override void OnClick() => _flyout.Toggle();
}
