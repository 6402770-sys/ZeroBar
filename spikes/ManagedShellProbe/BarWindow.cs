using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Interop;
using ManagedShell.WindowsTasks;
using ManagedShell.WindowsTray;

namespace ManagedShellProbe;

public sealed class BarWindow : AppBarWindow
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder sb, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    private static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");
    private static readonly string TargetPath = Path.Combine(Path.GetTempPath(), "ManagedShellProbe.target");

    private readonly ProbeApp _app;
    private readonly ShellManager _shell;
    private readonly bool _handleTaskbarCreated;
    private readonly ItemsControl _tasks;
    private readonly ItemsControl _tray;
    private uint _explorerPid;

    public BarWindow(ProbeApp app, ShellManager shell, bool transparent, bool handleTaskbarCreated)
        : base(shell.AppBarManager, shell.ExplorerHelper, shell.FullScreenHelper,
               AppBarScreen.FromPrimaryScreen(), AppBarEdge.Bottom, AppBarMode.Normal, 48)
    {
        _app = app;
        _shell = shell;
        _handleTaskbarCreated = handleTaskbarCreated;
        Title = "ManagedShellProbe";

        Brush barBrush = new SolidColorBrush(Color.FromArgb(transparent ? (byte)0xDD : (byte)0xFF, 0x20, 0x20, 0x24));
        var root = new DockPanel { LastChildFill = true };

        var close = new Button { Content = "✕", Width = 40, Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        close.Click += (_, _) => _app.GracefulShutdown("close-button");
        DockPanel.SetDock(close, Dock.Left);
        root.Children.Add(close);

        _tray = new ItemsControl
        {
            ItemsSource = shell.NotificationArea.AllIcons,
            ItemsPanel = Panel("StackPanel Orientation=\"Horizontal\""),
            ItemTemplate = MakeTemplate(
                "<Border Background=\"Transparent\" Width=\"28\" Height=\"40\" ToolTip=\"{Binding Title}\">" +
                "<Image Source=\"{Binding Icon}\" Width=\"16\" Height=\"16\"/></Border>"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        _tray.AddHandler(MouseDownEvent, new MouseButtonEventHandler(Tray_MouseDown), true);
        _tray.AddHandler(MouseUpEvent, new MouseButtonEventHandler(Tray_MouseUp), true);
        DockPanel.SetDock(_tray, Dock.Right);
        root.Children.Add(_tray);

        _tasks = new ItemsControl
        {
            ItemsSource = shell.Tasks.GroupedWindows,
            ItemsPanel = Panel("StackPanel Orientation=\"Horizontal\""),
            ItemTemplate = MakeTemplate(
                "<Button Tag=\"{Binding}\" Margin=\"2,4\" Padding=\"6,0\" Background=\"#30FFFFFF\" Foreground=\"White\" BorderThickness=\"0\" MaxWidth=\"180\">" +
                "<StackPanel Orientation=\"Horizontal\"><Image Source=\"{Binding Icon}\" Width=\"16\" Height=\"16\" Margin=\"0,0,6,0\"/>" +
                "<TextBlock Text=\"{Binding Title}\" TextTrimming=\"CharacterEllipsis\" VerticalAlignment=\"Center\"/></StackPanel></Button>"),
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _tasks.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(Task_Click));
        root.Children.Add(_tasks);

        if (transparent)
        {
            // Probar si AppBarWindow tolera ventana por píxel + cápsula con margen y esquinas.
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Content = new Border { Margin = new Thickness(8), CornerRadius = new CornerRadius(12), Background = barBrush, Child = root, BorderBrush = new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)), BorderThickness = new Thickness(1) };
        }
        else
        {
            Background = barBrush;
            Content = root;
        }

        ((System.Collections.Specialized.INotifyCollectionChanged)shell.Tasks.GroupedWindows).CollectionChanged += (_, e) => Program.Log($"tasks changed ({e.Action}) count={shell.Tasks.GroupedWindows.Cast<object>().Count()}");
        shell.NotificationArea.TrayIcons.CollectionChanged += (_, e) => Program.Log($"tray changed ({e.Action}) count={shell.NotificationArea.TrayIcons.Count}");
    }

    private static ItemsPanelTemplate Panel(string inner) =>
        (ItemsPanelTemplate)XamlReader.Parse($"<ItemsPanelTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><{inner}/></ItemsPanelTemplate>");

    private static DataTemplate MakeTemplate(string inner) =>
        (DataTemplate)XamlReader.Parse($"<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">{inner}</DataTemplate>");

    protected override void OnSourceInitialized(object sender, EventArgs e)
    {
        base.OnSourceInitialized(sender, e);
        _explorerPid = ExplorerPid();
        Program.Log($"SourceInitialized: hwnd={Handle} explorerPid={_explorerPid} rect={WindowRect.Left},{WindowRect.Top},{WindowRect.Right},{WindowRect.Bottom} dpi={DpiScale}");
    }

    private uint ExplorerPid()
    {
        IntPtr tray = NativeRestore.FindExplorerTray();
        GetWindowThreadProcessId(tray, out uint pid);
        return pid;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_TASKBARCREATED)
        {
            uint pid = ExplorerPid();
            Program.Log($"TaskbarCreated received; explorer pid {_explorerPid} -> {pid}; handler={(_handleTaskbarCreated ? "on" : "off")}");
            if (_handleTaskbarCreated && pid != 0 && pid != _explorerPid)
            {
                _explorerPid = pid;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(OnExplorerRestarted));
            }
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    private void OnExplorerRestarted()
    {
        Program.Log("explorer restarted: re-hiding native taskbar and re-registering AppBar");
        _shell.ExplorerHelper.SetTaskbarState(NativeMethods.ABState.AutoHide);
        _shell.ExplorerHelper.SetTaskbarVisibility((int)NativeMethods.SetWindowPosFlags.SWP_HIDEWINDOW);
        UnregisterAppBar();
        RegisterAppBar();
        Program.Log($"re-registered: rect={WindowRect.Left},{WindowRect.Top},{WindowRect.Right},{WindowRect.Bottom}");
    }

    // ---- Tareas ----
    private void Task_Click(object sender, RoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ApplicationWindow w) Activate(w, "click");
    }

    private void Activate(ApplicationWindow w, string why)
    {
        Program.Log($"activate ({why}) '{w.Title}' state={w.State} fgBefore='{Fg()}'");
        if (w.State == ApplicationWindow.WindowState.Active) w.Minimize(); else w.BringToFront();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Program.Log($"activate result fgAfter='{Fg()}'")));
    }

    public void ActivateNextTask()
    {
        string target = ReadTarget("task");
        var w = _shell.Tasks.GroupedWindows.Cast<ApplicationWindow>().FirstOrDefault(x => x.ShowInTaskbar && target != null && x.Title.Contains(target, StringComparison.OrdinalIgnoreCase));
        if (w == null) { Program.Log($"activate: no task matching '{target}'"); return; }
        Activate(w, "event");
    }

    private static string Fg()
    {
        var sb = new System.Text.StringBuilder(256);
        GetWindowText(GetForegroundWindow(), sb, 256);
        return sb.ToString();
    }

    // ---- Bandeja ----
    private static NotifyIcon IconOf(object src) => (src as FrameworkElement)?.DataContext as NotifyIcon;

    private void Tray_MouseDown(object sender, MouseButtonEventArgs e)
    {
        var icon = IconOf(e.OriginalSource);
        if (icon == null) return;
        Program.Log($"tray real mouse down {e.ChangedButton} '{icon.Title}'");
        icon.IconMouseDown(e.ChangedButton, ManagedShell.Common.Helpers.MouseHelper.GetCursorPositionParam(), (int)GetDoubleClickTime());
    }

    private void Tray_MouseUp(object sender, MouseButtonEventArgs e)
    {
        var icon = IconOf(e.OriginalSource);
        if (icon == null) return;
        Program.Log($"tray real mouse up {e.ChangedButton} '{icon.Title}'");
        icon.IconMouseUp(e.ChangedButton, ManagedShell.Common.Helpers.MouseHelper.GetCursorPositionParam(), (int)GetDoubleClickTime());
    }

    /// <summary>Simula el clic del usuario por el mismo camino (IconMouseDown/Up), con la posición del ícono.</summary>
    public void ClickTray(MouseButton button)
    {
        string target = ReadTarget("tray");
        var icon = _shell.NotificationArea.TrayIcons.FirstOrDefault(i => target != null &&
            ((i.Title ?? "").Contains(target, StringComparison.OrdinalIgnoreCase) || (i.Path ?? "").Contains(target, StringComparison.OrdinalIgnoreCase)));
        if (icon == null) { Program.Log($"tray click: no icon matching '{target}'"); return; }

        uint mouse = 0;
        var container = _tray.ItemContainerGenerator.ContainerFromItem(icon) as FrameworkElement;
        if (container != null)
        {
            Point p = container.PointToScreen(new Point(container.ActualWidth / 2, container.ActualHeight / 2));
            mouse = (uint)NativeMethods.MakeLParam((int)p.X, (int)p.Y);
            icon.Placement = new NativeMethods.Rect { Left = (int)p.X - 14, Top = (int)p.Y - 20, Right = (int)p.X + 14, Bottom = (int)p.Y + 20 };
        }
        Program.Log($"tray click {button} '{icon.Title}' v={icon.Version} mouse=0x{mouse:X}");
        int dbl = (int)GetDoubleClickTime();
        icon.IconMouseDown(button, mouse, dbl);
        icon.IconMouseUp(button, mouse, dbl);
    }

    private static string ReadTarget(string key)
    {
        try
        {
            foreach (var line in File.ReadAllLines(TargetPath))
                if (line.StartsWith(key + "=")) return line[(key.Length + 1)..];
        }
        catch { }
        return null;
    }
}
