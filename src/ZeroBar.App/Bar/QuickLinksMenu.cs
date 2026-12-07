using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ZeroBar.App.Shell;
using ZeroBar.App.Widgets;
using ZeroBar.App.Widgets.Flyouts;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Ipc;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Shell;

namespace ZeroBar.App.Bar;

/// <summary>
/// Menú de clic derecho del botón Zero, como el Win+X de Windows. ContextMenu de WPF con el estilo de Wpf.Ui, sin íconos. Se arma de
/// nuevo en cada apertura (para que tome el idioma actual) a partir de <see cref="Entries"/>, que es solo datos.
/// </summary>
internal sealed class QuickLinksMenu(WidgetServices services, Action openSearch)
{
    /// <summary>Qué hace un comando al elegirlo.</summary>
    internal enum Kind
    {
        /// <summary>Abre <c>Target</c> (con <c>Args</c>) con el shell.</summary>
        Shell,
        /// <summary>Windows Terminal (<c>wt.exe</c>) o, si no está, PowerShell.</summary>
        Terminal,
        /// <summary>Lo mismo, elevado (<c>runas</c>); cancelar el UAC no es un error.</summary>
        TerminalAdmin,
        /// <summary>Buscar: ZeroStart si está corriendo o instalado (<c>openSearch</c>); si no, abre <c>Target</c>.</summary>
        Search,
        /// <summary>Un exe del sistema sin ventana (shutdown.exe).</summary>
        Hidden,
        /// <summary>Suspender (<see cref="PowerActions.Suspend"/>).</summary>
        Suspend,
        /// <summary>Submenú con los <c>Children</c>.</summary>
        Submenu,
    }

    /// <summary>Un ítem del menú: texto es/en y destino. <c>Es == null</c> es un separador.</summary>
    internal sealed record Command(string? Es, string? En, Kind How = Kind.Shell, string Target = "", string Args = "",
        IReadOnlyList<Command>? Children = null)
    {
        public static readonly Command Separator = new(null, null);
        public bool IsSeparator => Es is null;
    }

    private const string RunDialog = "shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}";
    private const string ShowDesktop = "shell:::{3080F90D-D7AD-11D9-BD98-0000947B0257}";

    /// <summary>Contenido del submenú "Apagar o cerrar sesión". Sin confirmación, como Windows.</summary>
    internal static readonly IReadOnlyList<Command> ShutdownEntries =
    [
        new("Cerrar sesión", "Sign out", Kind.Hidden, "shutdown.exe", "/l"),
        new("Suspender", "Sleep", Kind.Suspend),
        new("Apagar", "Shut down", Kind.Hidden, "shutdown.exe", "/s /t 0"),
        new("Reiniciar", "Restart", Kind.Hidden, "shutdown.exe", "/r /t 0"),
    ];

    /// <summary>Los ítems del menú, en orden; las líneas de Windows son <see cref="Command.Separator"/>.</summary>
    internal static readonly IReadOnlyList<Command> Entries =
    [
        new("Aplicaciones instaladas", "Installed apps", Target: "ms-settings:appsfeatures"),
        new("Opciones de energía", "Power options", Target: "ms-settings:powersleep"),
        new("Visor de eventos", "Event Viewer", Target: "eventvwr.msc"),
        new("Sistema", "System", Target: "ms-settings:about"),
        new("Administrador de dispositivos", "Device Manager", Target: "devmgmt.msc"),
        new("Conexiones de red", "Network connections", Target: "ms-settings:network"),
        new("Administración de discos", "Disk Management", Target: "diskmgmt.msc"),
        new("Administración de equipos", "Computer Management", Target: "compmgmt.msc"),
        new("Terminal", "Terminal", Kind.Terminal),
        new("Terminal (Administrador)", "Terminal (Admin)", Kind.TerminalAdmin),
        Command.Separator,
        new("Administrador de tareas", "Task Manager", Target: "taskmgr.exe"),
        new("Configuración", "Settings", Target: "ms-settings:"),
        new("Explorador de archivos", "File Explorer", Target: "explorer.exe"),
        new("Buscar", "Search", Kind.Search, "search-ms:"),
        new("Ejecutar", "Run", Target: "explorer.exe", Args: RunDialog),
        Command.Separator,
        new("Apagar o cerrar sesión", "Shut down or sign out", Kind.Submenu, Children: ShutdownEntries),
        new("Escritorio", "Desktop", Target: "explorer.exe", Args: ShowDesktop),
    ];

    /// <summary>Hueco visible entre la isla del botón y el menú (el mismo que el de los paneles: <see cref="FlyoutHost.Gap"/>).</summary>
    private const double Gap = FlyoutHost.Gap;

    private bool _held;

