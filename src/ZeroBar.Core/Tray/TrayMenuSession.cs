namespace ZeroBar.Core.Tray;

/// <summary>Qué debe hacer la bandeja con el desplegable tras un evento del menú de una app (<see cref="TrayMenuSession"/>).</summary>
public enum TrayMenuAction
{
    /// <summary>Nada: el menú sigue en curso o el evento no es de interés.</summary>
    None,

    /// <summary>El primer plano pasó a un tercero: salir del modo menú y cerrar el desplegable.</summary>
    Close,

    /// <summary>El menú de la app dueña se cerró: salir del modo menú y devolverle el primer plano y el foco al desplegable.</summary>
    Reclaim,
}

/// <summary>
/// Modo "menú" del desplegable de la bandeja (puro): mientras el menú contextual de la app dueña de un ícono está abierto, el
/// desplegable tiene que quedarse. Sigue la anidación de <c>EVENT_SYSTEM_MENUPOPUPSTART/END</c> de la app dueña (un submenú abre y cierra
/// dentro del menú, así que solo cuando la profundidad vuelve a 0 el menú terminó) y el cambio de primer plano: pasar a un proceso que
/// no es ni ZeroBar ni la dueña cierra el desplegable. Los eventos de menú de otros procesos se ignoran. Al devolver
/// <see cref="TrayMenuAction.Close"/> o <see cref="TrayMenuAction.Reclaim"/> la sesión terminó y todo lo posterior da
/// <see cref="TrayMenuAction.None"/>. Un fin de menú con profundidad 0 (sin inicio visto, p. ej. el de un menú anterior de la misma app)
/// se ignora: el hook se instala antes de que la app muestre su menú, así que un inicio perdido no es esperable.
/// </summary>
public sealed class TrayMenuSession(uint ownerPid, uint ownPid)
{
    private int _depth;
    private bool _finished;

    /// <summary>Terminó (ya devolvió <see cref="TrayMenuAction.Close"/> o <see cref="TrayMenuAction.Reclaim"/>).</summary>
    public bool Finished => _finished;

    /// <summary>La app dueña abrió un menú o submenú.</summary>
    public TrayMenuAction OnMenuPopupStart(uint pid)
    {
        if (_finished || pid != ownerPid) return TrayMenuAction.None;
        _depth++;
        return TrayMenuAction.None;
    }

    /// <summary>La app dueña cerró un menú o submenú.</summary>
    public TrayMenuAction OnMenuPopupEnd(uint pid)
    {
        if (_finished || pid != ownerPid || _depth == 0) return TrayMenuAction.None;
        if (--_depth > 0) return TrayMenuAction.None;
        _finished = true;
        return TrayMenuAction.Reclaim;
    }

    /// <summary>El primer plano pasó a una ventana del proceso <paramref name="pid"/> (0: ninguna o desconocido).</summary>
    public TrayMenuAction OnForeground(uint pid)
    {
        if (_finished || pid == 0 || pid == ownerPid || pid == ownPid) return TrayMenuAction.None;
        _finished = true;
        return TrayMenuAction.Close;
    }
}
