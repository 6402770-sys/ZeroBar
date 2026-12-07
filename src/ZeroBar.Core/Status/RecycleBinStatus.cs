using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Papelera (todas las unidades): <paramref name="Known"/> false = todavía no se leyó o la lectura falló.</summary>
public sealed record RecycleBinSnapshot(bool Known, long Items, ulong Bytes)
{
    public static RecycleBinSnapshot Unknown { get; } = new(false, 0, 0);

    /// <summary>Se leyó y no hay nada.</summary>
    public bool IsEmpty => Known && Items <= 0;
}

/// <summary>Glifo y textos del widget de Papelera (puros).</summary>
public static class RecycleBinText
{
    /// <summary>Segoe Fluent Icons: E74D Delete (no hay glifos distintos de papelera vacía y llena).</summary>
    public const string Glyph = "";

    /// <summary>Espera sin eventos antes de releer, para que borrar muchos archivos haga una sola lectura (ms).</summary>
    public const int CoalesceMs = 500;

    /// <summary>La celda se atenúa cuando está vacía (o no se sabe).</summary>
    public static bool IsDimmed(RecycleBinSnapshot snapshot) => !snapshot.Known || snapshot.IsEmpty;

    public static string Count(long items, Lang lang) => lang == Lang.En
        ? (items == 1 ? "1 item" : $"{items} items")
        : (items == 1 ? "1 elemento" : $"{items} elementos");

    /// <summary>"Papelera: 12 elementos · 340 MB" / "Papelera vacía".</summary>
    public static string Tooltip(RecycleBinSnapshot snapshot, Lang lang)
    {
        if (!snapshot.Known) return lang == Lang.En ? "Recycle Bin" : "Papelera";
        if (snapshot.IsEmpty) return lang == Lang.En ? "Recycle Bin is empty" : "Papelera vacía";
        string label = lang == Lang.En ? "Recycle Bin" : "Papelera";
        return $"{label}: {Count(snapshot.Items, lang)} · {ByteFormat.Size(snapshot.Bytes, lang)}";
    }

    /// <summary>Línea grande del panel: la cantidad, o "Vacía".</summary>
    public static string PanelCount(RecycleBinSnapshot snapshot, Lang lang)
    {
        if (!snapshot.Known) return "—";
        return snapshot.IsEmpty ? (lang == Lang.En ? "Empty" : "Vacía") : Count(snapshot.Items, lang);
    }

    /// <summary>Línea gris del panel: el tamaño ("340 MB"); vacío si no hay nada o no se sabe.</summary>
    public static string PanelSize(RecycleBinSnapshot snapshot, Lang lang) =>
        !snapshot.Known || snapshot.IsEmpty ? "" : ByteFormat.Size(snapshot.Bytes, lang);
}
