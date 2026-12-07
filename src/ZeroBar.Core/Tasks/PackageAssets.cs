namespace ZeroBar.Core.Tasks;

/// <summary>
/// Imágenes de apps empaquetadas (las que una jump list trae en <c>PKEY_AppUserModel_DestListLogoUri</c>). Puro: solo rutas y nombres;
/// Platform pone la carpeta de instalación del paquete y lista la carpeta.
/// <list type="bullet">
/// <item><c>ms-appx:///ruta</c> (o <c>ms-appx://paquete/ruta</c>) → carpeta de instalación del paquete + ruta.</item>
/// <item><c>ms-appdata:///local|roaming|temp/ruta</c> → <c>%LOCALAPPDATA%\Packages\&lt;familia&gt;\LocalState|RoamingState|TempState\ruta</c>.</item>
/// <item><c>file:///…</c> o una ruta absoluta → tal cual.</item>
/// </list>
/// Los assets suelen existir solo con calificadores (<c>logo.scale-200.png</c>, <c>logo.targetsize-16_altform-unplated.png</c>):
/// <see cref="PickVariant"/> elige el más cercano al tamaño pedido.
/// </summary>
public static class PackageAssets
{
    /// <summary>Familia del paquete de un AUMID de app empaquetada (<c>Familia_editor!App</c> → <c>Familia_editor</c>); vacío si no es.</summary>
    public static string FamilyNameOf(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return "";
        int bang = aumid.IndexOf('!');
        if (bang <= 0) return "";
        string family = aumid[..bang].Trim();
        return family.Contains('_') && !family.Contains('\\') ? family : "";
    }

    /// <summary>
    /// Ruta del archivo al que apunta <paramref name="uri"/> (sin mirar si existe); vacío si el esquema no se conoce o falta lo que
    /// necesita (carpeta de instalación para <c>ms-appx</c>, familia para <c>ms-appdata</c>).
    /// </summary>
    /// <param name="installDir">Carpeta de instalación del paquete (vacía si no se sabe).</param>
    /// <param name="familyName">Familia del paquete (vacía si no se sabe).</param>
    /// <param name="packagesRoot"><c>%LOCALAPPDATA%\Packages</c>.</param>
    public static string Resolve(string? uri, string installDir, string familyName, string packagesRoot)
    {
        if (string.IsNullOrWhiteSpace(uri)) return "";
        string u = uri.Trim();
        if (TryStrip(u, "ms-appx:", out string appx))
            return installDir.Length > 0 && Relative(appx, hasAuthority: true) is { Length: > 0 } rel ? Join(installDir, rel) : "";
        if (TryStrip(u, "ms-appdata:", out string appdata))
        {
            if (familyName.Length == 0 || packagesRoot.Length == 0 || Relative(appdata, hasAuthority: true) is not { Length: > 0 } rel) return "";
            int cut = rel.IndexOf('\\');
            string root = cut > 0 ? rel[..cut] : rel, rest = cut > 0 ? rel[(cut + 1)..] : "";
            string? state = root.ToLowerInvariant() switch
            {
                "local" => "LocalState",
                "roaming" => "RoamingState",
                "temp" => "TempState",
                _ => null,
            };
            return state is null || rest.Length == 0 ? "" : Join(Join(Join(packagesRoot, familyName), state), rest);
        }
        if (TryStrip(u, "file:", out string file)) return Relative(file, hasAuthority: true) is { Length: > 0 } path && IsRooted(path) ? path : "";
        if (u.Contains("://", StringComparison.Ordinal)) return "";
        string plain = u.Replace('/', '\\');
        return IsRooted(plain) ? plain : "";
    }

