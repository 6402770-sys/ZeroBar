using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ZeroBar.App.Tasks;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Core.Tasks;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Aplicaciones (T17b): una fila de botones de 32 px de ancho, uno por ítem de la lista guardada en el ajuste <c>items</c>, con el ícono del
/// shell del archivo (20 px, <see cref="TasksModel.LoadFileIconAsync"/>: se pide fuera del hilo de UI y aparece al llegar), un globo para
/// direcciones y un símbolo de sistema para comandos; un programa cuyo archivo no existe muestra una página atenuada. El tooltip es el nombre.
/// Sin ítems queda una sola celda con el glifo del catálogo atenuado que abre Configuración → Widgets. El ancho solo cambia al cambiar la
/// lista, y entonces la barra reconstruye la vista. El clic lanza con el shell (<c>UseShellExecute</c>) en un hilo aparte. Los archivos
/// soltados en un programa se abren con él; un arrastre que se queda sobre una carpeta la abre.
/// </summary>
internal sealed class AppLauncherView : WidgetView
{
    private const double ButtonWidth = 32, IconSize = 20;

    private readonly TasksModel _tasks;
    private readonly DragSpring _spring = new();

    public AppLauncherView(WidgetInstance instance, WidgetContext context) : base(instance, context)
    {
        _tasks = context.Services.Tasks;
        IReadOnlyList<LauncherItem> items = WidgetOptions.LauncherItems(instance);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (items.Count == 0)
        {
            Border empty = Cells.Cell(ButtonWidth, context.CellHeight, Cells.Glyph(AppLauncherText.CatalogGlyph, 16));
            empty.Opacity = 0.5;
            empty.ToolTip = AppLauncherText.EmptyTip(L.Current);
            Cells.OnClick(empty, () => context.Services.OpenWidgetSettings(instance.Id));
            row.Children.Add(empty);
        }
        else
        {
            foreach (LauncherItem item in items) row.Children.Add(CreateButton(item, context.CellHeight));
        }
        Child = row;
        Unloaded += (_, _) => _spring.Cancel();
    }

    private Border CreateButton(LauncherItem item, double height)
    {
        LauncherKind kind = item.Kind(File.Exists);
        UIElement content;
        double opacity = 1;
        switch (kind)
        {
            case LauncherKind.Url:
                content = Cells.Glyph(AppLauncherText.UrlGlyph, IconSize - 4);
                break;
            case LauncherKind.Command:
                content = Cells.Glyph(AppLauncherText.CommandGlyph, IconSize - 4);
                break;
            default:
                if (File.Exists(item.Target) || Directory.Exists(item.Target))
                {
                    var image = new Image { Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                    content = image;
                    _ = LoadIcon(image, item.Target);
                }
                else
                {
                    content = Cells.Glyph(AppLauncherText.MissingGlyph, IconSize - 4);
                    opacity = 0.5;
                }
                break;
        }
        Border cell = Cells.Cell(ButtonWidth, height, content);
        cell.Opacity = opacity;
        cell.ToolTip = item.Name;
        Cells.OnClick(cell, () => Launch(item, kind));
        if (Directory.Exists(item.Target)) OpenOnDragHover(cell, () => Launch(item, kind));
        else if (kind == LauncherKind.Program && FileDrop.IsLauncher(item.Target)) AcceptFiles(cell, item);
        return cell;
    }

    // Un arrastre quieto sobre una carpeta la abre, para soltar adentro (soltar en el botón no hace nada).
    private void OpenOnDragHover(Border cell, Action open)
    {
        cell.AllowDrop = true;
        cell.DragEnter += (_, e) =>
        {
            Reject(e);
            if (DragPayload.IsOwnWidget(e.Data)) return;
            _spring.Start(DragSpring.OpenFolder, () =>
            {
                NativeWindow.ClaimLastInput();
                open();
            });
        };
        cell.DragOver += (_, e) => Reject(e);
        cell.DragLeave += (_, _) => _spring.Cancel();
        static void Reject(DragEventArgs e)
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        }
    }

    private void AcceptFiles(Border cell, LauncherItem item)
    {
        IReadOnlyList<string> files = [];
        cell.AllowDrop = true;
        cell.DragEnter += (_, e) =>
        {
            files = DragPayload.Files(e.Data);
            Answer(e);
        };
        cell.DragOver += (_, e) => Answer(e);
        cell.Drop += (_, e) =>
        {
            Answer(e);
            if (e.Effects == DragDropEffects.None) return;
            _tasks.OpenDropped([new FileOpen(new PinnedApp { Name = item.Name, Path = item.Target, Arguments = item.Arguments }, files)]);
        };
        void Answer(DragEventArgs e)
        {
            e.Effects = DragPayload.EffectFor(e, files.Count > 0);
            e.Handled = true;
        }
    }

    private async Task LoadIcon(Image image, string path)
    {
        ImageSource? icon = await _tasks.LoadFileIconAsync(path, (int)IconSize);
        if (icon is not null) image.Source = icon;
    }

    /// <summary>Lanza el ítem en un hilo aparte: el shell puede tardar (red, UAC). Un UAC cancelado (1223) no es un error.</summary>
    private static void Launch(LauncherItem item, LauncherKind kind)
    {
        ZeroBar.Platform.Shell.NativeWindow.AllowAnyForeground(); // la barra recibió el clic: le cede el primer plano a lo que se abra
        _ = Task.Run(() =>
        {
            try
            {
                string file = item.Target, arguments = item.Arguments;
                if (kind == LauncherKind.Command) (file, arguments) = AppLauncherText.SplitCommand(item.Target, item.Arguments);
                var psi = new ProcessStartInfo(file, arguments) { UseShellExecute = true };
                if (kind == LauncherKind.Program && Path.GetDirectoryName(item.Target) is { Length: > 0 } dir && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi)?.Dispose();
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { /* el usuario canceló el UAC */ }
            catch (Exception ex)
            {
                Log.Warn($"aplicaciones: no se pudo abrir '{item.Name}' ({item.Target})", ex);
            }
        });
    }
}
