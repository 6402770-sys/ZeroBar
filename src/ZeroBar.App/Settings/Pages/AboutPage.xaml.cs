// Origen: ZeroStart/src/ZeroStart.App/Settings/Pages/AboutPage.xaml.cs
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ZeroBar.Core;
using ZeroBar.Core.Localization;

namespace ZeroBar.App.Settings.Pages;

public partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = L.T("Versión ", "Version ") + (v is null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}");
        DataCard.Description = AppPaths.Root;
    }

    private void OpenManagedShell_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://github.com/cairoshell/ManagedShell") { UseShellExecute = true })?.Dispose();
    }

    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        AppPaths.EnsureCreated();
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.Root}\"") { UseShellExecute = false })?.Dispose();
    }
}
