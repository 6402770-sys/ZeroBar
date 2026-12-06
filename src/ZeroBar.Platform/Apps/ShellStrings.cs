// Origen: ZeroStart/src/ZeroStart.Platform/Shell/ShellStrings.cs
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace ZeroBar.Platform.Apps;

/// <summary>Lectura de strings del shell con liberación de la memoria COM.</summary>
internal static unsafe class ShellStrings
{
    public static string? DisplayName(IShellItem* item, SIGDN kind)
    {
        PWSTR p = default;
        try
        {
            item->GetDisplayName(kind, &p);
            return p.Value is null ? null : p.ToString();
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally { if (p.Value is not null) PInvoke.CoTaskMemFree(p.Value); }
    }

    public static string? Property(IShellItem2* item, in PROPERTYKEY key)
    {
        PWSTR p = default;
        try
        {
            fixed (PROPERTYKEY* k = &key) item->GetString(k, &p);
            return p.Value is null ? null : p.ToString();
        }
        catch (System.Runtime.InteropServices.COMException) { return null; }
        finally { if (p.Value is not null) PInvoke.CoTaskMemFree(p.Value); }
    }
}
