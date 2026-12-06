using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Objeto COM mínimo hecho a mano para recibir callbacks de Core Audio (<c>IAudioEndpointVolumeCallback</c>, <c>IMMNotificationClient</c>):
/// CsWin32 sin marshaling no trae una forma de implementar interfaces de COM en C#, así que acá se arma la tabla virtual con
/// <c>[UnmanagedCallersOnly]</c> y un bloque de memoria nativa [tabla virtual | cuenta de referencias | GCHandle del dueño | IID].
/// Los métodos propios de cada interfaz los pone quien llama en su tabla (después de los tres de IUnknown, que son de acá).
/// Los callbacks llegan en hilos del sistema: el dueño solo debe encolar trabajo, nunca tocar COM ni esperar al hilo de UI.
/// </summary>
internal static unsafe class ManagedComObject
{
    private static readonly Guid IUnknownIid = new("00000000-0000-0000-C000-000000000046");

    [StructLayout(LayoutKind.Sequential)]
    private struct Instance
    {
        public void** Vtbl;
        public int Refs;
        public nint Handle;
        public Guid Iid;
    }

    /// <summary>
    /// Tabla virtual con IUnknown y <paramref name="methods"/> a continuación. Vive lo que el proceso (se arma una vez por interfaz).
    /// </summary>
    public static void** CreateVtable(params nint[] methods)
    {
        void** vtbl = (void**)NativeMemory.Alloc((nuint)((3 + methods.Length) * sizeof(void*)));
        vtbl[0] = (delegate* unmanaged[Stdcall]<Instance*, Guid*, void**, int>)&QueryInterface;
        vtbl[1] = (delegate* unmanaged[Stdcall]<Instance*, uint>)&AddRef;
        vtbl[2] = (delegate* unmanaged[Stdcall]<Instance*, uint>)&Release;
        for (int i = 0; i < methods.Length; i++) vtbl[3 + i] = (void*)methods[i];
        return vtbl;
    }

    /// <summary>Crea el objeto con una referencia (la de quien lo crea; se suelta con <see cref="Release"/> al dar de baja el registro).</summary>
    public static void* Create(void** vtbl, Guid iid, object owner)
    {
        Instance* instance = (Instance*)NativeMemory.Alloc((nuint)sizeof(Instance));
        instance->Vtbl = vtbl;
        instance->Refs = 1;
        instance->Handle = GCHandle.ToIntPtr(GCHandle.Alloc(owner));
        instance->Iid = iid;
        return instance;
    }

    /// <summary>Suelta la referencia de quien creó el objeto (el objeto se libera cuando también el sistema soltó la suya).</summary>
    public static void ReleaseOwnerReference(void* self) => ReleaseCore((Instance*)self);

    /// <summary>El dueño del objeto que recibió el callback (null si no es del tipo pedido).</summary>
    public static T? Owner<T>(void* self) where T : class => GCHandle.FromIntPtr(((Instance*)self)->Handle).Target as T;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int QueryInterface(Instance* self, Guid* riid, void** ppv)
    {
        if (ppv is null) return unchecked((int)0x80004003); // E_POINTER
        if (*riid == IUnknownIid || *riid == self->Iid)
        {
            Interlocked.Increment(ref self->Refs);
            *ppv = self;
            return 0;
        }
        *ppv = null;
        return unchecked((int)0x80004002); // E_NOINTERFACE
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint AddRef(Instance* self) => (uint)Interlocked.Increment(ref self->Refs);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Release(Instance* self) => ReleaseCore(self);

    private static uint ReleaseCore(Instance* self)
    {
        int refs = Interlocked.Decrement(ref self->Refs);
        if (refs == 0)
        {
            GCHandle.FromIntPtr(self->Handle).Free();
            NativeMemory.Free(self);
        }
        return (uint)refs;
    }
}
