using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Tasks;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// VS Code (T17g): el ícono de <c>Code.exe</c> a 20 px (<see cref="TasksModel.LoadFileIconAsync"/>, fuera del hilo de UI; aparece al llegar). Sin
/// VS Code instalado: el glifo del catálogo a media opacidad y el tooltip "No se encontró VS Code". El clic abre <see cref="VsCodePanel"/>, que lee los
/// recientes en ese momento (sin vigilantes ni timers). La ubicación se busca al crear la vista.
/// </summary>
internal sealed class VsCodeView : ClickableCellView
{
    private const double IconSize = 20;

    private readonly FlyoutHost _flyout;

    public VsCodeView(WidgetInstance instance, WidgetContext context) : this(instance, context, VsCodeRecents.Locate()) { }

    private VsCodeView(WidgetInstance instance, WidgetContext context, VsCodeInstall? install)
        : base(instance, context, 32, Content(install))
    {
        _flyout = new FlyoutHost(context, Cell, new VsCodePanel(WidgetOptions.VsCodeMax(instance)));
        SetTip(Tip());
        Cell.MouseEnter += (_, _) => SetTip(Tip()); // el idioma pudo cambiar
        if (install is not null && Cell.Child is Image image) _ = LoadIcon(context.Services.Tasks, image, install.ExePath);

        string Tip() => install is null ? VsCodeText.NotFoundTip(L.Current) : VsCodeText.CellTip(L.Current);
    }

    private static UIElement Content(VsCodeInstall? install)
    {
        if (install is null)
        {
            TextBlock glyph = Cells.Glyph(VsCodeText.CatalogGlyph, 16);
            glyph.Opacity = 0.5;
            return glyph;
        }
        var image = new Image { Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static async Task LoadIcon(TasksModel tasks, Image image, string path)
    {
        ImageSource? icon = await tasks.LoadFileIconAsync(path, (int)IconSize);
        if (icon is not null) image.Source = icon;
    }

    protected override void OnClick() => _flyout.Toggle();
}
