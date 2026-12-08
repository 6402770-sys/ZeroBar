// Origen: ZeroStart/src/ZeroStart.App/Settings/SettingsContext.cs (sin apps, archivos ni atajos; con aplicar-en-vivo y guardado diferido)
using System.IO;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using ZeroBar.App.Theming;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Settings;

/// <summary>
/// Lo que las páginas de la configuración necesitan (se pasa a mano: sin contenedor en las páginas). Vive mientras la ventana está
/// abierta. <see cref="Update"/> aplica el cambio a la barra al instante y agrupa el guardado en disco (300 ms después del último cambio,
/// con un <see cref="DispatcherTimer"/> de un tiro que solo existe tras un cambio); <see cref="Dispose"/> guarda lo pendiente.
/// </summary>
public sealed class SettingsContext(SettingsStore store, Dispatcher dispatcher, Action applied, Action<SettingsPage> reopen,
    Action restoreAndExit, ThemeService theme, IPrimaryMonitor monitor, Func<string, int, Task<System.Windows.Media.ImageSource?>>? fileIcon = null) : IDisposable
{
    private const int SaveDebounceMs = 300;

    private DispatcherTimer? _timer;
    private bool _disposed;

    public SettingsStore Store { get; } = store;

    /// <summary>Tema vigente de la barra (paleta, claro/oscuro, fondo efectivo); lo usa la vista previa y, tras escribir <c>theme.json</c>, <see cref="ThemeService.Reload"/>.</summary>
    public ThemeService Theme { get; } = theme;

    /// <summary>Ícono del shell de un archivo (ruta, px lógicos), el mismo que usa la barra (T17b: editor del widget Aplicaciones); null si no hay barra.</summary>
    public Func<string, int, Task<System.Windows.Media.ImageSource?>> FileIcon { get; } = fileIcon ?? ((_, _) => Task.FromResult<System.Windows.Media.ImageSource?>(null));

    /// <summary>Monitor principal (tamaño y escala para dibujar la vista previa a escala de la pantalla real).</summary>
    public IPrimaryMonitor Monitor { get; } = monitor;

    /// <summary>Anfitrión de <see cref="ContentDialog"/> de la ventana (para confirmaciones); lo fija la ventana.</summary>
    public ContentDialogHost? DialogHost { get; set; }

    /// <summary>Ajustes vigentes (ya incluyen lo que está pendiente de guardar).</summary>
    public BarSettings Current => Store.Current;

    /// <summary>
    /// Cambia los ajustes: <see cref="SettingsStore.Apply"/> (en memoria; dispara <c>Changed</c>, y con eso la barra se reposiciona y
    /// redibuja al instante) y programa el guardado. Hilo de UI. Para valores de una sola vez (toggles, combos) y para sliders por igual.
    /// </summary>
    public void Update(Func<BarSettings, BarSettings> change)
    {
        if (_disposed) return;
        Store.Apply(change);
        applied();
        _timer?.Stop();
        _timer ??= CreateTimer();
        _timer.Start();
    }

    /// <summary>Guarda ya lo pendiente (si hay algo).</summary>
    public void Flush()
    {
        _timer?.Stop();
        try { Store.Flush(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ZeroBar.Core.Diagnostics.Log.Warn("configuración: no se pudo guardar settings.json", ex);
        }
    }

    /// <summary>Widget que la página Widgets tiene que dejar elegido al mostrarse (lo pide un widget sin configurar al hacerle clic). Lo consume <see cref="TakeFocusWidget"/>.</summary>
    private string? _focusWidgetId;

    /// <summary>Se pidió elegir un widget (<see cref="RequestFocusWidget"/>); la página Widgets abierta lo toma con <see cref="TakeFocusWidget"/>.</summary>
    public event Action? FocusWidgetRequested;

    /// <summary>Pide que la página Widgets muestre elegido el widget <paramref name="id"/> (con sus ajustes), ahora si está abierta o al crearse.</summary>
    public void RequestFocusWidget(string id)
    {
        _focusWidgetId = id;
        FocusWidgetRequested?.Invoke();
    }

    /// <summary>El widget pendiente de elegir, una sola vez (null si no hay).</summary>
    public string? TakeFocusWidget()
    {
        string? id = _focusWidgetId;
        _focusWidgetId = null;
        return id;
    }

    /// <summary>Cierra la ventana y la vuelve a abrir en <paramref name="page"/> (para que tome el idioma nuevo).</summary>
    public void Reopen(SettingsPage page) => reopen(page);

    /// <summary>Cierra ZeroBar y devuelve la barra de Windows (mismo camino que el menú contextual). La confirmación la pide la página.</summary>
    public void RestoreAndExit() => restoreAndExit();

    public void Dispose()
    {
        if (_disposed) return;
        Flush();
        _disposed = true;
        _timer = null;
    }

    private DispatcherTimer CreateTimer()
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
        t.Tick += (_, _) => Flush();
        return t;
    }
}