    /// <summary>
    /// El archivo de <paramref name="files"/> (nombres de una carpeta) que mejor sirve como <paramref name="requested"/> a
    /// <paramref name="sizePx"/>: el exacto si está; si no, la variante con calificadores (<c>nombre.calificadores.ext</c>) de tamaño
    /// más cercano por arriba (<c>targetsize-N</c> = N px, <c>scale-N</c> = N % de 16 px), primero las del tema (<paramref name="darkTheme"/>:
    /// <c>theme-dark</c>/<c>contrast-black</c> en oscuro, <c>theme-light</c>/<c>contrast-white</c> en claro) y nunca de alto contraste si
    /// hay otra. Null si ninguna.
    /// </summary>
    public static string? PickVariant(string requested, IEnumerable<string> files, int sizePx, bool darkTheme)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (string.IsNullOrWhiteSpace(requested)) return null;
        int dot = requested.LastIndexOf('.');
        if (dot <= 0) return null;
        string stem = requested[..dot], ext = requested[dot..];
        string? best = null;
        int bestScore = int.MaxValue;
        foreach (string name in files)
        {
            if (string.Equals(name, requested, StringComparison.OrdinalIgnoreCase)) return name;
            if (name.Length <= stem.Length + ext.Length + 1 || name[stem.Length] != '.'
                || !name.StartsWith(stem, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) continue;
            string qualifiers = name[(stem.Length + 1)..^ext.Length];
            if (qualifiers.Contains('.')) continue; // otro archivo ("logo.wide.scale-100.png"), no una variante de "logo.png"
            int score = Score(qualifiers, Math.Max(1, sizePx), darkTheme);
            if (score < bestScore) { best = name; bestScore = score; }
        }
        return best;
    }

    // Menor = mejor. Primero el tema: una variante del tema contrario (theme-light en oscuro; contrast-white, glifo negro, en oscuro)
    // se ve mal; las de contraste del tema van después de las normales y las de alto contraste propiamente dicho, al final. Después el
    // tamaño estimado: por debajo del pedido se ve borroso al agrandar, así que pesa más.
    private static int Score(string qualifiers, int sizePx, bool darkTheme)
    {
        int size = 16, penalty = 0;
        foreach (string q in qualifiers.ToLowerInvariant().Split('_'))
        {
            if (q.StartsWith("targetsize-", StringComparison.Ordinal) && int.TryParse(q["targetsize-".Length..], out int t)) size = t;
            else if (q.StartsWith("scale-", StringComparison.Ordinal) && int.TryParse(q["scale-".Length..], out int s)) size = 16 * s / 100;
            else if (q is "contrast-standard") { }
            else if (q is "contrast-black") penalty += darkTheme ? 10_000 : 1_000_000;
            else if (q is "contrast-white") penalty += darkTheme ? 1_000_000 : 10_000;
            else if (q.StartsWith("contrast-", StringComparison.Ordinal)) penalty += 100_000_000;
            else if (q is "theme-dark") penalty += darkTheme ? 0 : 1_000_000;
            else if (q is "theme-light" or "altform-lightunplated") penalty += darkTheme ? 1_000_000 : 0;
        }
        return penalty + (size >= sizePx ? size - sizePx : 1000 + (sizePx - size));
    }

    private static bool TryStrip(string uri, string scheme, out string rest)
    {
        bool ok = uri.StartsWith(scheme, StringComparison.OrdinalIgnoreCase);
        rest = ok ? uri[scheme.Length..] : "";
        return ok;
    }

    // "///a/b" o "//autoridad/a/b" → "a\b" decodificado; sin "..", que saldría de la carpeta del paquete.
    private static string Relative(string rest, bool hasAuthority)
    {
        string r = rest;
        int query = r.IndexOfAny(['?', '#']);
        if (query >= 0) r = r[..query];
        if (hasAuthority && r.StartsWith("//", StringComparison.Ordinal))
        {
            int slash = r.IndexOf('/', 2);
            r = slash < 0 ? "" : r[(slash + 1)..];
        }
        r = Uri.UnescapeDataString(r.TrimStart('/')).Replace('/', '\\');
        if (r.Split('\\').Any(part => part == "..")) return "";
        return r;
    }

    private static bool IsRooted(string path) =>
        path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\' || path.StartsWith(@"\\", StringComparison.Ordinal);

    private static string Join(string dir, string rel) => dir.TrimEnd('\\') + "\\" + rel.TrimStart('\\');
}
