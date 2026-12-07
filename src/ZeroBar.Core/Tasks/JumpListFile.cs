using System.Buffers.Binary;
using System.Text;

namespace ZeroBar.Core.Tasks;

/// <summary>Tipo de una categoría de un <c>.customDestinations-ms</c>.</summary>
public enum JumpListFileCategoryKind
{
    /// <summary>Categoría con nombre propio (<c>ICustomDestinationList.AppendCategory</c>).</summary>
    Custom = 0,

    /// <summary>Categoría conocida (Frecuentes/Recientes): solo un número; sus entradas viven en <c>AutomaticDestinations</c>.</summary>
    Known = 1,

    /// <summary>Las tareas de la app (<c>ICustomDestinationList.AddUserTasks</c>).</summary>
    Tasks = 2,
}

/// <summary>Una entrada sin interpretar: el CLSID del objeto COM y sus bytes de <c>IPersistStream</c> (normalmente un ShellLink).</summary>
public sealed record JumpListFileEntry(Guid Clsid, byte[] Data);

/// <summary>Una categoría tal como está en el archivo. <see cref="KnownId"/> solo vale para <see cref="JumpListFileCategoryKind.Known"/>.</summary>
public sealed record JumpListFileCategory(JumpListFileCategoryKind Kind, string Name, int KnownId, IReadOnlyList<JumpListFileEntry> Entries);

/// <summary>
/// Resultado de recorrer un <c>.customDestinations-ms</c>: las categorías leídas enteras, en el orden del archivo. Si el archivo está
/// cortado o trae algo que no se sabe medir, <see cref="Complete"/> es false y quedan solo las categorías anteriores.
/// </summary>
public sealed record JumpListFileContents(IReadOnlyList<JumpListFileCategory> Categories, bool Complete, string Problem)
{
    public static readonly JumpListFileContents Empty = new([], true, "");
}

/// <summary>
/// Recorre la estructura de un <c>%APPDATA%\Microsoft\Windows\Recent\CustomDestinations\&lt;hash&gt;.customDestinations-ms</c> (las
/// listas personalizadas que una app escribe con <c>ICustomDestinationList</c>). Puro: solo bytes; los objetos COM los arma Platform.
/// <para>Formato (little-endian; verificado contra los archivos reales de Windows 11):</para>
/// <list type="bullet">
/// <item>Encabezado: versión u32 (= 2), cantidad de categorías u32, reservado u32.</item>
/// <item>Cada categoría: tipo u32. 0 = personalizada: largo del nombre u16 (caracteres) + nombre UTF-16, cantidad u32 y entradas.
/// 1 = conocida: id i32 (1 frecuentes, 2 recientes; -1 se ve en archivos reales), sin entradas. 2 = tareas: cantidad u32 y entradas.
/// Después, la marca de fin <c>0xBABFFBAB</c>.</item>
/// <item>Cada entrada: CLSID (16 bytes) + los datos que escribió <c>IPersistStream.Save</c>, sin largo delante. Para medirlos se lee
/// el formato ShellLink (MS-SHLLINK, <see cref="ShellLinkSize"/>); otro CLSID no se sabe medir y corta el recorrido.</item>
/// </list>
/// </summary>
public static class JumpListFile
{
    public const uint Version = 2;
    public const uint CategoryFooter = 0xBABFFBAB;

    /// <summary>CLSID_ShellLink (<c>00021401-0000-0000-C000-000000000046</c>).</summary>
    public static readonly Guid ShellLinkClsid = new("00021401-0000-0000-C000-000000000046");

    // Límites de cordura para no reservar memoria por un archivo roto.
    private const int MaxCategories = 256, MaxEntries = 4096;

    /// <summary>Recorre el archivo. Nunca lanza: un archivo raro devuelve lo leído hasta ahí con el motivo.</summary>
    public static JumpListFileContents Parse(ReadOnlySpan<byte> data)
    {
        var categories = new List<JumpListFileCategory>();
        int pos = 0;
        if (!ReadU32(data, ref pos, out uint version) || !ReadU32(data, ref pos, out uint count) || !ReadU32(data, ref pos, out _))
            return new(categories, false, "encabezado cortado");
        if (version != Version) return new(categories, false, $"versión {version}");
        if (count > MaxCategories) return new(categories, false, $"{count} categorías");

        for (uint c = 0; c < count; c++)
        {
            if (!ReadU32(data, ref pos, out uint type)) return new(categories, false, "categoría cortada");
            string name = "";
            int knownId = 0;
            var entries = new List<JumpListFileEntry>();
            switch (type)
            {
                case (uint)JumpListFileCategoryKind.Custom:
                    if (!ReadU16(data, ref pos, out ushort chars) || pos + chars * 2 > data.Length) return new(categories, false, "nombre cortado");
                    name = Encoding.Unicode.GetString(data.Slice(pos, chars * 2));
                    pos += chars * 2;
                    if (ReadEntries(data, ref pos, entries) is { } customProblem) return new(categories, false, customProblem);
                    break;
                case (uint)JumpListFileCategoryKind.Known:
                    if (!ReadU32(data, ref pos, out uint id)) return new(categories, false, "categoría conocida cortada");
                    knownId = unchecked((int)id);
                    break;
                case (uint)JumpListFileCategoryKind.Tasks:
                    if (ReadEntries(data, ref pos, entries) is { } tasksProblem) return new(categories, false, tasksProblem);
                    break;
                default:
                    return new(categories, false, $"tipo de categoría {type}");
            }
            if (!ReadU32(data, ref pos, out uint footer) || footer != CategoryFooter) return new(categories, false, "sin marca de fin de categoría");
            categories.Add(new JumpListFileCategory((JumpListFileCategoryKind)type, name, knownId, entries));
        }
        return new(categories, true, "");
    }

