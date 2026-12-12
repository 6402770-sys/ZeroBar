using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Theming;
using ZeroBar.Core.Geometry;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Presets;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ZeroBar.App.Settings.Pages;

/// <summary>
/// Presets: los de fábrica (<see cref="BuiltInPresets"/>) y los que guardó el usuario, cada uno en una tarjeta con la vista previa de su
/// barra (<see cref="BarPreviewView"/>), nombre, descripción y "Aplicar". Aplicar, guardar, borrar y deshacer son funciones puras de
/// <see cref="PresetApplier"/> pasadas por <see cref="SettingsContext.Update"/> (la barra cambia al instante). Tras cada cambio la página
/// se vuelve a armar entera (insignias "En uso", tarjeta de deshacer, listas). Las otras páginas (Apariencia, Widgets) se crean de nuevo cada
/// vez que se navega a ellas (<c>NavigationCacheMode.Disabled</c>, el default de Wpf.Ui), así que muestran el estado nuevo.
/// </summary>
public partial class PresetsPage : Page
{
    private const double CardWidth = 220;

    // Las vistas previas usan un monitor virtual de 1000×450 px (escala 1) dibujado en 400×180: con el monitor real la barra queda de
    // 4-5 px en una tarjeta de 220 y no se distinguen los widgets. Mismo cálculo de siempre (BarPreviewLayout), solo cambia el tamaño.
    private const double PreviewWidth = 400, PreviewHeight = 180;
    private static readonly MonitorInfo PreviewMonitor = new(new PixelRect(0, 0, 1000, 450), 1.0);

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly Brush _desktop;

    public SettingsContext Ctx { get; }

