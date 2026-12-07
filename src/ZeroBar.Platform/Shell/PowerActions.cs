using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Shell;

/// <summary>
/// Acciones de energía y sesión: la definición única que comparten el menú del botón Zero (Win+X) y el widget "Menú de apagado".
/// Sin confirmación: pedirla es cosa de quien llama.
/// </summary>
public static class PowerActions
{
    /// <summary>Bloquea la sesión (<c>LockWorkStation</c>). Devuelve false si Windows lo rechazó.</summary>
    public static bool Lock() => PInvoke.LockWorkStation();

    /// <summary>Suspende el equipo (no hiberna, sin forzar). Devuelve false si Windows lo rechazó.</summary>
    public static bool Suspend() => PInvoke.SetSuspendState(new BOOLEAN(false), new BOOLEAN(false), new BOOLEAN(false)) != 0;

    /// <summary>Hiberna el equipo (sin forzar). Devuelve false si Windows lo rechazó.</summary>
    public static bool Hibernate() => PInvoke.SetSuspendState(new BOOLEAN(true), new BOOLEAN(false), new BOOLEAN(false)) != 0;

    /// <summary>¿Puede hibernar? (<c>GetPwrCapabilities</c>: hay archivo de hibernación). Se lee en cada apertura del panel: se puede (des)activar en caliente.</summary>
    public static bool IsHibernateAvailable()
    {
        try
        {
            return PInvoke.GetPwrCapabilities(out SYSTEM_POWER_CAPABILITIES caps) != 0 && caps.HiberFilePresent;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Los argumentos de <c>shutdown.exe</c> de la acción, o null si no se hace con él.</summary>
    public static string? ShutdownArguments(PowerAction action) => action switch
    {
        PowerAction.SignOut => "/l",
        PowerAction.Restart => "/r /t 0",
        PowerAction.Shutdown => "/s /t 0",
        _ => null,
    };

    /// <summary>Ejecuta la acción. Devuelve false si Windows la rechazó; un error al lanzar <c>shutdown.exe</c> sube como excepción.</summary>
    public static bool Run(PowerAction action)
    {
        switch (action)
        {
            case PowerAction.Lock: return Lock();
            case PowerAction.Sleep: return Suspend();
            case PowerAction.Hibernate: return Hibernate();
            default:
                if (ShutdownArguments(action) is not { } args) return false;
                Process.Start(new ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
                return true;
        }
    }
}
