using System.Diagnostics;
using ZeroBar.Core.Diagnostics;

namespace ZeroBar.Platform.Shell;

/// <summary>Abre URIs del shell de Windows (<c>ms-actioncenter:</c> y similares) sin sintetizar teclas.</summary>
public static class ShellLauncher
{
    /// <summary>Centro de notificaciones (clic en el reloj).</summary>
    public const string NotificationCenterUri = "ms-actioncenter:";

    /// <summary>Configuración rápida de Windows 11 (clic en la batería).</summary>
    public const string QuickSettingsUri = "ms-actioncenter:controlcenter/&showFooter=true";

    /// <summary>Configuración de sonido (plan B si no se puede cambiar la salida predeterminada).</summary>
    public const string SoundSettingsUri = "ms-settings:sound";

    /// <summary>Mezclador de volumen por aplicación (pie del panel de volumen).</summary>
    public const string VolumeMixerUri = "ms-settings:apps-volume";

    /// <summary>Configuración de Wi-Fi (pie del panel de red, redes empresariales y "Abrir Configuración" si falla una conexión).</summary>
    public const string WifiSettingsUri = "ms-settings:network-wifi";

    /// <summary>Privacidad de ubicación (sin ese permiso Windows 11 no deja que una app de escritorio vea las redes cercanas).</summary>
    public const string LocationSettingsUri = "ms-settings:privacy-location";

    /// <summary>Administrador de tareas (clic en el widget de CPU/RAM; se abre con <see cref="OpenUri"/>).</summary>
    public const string TaskManagerExe = "taskmgr.exe";

    /// <summary>Configuración de almacenamiento (pie del panel de Disco).</summary>
    public const string StorageSettingsUri = "ms-settings:storagesense";

    /// <summary>Estado de la red (pie del panel de Tráfico).</summary>
    public const string NetworkStatusUri = "ms-settings:network-status";

    /// <summary>Configuración de pantalla (pie del panel de Brillo).</summary>
    public const string DisplaySettingsUri = "ms-settings:display";

    /// <summary>Configuración de Bluetooth (pie del panel de Bluetooth).</summary>
    public const string BluetoothSettingsUri = "ms-settings:bluetooth";

    /// <summary>Opciones de energía (pie del panel de Plan de energía).</summary>
    public const string PowerSettingsUri = "ms-settings:powersleep";

    /// <summary>La Papelera en el Explorador (botón Abrir de su panel).</summary>
    public const string RecycleBinUri = "shell:RecycleBinFolder";

    /// <summary>Idioma y región (pie del panel de Idioma).</summary>
    public const string LanguageSettingsUri = "ms-settings:regionlanguage";

    /// <summary>Fecha y hora (pie del panel del reloj).</summary>
    public const string DateTimeSettingsUri = "ms-settings:dateandtime";

    /// <summary>La Vista de tareas (escritorios virtuales en solo lectura): el Explorador con su CLSID.</summary>
    public const string TaskViewArgument = "shell:::{3080F90E-D7AD-11D9-BD98-0000947B0257}";

    /// <summary>Abre la Vista de tareas (<c>explorer.exe shell:::{3080F90E-...}</c>). Si falla lo registra y sigue.</summary>
    public static void OpenTaskView()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", TaskViewArgument) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn("no se pudo abrir la Vista de tareas", ex);
        }
    }

    /// <summary>Abre <paramref name="uri"/> con el shell. Si falla lo registra y sigue (un clic que no hace nada es mejor que una excepción en la barra).</summary>
    public static void OpenUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Warn($"no se pudo abrir '{uri}'", ex);
        }
    }
}
