using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Plan de energía (T15b). Lectura y cambio por powrprof (CsWin32): <c>PowerGetActiveScheme</c>, <c>PowerEnumerate</c> (ACCESS_SCHEME),
/// <c>PowerReadFriendlyName</c> y <c>PowerSetActiveScheme</c>. Aviso de cambio: <c>PowerSettingRegisterNotification</c> sobre
/// <c>GUID_ACTIVE_POWERSCHEME</c> con callback (<c>DEVICE_NOTIFY_CALLBACK</c>), registrado solo mientras hay un oyente y soltado al irse el
/// último; el callback llega en un hilo del sistema y solo pide una relectura en el de UI (<see cref="StatusWatcher{T}"/>).
/// </summary>
public sealed unsafe class PowerPlanWatcher : StatusWatcher<PowerPlanSnapshot>
{
    // Una sola instancia registrada a la vez (el callback es estático); quien se registra después reemplaza a la anterior.
    private static PowerPlanWatcher? s_current;

    private HPOWERNOTIFY _registration;

    public PowerPlanWatcher(Action<Action> post) : base(post) { }

    protected override PowerPlanSnapshot Fallback => PowerPlanSnapshot.None;

    protected override void OnStart()
    {
        s_current = this;
        DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS parameters = default;
        parameters.Callback = &Callback;
        void* handle = null;
        Guid setting = PInvoke.GUID_ACTIVE_POWERSCHEME;
        WIN32_ERROR result = PInvoke.PowerSettingRegisterNotification(&setting, REGISTER_NOTIFICATION_FLAGS.DEVICE_NOTIFY_CALLBACK,
            new HANDLE(&parameters), &handle);
        if (result != WIN32_ERROR.ERROR_SUCCESS)
        {
            Log.Warn($"plan de energía: PowerSettingRegisterNotification falló ({result}); sin avisos en vivo");
            return;
        }
        _registration = new HPOWERNOTIFY((nint)handle);
    }

    protected override void OnStop()
    {
        if (ReferenceEquals(s_current, this)) s_current = null;
        if (_registration.Value == 0) return;
        PInvoke.PowerSettingUnregisterNotification(_registration);
        _registration = default;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Callback(void* context, uint type, void* setting)
    {
        try { s_current?.RequestRefresh(); }
        catch (Exception ex) { Log.Error("plan de energía: error en el callback", ex); }
        return 0;
    }

    protected override PowerPlanSnapshot Read()
    {
        Guid? active = ActiveId();
        return active is null ? PowerPlanSnapshot.None : new PowerPlanSnapshot(active.Value, FriendlyName(active.Value) ?? "");
    }

    /// <summary>Los esquemas de energía instalados, por nombre. Lectura de una vez (se pide al abrir el panel).</summary>
    public IReadOnlyList<PowerPlan> ListPlans()
    {
        var plans = new List<PowerPlan>();
        for (uint index = 0; index < 64; index++)
        {
            Guid id;
            uint size = (uint)sizeof(Guid);
            if (PInvoke.PowerEnumerate(default, null, null, POWER_DATA_ACCESSOR.ACCESS_SCHEME, index, (byte*)&id, &size) != WIN32_ERROR.ERROR_SUCCESS) break;
            if (FriendlyName(id) is { } name) plans.Add(new PowerPlan(id, name));
        }
        return PowerPlanText.Arrange(plans);
    }

    /// <summary>Activa <paramref name="id"/>. false si Windows lo rechazó (queda en el log). El aviso de cambio llega solo.</summary>
    public bool SetActive(Guid id)
    {
        WIN32_ERROR result = PInvoke.PowerSetActiveScheme(default, &id);
        if (result == WIN32_ERROR.ERROR_SUCCESS) return true;
        Log.Warn($"plan de energía: PowerSetActiveScheme falló ({result})");
        return false;
    }

    private static Guid? ActiveId()
    {
        Guid* active = null;
        if (PInvoke.PowerGetActiveScheme(default, &active) != WIN32_ERROR.ERROR_SUCCESS || active is null) return null;
        try { return *active; }
        finally { PInvoke.LocalFree(new HLOCAL(active)); }
    }

    private static string? FriendlyName(Guid id)
    {
        uint size = 0;
        if (PInvoke.PowerReadFriendlyName(default, &id, null, null, null, &size) != WIN32_ERROR.ERROR_SUCCESS || size < 2) return null;
        byte[] buffer = new byte[size];
        fixed (byte* p = buffer)
        {
            if (PInvoke.PowerReadFriendlyName(default, &id, null, null, p, &size) != WIN32_ERROR.ERROR_SUCCESS) return null;
            string name = Marshal.PtrToStringUni((nint)p) ?? "";
            return name.Length == 0 ? null : name;
        }
    }
}
