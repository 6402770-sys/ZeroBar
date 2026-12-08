namespace ZeroBar.Core.Shell;

/// <summary>Decisiones puras del shell host sobre la barra nativa (SPEC §Invariante de seguridad).</summary>
public static class TaskbarPolicy
{
    /// <summary>
    /// Qué estado de la barra nativa restaurar: el guardado en disco si se pudo leer; si falta o está corrupto, el estado en vivo
    /// (se muestra la nativa sin cambiar su auto-ocultar).
    /// </summary>
    public static int ResolveState(int? stored, int live) => stored ?? live;

    /// <summary>
    /// ¿Un <c>TaskbarCreated</c> es un reinicio real del Explorador? Sí si hay una barra del Explorador y es otra ventana o de otro
    /// proceso que la guardada (también cuando no había Explorador al arrancar: <paramref name="savedTray"/> = 0). El propio
    /// ManagedShell difunde ese mensaje al arrancar y al cerrar: en ese caso nada cambió y se ignora.
    /// </summary>
    public static bool IsExplorerRestart(nint savedTray, uint savedPid, nint currentTray, uint currentPid)
        => currentTray != 0 && (currentTray != savedTray || currentPid != savedPid);

    /// <summary>
    /// ¿Terminó el Explorador que se estaba vigilando y toca buscar la barra nueva sin esperar a <c>TaskbarCreated</c>? Solo si no
    /// se restauró ya la nativa (después de eso nada oculta nada) y el aviso es del proceso vigente: la espera de uno anterior
    /// (reemplazado por un reinicio) no cuenta.
    /// </summary>
    public static bool ShouldWatchForNewTray(bool restored, uint exitedPid, uint currentPid)
        => !restored && exitedPid != 0 && exitedPid == currentPid;
}
