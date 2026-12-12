using System.Globalization;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Las distribuciones de teclado instaladas y su descripción (T15b): <c>GetKeyboardLayoutList</c> para la lista, el idioma por el LANGID del HKL
/// (nombre nativo de .NET y abreviatura de Windows, <see cref="WindowsAbbreviation"/>) y el nombre y el KLID de la distribución del registro, <c>HKLM\SYSTEM\CurrentControlSet\Control\Keyboard Layouts\&lt;KLID&gt;</c>:
/// <c>Layout Display Name</c> (cadena indirecta, se resuelve con <c>SHLoadIndirectString</c>: sale en el idioma de Windows) y, si falta,
/// <c>Layout Text</c>. Los nombres no cambian mientras corre la app: se guardan por HKL.
/// <para>
/// HKL → KLID: la palabra baja es el LANGID del idioma de entrada y la alta, la baja del KLID de la distribución (HKL 0x080A2C0A = idioma
/// es-AR con la distribución 0000080A). Si la alta empieza en F (Dvorak, IME) lleva un <c>Layout Id</c> en lugar del KLID: se busca la clave que lo tiene.
/// </para>
/// </summary>
public static unsafe class KeyboardLayouts
{
    private const string KeyPath = @"SYSTEM\CurrentControlSet\Control\Keyboard Layouts";

    private static readonly Dictionary<long, InputLayout> s_cache = [];

    /// <summary>Lo instalado, en el orden de Windows. Vacío si falla.</summary>
    public static IReadOnlyList<InputLayout> Installed()
    {
        try
        {
            int count = PInvoke.GetKeyboardLayoutList(0, null);
            if (count <= 0) return [];
            var buffer = new HKL[count];
            int got;
            fixed (HKL* p = buffer) got = PInvoke.GetKeyboardLayoutList(count, p);
            var list = new List<InputLayout>(got);
            for (int i = 0; i < got; i++) list.Add(Describe(Normalize(buffer[i])));
            return list;
        }
        catch (Exception ex)
        {
            Log.Warn("idioma: no se pudo listar las distribuciones", ex);
            return [];
        }
    }

    /// <summary>El HKL como número sin signo extendido (el HKL es un puntero: en x64 puede venir extendido con 1s).</summary>
    internal static long Normalize(HKL hkl) => (long)((ulong)hkl.Value & 0xFFFFFFFFUL);

    public static long CurrentOf(nint hwnd)
    {
        uint thread = hwnd == 0 ? 0 : PInvoke.GetWindowThreadProcessId(new Windows.Win32.Foundation.HWND(hwnd), null);
        return Normalize(PInvoke.GetKeyboardLayout(thread));
    }

    public static InputLayout Describe(long hkl)
    {
        if (s_cache.TryGetValue(hkl, out InputLayout? cached)) return cached;
        int langId = (int)(hkl & 0xFFFF);
        CultureInfo? culture = Culture(langId);
        (string name, uint klid) = LayoutName(hkl);
        var layout = new InputLayout(hkl, culture?.NativeName ?? "", name, WindowsAbbreviation(culture), klid);
        s_cache[hkl] = layout;
        return layout;
    }

    private static CultureInfo? Culture(int langId)
    {
        try { return CultureInfo.GetCultureInfo(langId); }
        catch (Exception) { return null; } // LANGID sin cultura en .NET
    }

    /// <summary>
    /// La abreviatura con que Windows muestra el idioma en su indicador de entrada: <c>Windows.Globalization.Language.AbbreviatedName</c>
    /// (WinRT documentada; en 26300 da ESP para es-MX y es-AR, ENG para en-US, POR, FRA, DEU, CES, igual que el indicador). Vacía si falla.
    /// </summary>
    private static string WindowsAbbreviation(CultureInfo? culture)
    {
        if (culture is null || culture.Name.Length == 0) return "";
        try { return new Windows.Globalization.Language(culture.Name).AbbreviatedName ?? ""; }
        catch (Exception ex)
        {
            Log.Warn($"idioma: no se pudo leer la abreviatura de Windows de {culture.Name}", ex);
            return "";
        }
    }

    // El nombre de la distribución y su KLID (0 si no se encontró la clave).
    private static (string Name, uint Klid) LayoutName(long hkl)
    {
        try
        {
            using RegistryKey? root = Registry.LocalMachine.OpenSubKey(KeyPath);
            if (root is null) return ("", 0);
            string? klid = KeyName(root, hkl);
            if (klid is null) return ("", 0);
            uint klidValue = uint.TryParse(klid, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint parsed) ? parsed : 0;
            using RegistryKey? key = root.OpenSubKey(klid);
            if (key is null) return ("", klidValue);
            if (key.GetValue("Layout Display Name") is string indirect && Resolve(indirect) is { Length: > 0 } display) return (display, klidValue);
            return (key.GetValue("Layout Text") as string ?? "", klidValue);
        }
        catch (Exception ex)
        {
            Log.Warn("idioma: no se pudo leer el nombre de la distribución", ex);
            return ("", 0);
        }
    }

    private static string? KeyName(RegistryKey root, long hkl)
    {
        int high = (int)((hkl >> 16) & 0xFFFF);
        if ((high & 0xF000) != 0xF000) return high.ToString("X8", CultureInfo.InvariantCulture); // la palabra alta es la baja del KLID: 0000080A
        // 0xFxxx: la distribución lleva un "Layout Id" (Dvorak, IME...): se busca la clave que lo tiene.
        string id = (high & 0x0FFF).ToString("X4", CultureInfo.InvariantCulture);
        foreach (string name in root.GetSubKeyNames())
        {
            using RegistryKey? candidate = root.OpenSubKey(name);
            if (candidate?.GetValue("Layout Id") as string is { } layoutId && string.Equals(layoutId, id, StringComparison.OrdinalIgnoreCase)) return name;
        }
        return null;
    }

    // "@%SystemRoot%\system32\input.dll,-5000" → el texto del recurso; si no se puede, vacío.
    private static string Resolve(string text)
    {
        if (!text.StartsWith('@')) return text;
        const int Size = 256;
        char* buffer = stackalloc char[Size];
        fixed (char* source = text)
            if (PInvoke.SHLoadIndirectString(source, buffer, Size, null).Failed) return "";
        return new string(buffer);
    }
}
