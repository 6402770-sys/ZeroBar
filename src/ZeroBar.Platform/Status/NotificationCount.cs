using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Notificaciones (T17d): cuántas hay en el centro de Windows y cuántas son nuevas, por WNF (ver docs/SPIKE-notifications.md):
/// <c>WNF_SHEL_NOTIFICATION_TOTAL</c> (<c>0x0D83063EA3B8D035</c>, el total) y <c>WNF_SHEL_NOTIFICATIONS</c> (<c>0x0D83063EA3BC1035</c>, nuevas
/// sin ver). Cada estado es un <c>uint</c> de 4 bytes: se lee con <c>NtQueryWnfStateData</c> y el sistema avisa de cada cambio con
/// <c>RtlSubscribeWnfStateChangeNotification</c> (unos 10 ms después, sin polling).
/// <para>
/// <b>5.ª excepción a "P/Invoke solo con CsWin32"</b> (CLAUDE.md): esas tres funciones de <c>ntdll</c> no están en los metadatos de CsWin32;
/// se declaran con <c>[LibraryImport]</c> como en <c>Composition/Accent.cs</c>. Solo se leen y escuchan esos dos estados: nunca
/// <c>NtUpdateWnfStateData</c>. Verificado en 26300; si algo falla, <see cref="NotificationSnapshot.Available"/> es false (una línea en el log) y
/// el widget queda como botón sin número.
/// </para>
/// <para>
/// Como los otros vigilantes (<see cref="StatusWatcher{T}"/>), solo se suscribe mientras hay oyentes. El callback llega en un hilo del pool del
/// sistema y solo pide una relectura en el hilo de UI (<c>post</c>, agrupada). El callback es un puntero a un método estático
/// <c>[UnmanagedCallersOnly]</c> (no hay delegado que mantener vivo) y encuentra a su vigilante por un id numérico en una tabla: al detenerse
/// se saca de la tabla antes de desuscribir, así un aviso en vuelo no toca nada liberado.
/// </para>
/// </summary>
public sealed unsafe partial class NotificationCountWatcher : StatusWatcher<NotificationSnapshot>
{
    private const ulong WnfTotal = 0x0D83063EA3B8D035, WnfUnseen = 0x0D83063EA3BC1035;

    private static readonly ConcurrentDictionary<nint, NotificationCountWatcher> Instances = new();
    private static long s_nextId;

    private nint _id;
    private nint _subTotal, _subUnseen;
    private bool _subscribeFailed, _warned;

    public NotificationCountWatcher(Action<Action> post) : base(post) { }

    protected override NotificationSnapshot Fallback => NotificationSnapshot.Unavailable;

    protected override void OnStart()
    {
        _subscribeFailed = false;
        _id = (nint)Interlocked.Increment(ref s_nextId);
        Instances[_id] = this;
        try
        {
            _subTotal = Subscribe(WnfTotal);
            _subUnseen = Subscribe(WnfUnseen);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            _subscribeFailed = true;
            Warn("ntdll no exporta las funciones de WNF", ex);
        }
        if (_subTotal == 0 || _subUnseen == 0) _subscribeFailed = true;
    }

    protected override void OnStop()
    {
        Instances.TryRemove(_id, out _); // primero: un aviso en vuelo ya no encuentra al vigilante
        nint total = _subTotal, unseen = _subUnseen;
        _subTotal = _subUnseen = 0;
        if (total != 0) Unsubscribe(total);
        if (unseen != 0) Unsubscribe(unseen);
    }

    protected override NotificationSnapshot Read()
    {
        if (_subscribeFailed) return NotificationSnapshot.Unavailable;
        try
        {
            if (!TryQuery(WnfTotal, out uint total)) return NotificationSnapshot.Unavailable;
            if (!TryQuery(WnfUnseen, out uint unseen)) return NotificationSnapshot.Unavailable;
            return new NotificationSnapshot(true, (int)Math.Min(total, int.MaxValue), (int)Math.Min(unseen, int.MaxValue));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Warn("ntdll no exporta las funciones de WNF", ex);
            return NotificationSnapshot.Unavailable;
        }
    }

    private bool TryQuery(ulong state, out uint value) => TryQuery(state, out value, out _);

    private bool TryQuery(ulong state, out uint value, out uint changeStamp)
    {
        value = 0;
        uint size = sizeof(uint);
        uint buffer = 0;
        int status = NtQueryWnfStateData(ref state, 0, 0, out changeStamp, (byte*)&buffer, ref size);
        if (status != 0 || (size != 0 && size < sizeof(uint))) // 0 bytes = estado sin datos todavía: vale 0
        {
            Warn($"NtQueryWnfStateData({state:X16}) devolvió 0x{status:X8} con {size} bytes");
            return false;
        }
        value = buffer;
        return true;
    }

    private nint Subscribe(ulong state)
    {
        // El sello del estado actual: así el sistema solo avisa de lo que cambie después (si la lectura falla queda en 0 y avisa del próximo cambio).
        if (!TryQuery(state, out _, out uint stamp)) stamp = 0;
        int status = RtlSubscribeWnfStateChangeNotification(out nint subscription, state, stamp, &OnWnfChanged, _id, 0, 0, 0);
        if (status != 0)
        {
            Warn($"RtlSubscribeWnfStateChangeNotification({state:X16}) devolvió 0x{status:X8}");
            return 0;
        }
        return subscription;
    }

    private static void Unsubscribe(nint subscription)
    {
        try { RtlUnsubscribeWnfStateChangeNotification(subscription); }
        catch (Exception ex) { Log.Warn("notificaciones: falló al desuscribir de WNF", ex); }
    }

    private void Warn(string message, Exception? ex = null)
    {
        if (_warned) return;
        _warned = true;
        Log.Warn($"notificaciones: {message}; el widget queda sin número", ex);
    }

    /// <summary>El callback de WNF: cualquier hilo del pool del sistema. No puede lanzar (un escape tumbaría el proceso).</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int OnWnfChanged(ulong name, uint changeStamp, nint typeId, nint context, byte* buffer, uint size)
    {
        try
        {
            if (Instances.TryGetValue(context, out NotificationCountWatcher? watcher)) watcher.RequestRefresh();
        }
        catch
        {
            // sin nada que hacer: el próximo aviso o la próxima lectura lo corrige
        }
        return 0;
    }

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryWnfStateData(ref ulong stateName, nint typeId, nint explicitScope, out uint changeStamp, byte* buffer, ref uint bufferSize);

    [LibraryImport("ntdll.dll")]
    private static partial int RtlSubscribeWnfStateChangeNotification(out nint subscription, ulong stateName, uint changeStamp,
        delegate* unmanaged[Stdcall]<ulong, uint, nint, nint, byte*, uint, int> callback, nint callbackContext, nint typeId, uint serializationGroup, uint flags);

    [LibraryImport("ntdll.dll")]
    private static partial int RtlUnsubscribeWnfStateChangeNotification(nint subscription);
}
