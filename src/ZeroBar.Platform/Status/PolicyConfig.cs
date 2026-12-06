using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.Audio;
using Windows.Win32.System.Com;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Cambia el dispositivo de salida predeterminado de Windows. Core Audio no tiene una API pública para eso: se usa
/// <c>IPolicyConfig</c> (interfaz COM no documentada, la que usan SoundSwitch y EarTrumpet). Es la SEGUNDA excepción a "P/Invoke solo
/// con CsWin32" (la otra es <c>SetWindowCompositionAttribute</c>): la interfaz no está en los metadatos de CsWin32, así que se crea el
/// objeto con <c>CoCreateInstance</c> (CsWin32) y se llama el único método que hace falta por su tabla virtual. Al ser no documentada
/// puede cambiar en una versión futura de Windows: quien llama debe tener un plan B (<see cref="AudioEndpointWatcher.SetDefaultOutput"/>
/// abre Configuración de sonido si esto falla).
/// </summary>
internal static unsafe class PolicyConfig
{
    private static readonly Guid ClsidPolicyConfigClient = new("870af99c-171d-4f9e-af0d-e63df40c2bc9");
    private static readonly Guid IidPolicyConfig = new("f8679f50-850a-41cf-9c72-430f290290c8");

    // Tabla virtual de IPolicyConfig: IUnknown (0-2), GetMixFormat, GetDeviceFormat, ResetDeviceFormat, SetDeviceFormat,
    // GetProcessingPeriod, SetProcessingPeriod, GetShareMode, SetShareMode, GetPropertyValue, SetPropertyValue (3-12),
    // SetDefaultEndpoint (13), SetEndpointVisibility (14).
    private const int ReleaseSlot = 2, SetDefaultEndpointSlot = 13;

    /// <summary>
    /// Pone <paramref name="deviceId"/> como predeterminado en los tres roles (consola, multimedia y comunicaciones). Hilo de UI (COM).
    /// Lanza si no se puede crear el objeto o si algún rol devuelve un HRESULT de error (un rol que falló después de otro que anduvo
    /// deja el cambio a medias: el que llama lo trata como fallo).
    /// </summary>
    public static void SetDefaultEndpoint(string deviceId)
    {
        Guid clsid = ClsidPolicyConfigClient, iid = IidPolicyConfig;
        void* policy = null;
        PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_ALL, &iid, &policy).ThrowOnFailure();
        try
        {
            void** vtbl = *(void***)policy;
            var setDefault = (delegate* unmanaged[Stdcall]<void*, char*, ERole, HRESULT>)vtbl[SetDefaultEndpointSlot];
            fixed (char* id = deviceId) // terminado en NUL
            {
                foreach (ERole role in new[] { ERole.eConsole, ERole.eMultimedia, ERole.eCommunications })
                    setDefault(policy, id, role).ThrowOnFailure();
            }
        }
        finally
        {
            ((delegate* unmanaged[Stdcall]<void*, uint>)(*(void***)policy)[ReleaseSlot])(policy);
        }
    }
}
