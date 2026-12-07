using ZeroBar.Core.Localization;

namespace ZeroBar.Core.Status;

/// <summary>Una unidad fija. <paramref name="Letter"/> es "C:"; <paramref name="Label"/> la etiqueta del volumen (null o vacía si no tiene).</summary>
public sealed record DiskInfo(string Letter, string? Label, ulong TotalBytes, ulong FreeBytes);

/// <summary>Textos y elección de unidad del widget de Disco (puros).</summary>
public static class DiskText
{
    /// <summary>Con el 90 % usado o más el medidor del panel va en rojo.</summary>
    public const int CriticalPercent = 90;

    public const string Missing = "—";

    /// <summary>El valor más ancho posible de la celda.</summary>
    public const string WorstCaseValue = "100 %", WorstCaseLabel = "W:";

    /// <summary>"c", "C:", "c:\" → "C:"; cualquier otra cosa → null.</summary>
    public static string? NormalizeDrive(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = text.Trim();
        if (t.Length is < 1 or > 3) return null;
        if (!char.IsAsciiLetter(t[0])) return null;
        string rest = t[1..];
        if (rest is not ("" or ":" or ":\\" or ":/")) return null;
        return char.ToUpperInvariant(t[0]) + ":";
    }

    /// <summary>Unidad del sistema a partir de <c>%SystemDrive%</c> ("C:" si falta o es inválida).</summary>
    public static string SystemDrive(string? environmentValue) => NormalizeDrive(environmentValue) ?? "C:";

    /// <summary>La unidad de la celda: la configurada (o la del sistema si no hay) si está entre las presentes; si no, null.</summary>
    public static DiskInfo? Pick(IReadOnlyList<DiskInfo> disks, string? configured, string systemDrive)
    {
        string wanted = NormalizeDrive(configured) ?? NormalizeDrive(systemDrive) ?? "C:";
        return disks.FirstOrDefault(d => string.Equals(d.Letter, wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Uso 0-100 entero (redondeado). Sin tamaño da 0.</summary>
    public static int UsedPercent(DiskInfo disk)
    {
        if (disk.TotalBytes == 0) return 0;
        ulong free = Math.Min(disk.FreeBytes, disk.TotalBytes);
        double used = (disk.TotalBytes - free) * 100.0 / disk.TotalBytes;
        return Math.Clamp((int)Math.Round(used, MidpointRounding.AwayFromZero), 0, 100);
    }

    public static bool IsCritical(DiskInfo disk) => UsedPercent(disk) >= CriticalPercent;

    /// <summary>"Disco local (C:)" o "Datos (D:)" (en: "Local disk (C:)").</summary>
    public static string Name(DiskInfo disk, Lang lang)
    {
        string label = string.IsNullOrWhiteSpace(disk.Label) ? (lang == Lang.En ? "Local disk" : "Disco local") : disk.Label.Trim();
        return $"{label} ({disk.Letter})";
    }

    /// <summary>"120 GB libres de 476 GB" (en: "120 GB free of 476 GB").</summary>
    public static string Detail(DiskInfo disk, Lang lang)
    {
        string free = ByteFormat.Size(disk.FreeBytes, lang), total = ByteFormat.Size(disk.TotalBytes, lang);
        return lang == Lang.En ? $"{free} free of {total}" : $"{free} libres de {total}";
    }

    /// <summary>"Disco local (C:) · 120 GB libres de 476 GB".</summary>
    public static string Tooltip(DiskInfo disk, Lang lang) => $"{Name(disk, lang)} · {Detail(disk, lang)}";

    /// <summary>Tooltip de la unidad elegida cuando no está.</summary>
    public static string MissingTooltip(string letter, Lang lang) =>
        lang == Lang.En ? $"Drive {letter} is not available" : $"La unidad {letter} no está disponible";

    /// <summary>Etiqueta y valor de la celda: ("C:", "45 %"); sin la unidad, (letra, "—").</summary>
    public static (string Label, string Value) Cell(DiskInfo? disk, string fallbackLetter) =>
        disk is null ? (fallbackLetter, Missing) : (disk.Letter, StatsText.Percent(UsedPercent(disk)));
}
