using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZeroBar.App.Theming;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets.Flyouts;

/// <summary>
/// Panel de Fondos de pantalla (T17g): encabezado de 32 ("Fondos de pantalla" 13 SemiBold y el nombre de la carpeta en gris de 12 a la derecha) y una
/// grilla de miniaturas 16:9 de 3 columnas (separación de 4) en un <see cref="ThinScrollViewer"/> de hasta 360. El fondo actual lleva un borde de 2 con el
/// acento; el clic en una miniatura lo pone (el panel sigue abierto y el borde se mueve). Pie: "Aleatorio" y "Abrir carpeta". Las miniaturas se
/// decodifican fuera del hilo de UI (hasta 3 a la vez, al doble del ancho mostrado) mientras se ve un recuadro gris; los archivos ilegibles quedan grises.
/// Con la carpeta ausente o vacía se ve el mensaje y "Elegir carpeta" (el selector de carpetas de Windows). La carpeta se vuelve a leer en cada apertura y al
/// cerrar se sueltan las miniaturas.
/// </summary>
internal sealed class WallpaperPanel(WallpaperController controller, Action chooseFolder) : FlyoutContent
{
    private const double MaxListHeight = 360, Gap = 4, ThumbBorder = 2;
    private const int Columns = 3, MaxParallelDecodes = 3, MaxThumbnails = 60; // 60 miniaturas ≈ 4 MB; el resto de la carpeta sigue en la rueda, "Aleatorio" y el cambio automático

    // Ancho de una miniatura: el contenido menos las dos separaciones, entre tres (el UniformGrid sale 2 px a cada lado para que el hueco sea de 4).
    private static readonly double CellWidth = (FlyoutHost.ContentWidth - (Columns - 1) * Gap) / Columns;
    private static readonly double CellHeight = Math.Round(CellWidth * 9 / 16, 1);

    private readonly TextBlock _folderName = Cells.Label("", 12);
    private readonly Border _body = new();
    private readonly List<(string Path, Border Frame, Border Image)> _thumbs = [];
    private FlyoutHost? _host;
    private CancellationTokenSource? _cts;
    private int _version;

    public override UIElement Build(FlyoutHost host)
    {
        _host = host;
        TextBlock title = Cells.Label(L.T("Fondos de pantalla", "Wallpapers"), 13);
        title.FontWeight = FontWeights.SemiBold;
        _folderName.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        _folderName.HorizontalAlignment = HorizontalAlignment.Right;
        _folderName.TextTrimming = TextTrimming.CharacterEllipsis;
        _folderName.Margin = new Thickness(12, 0, 0, 0);
        _folderName.ToolTip = controller.Folder;
        _folderName.Text = FolderLabel(controller.Folder);
        var header = new Grid { Height = 32 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.Children.Add(title);
        Grid.SetColumn(_folderName, 1);
        header.Children.Add(_folderName);

        var root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_body);
        return root;
    }

    public override void OnOpening()
    {
        controller.Changed += MarkCurrent;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _ = LoadAsync(++_version, _cts.Token);
    }

    public override void OnClosed()
    {
        controller.Changed -= MarkCurrent;
        _cts?.Cancel();
        _cts = null;
        _version++;
        ClearThumbs();
        _body.Child = null;
    }

    private async Task LoadAsync(int version, CancellationToken ct)
    {
        try
        {
            WallpaperFolderListing listing = await controller.SnapshotAsync();
            if (version != _version || ct.IsCancellationRequested) return;
            _body.Child = listing.State == WallpaperFolderState.Ok ? BuildGrid(listing.Images, ct) : BuildMessage(listing.State);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warn("fondos: no se pudo armar el panel", ex);
        }
    }

    private static string FolderLabel(string folder)
    {
        string trimmed = folder.TrimEnd('\\', '/');
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : folder;
    }

    // ---- Mensaje (carpeta ausente o vacía) ----

