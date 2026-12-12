// Origen: ZeroStart/src/ZeroStart.App/Settings/SettingsWindow.xaml.cs (sin backdrop propio ni transiciones animadas)
using System.Windows;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;
using ZeroBar.App.Settings.Pages;

namespace ZeroBar.App.Settings;

/// <summary>
/// Ventana de Configuración: ventana normal (con ícono en la barra de tareas; no es NOACTIVATE ni hija de la barra). El tema claro/oscuro
/// y el acento salen de los recursos de Wpf.Ui que fija <c>ThemeService</c>. Se crea al abrirla y se destruye al cerrarla.
/// </summary>
public partial class SettingsWindow : FluentWindow
{
    private static readonly (SettingsPage Page, Type Type)[] Map =
    [
        (SettingsPage.General, typeof(GeneralPage)), (SettingsPage.Appearance, typeof(AppearancePage)),
        (SettingsPage.Widgets, typeof(WidgetsPage)), (SettingsPage.Presets, typeof(PresetsPage)), (SettingsPage.About, typeof(AboutPage)),
    ];

    private readonly SettingsContext _ctx;
    private readonly SettingsPage _initial;

    public SettingsWindow(SettingsContext ctx, SettingsPage initial)
    {
        _ctx = ctx;
        _initial = initial;
        InitializeComponent();
        ctx.DialogHost = DialogHost;
        Icon = AppIcon.Load(32);
        Bar.Icon = new ImageIcon { Source = AppIcon.Load(16), Width = 16, Height = 16 };
        Nav.SetPageProviderService(new PageProvider(ctx));
        // El ScrollViewer externo de WPF-UI es el que scrollea las páginas (con la rueda): sin scroll horizontal, así el
        // contenido se ajusta al ancho en vez de medirse con ancho infinito.
        Nav.Loaded += (_, _) =>
        {
            if (Nav.Template.FindName("PART_NavigationViewContentPresenter", Nav) is DependencyObject p
                && FirstScrollViewer(p) is { } sv)
                sv.HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
        };
        Loaded += (_, _) => NavigateTo(_initial);
        Closed += (_, _) => _ctx.Dispose(); // guarda lo pendiente
    }

    /// <summary>Trae la ventana al frente (la restaura si está minimizada).</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    public void NavigateTo(SettingsPage page)
    {
        foreach (var (p, type) in Map)
            if (p == page) { Nav.Navigate(type); return; }
    }

    private static System.Windows.Controls.ScrollViewer? FirstScrollViewer(DependencyObject d)
    {
        int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
        for (int i = 0; i < n; i++)
        {
            var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
            if (c is System.Windows.Controls.ScrollViewer sv) return sv;
            if (FirstScrollViewer(c) is { } r) return r;
        }
        return null;
    }

    private sealed class PageProvider(SettingsContext ctx) : INavigationViewPageProvider
    {
        public object? GetPage(Type pageType) => pageType.Name switch
        {
            nameof(GeneralPage) => new GeneralPage(ctx),
            nameof(AppearancePage) => new AppearancePage(ctx),
            nameof(WidgetsPage) => new WidgetsPage(ctx),
            nameof(PresetsPage) => new PresetsPage(ctx),
            nameof(AboutPage) => new AboutPage(),
            _ => null,
        };
    }
}
