using System.Windows;
using System.Windows.Controls;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Notas y pendientes (T15d2b): glifo de nota (Segoe Fluent Icons, 16 px) y, solo si hay pendientes, su cantidad (12 px). Se pide redibujar
/// la barra solo cuando el texto de la cantidad cambia. Tooltip "Notas · 3 pendientes". El clic abre <see cref="NotesPanel"/>. Los datos son
/// de <see cref="NotesStore"/> (uno por proceso); la vista solo escucha mientras está cargada.
/// </summary>
internal sealed class NotesView : ClickableCellView
{
    private readonly NotesStore _store;
    private readonly FlyoutHost _flyout;
    private readonly TextBlock _count;
    private bool _loaded;

    public NotesView(WidgetInstance instance, WidgetContext context) : this(instance, context, Cells.Label("", 12)) { }

    private NotesView(WidgetInstance instance, WidgetContext context, TextBlock count) : base(instance, context, double.NaN, Content(count))
    {
        _count = count;
        _store = context.Services.Notes;
        _flyout = new FlyoutHost(context, Cell, new NotesPanel(_store));
        Apply(_store.Document, notifyWidth: false);
        Loaded += (_, _) =>
        {
            _loaded = true;
            _store.Changed -= OnChanged;
            _store.Changed += OnChanged;
            Apply(_store.Document, notifyWidth: true);
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            _store.Changed -= OnChanged;
        };
    }

    private static StackPanel Content(TextBlock count)
    {
        count.Margin = new Thickness(4, 0, 0, 0);
        count.Visibility = Visibility.Collapsed;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(Cells.Glyph(NotesText.Glyph, 16));
        row.Children.Add(count);
        return row;
    }

    private void OnChanged(NotesDocument doc) => Apply(doc, notifyWidth: _loaded);

    private void Apply(NotesDocument doc, bool notifyWidth)
    {
        int pending = doc.PendingCount;
        string text = pending > 0 ? pending.ToString(L.Culture) : "";
        bool changed = _count.Text != text;
        if (changed)
        {
            _count.Text = text;
            _count.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        SetTip(NotesText.Tooltip(pending, L.Current));
        if (changed && notifyWidth) Context.Services.RequestRender();
    }

    protected override void OnClick() => _flyout.Toggle();
}
