using Windows.Win32;
using Windows.Win32.Foundation;

namespace ZeroBar.Platform.Shell;

/// <summary>Acciones de energía del menú del botón Zero.</summary>
public static class PowerActions
{
    /// <summary>Suspende el equipo (no hiberna, sin forzar). Devuelve false si Windows lo rechazó.</summary>
    public static bool Suspend() => PInvoke.SetSuspendState(new BOOLEAN(false), new BOOLEAN(false), new BOOLEAN(false)) != 0;
}
