using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>
/// Lo que muestra el widget "Notificaciones" (T17d). <paramref name="Total"/> = notificaciones en el centro de Windows
/// (<c>WNF_SHEL_NOTIFICATION_TOTAL</c>); <paramref name="Unseen"/> = nuevas sin ver (<c>WNF_SHEL_NOTIFICATIONS</c>, vuelve a 0 al abrir el centro).
/// Con <paramref name="Available"/> en false no se pudo leer el conteo y el widget queda como botón sin número.
/// </summary>
public sealed record NotificationSnapshot(bool Available, int Total, int Unseen)
{
    /// <summary>Sin conteo: el widget es solo un botón que abre el centro de notificaciones.</summary>
    public static NotificationSnapshot Unavailable { get; } = new(false, 0, 0);

    /// <summary>Hay notificaciones nuevas sin ver (el conteo va en el color de acento).</summary>
    public bool HasUnseen => Available && Unseen > 0;
}

/// <summary>Textos y reglas del widget "Notificaciones" (T17d). Todo puro.</summary>
public static class NotificationText
{
    /// <summary>Segoe Fluent Icons: E91C ActionCenter (campana del centro de notificaciones; catálogo y celda).</summary>
    public const string CatalogGlyph = "";

    /// <summary>Tope del número de la celda: más de eso se muestra "99+" para que el ancho no crezca sin límite.</summary>
    public const int MaxShown = 99;

    /// <summary>Texto del número de la celda: vacío sin conteo o en 0; "5"; "99+".</summary>
    public static string CountText(NotificationSnapshot snapshot)
    {
        if (!snapshot.Available || snapshot.Total <= 0) return "";
        return snapshot.Total > MaxShown ? MaxShown + "+" : snapshot.Total.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>"3 notificaciones (1 nueva)" / "1 notificación" / "Sin notificaciones"; sin conteo, "Abrir el centro de notificaciones".</summary>
    public static string Tooltip(NotificationSnapshot snapshot, Lang lang)
    {
        if (!snapshot.Available) return lang == Lang.En ? "Open the notification center" : "Abrir el centro de notificaciones";
        int total = Math.Max(0, snapshot.Total);
        if (total == 0) return lang == Lang.En ? "No notifications" : "Sin notificaciones";
        int unseen = Math.Clamp(snapshot.Unseen, 0, total);
        if (lang == Lang.En)
        {
            string text = total == 1 ? "1 notification" : $"{total} notifications";
            return unseen > 0 ? $"{text} ({unseen} new)" : text;
        }
        string es = total == 1 ? "1 notificación" : $"{total} notificaciones";
        return unseen > 0 ? $"{es} ({unseen} {(unseen == 1 ? "nueva" : "nuevas")})" : es;
    }
}
