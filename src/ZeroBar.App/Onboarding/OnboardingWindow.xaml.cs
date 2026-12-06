// Origen: ZeroStart/src/ZeroStart.App/Onboarding/OnboardingWindow.xaml.cs
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Wpf.Ui.Controls;
using ZeroBar.App.Shell;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Settings;

namespace ZeroBar.App.Onboarding;

/// <summary>
/// Primer arranque. "Entendido", "Abrir Configuración" y la X guardan una sola vez (iniciar con Windows y OnboardingShown) y cierran.
/// El apagado cierra con <see cref="CloseWithoutSaving"/>: no marca OnboardingShown. Quien la crea la suelta en Closed.
/// </summary>
public partial class OnboardingWindow : FluentWindow
{
    private const string CopyGlyph = "", CheckGlyph = "";

    private readonly SettingsStore _store;
    private readonly Action _openSettings;
    private readonly bool _initialStartup;
    private readonly DispatcherTimer _copyTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private bool _committed, _openSettingsAfter;
    private string _closedWith = "la X";

    public OnboardingWindow(SettingsStore store, Action openSettings)
    {
        _store = store;
        _openSettings = openSettings;
        InitializeComponent();
        Icon = AppIcon.Load(32);
        _initialStartup = store.Current.General.LaunchAtStartup;
        Startup.IsChecked = _initialStartup;
        _copyTimer.Tick += (_, _) =>
        {
            _copyTimer.Stop();
            CopyButton.Content = CopyGlyph;
        };
    }

    /// <summary>Cierre por el apagado: no guarda nada (el diálogo vuelve a salir en el próximo arranque).</summary>
    public void CloseWithoutSaving()
    {
        Log.Info("bienvenida: cerrada por el apagado (sin guardar)");
        _committed = true;
        Close();
    }

    private void GotIt_Click(object sender, RoutedEventArgs e)
    {
        _closedWith = "Entendido";
        Close();
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        _openSettingsAfter = true;
        _closedWith = "Abrir Configuración";
        Close();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string exe = Environment.ProcessPath ?? "ZeroBar.exe";
            Clipboard.SetText($"\"{exe}\" --restore-taskbar");
            CopyButton.Content = CheckGlyph;
            _copyTimer.Stop();
            _copyTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Warn("bienvenida: no se pudo copiar al portapapeles", ex);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_committed) return;
        _committed = true;
        bool startup = Startup.IsChecked == true;
        Log.Info($"bienvenida: cerrada con {_closedWith}");
        bool changed = startup != _initialStartup; // si no lo tocó acá, se respeta lo que haya cambiado la Configuración mientras tanto
        try
        {
            _store.Update(s => s with
            {
                General = s.General with { OnboardingShown = true, LaunchAtStartup = changed ? startup : s.General.LaunchAtStartup },
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("bienvenida: no se pudo guardar settings.json", ex);
        }
        if (changed) StartupSync.Sync(startup);
    }

    protected override void OnClosed(EventArgs e)
    {
        _copyTimer.Stop();
        base.OnClosed(e);
        if (_openSettingsAfter) _openSettings();
    }

}
