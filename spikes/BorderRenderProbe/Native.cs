// Spike T2b (descartable). P/Invoke a mano: el spike no usa CsWin32.
using System.Runtime.InteropServices;

namespace BorderRenderProbe;

internal static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int L, R, T, B; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy { public int AccentState; public int AccentFlags; public uint GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttribData { public int Attribute; public void* Data; public int SizeOfData; }

    [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttribData data);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern int SetWindowRgn(nint hwnd, nint rgn, bool redraw);
    [DllImport("user32.dll")] public static extern nint WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(nint hwnd, char* buf, int max);
    [DllImport("user32.dll")] public static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint hwnd, int idx);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint hwnd, int idx, nint val);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint hwnd, int msg, nint wp, nint lp);
    [DllImport("user32.dll")] public static extern nint SendMessageW(nint hwnd, int msg, nint wp, nint lp);

    [DllImport("gdi32.dll")] public static extern nint CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);
    [DllImport("gdi32.dll")] public static extern nint CreateRectRgn(int x1, int y1, int x2, int y2);
    [DllImport("gdi32.dll")] public static extern int CombineRgn(nint dst, nint a, nint b, int mode);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] public static extern bool BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] public static extern int GetDIBits(nint dc, nint bmp, uint start, uint lines, void* bits, BITMAPINFOHEADER* bi, uint usage);

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint hwnd, int attr, void* val, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(nint hwnd, ref MARGINS m);

    [DllImport("kernel32.dll")] public static extern bool QueryProcessCycleTime(nint process, out ulong cycles);
    [DllImport("kernel32.dll")] public static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(nint h);

    [StructLayout(LayoutKind.Sequential)]
    public struct DispatcherQueueOptions { public int dwSize; public int threadType; public int apartmentType; }
    [DllImport("CoreMessaging.dll")] public static extern int CreateDispatcherQueueController(DispatcherQueueOptions opts, out nint controller);

    public const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1;
    public static readonly nint HWND_TOPMOST = -1;
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;

    public static void SetDwmInt(nint hwnd, int attr, int value) => DwmSetWindowAttribute(hwnd, attr, &value, sizeof(int));

    public static int SetAccent(nint hwnd, int state, uint gradientAbgr)
    {
        var p = new AccentPolicy { AccentState = state, AccentFlags = state == 4 || state == 3 ? 2 : 0, GradientColor = gradientAbgr };
        var d = new WindowCompositionAttribData { Attribute = 19, Data = &p, SizeOfData = sizeof(AccentPolicy) };
        return SetWindowCompositionAttribute(hwnd, ref d);
    }

    public static string ClassName(nint hwnd)
    {
        char* buf = stackalloc char[256];
        int n = GetClassName(hwnd, buf, 256);
        return new string(buf, 0, n);
    }

    public static ulong SelfCycles() { QueryProcessCycleTime(GetCurrentProcess(), out var c); return c; }

    /// <summary>Copia un rect de la pantalla (BitBlt SRCCOPY|CAPTUREBLT) a BGRA.</summary>
    public static int[] CaptureScreen(int x, int y, int w, int h)
    {
        nint screen = GetDC(0);
        nint mem = CreateCompatibleDC(screen);
        nint bmp = CreateCompatibleBitmap(screen, w, h);
        nint old = SelectObject(mem, bmp);
        BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020 | 0x40000000);
        SelectObject(mem, old);
        var px = new int[w * h];
        var bi = new BITMAPINFOHEADER { biSize = sizeof(BITMAPINFOHEADER), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        fixed (int* p = px) GetDIBits(mem, bmp, 0, (uint)h, p, &bi, 0);
        DeleteObject(bmp); DeleteDC(mem); ReleaseDC(0, screen);
        for (int i = 0; i < px.Length; i++) px[i] |= unchecked((int)0xFF000000);
        return px;
    }

    // ICompositorDesktopInterop::CreateDesktopWindowTarget (slot 3).
    public static nint CreateDesktopWindowTarget(nint compositorUnknown, nint hwnd, bool topmost)
    {
        var iid = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(compositorUnknown, in iid, out nint interop));
        nint target;
        var fn = (delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)(*(*(void***)interop + 3));
        int hr = fn(interop, hwnd, topmost ? 1 : 0, &target);
        Marshal.Release(interop);
        Marshal.ThrowExceptionForHR(hr);
        return target;
    }
}
