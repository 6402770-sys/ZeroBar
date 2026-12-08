// Origen (navegación con flechas entre tiles, tema compartido): ZeroStart/src/ZeroStart.App/Settings/Pages/AppearancePage.xaml.cs
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;
using ZeroBar.Platform.Shell;
using ThemeMode = ZeroBar.Core.Theme.ThemeMode;

namespace ZeroBar.App.Settings.Pages;

/// <summary>
/// Apariencia: vista previa en vivo (<see cref="BarPreviewView"/>), modo, posición, medidas, contorno, fondo, comportamiento y el tema
/// compartido con ZeroStart. Todo se aplica al instante por <see cref="SettingsContext.Update"/> (la barra real y la vista previa); el
/// tema va a <c>theme.json</c> (<see cref="ZeroTheme.Save()"/>, atómico) y se recarga en el momento con <see cref="ThemeService.Reload"/>.
/// Arranca con los valores vigentes; no se refresca si los ajustes cambian desde afuera. Mientras está en pantalla escucha
/// <see cref="ThemeService.Changed"/> (para redibujar la vista previa) y lo suelta en <c>Unloaded</c>.
/// </summary>
public partial class AppearancePage : Page
{
    private static readonly (string Es, string En)[] AccentNames =
    [
        ("Azul", "Blue"), ("Violeta", "Purple"), ("Magenta", "Magenta"), ("Rojo", "Red"),
        ("Naranja", "Orange"), ("Amarillo", "Yellow"), ("Verde", "Green"), ("Turquesa", "Teal"),
    ];

    private readonly bool _loading = true;
    private bool _syncing;
    private readonly MonitorInfo _monitor;

    public SettingsContext Ctx { get; }

    public AppearancePage(SettingsContext ctx)
    {
        Ctx = ctx;
        InitializeComponent();
        _monitor = ReadMonitor(ctx);

        AppearanceSettings a = ctx.Current.Appearance.Normalized();
        Select(a.Mode switch { BarMode.Docked => ModeDocked, BarMode.Islands => ModeIslands, BarMode.Dynamic => ModeDynamic, _ => ModeFloating });
        Select(a.Position == BarEdge.Top ? PosTop : PosBottom);
        HeightSlider.Value = a.Height;
        RadiusSlider.Value = a.CornerRadius;
        SideSlider.Value = a.SideMargin;
        EdgeSlider.Value = a.EdgeMargin;
        GapSlider.Value = a.IslandGap;
        OutlineWidthSlider.Value = a.OutlineWidth;
        OutlineOpacitySlider.Value = a.OutlineOpacity;
        OutlineChoice outline = AppearanceChoices.OutlineOf(a.OutlineColor);
        OutlineCustomItem.Visibility = outline == OutlineChoice.Custom ? Visibility.Visible : Visibility.Collapsed;
        SelectByTag(OutlineColorBox, outline.ToString());
        SelectByTag(AutoHideBox, a.AutoHide.ToString());
        ReserveToggle.IsChecked = a.ReserveMargin;
        AnimToggle.IsChecked = a.Animations;

        ZeroTheme theme = ctx.Theme.Theme;
        SelectByTag(ThemeBox, theme.Mode.ToString());
        SelectByTag(BackdropBox, theme.Backdrop.ToString());
        BuildAccents(theme.Accent);
        SyncOpacitySlider();
        SyncFlyoutOpacity();

        Preview.SetDesktop(DesktopBrush.Create(ctx.Theme.Accent));
        _loading = false;
        ApplyEnabled();
        RefreshPreview();

        Loaded += (_, _) =>
        {
            ctx.Theme.Changed -= OnThemeChanged;
            ctx.Theme.Changed += OnThemeChanged;
            RefreshPreview();
        };
        Unloaded += (_, _) => ctx.Theme.Changed -= OnThemeChanged;
    }

