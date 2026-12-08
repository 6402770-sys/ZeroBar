using System.Text.Json;

namespace ZeroBar.Core.Status;

/// <summary>Una fila de la tabla de <c>winget upgrade</c>. <paramref name="Source"/> puede venir vacío.</summary>
public sealed record WingetPackage(string Name, string Id, string Version, string Available, string Source);

/// <summary>
/// Lee la tabla que imprime <c>winget upgrade --include-unknown --disable-interactivity</c> con la salida redirigida (T17f; reglas de
/// docs/SPIKE-updates.md §2). <c>winget</c> no da JSON para <c>upgrade</c>: se corta por la posición de las columnas, no por espacios (los ids pueden
/// tener espacios, como <c>ARP\Machine\X64\Steam App 431960</c>, y las versiones <c>&lt; 1.2.3</c> o <c>Unknown</c>). La cabecera y el pie están
/// localizados: no se comparan textos, solo se usa la línea de guiones.
/// </summary>
public static class WingetTable
{
    /// <summary>Las filas de todas las tablas de la salida (puede haber una segunda: paquetes que piden un objetivo explícito). Sin tabla: vacío.</summary>
    public static IReadOnlyList<WingetPackage> Parse(string? output)
    {
        var result = new List<WingetPackage>();
        if (string.IsNullOrEmpty(output)) return result;
        List<string> lines = Normalize(output);
        for (int i = 1; i < lines.Count; i++)
        {
            if (!IsDashLine(lines[i])) continue;
            List<int> starts = ColumnStarts(lines[i - 1]);
            if (starts.Count is < 4 or > 5) continue; // Nombre, Id, Versión, Disponible[, Origen]
            int next = i + 1;
            for (; next < lines.Count; next++)
            {
                string row = lines[next];
                if (row.Trim().Length == 0) break;                  // fin de la tabla
                if (row.Length < starts[3]) break;                  // el pie ("N upgrades available.") no llega a la columna Disponible
                if (!SeparatorsAligned(row, starts)) continue;      // nombre ancho (CJK) que corrió las columnas, o un pie largo: se descarta la fila
                string id = Col(row, starts, 1), available = Col(row, starts, 3);
                if (id.Length == 0 || available.Length == 0) continue;
                result.Add(new WingetPackage(Col(row, starts, 0), id, Col(row, starts, 2), available, starts.Count > 4 ? Col(row, starts, 4) : ""));
            }
            i = next; // sigue la búsqueda de otra tabla después de esta
        }
        return result;
    }

    // En una fila de datos hay un espacio justo antes del inicio de cada columna (winget las rellena); si no, las columnas se corrieron.
    private static bool SeparatorsAligned(string row, List<int> starts)
    {
        for (int k = 1; k < starts.Count; k++)
            if (starts[k] <= row.Length && row[starts[k] - 1] != ' ') return false;
        return true;
    }

    private static string Col(string row, List<int> starts, int k)
    {
        int s = starts[k];
        if (s >= row.Length) return "";
        int e = k + 1 < starts.Count ? Math.Min(starts[k + 1], row.Length) : row.Length;
        return row[s..e].Trim();
    }

    // \r\n -> \n; de cada línea queda lo que sigue al último \r (el spinner de la consola reescribe la línea con \r); sin BOM.
    private static List<string> Normalize(string output)
    {
        var lines = new List<string>();
        foreach (string raw in output.Replace("\r\n", "\n").Split('\n'))
        {
            int cr = raw.LastIndexOf('\r');
            lines.Add(cr >= 0 ? raw[(cr + 1)..] : raw);
        }
        if (lines.Count > 0) lines[0] = lines[0].TrimStart('﻿');
        return lines;
    }

    private static bool IsDashLine(string line)
    {
        string t = line.TrimEnd();
        return t.Length >= 10 && t.All(c => c == '-');
    }

    // Inicio de cada columna: la primera letra de la cabecera y cada carácter que sigue a un espacio.
    private static List<int> ColumnStarts(string header)
    {
        var starts = new List<int>();
        for (int c = 0; c < header.Length; c++)
            if (header[c] != ' ' && (c == 0 || header[c - 1] == ' ')) starts.Add(c);
        return starts;
    }
}

