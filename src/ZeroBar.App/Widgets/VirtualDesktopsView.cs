using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Escritorios virtuales (T15c): una píldora de 24×24 (radio 6, número 1..N en 12 px SemiBold) por escritorio; la actual con el fondo del
/// acento y el número en su color de contraste, las demás transparentes con hover (<see cref="PressVisual"/>). Después, un botón "+" (E710)
/// que crea un escritorio. Tooltip de cada píldora: su nombre ("Escritorio 2" si no tiene). Clic = cambiar a ese escritorio; rueda sobre el
/// widget = anterior/siguiente sin dar la vuelta; clic derecho en una píldora = menú con "Cambiar nombre…" (<see cref="DesktopRenamePanel"/>)
/// y "Eliminar" (apagado si es el único).
/// <para>
/// En solo lectura (la API interna no anda en este build, ver <see cref="VirtualDesktopWatcher"/>) las píldoras siguen mostrando cantidad,
/// actual y nombres, pero el clic abre la Vista de tareas; no hay "+", ni rueda, ni menú (el clic derecho sube al menú de la barra).
/// </para>
/// </summary>
internal sealed class VirtualDesktopsView : WidgetView
{
    private const double PillSize = 24, NumberSize = 12, AddGlyphSize = 12;
    private static readonly Thickness PillMargin = new(1, 0, 1, 0);

    private readonly VirtualDesktopWatcher _desktops;
    private readonly StackPanel _row;
    private readonly Border _add;
    private readonly FlyoutHost _renameFlyout;
    private readonly DesktopRenamePanel _renamePanel;
    private VirtualDesktopSnapshot? _shown;
    private bool _menuHeld;
    private int _wheel;

    public VirtualDesktopsView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _desktops = context.Services.Desktops;
        _row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _add = Cells.Cell(PillSize, PillSize, Cells.Glyph(VirtualDesktopText.AddGlyph, AddGlyphSize));
        _add.Margin = PillMargin;
        Cells.OnClick(_add, () => _desktops.Create());

        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = System.Windows.Media.Brushes.Transparent };
        content.Children.Add(_row);
        content.Children.Add(_add);
        content.MouseWheel += OnWheel;
        Child = content;

        _renamePanel = new DesktopRenamePanel((id, name) => _desktops.Rename(id, name));
        _renameFlyout = new FlyoutHost(context, this, _renamePanel);
        _renamePanel.Host = _renameFlyout;

        Apply(_desktops.Current);
        Loaded += (_, _) =>
        {
            _desktops.Changed -= Apply;
            _desktops.Changed += Apply;
            Apply(_desktops.Current);
        };
        Unloaded += (_, _) => _desktops.Changed -= Apply;
    }

    private void Apply(VirtualDesktopSnapshot snapshot)
    {
        if (snapshot.Equals(_shown)) return;
        // El ancho cambia con la cantidad y con el "+" (solo con control): la barra tiene que volver a medir las zonas.
        bool widthChanged = _shown is not null && (_shown.Count != snapshot.Count || _shown.CanControl != snapshot.CanControl);
        _shown = snapshot;
        _row.Children.Clear();
        for (int i = 0; i < snapshot.Count; i++) _row.Children.Add(Pill(snapshot, i));
        _add.Visibility = snapshot.CanControl ? Visibility.Visible : Visibility.Collapsed;
        _add.ToolTip = L.T("Nuevo escritorio", "New desktop");
        if (widthChanged) Context.Services.RequestRender();
    }

    private Border Pill(VirtualDesktopSnapshot snapshot, int index)
    {
        bool current = index == snapshot.CurrentIndex;
        TextBlock number = Cells.Label(VirtualDesktopText.Number(index), NumberSize, TextAlignment.Center);
        number.FontWeight = FontWeights.SemiBold;
        number.HorizontalAlignment = HorizontalAlignment.Center;

        Border pill;
        if (current)
        {
            // El relleno es el acento: el hover no pinta el fondo, solo queda el efecto de apretado.
            pill = new Border
            {
                Width = PillSize,
                Height = PillSize,
                CornerRadius = new CornerRadius(6),
                VerticalAlignment = VerticalAlignment.Center,
                Child = number,
                UseLayoutRounding = true,
            };
            pill.SetResourceReference(Border.BackgroundProperty, BarResources.Accent);
            number.Foreground = FlyoutHost.AccentContrastBrush();
            Motion.AttachPress(pill, PressStyle.Icon, paintBackground: false);
        }
        else
        {
            pill = Cells.Cell(PillSize, PillSize, number);
        }
        pill.Margin = PillMargin;
        VirtualDesktopEntry entry = snapshot.Desktops[index];
        pill.ToolTip = VirtualDesktopText.DisplayName(entry, index, L.Current);
        Cells.OnClick(pill, () => _desktops.SwitchTo(index));
        if (snapshot.CanControl)
        {
            pill.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowMenu(pill, snapshot, index);
            };
        }
        return pill;
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_shown is not { CanControl: true }) return;
        e.Handled = true;
        // Los touchpads mandan deltas parciales: se acumulan hasta completar una muesca (120).
        _wheel += e.Delta;
        int notches = _wheel / 120;
        if (notches == 0) return;
        _wheel -= notches * 120;
        _desktops.Step(notches);
    }

    private void ShowMenu(Border pill, VirtualDesktopSnapshot snapshot, int index)
    {
        VirtualDesktopEntry entry = snapshot.Desktops[index];
        // FontFamily/FontSize explícitos: no heredar nada de la barra.
        var menu = new ContextMenu { FontFamily = Cells.TextFont, FontSize = 14, PlacementTarget = pill, Placement = PlacementMode.MousePoint };
        menu.Opened += (_, _) => SetMenuHeld(true);
        menu.Closed += (_, _) => SetMenuHeld(false);

        var rename = new MenuItem { Header = L.T("Cambiar nombre…", "Rename…") };
        rename.Click += (_, _) =>
        {
            _renamePanel.Prepare(entry.Id, VirtualDesktopText.DisplayName(entry, index, L.Current));
            _renameFlyout.Open();
        };
        var remove = new MenuItem { Header = L.T("Eliminar", "Remove"), IsEnabled = VirtualDesktopRules.CanRemove(snapshot.Count) };
        remove.Click += (_, _) => _desktops.Remove(entry.Id);
        menu.Items.Add(rename);
        menu.Items.Add(remove);

        // Como los demás menús: sin la barra en primer plano no se cierra con Esc ni con un clic afuera.
        Context.Services.BringBarToForeground();
        menu.IsOpen = true;
    }

    // Una sola retención por menú aunque Opened/Closed se repitan.
    private void SetMenuHeld(bool held)
    {
        if (_menuHeld == held) return;
        _menuHeld = held;
        Context.Services.HoldBar(held);
    }
}