    // ---- Modo y posición ----

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out BarMode mode)) return;
        Change(a => a with { Mode = mode });
    }

    private void Position_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag } || !Enum.TryParse(tag, out BarEdge edge)) return;
        Change(a => a with { Position = edge });
    }

    // ---- Medidas, contorno y fondo ----

    private void Height_Changed(object? sender, int v) => Change(a => a with { Height = v });
    private void Radius_Changed(object? sender, int v) => Change(a => a with { CornerRadius = v });
    private void Side_Changed(object? sender, int v) => Change(a => a with { SideMargin = v });
    private void Edge_Changed(object? sender, int v) => Change(a => a with { EdgeMargin = v });
    private void Gap_Changed(object? sender, int v) => Change(a => a with { IslandGap = v });
    private void OutlineWidth_Changed(object? sender, int v) => Change(a => a with { OutlineWidth = v });
    private void OutlineOpacity_Changed(object? sender, int v) => Change(a => a with { OutlineOpacity = v });
    /// <summary>
    /// Un solo slider para las dos opacidades: con el fondo Transparente (el elegido, no el efectivo) edita <c>TransparentOpacity</c>
    /// (0–80); con los demás, <c>BackgroundOpacity</c> (40–100). <see cref="SyncOpacitySlider"/> cambia rango y valor al cambiar de fondo.
    /// </summary>
    private void BackgroundOpacity_Changed(object? sender, int v)
    {
        if (_syncing) return; // cambiar el rango puede acotar el valor y avisar sin que el usuario haya movido nada
        if (IsTransparentBackdrop) Change(a => a with { TransparentOpacity = v });
        else Change(a => a with { BackgroundOpacity = v });
    }

    private bool IsTransparentBackdrop => Ctx.Theme.Theme.Backdrop == Backdrop.Transparent;

    private void SyncOpacitySlider()
    {
        AppearanceSettings a = Ctx.Current.Appearance.Normalized();
        bool transparent = IsTransparentBackdrop;
        _syncing = true;
        try
        {
            // Los dos rangos (0–80 y 40–100) se solapan: asignar primero el mínimo y después el máximo nunca los cruza.
            BackgroundOpacitySlider.Minimum = transparent ? 0 : AppearanceSettings.MinBackgroundOpacity;
            BackgroundOpacitySlider.Maximum = transparent ? AppearanceSettings.MaxTransparentOpacity : 100;
            BackgroundOpacitySlider.Value = transparent ? a.TransparentOpacity : a.BackgroundOpacity;
        }
        finally { _syncing = false; }
    }

    // ---- Opacidad de los paneles de los widgets (solo con el fondo Transparente) ----

    private bool _flyoutSyncing;

    private string? SelectedFlyoutWidget => (FlyoutWidgetBox.SelectedItem as ComboBoxItem)?.Tag as string;

    private void FlyoutOpacity_Changed(object? sender, int v)
    {
        // _loading: el XAML fija Minimum=30 y el valor salta de 0 a 30 antes de que existan Ctx y el combo (crasheaba al abrir la página).
        if (_loading || _flyoutSyncing) return;
        Change(a => a with { FlyoutOpacity = v });
        SyncFlyoutWidgetSlider(); // el widget elegido sin valor propio muestra el general
    }

    private void FlyoutSame_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _flyoutSyncing) return;
        bool same = FlyoutSameToggle.IsChecked == true;
        Change(a => a with { FlyoutOpacitySame = same });
        SyncFlyoutOpacity();
    }

    private void FlyoutWidget_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _flyoutSyncing) return;
        SyncFlyoutWidgetSlider();
    }

    private void FlyoutWidgetOpacity_Changed(object? sender, int v)
    {
        if (_loading || _flyoutSyncing || SelectedFlyoutWidget is not { } type) return;
        Change(a => a with { FlyoutOpacityByWidget = new Dictionary<string, int>(a.FlyoutOpacityByWidget) { [type] = v } });
        FlyoutWidgetReset.IsEnabled = true;
    }

    private void FlyoutWidgetReset_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedFlyoutWidget is not { } type) return;
        Change(a =>
        {
            var values = new Dictionary<string, int>(a.FlyoutOpacityByWidget);
            values.Remove(type);
            return a with { FlyoutOpacityByWidget = values };
        });
        SyncFlyoutWidgetSlider();
    }

    private void SyncFlyoutOpacity()
    {
        AppearanceSettings a = Ctx.Current.Appearance.Normalized();
        _flyoutSyncing = true;
        try
        {
            FlyoutOpacityPanel.Visibility = IsTransparentBackdrop ? Visibility.Visible : Visibility.Collapsed;
            FlyoutOpacitySlider.Value = a.FlyoutOpacity;
            FlyoutSameToggle.IsChecked = a.FlyoutOpacitySame;
            FlyoutWidgetCard.Visibility = a.FlyoutOpacitySame ? Visibility.Collapsed : Visibility.Visible;
            if (!a.FlyoutOpacitySame) FillFlyoutWidgets();
        }
        finally { _flyoutSyncing = false; }
        if (!a.FlyoutOpacitySame) SyncFlyoutWidgetSlider();
    }

    /// <summary>Los widgets con panel que hay en la barra (también dentro de grupos), con su nombre; conserva la selección si sigue.</summary>
    private void FillFlyoutWidgets()
    {
        string? keep = SelectedFlyoutWidget;
        var types = new List<string>();
        void Collect(IEnumerable<WidgetInstance> widgets)
        {
            foreach (WidgetInstance w in widgets)
            {
                if (WidgetCatalog.HasPanel(w.Type) && !types.Contains(w.Type)) types.Add(w.Type);
                Collect(w.Children);
            }
        }
        ZoneSettings zones = Ctx.Current.Zones;
        Collect(zones.Left);
        Collect(zones.Center);
        Collect(zones.Right);

        FlyoutWidgetBox.Items.Clear();
        foreach (string type in types.OrderBy(WidgetCatalog.Name, StringComparer.CurrentCultureIgnoreCase))
            FlyoutWidgetBox.Items.Add(new ComboBoxItem { Tag = type, Content = WidgetCatalog.Name(type) });
        SelectByTag(FlyoutWidgetBox, keep ?? "");
        if (FlyoutWidgetBox.SelectedItem is null && FlyoutWidgetBox.Items.Count > 0) FlyoutWidgetBox.SelectedIndex = 0;
    }

    /// <summary>El slider del widget elegido: su valor propio o, si no tiene, el general.</summary>
    private void SyncFlyoutWidgetSlider()
    {
        AppearanceSettings a = Ctx.Current.Appearance.Normalized();
        string? type = SelectedFlyoutWidget;
        bool own = type is not null && a.FlyoutOpacityByWidget.ContainsKey(type);
        _flyoutSyncing = true;
        try
        {
            FlyoutWidgetSlider.IsEnabled = type is not null;
            FlyoutWidgetReset.IsEnabled = own;
            FlyoutWidgetSlider.Value = own ? a.FlyoutOpacityByWidget[type!] : a.FlyoutOpacity;
        }
        finally { _flyoutSyncing = false; }
    }

    private void OutlineColor_Changed(object sender, SelectionChangedEventArgs e)
    {
        // "Personalizado" solo aparece si settings.json trae otro color: elegirlo no cambia nada.
        if (_loading || TagOf(OutlineColorBox) is not string tag || !Enum.TryParse(tag, out OutlineChoice choice) || choice == OutlineChoice.Custom) return;
        string value = AppearanceChoices.OutlineValue(choice);
        Change(a => a with { OutlineColor = value });
    }

    private void Reserve_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = ReserveToggle.IsChecked == true;
        Change(a => a with { ReserveMargin = v });
    }

    private void AutoHide_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TagOf(AutoHideBox) is not string tag || !Enum.TryParse(tag, out AutoHideMode mode)) return;
        Change(a => a with { AutoHide = mode });
    }

    private void Anim_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = AnimToggle.IsChecked == true;
        Change(a => a with { Animations = v });
    }

    /// <summary>Un cambio de apariencia: se aplica a la barra (y se guarda diferido) y se redibuja la vista previa.</summary>
    private void Change(Func<AppearanceSettings, AppearanceSettings> change)
    {
        if (_loading) return;
        Ctx.Update(s => s with { Appearance = change(s.Appearance) });
        ApplyEnabled();
        RefreshPreview();
    }

    /// <summary>Radio y márgenes no aplican en Pegada, la separación solo en Islas/Dinámica, y el color y la opacidad del contorno solo con grosor.</summary>
    private void ApplyEnabled()
    {
        AppearanceSettings a = Ctx.Current.Appearance.Normalized();
        bool shape = AppearanceChoices.UsesCornersAndMargins(a.Mode);
        RadiusCard.IsEnabled = SideCard.IsEnabled = EdgeCard.IsEnabled = shape;
        GapCard.IsEnabled = AppearanceChoices.UsesIslandGap(a.Mode);
        OutlineColorCard.IsEnabled = OutlineOpacityCard.IsEnabled = a.OutlineWidth > 0;
    }

    // ---- Vista previa ----

    private void OnThemeChanged()
    {
        SyncOpacitySlider(); // el fondo pudo cambiar (acá o desde ZeroStart)
        SyncFlyoutOpacity();
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        AppearanceSettings a = Ctx.Current.Appearance.Normalized();
        ThemeService theme = Ctx.Theme;
        Backdrop effective = BackdropResolver.Resolve(theme.Backdrop, theme.TransparencyEnabled, micaAvailable: true).Effective;
        Preview.Show(a, Ctx.Current.Zones, _monitor, theme.Palette(a, effective), effective);
    }

    private static MonitorInfo ReadMonitor(SettingsContext ctx)
    {
        try { return ctx.Monitor.Get(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Warn("vista previa: no se pudo leer el monitor principal; se usa 1920×1080", ex);
            return new MonitorInfo(new ZeroBar.Core.Geometry.PixelRect(0, 0, 1920, 1080), 1.0);
        }
    }

    // ---- Tema compartido ----

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TagOf(ThemeBox) is not string tag || !Enum.TryParse(tag, out ThemeMode mode)) return;
        SaveTheme(t => t with { Mode = mode });
    }

    private void Backdrop_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TagOf(BackdropBox) is not string tag || !Enum.TryParse(tag, out Backdrop backdrop)) return;
        SaveTheme(t => t with { Backdrop = backdrop });
    }

    private void Accent_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not RadioButton { Tag: string tag }) return;
        string accent = ZeroTheme.TryNormalizeHexColor(tag, out string hex) ? hex : ZeroTheme.SystemAccent;
        SaveTheme(t => t with { Accent = accent });
    }

    /// <summary>
    /// Escribe <c>theme.json</c> a partir de lo que hay en disco ahora (no de lo que tenía la página: ZeroStart pudo cambiarlo) y lo
    /// recarga en el acto, así la barra y la vista previa cambian sin esperar los 200 ms del vigilante (que después lo relee sin cambios).
    /// ZeroStart lo toma solo con su propio vigilante.
    /// </summary>
    private void SaveTheme(Func<ZeroTheme, ZeroTheme> change)
    {
        try
        {
            ZeroTheme current = ZeroTheme.Load();
            ZeroTheme next = change(current);
            if (next != current) next.Save();
            ThemeError.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("tema: no se pudo guardar theme.json", ex);
            ThemeError.Visibility = Visibility.Visible;
            return;
        }
        Ctx.Theme.Reload();
    }

    /// <summary>"Sistema" y una muestra por acento de <see cref="AppearanceChoices.AccentPresets"/> (más una propia si el tema trae otro color).</summary>
    private void BuildAccents(string accent)
    {
        var style = (Style)FindResource("AccentSwatch");
        string current = ZeroTheme.TryNormalizeHexColor(accent, out string hex) ? hex : ZeroTheme.SystemAccent;
        for (int i = 0; i < AppearanceChoices.AccentPresets.Count; i++)
            AccentPanel.Children.Add(Swatch(style, AppearanceChoices.AccentPresets[i], L.T(AccentNames[i].Es, AccentNames[i].En)));
        if (current != ZeroTheme.SystemAccent && AppearanceChoices.AccentPresetIndex(current) < 0)
            AccentPanel.Children.Add(Swatch(style, current, L.T("Personalizado", "Custom")));

        foreach (RadioButton r in AccentPanel.Children.OfType<RadioButton>())
            r.IsChecked = (string?)r.Tag == current;
    }

    private RadioButton Swatch(Style style, string hex, string name)
    {
        Argb.TryParseHex(hex, out Argb color);
        var r = new RadioButton
        {
            Style = style,
            Tag = hex,
            GroupName = "accent",
            Width = 24,
            Background = BarResources.ToBrush(color),
            ToolTip = name,
        };
        AutomationProperties.SetName(r, name);
        r.Checked += Accent_Checked;
        return r;
    }

    // ---- Utilidades ----

    /// <summary>
    /// Flechas entre los tiles de un grupo (con cierre cíclico): mueve el foco y selecciona. Se resuelve acá porque el ScrollViewer de
    /// la página se queda con las flechas antes de que la navegación de foco de WPF las vea.
    /// </summary>
    private void Tiles_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        int step = e.Key switch { Key.Right or Key.Down => 1, Key.Left or Key.Up => -1, _ => 0 };
        if (step == 0 || sender is not Panel panel || Keyboard.FocusedElement is not RadioButton current) return;
        var tiles = panel.Children.OfType<RadioButton>().ToList();
        int i = tiles.IndexOf(current);
        if (i < 0) return;
        var next = tiles[(i + step + tiles.Count) % tiles.Count];
        next.Focus();
        next.IsChecked = true;
        e.Handled = true;
    }

    private static void Select(RadioButton tile) => tile.IsChecked = true;

    private static object? TagOf(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag;

    private static void SelectByTag(ComboBox box, string tag)
    {
        foreach (ComboBoxItem item in box.Items.OfType<ComboBoxItem>())
            if ((string?)item.Tag == tag) { box.SelectedItem = item; return; }
    }
}
