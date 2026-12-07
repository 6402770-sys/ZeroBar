using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Apps;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Título de ventana (T15c): ícono de 16 px y título en 12 px, una línea con puntos suspensivos, de la última ventana de aplicación que estuvo en
/// primer plano (<see cref="ForegroundWindowWatcher"/>). El ancho sigue al título (pedido del usuario) hasta el máximo de la opción
/// <c>width</c> (160/240/320, default 240), en escalones de 16 px: hay títulos que cambian cada segundo (terminales, pestañas) y la barra
/// solo se vuelve a medir cuando cambia el escalón. Sin ventana: "Escritorio" en gris y sin ícono. Tooltip: título
/// completo. Clic = esa ventana pasa a primer plano (restaurada si estaba minimizada); el medio no hace nada.
/// <para>
/// El ícono sale de la ventana (<see cref="WindowIcons"/>, al tamaño final) y, si no lo da, el que ManagedShell sacó para el botón de tareas.
/// Se lee al cambiar de ventana (y, si faltó, al cambiar el título), no por cada cambio de título.
/// </para>
/// </summary>
internal sealed class WindowTitleView : ClickableCellView
{
    private const double IconSize = 16, Gap = 6, Pad = 8, Step = 16;

    private readonly ForegroundWindowWatcher _foreground;
    private readonly Image _icon;
    private readonly TextBlock _title;
    private readonly Grid _content;
    private readonly double _maxWidth;
    private ForegroundWindowSnapshot? _shown;
    private long _iconFor;
    private bool _iconMissing;

    public WindowTitleView(WidgetInstance instance, WidgetContext context)
        : this(instance, context, WidgetOptions.TitleWidth(instance), new Image { Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center },
            Cells.Label("", 12)) { }

    private WindowTitleView(WidgetInstance instance, WidgetContext context, int width, Image icon, TextBlock title)
        : this(instance, context, width, icon, title, Content(icon, title, width)) { }

    private WindowTitleView(WidgetInstance instance, WidgetContext context, int width, Image icon, TextBlock title, Grid content)
        : base(instance, context, double.NaN, content, PressStyle.Row)
    {
        _icon = icon;
        _title = title;
        _content = content;
        _maxWidth = width;
        _foreground = context.Services.Foreground;
        Apply(_foreground.Current, notifyWidth: false);
        Loaded += (_, _) =>
        {
            _foreground.Changed -= OnChanged;
            _foreground.Changed += OnChanged;
            Apply(_foreground.Current, notifyWidth: true);
        };
        Unloaded += (_, _) => _foreground.Changed -= OnChanged;
    }

    private void OnChanged(ForegroundWindowSnapshot snapshot) => Apply(snapshot, notifyWidth: true);

    private static Grid Content(Image icon, TextBlock title, int width)
    {
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.TextWrapping = TextWrapping.NoWrap;
        title.MaxWidth = width - 2 * Pad - IconSize - Gap; // reserva el sitio del ícono siempre: el texto no salta al aparecer
        title.Margin = new Thickness(IconSize + Gap, 0, 0, 0);
        var grid = new Grid { Margin = new Thickness(Pad, 0, Pad, 0), VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(icon);
        grid.Children.Add(title);
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        return grid;
    }

    private void Apply(ForegroundWindowSnapshot snapshot, bool notifyWidth)
    {
        if (snapshot == _shown) return;
        _shown = snapshot;
        Lang lang = L.Current;
        string text = WindowTitleText.CellText(snapshot, lang);
        if (_title.Text != text) _title.Text = text;
        if (WindowTitleText.IsPlaceholder(snapshot)) _title.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        else _title.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Text);
        SetTip(WindowTitleText.Tooltip(snapshot, lang));
        ApplyIcon(snapshot);
        FitWidth(notifyWidth);
    }

    // Ancho del contenido: ícono + texto medido, redondeado hacia arriba al escalón y con tope en el máximo. Solo si cambia se pide un dibujo.
    private void FitWidth(bool notifyWidth)
    {
        _title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); // MaxWidth ya topa el texto
        double natural = _title.Margin.Left + _title.DesiredSize.Width;
        double width = Math.Min(_maxWidth - 2 * Pad, Math.Ceiling(natural / Step) * Step);
        if (Math.Abs(_content.Width - width) < 0.5) return;
        _content.Width = width;
        if (notifyWidth) Context.Services.RequestRender();
    }

    private void ApplyIcon(ForegroundWindowSnapshot snapshot)
    {
        if (!snapshot.HasWindow)
        {
            _iconFor = 0;
            _icon.Source = null;
            _icon.Visibility = Visibility.Collapsed;
            _title.Margin = new Thickness(0);
            return;
        }
        if (snapshot.Hwnd != _iconFor || _iconMissing)
        {
            _iconFor = snapshot.Hwnd;
            int pixels = (int)Math.Round(IconSize * VisualTreeHelper.GetDpi(this).DpiScaleX);
            ImageSource? source = WindowIcons.Read(snapshot.Hwnd, pixels) ?? Context.Services.Tasks.IconOfWindow(snapshot.Hwnd);
            _iconMissing = source is null;
            _icon.Source = source;
        }
        _icon.Visibility = _icon.Source is null ? Visibility.Hidden : Visibility.Visible; // Hidden: el sitio del ícono se conserva
        _title.Margin = new Thickness(IconSize + Gap, 0, 0, 0);
    }

    protected override void OnClick()
    {
        if (_shown is { HasWindow: true } window) _foreground.Activate(window.Hwnd);
    }
}