    /// <summary>
    /// Cuánto sobresale la isla del botón (<see cref="SurfaceView"/>, con relleno) más allá de la celda, del lado del menú. Medido con un
    /// probe (2026-12-07): con <c>Placement</c> Top/Bottom el menú de Wpf.Ui se ubica por su borde visible (el margen de sombra de la
    /// plantilla no corre nada), así que el offset es solo hueco + esto. No se mide el menú abierto: su borde se anima al abrir.
    /// </summary>
    private static double IslandOverhang(FrameworkElement target, bool above)
    {
        FrameworkElement? island = null;
        for (DependencyObject? d = target; d is not null; d = System.Windows.Media.VisualTreeHelper.GetParent(d))
            if (d is SurfaceView s) { island = s; break; }
        if (island is null || PresentationSource.FromVisual(target) is null) return 0;
        Rect cell = PopupChrome.ScreenRect(target), surface = PopupChrome.ScreenRect(island);
        return Math.Max(0, above ? cell.Top - surface.Top : surface.Bottom - cell.Bottom);
    }

    public void Show(FrameworkElement target)
    {
        // FontFamily/FontSize explícitos: no heredar nada de la barra.
        var menu = new ContextMenu { FontFamily = Cells.TextFont, FontSize = 14, PlacementTarget = target };
        // Anclado al botón (como el Win+X): arriba con la barra abajo, abajo con la barra arriba; borde izquierdo con borde izquierdo,
        // a Gap px de la isla (no de la celda).
        bool above = services.Edge() == BarEdge.Bottom;
        double away = Gap + IslandOverhang(target, above);
        menu.Placement = above ? PlacementMode.Top : PlacementMode.Bottom;
        menu.HorizontalOffset = 0;
        menu.VerticalOffset = above ? -away : away;
        menu.Opened += (_, _) => SetHeld(true);
        menu.Closed += (_, _) => SetHeld(false);
        foreach (Command c in Entries) menu.Items.Add(Item(c));
        // Como los demás menús: sin la barra en primer plano no se cierra con Esc ni con un clic afuera.
        services.BringBarToForeground();
        menu.IsOpen = true;
    }

    // Una sola retención por menú aunque Opened/Closed se repitan.
    private void SetHeld(bool held)
    {
        if (_held == held) return;
        _held = held;
        services.HoldBar(held);
    }

    private Control Item(Command c)
    {
        if (c.IsSeparator) return new Separator();
        var item = new MenuItem { Header = L.T(c.Es!, c.En!) };
        if (c.How == Kind.Submenu)
        {
            foreach (Command child in c.Children ?? []) item.Items.Add(Item(child));
            SubmenuPlacement.Attach(item);
        }
        else
            item.Click += (_, _) => Run(c);
        return item;
    }

    private void Run(Command c)
    {
        try
        {
            switch (c.How)
            {
                case Kind.Shell: Start(new ProcessStartInfo(c.Target, c.Args) { UseShellExecute = true }); break;
                case Kind.Terminal: Start(new ProcessStartInfo(TerminalExe()) { UseShellExecute = true }); break;
                case Kind.TerminalAdmin: Start(new ProcessStartInfo(TerminalExe()) { UseShellExecute = true, Verb = "runas" }); break;
                case Kind.Search:
                    if (ZeroStartAvailable()) openSearch();
                    else Start(new ProcessStartInfo(c.Target) { UseShellExecute = true });
                    break;
                case Kind.Hidden: Start(new ProcessStartInfo(c.Target, c.Args) { UseShellExecute = false, CreateNoWindow = true }); break;
                case Kind.Suspend:
                    if (!PowerActions.Suspend()) Log.Warn("zero: Windows rechazó suspender");
                    break;
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // El usuario canceló el aviso de UAC: no es un error.
        }
        catch (Exception ex)
        {
            Log.Warn($"zero: falló '{c.Es}'", ex);
        }
    }

    private static void Start(ProcessStartInfo info) => Process.Start(info)?.Dispose();

    /// <summary>ZeroStart corriendo (su pipe existe) o instalado: en ambos casos el botón puede pedirle que abra.</summary>
    private static bool ZeroStartAvailable() =>
        ZeroStartClient.IsInstalled || NativeWindow.PipeExists(PipeProtocol.StartPipe);

    /// <summary>Windows Terminal si está (alias de ejecución en WindowsApps o en el PATH); si no, PowerShell.</summary>
    private static string TerminalExe()
    {
        string apps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps");
        if (File.Exists(Path.Combine(apps, "wt.exe"))) return "wt.exe";
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try { if (File.Exists(Path.Combine(dir.Trim(), "wt.exe"))) return "wt.exe"; }
            catch (ArgumentException) { /* entrada de PATH inválida */ }
        }
        return "powershell.exe";
    }
}
