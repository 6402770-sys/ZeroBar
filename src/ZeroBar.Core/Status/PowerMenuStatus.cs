using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Las acciones de energía y sesión que ofrecen el menú del botón Zero (Win+X) y el widget "Menú de apagado" (T17a).</summary>
public enum PowerAction
{
    Lock,
    SignOut,
    Sleep,
    Hibernate,
    Restart,
    Shutdown,
}

/// <summary>Resultado de un clic sobre una fila del menú de apagado.</summary>
public enum PowerClick
{
    /// <summary>Ejecutar la acción ya.</summary>
    Execute,

    /// <summary>La fila quedó armada: falta un segundo clic para confirmar.</summary>
    Armed,
}

/// <summary>
/// Máquina de confirmación del menú de apagado (T17a): a lo sumo una fila armada. El primer clic en una acción que pide confirmación la arma;
/// el segundo sobre la misma la ejecuta; un clic en otra fila la desarma (y arma o ejecuta esa según corresponda). Sin confirmación
/// (opción apagada) o en las acciones que nunca la piden, el clic ejecuta directo. Pura: el temporizador de 3 s lo pone la vista y llama a
/// <see cref="Disarm"/>.
/// </summary>
public sealed class PowerMenuState
{
    /// <summary>La fila armada, o null.</summary>
    public PowerAction? Armed { get; private set; }

    /// <summary>Un clic en <paramref name="action"/>. <paramref name="confirm"/> es la opción "Pedir confirmación".</summary>
    public PowerClick Click(PowerAction action, bool confirm)
    {
        if (!confirm || !PowerMenuText.NeedsConfirmation(action) || Armed == action)
        {
            Armed = null;
            return PowerClick.Execute;
        }
        Armed = action;
        return PowerClick.Armed;
    }

    /// <summary>Desarma (tiempo cumplido, panel cerrado). Devuelve true si había una fila armada.</summary>
    public bool Disarm()
    {
        bool was = Armed is not null;
        Armed = null;
        return was;
    }
}

/// <summary>Glifos, textos y lista de filas del widget "Menú de apagado" (puros).</summary>
public static class PowerMenuText
{
    /// <summary>Segoe Fluent Icons: E7E8 PowerButton (celda y catálogo).</summary>
    public const string Glyph = "";

    /// <summary>Cuánto dura una fila armada sin segundo clic (ms).</summary>
    public const int ArmMs = 3000;

    /// <summary>Opción <c>confirm</c> del widget.</summary>
    public const string ConfirmKey = "confirm";

    /// <summary>Las filas del panel, en orden. Hibernar solo si el equipo puede hibernar (hay archivo de hibernación).</summary>
    public static IReadOnlyList<PowerAction> Actions(bool hibernateAvailable) =>
        hibernateAvailable
            ? [PowerAction.Lock, PowerAction.SignOut, PowerAction.Sleep, PowerAction.Hibernate, PowerAction.Restart, PowerAction.Shutdown]
            : [PowerAction.Lock, PowerAction.SignOut, PowerAction.Sleep, PowerAction.Restart, PowerAction.Shutdown];

    /// <summary>Cerrar sesión, reiniciar y apagar piden confirmación (si la opción está encendida); bloquear, suspender e hibernar nunca.</summary>
    public static bool NeedsConfirmation(PowerAction action) => action is PowerAction.SignOut or PowerAction.Restart or PowerAction.Shutdown;

    /// <summary>Glifo de Segoe Fluent Icons de la fila.</summary>
    public static string ActionGlyph(PowerAction action) => action switch
    {
        PowerAction.Lock => "",
        PowerAction.SignOut => "",
        PowerAction.Sleep => "",
        PowerAction.Hibernate => "",
        PowerAction.Restart => "",
        _ => "",
    };

    public static string Label(PowerAction action, Lang lang) => (action, lang) switch
    {
        (PowerAction.Lock, Lang.En) => "Lock",
        (PowerAction.Lock, _) => "Bloquear",
        (PowerAction.SignOut, Lang.En) => "Sign out",
        (PowerAction.SignOut, _) => "Cerrar sesión",
        (PowerAction.Sleep, Lang.En) => "Sleep",
        (PowerAction.Sleep, _) => "Suspender",
        (PowerAction.Hibernate, Lang.En) => "Hibernate",
        (PowerAction.Hibernate, _) => "Hibernar",
        (PowerAction.Restart, Lang.En) => "Restart",
        (PowerAction.Restart, _) => "Reiniciar",
        (_, Lang.En) => "Shut down",
        _ => "Apagar",
    };

    /// <summary>Texto de la fila armada: "¿Apagar? Clic de nuevo para confirmar".</summary>
    public static string ArmedLabel(PowerAction action, Lang lang) => lang == Lang.En
        ? $"{Label(action, lang)}? Click again to confirm"
        : $"¿{Label(action, lang)}? Clic de nuevo para confirmar";

    public static string Title(Lang lang) => lang == Lang.En ? "Shut down or sign out" : "Apagar o cerrar sesión";

    public static string Tooltip(Lang lang) => Title(lang);

    /// <summary>Opción <c>confirm</c>: valor guardado ("on"/"off").</summary>
    public static string ConfirmValue(bool on) => on ? "on" : "off";
}
