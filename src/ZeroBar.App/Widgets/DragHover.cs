using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using ZeroBar.App.Settings.Pages;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.App.Widgets;

/// <summary>
/// La espera de un arrastre quieto sobre un botón (como la barra de Windows: al quedarse encima, la ventana o la carpeta se abre para
/// soltar adentro). Un <see cref="DispatcherTimer"/> de un disparo que solo existe mientras se arrastra algo encima.
/// </summary>
internal sealed class DragSpring
{
    /// <summary>Traer una ventana al frente.</summary>
    public static readonly TimeSpan Activate = TimeSpan.FromMilliseconds(500);

    /// <summary>Abrir una carpeta (crea una ventana: un poco más, para no abrirla al pasar).</summary>
    public static readonly TimeSpan OpenFolder = TimeSpan.FromMilliseconds(800);

    private DispatcherTimer? _timer;
    private Action? _action;

    /// <summary>Arma la espera desde cero (reemplaza la que hubiera).</summary>
    public void Start(TimeSpan delay, Action action)
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer();
            _timer.Tick += (_, _) =>
            {
                Action? due = _action;
                Cancel();
                due?.Invoke();
            };
        }
        _timer.Stop();
        _action = action;
        _timer.Interval = delay;
        _timer.Start();
    }

    public void Cancel()
    {
        _timer?.Stop();
        _action = null;
    }
}

/// <summary>Lo que se está arrastrando desde otra ventana (OLE).</summary>
internal static class DragPayload
{
    /// <summary>Una ficha de Configuración → Widgets: no es para los botones de la barra.</summary>
    public static bool IsOwnWidget(IDataObject data)
    {
        try { return data.GetDataPresent(WidgetsPage.DragFormat); }
        catch (COMException) { return false; }
    }

    /// <summary>Las rutas de los archivos y carpetas; vacío si no son archivos (texto, un enlace, un adjunto que todavía no está en el disco).</summary>
    public static IReadOnlyList<string> Files(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files
                ? files.Where(f => !string.IsNullOrWhiteSpace(f)).ToArray()
                : [];
        }
        catch (Exception ex) when (ex is COMException or OutOfMemoryException or InvalidOperationException)
        {
            Log.Warn("arrastre: no se pudieron leer los archivos", ex);
            return [];
        }
    }

    /// <summary>
    /// El efecto a devolver al origen. Nunca <see cref="DragDropEffects.Move"/>: el origen podría borrar el archivo que solo se está abriendo.
    /// </summary>
    public static DragDropEffects EffectFor(DragEventArgs e, bool accepted) =>
        !accepted ? DragDropEffects.None
        : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
        : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link
        : DragDropEffects.None;
}