    // null = bien; si no, el motivo.
    private static string? ReadEntries(ReadOnlySpan<byte> data, ref int pos, List<JumpListFileEntry> entries)
    {
        if (!ReadU32(data, ref pos, out uint count)) return "cantidad de entradas cortada";
        if (count > MaxEntries) return $"{count} entradas";
        for (uint i = 0; i < count; i++)
        {
            if (pos + 16 > data.Length) return "CLSID cortado";
            var clsid = new Guid(data.Slice(pos, 16));
            pos += 16;
            if (clsid != ShellLinkClsid) return $"entrada con CLSID {clsid} (no se sabe medir)";
            int size = ShellLinkSize(data[pos..]);
            if (size <= 0) return "ShellLink inválido";
            entries.Add(new JumpListFileEntry(clsid, data.Slice(pos, size).ToArray()));
            pos += size;
        }
        return null;
    }

    // Banderas de MS-SHLLINK §2.1.1 que cambian el largo.
    private const uint HasLinkTargetIdList = 0x1, HasLinkInfo = 0x2, HasName = 0x4, HasRelativePath = 0x8, HasWorkingDir = 0x10,
        HasArguments = 0x20, HasIconLocation = 0x40, IsUnicode = 0x80;

    private const int ShellLinkHeaderSize = 0x4C;

    /// <summary>
    /// Largo en bytes de un ShellLink serializado (MS-SHLLINK) que empieza en <paramref name="data"/>[0]: encabezado de 0x4C bytes,
    /// LinkTargetIDList, LinkInfo, StringData y ExtraData hasta el bloque terminal (u32 &lt; 4). 0 si no es un ShellLink válido o
    /// está cortado.
    /// </summary>
    public static int ShellLinkSize(ReadOnlySpan<byte> data)
    {
        int pos = 0;
        if (!ReadU32(data, ref pos, out uint headerSize) || headerSize != ShellLinkHeaderSize || data.Length < ShellLinkHeaderSize) return 0;
        if (new Guid(data.Slice(4, 16)) != ShellLinkClsid) return 0;
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(data[0x14..]);
        pos = ShellLinkHeaderSize;

        if ((flags & HasLinkTargetIdList) != 0)
        {
            if (!ReadU16(data, ref pos, out ushort idListSize)) return 0;
            pos += idListSize;
        }
        if ((flags & HasLinkInfo) != 0)
        {
            int start = pos;
            if (!ReadU32(data, ref pos, out uint infoSize) || infoSize < 4) return 0;
            pos = start + (int)Math.Min(infoSize, int.MaxValue / 2);
        }
        int charSize = (flags & IsUnicode) != 0 ? 2 : 1;
        foreach (uint flag in (ReadOnlySpan<uint>)[HasName, HasRelativePath, HasWorkingDir, HasArguments, HasIconLocation])
        {
            if ((flags & flag) == 0) continue;
            if (!ReadU16(data, ref pos, out ushort chars)) return 0;
            pos += chars * charSize;
        }
        // ExtraData: bloques con su largo (incluido) hasta el terminal.
        while (true)
        {
            if (!ReadU32(data, ref pos, out uint blockSize)) return 0;
            if (blockSize < 4) return pos;
            pos += (int)Math.Min(blockSize, int.MaxValue / 2) - 4;
            if (pos > data.Length) return 0;
        }
    }

    private static bool ReadU32(ReadOnlySpan<byte> data, ref int pos, out uint value)
    {
        if (pos < 0 || pos + 4 > data.Length) { value = 0; return false; }
        value = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        return true;
    }

    private static bool ReadU16(ReadOnlySpan<byte> data, ref int pos, out ushort value)
    {
        if (pos < 0 || pos + 2 > data.Length) { value = 0; return false; }
        value = BinaryPrimitives.ReadUInt16LittleEndian(data[pos..]);
        pos += 2;
        return true;
    }
}