    public PresetsPage(SettingsContext ctx)
    {
        Ctx = ctx;
        InitializeComponent();
        _desktop = DesktopBrush.Create(ctx.Theme.Accent);
        Refresh();

        Loaded += (_, _) =>
        {
            ctx.Theme.Changed -= OnThemeChanged;
            ctx.Theme.Changed += OnThemeChanged;
        };
        Unloaded += (_, _) => ctx.Theme.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => Refresh(); // el acento, el modo o el fondo cambian los colores de las vistas previas

    // ---- Armado ----

    private void Refresh()
    {
        BarSettings s = Ctx.Current;

        UndoHost.Children.Clear();
        if (s.PresetBackup is { } backup) UndoHost.Children.Add(UndoCard(backup));

        BuiltInHost.Children.Clear();
        foreach (BarPreset p in BuiltInPresets.All)
        {
            string name = L.T(p.NameEs, p.NameEn);
            BuiltInHost.Children.Add(Card(p.Appearance, p.Zones, name, L.T(p.DescriptionEs, p.DescriptionEn), extra: null,
                inUse: PresetApplier.Matches(s, p.Appearance, p.Zones, ignorePanelOpacity: true),
                apply: () => ApplyPreset(p.Appearance, p.Zones, name, keepPanelOpacity: true), delete: null));
        }

        UserHost.Children.Clear();
        EmptyText.Visibility = s.Presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = s.Presets.Count < PresetApplier.MaxUserPresets;
        foreach (UserPreset p in s.Presets)
        {
            UserPreset preset = p;
            string saved = string.Format(L.Culture, L.T("Guardado el {0}", "Saved on {0}"), preset.SavedAt.LocalDateTime.ToString("d", L.Culture));
            UserHost.Children.Add(Card(preset.Appearance, preset.Zones, preset.Name, description: null, extra: saved,
                inUse: PresetApplier.Matches(s, preset.Appearance, preset.Zones, ignorePanelOpacity: false),
                apply: () => ApplyPreset(preset.Appearance, preset.Zones, preset.Name, keepPanelOpacity: false),
                delete: () => _ = DeleteAsync(preset)));
        }
    }

    /// <summary>Armar de nuevo la página fuera del evento que la provocó (el botón que se pulsó no se destruye dentro de su propio clic).</summary>
    private void RefreshLater() => Dispatcher.BeginInvoke(Refresh);

    private UIElement UndoCard(PresetSnapshot backup)
    {
        var button = new Wpf.Ui.Controls.Button { Content = L.T("Volver a la barra anterior", "Go back to the previous bar") };
        button.Click += (_, _) =>
        {
            Ctx.Update(PresetApplier.RestoreBackup);
            RefreshLater();
        };
        return new SettingCard
        {
            Title = string.Format(L.T("Se aplicó «{0}». ¿No te convence?", "“{0}” was applied. Not what you wanted?"), backup.AppliedName),
            Content = button,
        };
    }

    private UIElement Card(AppearanceSettings appearance, ZoneSettings zones, string name, string? description, string? extra,
        bool inUse, Action apply, Action? delete)
    {
        var preview = new BarPreviewView { Width = PreviewWidth, Height = PreviewHeight, IsHitTestVisible = false };
        preview.SetDesktop(_desktop);
        ShowPreview(preview, appearance, zones);

        var frame = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1) };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        var selected = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(2),
            IsHitTestVisible = false,
            Visibility = inUse ? Visibility.Visible : Visibility.Collapsed,
        };
        selected.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");

        var titleRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        titleRow.Children.Add(title);
        if (inUse)
        {
            var label = new TextBlock { Text = L.T("En uso", "In use"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextOnAccentFillColorPrimaryBrush");
            var badge = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(8, 0, 0, 0), Child = label };
            badge.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
            Grid.SetColumn(badge, 1);
            titleRow.Children.Add(badge);
        }

        var content = new StackPanel { Margin = new Thickness(12) };
        content.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = preview });
        content.Children.Add(titleRow);
        foreach (string? text in new[] { description, extra })
        {
            if (string.IsNullOrEmpty(text)) continue;
            var line = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            line.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            content.Children.Add(line);
        }

        var actions = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var applyButton = new Wpf.Ui.Controls.Button { Content = L.T("Aplicar", "Apply"), HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(applyButton, L.T($"Aplicar {name}", $"Apply {name}"));
        applyButton.Click += (_, _) => apply();
        actions.Children.Add(applyButton);
        if (delete is not null)
        {
            string tip = L.T("Borrar", "Delete");
            var deleteButton = new Wpf.Ui.Controls.Button
            {
                Style = (Style)FindResource("RowIconButton"),
                Content = new TextBlock { Text = "", FontFamily = IconFont, FontSize = 14 },
                ToolTip = tip,
            };
            System.Windows.Automation.AutomationProperties.SetName(deleteButton, L.T($"Borrar {name}", $"Delete {name}"));
            deleteButton.Click += (_, _) => delete();
            Grid.SetColumn(deleteButton, 1);
            actions.Children.Add(deleteButton);
        }
        content.Children.Add(actions);

        var card = new Grid { Width = CardWidth, Margin = new Thickness(0, 0, 12, 12) };
        card.Children.Add(frame);
        card.Children.Add(content);
        card.Children.Add(selected);
        return card;
    }

    private void ShowPreview(BarPreviewView preview, AppearanceSettings appearance, ZoneSettings zones)
    {
        AppearanceSettings a = appearance.Normalized();
        ThemeService theme = Ctx.Theme;
        Backdrop effective = BackdropResolver.Resolve(theme.Backdrop, theme.TransparencyEnabled, micaAvailable: true).Effective;
        preview.Show(a, zones, PreviewMonitor, theme.Palette(a, effective), effective);
    }

    // ---- Acciones ----

    private void ApplyPreset(AppearanceSettings appearance, ZoneSettings zones, string name, bool keepPanelOpacity)
    {
        Ctx.Update(s => PresetApplier.Apply(s, appearance, zones, name, keepPanelOpacity));
        RefreshLater();
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Ctx.DialogHost is not { } host) return;
        var box = new System.Windows.Controls.TextBox
        {
            Text = L.T($"Mi barra {Ctx.Current.Presets.Count + 1}", $"My bar {Ctx.Current.Presets.Count + 1}"),
            MaxLength = PresetApplier.MaxNameLength,
            MinWidth = 320,
        };
        System.Windows.Automation.AutomationProperties.SetName(box, L.T("Nombre del preset", "Preset name"));
        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        var dlg = new Wpf.Ui.Controls.ContentDialog(host)
        {
            Title = L.T("Guardar la barra actual", "Save the current bar"),
            Content = box,
            PrimaryButtonText = L.T("Guardar", "Save"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
            DefaultButton = Wpf.Ui.Controls.ContentDialogButton.Primary,
        };
        if (await dlg.ShowAsync() != Wpf.Ui.Controls.ContentDialogResult.Primary) return;

        string name = box.Text;
        DateTimeOffset now = DateTimeOffset.Now;
        Ctx.Update(s => PresetApplier.SaveCurrent(s, name, now));
        Refresh();
    }

    private async Task DeleteAsync(UserPreset preset)
    {
        if (Ctx.DialogHost is not { } host) return;
        var dlg = new Wpf.Ui.Controls.ContentDialog(host)
        {
            Title = L.T($"Borrar «{preset.Name}»", $"Delete “{preset.Name}”"),
            Content = L.T("Se borra este preset guardado. No se puede deshacer.", "This saved preset is deleted. This can't be undone."),
            PrimaryButtonText = L.T("Borrar", "Delete"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
            DefaultButton = Wpf.Ui.Controls.ContentDialogButton.Close,
        };
        if (await dlg.ShowAsync() != Wpf.Ui.Controls.ContentDialogResult.Primary) return;

        string id = preset.Id;
        Ctx.Update(s => PresetApplier.Delete(s, id));
        Refresh();
    }
}
