using System.Globalization;
using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Estado del permiso para leer las notificaciones (<c>UserNotificationListener</c>): <see cref="Unknown"/> hasta la primera consulta.</summary>
public enum NotificationAccess
{
    Unknown,
    Allowed,
    Denied,
    Unavailable,
}

/// <summary>
/// Una notificación del centro de Windows (T17d2). <paramref name="AppId"/> = AUMID de la app (puede estar vacío), <paramref name="AppName"/> = nombre
/// que muestra Windows. Los textos vienen sin tratar: <see cref="NotificationListText"/> los limpia para mostrarlos.
/// </summary>
public sealed record NotificationItem(uint Id, string AppId, string AppName, string Title, string Body, DateTimeOffset Time);

/// <summary>Las notificaciones de una app, la más nueva primero (<see cref="Items"/> nunca está vacío si salió de <see cref="NotificationListText.Group"/>).</summary>
/// <param name="Key">Clave de agrupación: el AUMID o, sin él, el nombre de la app (sin distinguir mayúsculas).</param>
public sealed record NotificationGroup(string Key, string AppId, string AppName, IReadOnlyList<NotificationItem> Items)
{
    /// <summary>La hora de la notificación más nueva del grupo (por eso los grupos se ordenan con ella).</summary>
    public DateTimeOffset Newest => Items.Count == 0 ? DateTimeOffset.MinValue : Items[0].Time;
}

/// <summary>Agrupación, textos y reglas del panel de Notificaciones (T17d2). Todo puro.</summary>
public static class NotificationListText
{
    /// <summary>Configuración &gt; Privacidad &gt; Notificaciones (donde se permite que las apps de escritorio las lean).</summary>
    public const string PrivacyUri = "ms-settings:privacy-notifications";

    /// <summary>Segoe Fluent Icons: E711 Cancel (la × de cada notificación).</summary>
    public const string DismissGlyph = "";

    /// <summary>Segoe Fluent Icons: E72E Lock (estado "sin permiso").</summary>
    public const string LockGlyph = "";

    /// <summary>Segoe Fluent Icons: ECAA AppIconDefault (cuando la app no tiene logo).</summary>
    public const string AppGlyph = "";

