using Windows.Win32;
using Windows.Win32.System.Com;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>Lo que devolvió leer el perfil de "No molestar": <see cref="Profile"/> o, si falló, <see cref="Failure"/> (motivo para el log).</summary>
internal sealed record QuietHoursReading(string? Profile, string? Failure)
{
    public bool Ok => Failure is null && Profile is not null;
}

/// <summary>
/// Cambia el perfil de "No molestar" de Windows 11. La API pública (<c>ToastNotificationManager</c>) solo lee y avisa; para escribir hay que usar
/// <c>IQuietHoursSettings</c>, la interfaz COM no documentada del servicio <c>WpnUserService</c> (la que usa Configuración). Es la CUARTA excepción
/// a "P/Invoke solo con CsWin32" (ver CLAUDE.md): la interfaz no está en los metadatos, así que se crea el objeto con <c>CoCreateInstance</c> de
/// CsWin32 y se llaman dos métodos por su tabla virtual, como <see cref="PolicyConfig"/>. Verificada en 26300 (ver docs/SPIKE-donotdisturb.md);
/// al ser interna puede cambiar: quien llama prueba con <see cref="ReadAsync"/> (<c>S_OK</c> y un id de perfil conocido) y, si falla, queda en
/// solo lectura y abre Configuración.
/// Todo corre en un hilo COM propio (<see cref="ComThread"/>, el mismo modelo que <see cref="VirtualDesktopManager"/>) con plazo de
/// <see cref="CallTimeout"/>; el objeto se crea y se suelta en cada llamada (son clics y avisos, no hay nada que mantener vivo).
/// </summary>
internal sealed unsafe class QuietHours : IDisposable
{
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private static readonly Guid ClsidQuietHoursSettings = new("F53321FA-34F8-4B7F-B9A3-361877CB94CF");
    private static readonly Guid IidQuietHoursSettings = new("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F");

    // Tabla virtual de IQuietHoursSettings: IUnknown (0-2), get_UserSelectedProfile (3), put_UserSelectedProfile (4).
    private const int ReleaseSlot = 2, GetProfileSlot = 3, PutProfileSlot = 4;

    private ComThread? _thread;

    /// <summary>El perfil que eligió el usuario (no el efectivo: una regla automática no lo cambia). Sirve de prueba de la interfaz.</summary>
    public Task<QuietHoursReading> ReadAsync() =>
        RunAsync("leer el perfil", ReadNow, new QuietHoursReading(null, "plazo vencido"), new QuietHoursReading(null, "excepción"));

    /// <summary>Elige el perfil <paramref name="profile"/> (un id de <see cref="QuietHoursProfiles"/>). false si falló o venció el plazo.</summary>
    public Task<bool> SetAsync(string profile) => RunAsync("cambiar el perfil", () => SetNow(profile), false, false);

    public void Dispose()
    {
        _thread?.Complete();
        _thread = null;
    }

    private Task<T> RunAsync<T>(string what, Func<T> work, T timedOut, T failed) =>
        (_thread ??= new ComThread("ZeroBar.QuietHours", "no molestar", "el servicio de notificaciones", () => { }))
            .RunAsync(what, work, timedOut, failed, CallTimeout);

    // ---- Hilo COM ----

    private static QuietHoursReading ReadNow()
    {
        void* settings = Create(out int hr);
        if (settings is null) return new QuietHoursReading(null, $"CoCreateInstance 0x{hr:X8}");
        try
        {
            char* text = null;
            hr = ((delegate* unmanaged[Stdcall]<void*, char**, int>)Slot(settings, GetProfileSlot))(settings, &text);
            if (hr < 0) return new QuietHoursReading(null, $"get_UserSelectedProfile 0x{hr:X8}");
            string? profile = text is null ? null : new string(text);
            PInvoke.CoTaskMemFree(text);
            return QuietHoursProfiles.IsValid(profile)
                ? new QuietHoursReading(profile, null)
                : new QuietHoursReading(null, $"perfil inesperado '{profile}'");
        }
        finally
        {
            Release(settings);
        }
    }

    private static bool SetNow(string profile)
    {
        void* settings = Create(out int hr);
        if (settings is null)
        {
            Log.Warn($"no molestar: CoCreateInstance devolvió 0x{hr:X8}");
            return false;
        }
        try
        {
            fixed (char* id = profile) // terminado en NUL
                hr = ((delegate* unmanaged[Stdcall]<void*, char*, int>)Slot(settings, PutProfileSlot))(settings, id);
            if (hr < 0) Log.Warn($"no molestar: put_UserSelectedProfile devolvió 0x{hr:X8}");
            return hr >= 0;
        }
        finally
        {
            Release(settings);
        }
    }

    private static void* Create(out int hr)
    {
        Guid clsid = ClsidQuietHoursSettings, iid = IidQuietHoursSettings;
        void* settings = null;
        hr = PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_LOCAL_SERVER, &iid, &settings).Value;
        return hr < 0 ? null : settings;
    }

    private static void* Slot(void* obj, int slot) => (*(void***)obj)[slot];

    private static void Release(void* obj) => ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, ReleaseSlot))(obj);
}
