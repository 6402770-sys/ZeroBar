using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ZeroBar.App.Widgets;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Localization;

namespace ZeroBar.App.Bar;

/// <summary>
/// Menú de clic derecho del área vacía de la barra (SPEC §Diseño). ContextMenu de WPF con el estilo de Wpf.Ui que carga App.xaml
/// (como el menú de bandeja de ZeroStart). Se arma la primera vez que se abre.
/// </summary>
public sealed class BarContextMenu(Action openSettings, Action restoreTaskbar)
{
    private ContextMenu? _menu;

    /// <summary>El menú se abrió (true) o se cerró (false): el auto-ocultar no esconde la barra con el menú abierto.</summary>
    public event Action<bool>? OpenChanged;

    public void Show(FrameworkElement target)
    {
        _menu ??= Build();
        _menu.PlacementTarget = target;
        _menu.Placement = PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }

    private ContextMenu Build()
    {
        // FontFamily/FontSize explícitos: no heredar nada de la barra.
        var menu = new ContextMenu { FontFamily = Cells.TextFont, FontSize = 14 };
        menu.Opened += (_, _) => OpenChanged?.Invoke(true);
        menu.Closed += (_, _) => OpenChanged?.Invoke(false);
        menu.Items.Add(Item(L.T("Configuración de ZeroBar", "ZeroBar settings"), openSettings));
        menu.Items.Add(Item(L.T("Administrador de tareas", "Task Manager"), OpenTaskManager));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Restaurar la barra de Windows", "Restore the Windows taskbar"), restoreTaskbar));
        return menu;
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { Log.Error($"menú: falló '{header}'", ex); }
        };
        return item;
    }

    private static void OpenTaskManager()
    {
        try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Log.Warn("menú: no se pudo abrir el Administrador de tareas", ex); }
    }
}