    private UIElement BuildMessage(WallpaperFolderState state)
    {
        TextBlock text = Cells.Label(WallpaperText.PanelMessage(state, L.Current), 13);
        text.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 4, 0, 0);
        Border choose = FlyoutHost.CreateTextButton(L.T("Elegir carpeta", "Choose folder"), () =>
        {
            _host?.Close();
            text.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, chooseFolder); // el diálogo modal, con el panel ya cerrado
        });
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        choose.Margin = new Thickness(0, 12, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(text);
        stack.Children.Add(choose);
        return stack;
    }

    // ---- Grilla ----

    private UIElement BuildGrid(IReadOnlyList<string> images, CancellationToken ct)
    {
        ClearThumbs();
        var grid = new UniformGrid { Columns = Columns, Margin = new Thickness(-Gap / 2) };
        foreach (string path in images.Take(MaxThumbnails))
        {
            var placeholder = new Border { CornerRadius = new CornerRadius(2), Opacity = 0.25 };
            placeholder.SetResourceReference(Border.BackgroundProperty, BarResources.Gray);
            var image = new Border { CornerRadius = new CornerRadius(2) };
            var holder = new Grid();
            holder.Children.Add(placeholder);
            holder.Children.Add(image);
            var frame = new Border
            {
                Height = CellHeight + 2 * ThumbBorder,
                Margin = new Thickness(Gap / 2),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(ThumbBorder),
                BorderBrush = Brushes.Transparent,
                Background = Brushes.Transparent,
                Child = holder,
                Cursor = Cursors.Hand,
                ToolTip = Path.GetFileName(path),
                UseLayoutRounding = true,
            };
            frame.MouseEnter += (_, _) => frame.Opacity = 0.85;
            frame.MouseLeave += (_, _) => frame.Opacity = 1;
            Cells.OnClick(frame, () => _ = controller.SetAsync(path));
            _thumbs.Add((path, frame, image));
            grid.Children.Add(frame);
        }
        MarkCurrent();
        _ = LoadThumbnailsAsync([.. _thumbs], ct);

        var root = new StackPanel();
        root.Children.Add(new ThinScrollViewer(CellHeight + Gap, MaxListHeight) { Content = grid });
        if (images.Count > MaxThumbnails)
        {
            TextBlock more = Cells.Label(L.T($"y {images.Count - MaxThumbnails} más en la carpeta", $"and {images.Count - MaxThumbnails} more in the folder"), 12);
            more.SetResourceReference(TextBlock.ForegroundProperty, BarResources.Gray);
            more.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(more);
        }
        var footer = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        Border random = FlyoutHost.CreateTextButton(L.T("Aleatorio", "Random"), () => _ = controller.NextAsync(WallpaperOrder.Random));
        Border open = FlyoutHost.CreateTextButton(L.T("Abrir carpeta", "Open folder"), OpenFolder);
        open.Margin = new Thickness(8, 0, 0, 0);
        footer.Children.Add(random);
        footer.Children.Add(open);
        root.Children.Add(footer);
        return root;
    }

    private void MarkCurrent()
    {
        foreach ((string path, Border frame, _) in _thumbs)
        {
            if (string.Equals(path, controller.Current, StringComparison.OrdinalIgnoreCase)) frame.SetResourceReference(Border.BorderBrushProperty, BarResources.Accent);
            else
            {
                frame.ClearValue(Border.BorderBrushProperty);
                frame.BorderBrush = Brushes.Transparent;
            }
        }
    }

    private void ClearThumbs()
    {
        foreach ((_, Border frame, Border image) in _thumbs)
        {
            image.Background = null; // suelta los bitmaps
            frame.Child = null;
        }
        _thumbs.Clear();
        if (_body.Child is StackPanel { Children.Count: > 0 } root && root.Children[0] is ThinScrollViewer { Content: UniformGrid grid }) grid.Children.Clear();
    }

    private void OpenFolder()
    {
        _host?.Close();
        try
        {
            if (!Directory.Exists(controller.Folder)) return;
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add(controller.Folder);
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            Log.Warn($"fondos: no se pudo abrir la carpeta '{controller.Folder}'", ex);
        }
    }

    // ---- Miniaturas ----

    private static async Task LoadThumbnailsAsync(IReadOnlyList<(string Path, Border Frame, Border Image)> items, CancellationToken ct)
    {
        var gate = new SemaphoreSlim(MaxParallelDecodes);
        int decodeWidth = (int)Math.Ceiling(CellWidth * 2);
        async Task One((string Path, Border Frame, Border Image) item)
        {
            try
            {
                await gate.WaitAsync(ct);
                try
                {
                    BitmapSource? bitmap = await Task.Run(() => Decode(item.Path, decodeWidth), ct);
                    if (bitmap is not null && !ct.IsCancellationRequested) item.Image.Background = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
                }
                finally { gate.Release(); }
            }
            catch (OperationCanceledException) { /* el panel se cerró */ }
        }
        await Task.WhenAll(items.Select(One));
    }

    /// <summary>Decodifica a <paramref name="width"/> px (fuera del hilo de UI) y congela el resultado; null si el archivo no se puede leer.</summary>
    private static BitmapSource? Decode(string path, int width)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.DecodePixelWidth = width;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return null; // ilegible: queda el recuadro gris
        }
    }
}
