// Origen: ZeroStart/src/ZeroStart.App/Settings/ThemeService.cs (lectura de AppsUseLightTheme y aplicación del tema de Wpf.Ui)
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Settings;
using ZeroBar.Core.Theme;

namespace ZeroBar.App.Theming;

/// <summary>
/// Tema vigente de la barra: <c>theme.json</c> compartido + claro/oscuro y acento de Windows. La paleta sale de
/// <see cref="BarPaletteResolver"/> (pura); acá solo se leen las fuentes y se aplica a los recursos de WPF y de Wpf.Ui (el menú).
/// Hilo de UI. Sin timers ni watchers: <see cref="Reload"/> lo llaman el watcher de archivos y el pipe, y
/// <see cref="OnSystemColorsChanged"/> la ventana al recibir <c>WM_SETTINGCHANGE "ImmersiveColorSet"</c>.
/// </summary>
public sealed class ThemeService
{
    private bool _applied;
    private bool _wpfUi; // los recursos de Wpf.Ui ya están (App.EnsureControlStyles): antes, tocarlos costaba ~70 ms del arranque
    private Backdrop _lastBackdrop = Backdrop.Transparent;

    public ZeroTheme Theme { get; private set; } = ZeroTheme.Default;
    public bool IsDark { get; private set; } = true;
    public Argb Accent { get; private set; } = BarPaletteResolver.FallbackAccent;
    public Backdrop Backdrop => Theme.Backdrop;

    /// <summary>"Efectos de transparencia" de Windows (<c>EnableTransparency</c>). Apagada: Acrílico y Mica se dibujan como Sólido (el backdrop saldría opaco).</summary>
    public bool TransparencyEnabled { get; private set; } = true;

    /// <summary>Cambió el modo resuelto, el acento resuelto, el fondo o la transparencia del sistema (hilo de UI).</summary>
    public event Action? Changed;

    /// <summary>Paleta para los ajustes de apariencia dados y el fondo que se dibuja de verdad (el relleno depende de él).</summary>
    public BarPalette Palette(AppearanceSettings appearance, Backdrop effective = Backdrop.Solid) =>
        BarPaletteResolver.Resolve(IsDark, Accent, appearance, effective);

    /// <summary>Vuelve a leer <c>theme.json</c> (ausente o corrupto = defaults) y lo del sistema.</summary>
    public void Reload()
    {
        Theme = ZeroTheme.Load();
        Resolve();
    }

    /// <summary>El sistema cambió el tema claro/oscuro o el acento (<c>ImmersiveColorSet</c>).</summary>
    public void OnSystemColorsChanged() => Resolve();

    private void Resolve()
    {
        bool dark = BarPaletteResolver.ResolveDark(Theme.Mode, SystemAppsUseLightTheme());
        Argb accent = BarPaletteResolver.ResolveAccent(Theme.Accent, SystemAccent());
        bool transparency = SystemTransparencyEnabled();
        bool changed = !_applied || dark != IsDark || accent != Accent || Theme.Backdrop != _lastBackdrop || transparency != TransparencyEnabled;
        IsDark = dark;
        Accent = accent;
        _lastBackdrop = Theme.Backdrop;
        TransparencyEnabled = transparency;
        if (!changed) return;

        if (_wpfUi) ApplyToWpfUi(dark, accent);
        BarResources.Apply(BarPaletteResolver.Resolve(dark, accent, new AppearanceSettings()));
        _applied = true;
        Log.Info($"tema: {(dark ? "oscuro" : "claro")}, acento {accent}, fondo {Theme.Backdrop}, transparencia del sistema {(transparency ? "activada" : "desactivada")}");
        Changed?.Invoke();
    }

    /// <summary>Los diccionarios de Wpf.Ui ya están cargados: se les aplica el tema vigente y, de acá en más, cada cambio.</summary>
    public void EnableWpfUi()
    {
        if (_wpfUi) return;
        _wpfUi = true;
        ApplyToWpfUi(IsDark, Accent);
    }

    /// <summary>Tema y acento de Wpf.Ui (para el menú contextual): el acento es el de la barra, no necesariamente el de Windows.</summary>
    private static void ApplyToWpfUi(bool dark, Argb accent)
    {
        try
        {
            var theme = dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(theme, WindowBackdropType.None, updateAccent: false);
            ApplicationAccentColorManager.Apply(BarResources.ToColor(accent), theme, systemGlassColor: false);
        }
        catch (Exception ex)
        {
            Log.Warn("tema: no se pudo aplicar a Wpf.Ui", ex);
        }
    }

    /// <summary><c>HKCU\...\Themes\Personalize\EnableTransparency</c>: solo 0 la apaga (ausente o ilegible = activada). Se relee en el mismo <c>ImmersiveColorSet</c>.</summary>
    private static bool SystemTransparencyEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return BackdropResolver.TransparencyFromRegistry(key?.GetValue("EnableTransparency") as int?);
        }
        catch { return true; }
    }

    private static bool SystemAppsUseLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    /// <summary>Acento de Windows: <c>HKCU\Software\Microsoft\Windows\DWM\AccentColor</c> (ABGR) o, si falta, el color de cristal de WPF.</summary>
    private static Argb SystemAccent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr) return Argb.FromAbgr(unchecked((uint)abgr));
        }
        catch { /* se prueba el siguiente */ }

        Color glass = SystemParameters.WindowGlassColor;
        return Argb.Opaque(glass.R, glass.G, glass.B);
    }
}
