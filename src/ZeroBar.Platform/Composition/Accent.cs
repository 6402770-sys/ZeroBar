using System.Runtime.InteropServices;

namespace ZeroBar.Platform.Composition;

/// <summary>
/// <c>ACCENT_ENABLE_HOSTBACKDROP</c> sobre una ventana, con <c>SetWindowCompositionAttribute</c>.
/// <para>
/// <b>Única excepción a "P/Invoke solo con CsWin32"</b> (CLAUDE.md): esa función de user32 no está documentada y por eso no figura
/// en los metadatos de Win32 que usa CsWin32, así que no se puede generar. Se declara a mano con <c>LibraryImport</c>, solo ella y
/// sus dos estructuras, y nada más en el proyecto usa este archivo salvo <see cref="BackdropCompositor"/>.
/// </para>
/// <para>
/// Hace falta porque el <c>HostBackdropBrush</c> de Windows.UI.Composition en una ventana Win32 pinta negro si la ventana no tiene
/// este interruptor encendido (docs/SPIKE-render.md §Hallazgos que deciden). Es el mismo truco que usan Windows Terminal y otros;
/// la forma y el radio los da el clip de composición, no el acento. Si una build futura lo rompe, el Acrílico se vería negro:
/// <see cref="EnableHostBackdrop"/> devuelve false si la llamada falla, pero no hay forma de leer si surtió efecto.
/// </para>
/// </summary>
internal static unsafe partial class Accent
{
    private const int WcaAccentPolicy = 19;       // WCA_ACCENT_POLICY
    private const int AccentEnableHostBackdrop = 5; // ACCENT_ENABLE_HOSTBACKDROP

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public AccentPolicy* Data;
        public int SizeOfData;
    }

    [LibraryImport("user32.dll", EntryPoint = "SetWindowCompositionAttribute")]
    private static partial int SetWindowCompositionAttribute(nint hwnd, ref WindowCompositionAttributeData data);

    /// <summary>Enciende el backdrop del host en la ventana. False si la llamada falló.</summary>
    public static bool EnableHostBackdrop(nint hwnd)
    {
        var policy = new AccentPolicy { AccentState = AccentEnableHostBackdrop };
        var data = new WindowCompositionAttributeData { Attribute = WcaAccentPolicy, Data = &policy, SizeOfData = sizeof(AccentPolicy) };
        return SetWindowCompositionAttribute(hwnd, ref data) != 0;
    }
}
