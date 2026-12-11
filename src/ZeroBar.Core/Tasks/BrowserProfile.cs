using System.Text.RegularExpressions;

namespace ZeroBar.Core.Tasks;

/// <summary>
/// AUMID de las ventanas de un navegador Chromium (Chrome, Edge, Helium…): <c>App.UserData.Profile1</c>, uno por perfil, y otro más para el
/// selector de perfiles (<c>SystemProfile</c>); el perfil Default lleva solo <c>App</c>. Las apps web llevan una parte más
/// (<c>App._crx_….UserData.Profile1</c>). Puro.
/// </summary>
public static partial class BrowserProfile
{
    [GeneratedRegex(@"^(?<app>.+)\.[^.]+\.(Default|Profile\d+|SystemProfile|GuestProfile)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>Los dos AUMID son de la misma app del navegador (o de la misma app web) y solo cambia el perfil.</summary>
    public static bool SameApp(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        Match ma = Pattern().Match(a), mb = Pattern().Match(b);
        if (!ma.Success && !mb.Success) return false;
        string[] pa = (ma.Success ? ma.Groups["app"].Value : a).Split('.'), pb = (mb.Success ? mb.Groups["app"].Value : b).Split('.');
        if (pa.Length != pb.Length) return false;
        for (int i = 0; i < pa.Length; i++)
            if (!SamePart(pa[i], pb[i])) return false;
        return true;
    }

    // Para no pasar de 64 caracteres, Chromium le saca el medio a las partes largas ("35A4C3XKL7BV5…" → "35A4C3XKBV5…"), y cuánto saca
    // depende del largo del perfil: la corta tiene que ser el principio de la larga seguido de su final.
    private static bool SamePart(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        (string cut, string full) = a.Length < b.Length ? (a, b) : (b, a);
        if (cut.Length < 8 || cut.Length == full.Length) return false;
        int head = 0;
        while (head < cut.Length && char.ToUpperInvariant(cut[head]) == char.ToUpperInvariant(full[head])) head++;
        return head > 0 && head < cut.Length && full.EndsWith(cut[head..], StringComparison.OrdinalIgnoreCase);
    }
}