/// <summary>Versiones de Scoop (T17f): comparación y lectura de los manifiestos <c>manifest.json</c> e <c>install.json</c>. Puro.</summary>
public static class ScoopVersions
{
    /// <summary>
    /// ¿La versión del bucket es distinta de la instalada? Scoop considera pendiente cualquier diferencia (no solo una mayor). No cuentan las
    /// que no se pueden comparar: vacías y las <c>nightly</c> (cambian solas todos los días).
    /// </summary>
    public static bool IsOutdated(string? installed, string? latest)
    {
        if (string.IsNullOrWhiteSpace(installed) || string.IsNullOrWhiteSpace(latest)) return false;
        if (IsNightly(installed) || IsNightly(latest)) return false;
        return Compare(installed, latest) != 0;
    }

    private static bool IsNightly(string version) => version.TrimStart().StartsWith("nightly", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Compara dos versiones por trozos (separados por cualquier símbolo y entre dígitos y letras): los números como números, los textos sin
    /// distinguir mayúsculas; un número es mayor que un texto ("1.0" &gt; "1.0-beta") y un trozo que falta vale 0 ("1.0" = "1.0.0"). Una "v" inicial se ignora.
    /// </summary>
    public static int Compare(string a, string b)
    {
        List<string> x = Segments(a), y = Segments(b);
        for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
        {
            int c = CompareSegment(i < x.Count ? x[i] : null, i < y.Count ? y[i] : null);
            if (c != 0) return c;
        }
        return 0;
    }

    private static int CompareSegment(string? a, string? b)
    {
        bool aNum = a is null || char.IsAsciiDigit(a[0]), bNum = b is null || char.IsAsciiDigit(b[0]); // lo que falta es el número 0
        if (aNum && bNum) return CompareNumbers(a ?? "0", b ?? "0");
        if (aNum) return 1;   // número (o nada) contra texto: la versión sin sufijo es la mayor
        if (bNum) return -1;
        return Math.Sign(string.Compare(a, b, StringComparison.OrdinalIgnoreCase));
    }

    private static int CompareNumbers(string a, string b)
    {
        a = a.TrimStart('0');
        b = b.TrimStart('0');
        if (a.Length != b.Length) return a.Length < b.Length ? -1 : 1;
        return Math.Sign(string.CompareOrdinal(a, b));
    }

    private static List<string> Segments(string version)
    {
        string v = version.Trim();
        if (v.Length > 1 && (v[0] is 'v' or 'V') && char.IsAsciiDigit(v[1])) v = v[1..];
        var parts = new List<string>();
        int start = -1;
        for (int i = 0; i <= v.Length; i++)
        {
            bool alnum = i < v.Length && char.IsAsciiLetterOrDigit(v[i]);
            bool boundary = !alnum || (start >= 0 && char.IsAsciiDigit(v[i]) != char.IsAsciiDigit(v[start]));
            if (start >= 0 && boundary)
            {
                parts.Add(v[start..i]);
                start = -1;
            }
            if (alnum && start < 0) start = i;
        }
        return parts;
    }

    /// <summary>El campo <c>version</c> de un manifiesto de Scoop, o null si no hay (o no se puede leer el JSON).</summary>
    public static string? ReadVersion(string? manifestJson)
    {
        if (string.IsNullOrWhiteSpace(manifestJson)) return null;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(manifestJson, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("version", out JsonElement version)) return null;
            string? text = version.ValueKind switch
            {
                JsonValueKind.String => version.GetString(),
                JsonValueKind.Number => version.GetRawText(),
                _ => null,
            };
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>De un <c>install.json</c>: el bucket (null si se instaló desde una URL o un archivo) y si la app está retenida (<c>"hold": true</c>: no se actualiza).</summary>
    public static (string? Bucket, bool Hold) ReadInstall(string? installJson)
    {
        if (string.IsNullOrWhiteSpace(installJson)) return (null, false);
        try
        {
            using JsonDocument doc = JsonDocument.Parse(installJson, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, false);
            string? bucket = doc.RootElement.TryGetProperty("bucket", out JsonElement b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            bool hold = doc.RootElement.TryGetProperty("hold", out JsonElement h) && h.ValueKind == JsonValueKind.True;
            return (string.IsNullOrWhiteSpace(bucket) ? null : bucket.Trim(), hold);
        }
        catch (JsonException)
        {
            return (null, false);
        }
    }

    /// <summary>¿El nombre de un bucket o de una app es seguro como parte de una ruta (sin separadores ni "..")?</summary>
    public static bool IsSafePathPart(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." && name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0;
}
