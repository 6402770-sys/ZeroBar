using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Layout;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Status;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>
/// Lo que la vista y su panel comparten del widget "Fondos de pantalla" (T17g): carpeta y orden elegidos, el fondo actual conocido y los cambios.
/// Un cambio a la vez (<see cref="Busy"/>: lo que llega mientras tanto se ignora). Hilo de UI. La carpeta se vuelve a leer en cada cambio.
/// </summary>
internal sealed class WallpaperController(WallpaperService service, string folder, WallpaperOrder order)
{
    private static readonly Func<int, int> Random = System.Random.Shared.Next;

    public string Folder { get; } = folder;

    public WallpaperOrder Order { get; } = order;

    /// <summary>El último fondo conocido (leído o puesto por nosotros); null si se desconoce.</summary>
    public string? Current { get; private set; }

    public bool Busy { get; private set; }

    /// <summary>Se cambió el fondo (hilo de UI).</summary>
    public event Action? Changed;

    /// <summary>Lee la carpeta y el fondo actual.</summary>
    public async Task<WallpaperFolderListing> SnapshotAsync()
    {
        Task<string?> current = service.GetCurrentAsync();
        WallpaperFolderListing listing = await WallpaperService.ListAsync(Folder);
        Current = await current ?? Current;
        return listing;
    }

    /// <summary>El siguiente según el orden elegido (o <paramref name="forced"/>). false si no había nada que poner, ya había un cambio en curso o falló.</summary>
    public async Task<bool> NextAsync(WallpaperOrder? forced = null)
    {
        if (Busy) return false;
        Busy = true;
        try
        {
            WallpaperFolderListing listing = await SnapshotAsync();
            if (WallpaperText.NextPick(listing.Images, Current, forced ?? Order, Random) is not { } pick) return false;
            return await ApplyAsync(pick);
        }
        finally { Busy = false; }
    }

    public async Task<bool> SetAsync(string path)
    {
        if (Busy) return false;
        Busy = true;
        try { return await ApplyAsync(path); }
        finally { Busy = false; }
    }

    private async Task<bool> ApplyAsync(string path)
    {
        if (!await service.SetAsync(path)) return false;
        Current = path;
        Changed?.Invoke();
        return true;
    }
}

/// <summary>
/// Fondos de pantalla (T17g): glifo de imagen (16 px). Tooltip "Fondo: nombre" y "Clic: elegir · Rueda: siguiente"; el clic abre
/// <see cref="WallpaperPanel"/>; la rueda pasa al siguiente fondo (según Orden; se ignora mientras hay un cambio en curso). Con la carpeta ausente o
/// vacía el glifo va a media opacidad y el tooltip lo dice. La carpeta se mira (fuera del hilo de UI) al cargar y al pasar el mouse. Con "Cambiar solo"
/// distinto de Nunca hay un <see cref="DispatcherTimer"/> de un disparo mientras la vista está cargada (no necesita la barra visible: es una acción, no
/// un sondeo); se rearma tras cada cambio, también los manuales.
/// </summary>
internal sealed class WallpaperView : ClickableCellView
{
    private readonly WallpaperController _controller;
    private readonly FlyoutHost _flyout;
    private readonly int _intervalMinutes;
    private DispatcherTimer? _timer;
    private WallpaperFolderState _state = WallpaperFolderState.Ok;
    private bool _loaded;

    /// <summary>Id del widget cuyo panel hay que reabrir cuando la vista nueva esté cargada (se eligió otra carpeta y la vista se reconstruyó). Solo hilo de UI.</summary>
    private static string? s_reopenId;

    public WallpaperView(WidgetInstance instance, WidgetContext context)
        : base(instance, context, 32, Cells.Glyph(WallpaperText.CatalogGlyph, 16))
    {
        _controller = new WallpaperController(context.Services.Wallpaper, WidgetOptions.WallpaperFolder(instance), WidgetOptions.WallpaperOrderOf(instance));
        _intervalMinutes = WidgetOptions.WallpaperInterval(instance);
        _flyout = new FlyoutHost(context, Cell, new WallpaperPanel(_controller, ChooseFolder));
        UpdateTip();
        Cell.MouseEnter += (_, _) => _ = RefreshAsync();
        Cell.MouseWheel += OnWheel;
        _controller.Changed += () =>
        {
            UpdateTip();
            Arm(); // un cambio manual reinicia la cuenta
        };
        Loaded += (_, _) =>
        {
            _loaded = true;
            _ = RefreshAsync();
            Arm();
            if (s_reopenId == Instance.Id)
            {
                s_reopenId = null;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (_loaded) _flyout.Open(); });
            }
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            StopTimer();
        };
    }

    private async Task RefreshAsync()
    {
        try
        {
            WallpaperFolderListing listing = await _controller.SnapshotAsync();
            if (!_loaded) return;
            _state = listing.State;
            UpdateTip();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ZeroBar.Core.Diagnostics.Log.Warn("fondos: no se pudo actualizar el estado de la vista", ex);
        }
    }

    private void UpdateTip()
    {
        double opacity = _state == WallpaperFolderState.Ok ? 1 : 0.5;
        if (Cell.Child is { } glyph && glyph.Opacity != opacity) glyph.Opacity = opacity;
        SetTip(WallpaperText.Tooltip(_state, _controller.Current, L.Current));
    }

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (_controller.Busy || e.Delta == 0) return;
        _ = _controller.NextAsync();
    }

    protected override void OnClick() => _flyout.Toggle();

    /// <summary>
    /// "Elegir carpeta" del panel: el selector de carpetas de Windows ahí mismo (el panel ya se cerró). Elegir otra guarda el ajuste del widget; la vista
    /// se reconstruye con la carpeta nueva y reabre el panel. Cancelar o elegir la misma no cambia nada.
    /// </summary>
    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Carpeta de fondos de pantalla", "Wallpaper folder") };
        if (Directory.Exists(_controller.Folder)) dialog.InitialDirectory = _controller.Folder;
        if (dialog.ShowDialog() != true) return;
        if (string.Equals(dialog.FolderName, _controller.Folder, StringComparison.OrdinalIgnoreCase)) { _flyout.Open(); return; }
        s_reopenId = Instance.Id;
        Context.Services.SetWidgetSettings(Instance.Id, [(WallpaperText.FolderKey, dialog.FolderName)]);
    }

    // ---- Cambio automático ----

    private void Arm()
    {
        StopTimer();
        if (!_loaded || _intervalMinutes <= 0) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(_intervalMinutes) };
        _timer.Tick += async (_, _) =>
        {
            StopTimer();
            try { await _controller.NextAsync(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { ZeroBar.Core.Diagnostics.Log.Warn("fondos: falló el cambio automático", ex); }
            finally { Arm(); }
        };
        _timer.Start();
    }

    private void StopTimer()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer = null;
    }
}
