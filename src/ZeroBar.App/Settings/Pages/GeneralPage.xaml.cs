// Origen: ZeroStart/src/ZeroStart.App/Settings/Pages/GeneralPage.xaml.cs (solo Iniciar con Windows e Idioma)
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Wpf.Ui.Controls;
using ZeroBar.App.Shell;
using ZeroBar.Core.Localization;
using ZeroBar.Core.Settings;
using ComboBoxItem = System.Windows.Controls.ComboBoxItem;

namespace ZeroBar.App.Settings.Pages;

public partial class GeneralPage : Page
{
    private readonly SettingsContext _ctx;
    private readonly bool _loading = true;

    public GeneralPage(SettingsContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var g = ctx.Current.General;
        Startup.IsChecked = g.LaunchAtStartup;
        LanguageBox.SelectedIndex = g.Language switch { L.Spanish => 1, L.English => 2, _ => 0 };
        ClosedBox.SelectedIndex = g.WhenZeroStartClosed == ZeroStartClosedAction.WindowsStart ? 1 : 0;
        if (!ZeroStartClient.IsInstalled)
            ClosedCard.Description = L.T("ZeroStart no está instalado: el botón abre el Inicio de Windows.", "ZeroStart isn't installed: the button opens Windows Start.");
        _loading = false;
    }

    private void Closed_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ClosedBox.SelectedItem is not ComboBoxItem { Tag: string tag }) return;
        var v = Enum.TryParse(tag, out ZeroStartClosedAction parsed) ? parsed : ZeroStartClosedAction.LaunchZeroStart;
        _ctx.Update(s => s with { General = s.General with { WhenZeroStartClosed = v } });
    }

    private void Startup_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool v = Startup.IsChecked == true;
        _ctx.Update(s => s with { General = s.General with { LaunchAtStartup = v } });
        StartupSync.Sync(v);
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string value }) return;
        if (value == _ctx.Current.General.Language) return;
        _ctx.Update(s => s with { General = s.General with { Language = value } });
        L.Set(L.Resolve(value, CultureInfo.CurrentUICulture));
        // Los textos se resuelven al construir las vistas: la ventana se cierra y se abre de nuevo en esta misma página.
        _ctx.Reopen(SettingsPage.General);
    }

    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx.DialogHost is not { } host) return;
        var dlg = new ContentDialog(host)
        {
            Title = L.T("Restaurar la barra de Windows", "Restore the Windows taskbar"),
            Content = L.T("ZeroBar se cierra y vuelve la barra de Windows.", "ZeroBar closes and the Windows taskbar comes back."),
            PrimaryButtonText = L.T("Restaurar y salir", "Restore and exit"),
            CloseButtonText = L.T("Cancelar", "Cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary) _ctx.RestoreAndExit();
    }
}