    private static readonly string[] MonthsEs = ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];
    private static readonly string[] MonthsEn = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    // ---- Agrupación ----

    /// <summary>
    /// Agrupa por app (AUMID; sin él, el nombre; sin nada, un grupo "sin app"). Dentro de cada grupo, la más nueva primero (a igual hora, el
    /// <see cref="NotificationItem.Id"/> mayor primero); los grupos van ordenados por su notificación más nueva. Los ítems nulos se ignoran.
    /// </summary>
    public static IReadOnlyList<NotificationGroup> Group(IEnumerable<NotificationItem?> items)
    {
        var buckets = new Dictionary<string, List<NotificationItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (NotificationItem? item in items)
        {
            if (item is null) continue;
            string key = KeyOf(item);
            if (!buckets.TryGetValue(key, out List<NotificationItem>? list)) buckets[key] = list = [];
            list.Add(item);
        }

        var groups = new List<NotificationGroup>(buckets.Count);
        foreach ((string key, List<NotificationItem> list) in buckets)
        {
            List<NotificationItem> ordered = [.. list.OrderByDescending(i => i.Time).ThenByDescending(i => i.Id)];
            string appId = ordered.Select(i => Clean(i.AppId)).FirstOrDefault(s => s.Length > 0) ?? "";
            string appName = ordered.Select(i => Clean(i.AppName)).FirstOrDefault(s => s.Length > 0) ?? "";
            groups.Add(new NotificationGroup(key, appId, appName, ordered));
        }
        return [.. groups.OrderByDescending(g => g.Newest).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)];
    }

    private static string KeyOf(NotificationItem item)
    {
        string appId = Clean(item.AppId);
        if (appId.Length > 0) return appId;
        string name = Clean(item.AppName);
        return name.Length > 0 ? "name:" + name : "";
    }

    // ---- Textos de una notificación ----

    /// <summary>Texto sin espacios de los bordes y sin renglones vacíos (los saltos de línea se normalizan a "\n"); nunca null.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        return string.Join("\n", lines.Select(l => l.Trim()).Where(l => l.Length > 0));
    }

    /// <summary>
    /// El título que se muestra: el de la notificación o, si viene vacío, el nombre de la app (y si tampoco hay, el AUMID; si nada, vacío).
    /// Siempre en una línea (un título con saltos se junta con espacios).
    /// </summary>
    public static string DisplayTitle(NotificationItem item)
    {
        string title = OneLine(Clean(item.Title));
        if (title.Length > 0) return title;
        string name = OneLine(Clean(item.AppName));
        return name.Length > 0 ? name : OneLine(Clean(item.AppId));
    }

    /// <summary>El cuerpo que se muestra (limpio; puede ser vacío).</summary>
    public static string DisplayBody(NotificationItem item) => Clean(item.Body);

    /// <summary>El nombre de app del encabezado de un grupo: el nombre, si no el AUMID y, sin nada, "Otras" / "Other".</summary>
    public static string AppLabel(NotificationGroup group, Lang lang)
    {
        string name = OneLine(Clean(group.AppName));
        if (name.Length > 0) return name;
        string id = OneLine(Clean(group.AppId));
        return id.Length > 0 ? id : (lang == Lang.En ? "Other" : "Otras");
    }

    private static string OneLine(string text) => text.Replace('\n', ' ');

    // ---- Hora ----

    /// <summary>
    /// La hora de una notificación, relativa a <paramref name="now"/> (se compara en el desfase de <paramref name="now"/>): menos de 1 min o en
    /// el futuro "ahora"; menos de 1 h "hace 5 min"; hoy "10:42"; ayer "ayer"; antes "12 dic" (con el año si no es el actual).
    /// </summary>
    public static string RelativeTime(DateTimeOffset time, DateTimeOffset now, Lang lang)
    {
        bool en = lang == Lang.En;
        TimeSpan age = now - time;
        if (age < TimeSpan.FromMinutes(1)) return en ? "now" : "ahora";
        if (age < TimeSpan.FromHours(1))
        {
            int minutes = (int)age.TotalMinutes;
            return en ? $"{minutes} min ago" : $"hace {minutes} min";
        }

        DateTime local = time.ToOffset(now.Offset).DateTime, today = now.DateTime.Date;
        if (local.Date == today) return local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == today.AddDays(-1)) return en ? "yesterday" : "ayer";
        string month = (en ? MonthsEn : MonthsEs)[local.Month - 1];
        string date = en ? $"{month} {local.Day}" : $"{local.Day} {month}";
        return local.Year == today.Year ? date : $"{date} {local.Year.ToString(CultureInfo.InvariantCulture)}";
    }

    // ---- Etiquetas del panel ----

    public static string Title(Lang lang) => lang == Lang.En ? "Notifications" : "Notificaciones";

    public static string ClearAll(Lang lang) => lang == Lang.En ? "Clear all" : "Borrar todo";

    public static string ClearApp(Lang lang) => lang == Lang.En ? "Clear" : "Borrar";

    public static string Dismiss(Lang lang) => lang == Lang.En ? "Dismiss" : "Descartar";

    public static string Empty(Lang lang) => lang == Lang.En ? "No new notifications" : "No hay notificaciones nuevas";

    public static string DeniedMessage(Lang lang) =>
        lang == Lang.En ? "To see your notifications, allow access in Settings." : "Para ver tus notificaciones, permití el acceso en Configuración.";

    public static string OpenPrivacy(Lang lang) => lang == Lang.En ? "Open privacy settings" : "Abrir privacidad";

    public static string UnavailableMessage(Lang lang) =>
        lang == Lang.En ? "Couldn't read your notifications." : "No se pudieron leer tus notificaciones.";

    public static string OpenWindowsCenter(Lang lang) => lang == Lang.En ? "Open the Windows center" : "Abrir el centro de Windows";

    public static string WindowsCenter(Lang lang) => lang == Lang.En ? "Windows notification center" : "Centro de Windows";

    public static string DoNotDisturb(Lang lang) => lang == Lang.En ? "Do not disturb" : "No molestar";
}
