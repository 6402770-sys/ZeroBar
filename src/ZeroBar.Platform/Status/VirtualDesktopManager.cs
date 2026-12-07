using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.WinRT;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// Distribución de la tabla virtual de <c>IVirtualDesktopManagerInternal</c> (interfaz interna del Explorador, no documentada) para una familia
/// de builds. Los IID y el orden de los métodos cambiaron entre versiones de Windows 11 (y el mismo IID 53F5CA0B tiene dos distribuciones: 24H2
/// insertó <c>SwitchDesktopAndMoveForegroundView</c> después de <c>SwitchDesktop</c>), así que cada entrada vale solo para su rango de builds.
/// Los números son posiciones en la tabla virtual (0-2 = IUnknown). Fuente: proyectos de código abierto que documentan la interfaz (solo los
/// datos de la interfaz).
/// </summary>
internal sealed record VirtualDesktopComLayout(string Name, int MinBuild, int MaxBuild, Guid ManagerIid, Guid DesktopIid,
    int GetCount, int GetCurrentDesktop, int GetDesktops, int SwitchDesktop, int CreateDesktop, int RemoveDesktop, int FindDesktop, int SetDesktopName)
{
    /// <summary><c>IVirtualDesktop</c>: IsViewVisible (3), GetId (4), GetName (5, HSTRING), GetWallpaperPath (6).</summary>
    public const int DesktopGetId = 4;

    private static readonly Guid IidManager24H2 = new("53F5CA0B-158F-4124-900C-057158060B27");
    private static readonly Guid IidManager22H2 = new("A3175F2D-239C-4BD2-8AA0-EEBA8B0B138E");
    private static readonly Guid IidDesktop = new("3F07F4BE-B107-441A-AF0F-39D82529072C");

    /// <summary>En orden de prueba. Ver el comentario de cada entrada: solo la primera se verificó en esta máquina.</summary>
    public static IReadOnlyList<VirtualDesktopComLayout> Known { get; } =
    [
        // 24H2 y siguientes. VERIFICADO en 26300 (2026-12-07): QueryService da la interfaz; las cadenas de formato del proxy (ActXPrxy.dll)
        // dan 25 métodos con la cantidad de parámetros esperada en cada posición; y una prueba descartable creó, cambió, renombró y eliminó
        // un escritorio con estas posiciones. Sin tope de build: una versión futura que cambie la tabla sin cambiar el IID rompería esto
        // (la verificación de solo lectura de la prueba no lo detecta: las posiciones 3, 6 y 7 son iguales en las dos distribuciones).
        new("24H2+", 26100, int.MaxValue, IidManager24H2, IidDesktop,
            GetCount: 3, GetCurrentDesktop: 6, GetDesktops: 7, SwitchDesktop: 9, CreateDesktop: 11, RemoveDesktop: 13, FindDesktop: 14, SetDesktopName: 16),
        // 23H2 desde 22631.3085 (mismo IID, sin SwitchDesktopAndMoveForegroundView). Según las fuentes; NO verificado aquí.
        new("23H2", 22621, 26099, IidManager24H2, IidDesktop,
            GetCount: 3, GetCurrentDesktop: 6, GetDesktops: 7, SwitchDesktop: 9, CreateDesktop: 10, RemoveDesktop: 12, FindDesktop: 13, SetDesktopName: 15),
        // 22H2 desde 22621.2215 hasta antes de 22631.3085. Según las fuentes; NO verificado aquí.
        new("22H2", 22621, 26099, IidManager22H2, IidDesktop,
            GetCount: 3, GetCurrentDesktop: 6, GetDesktops: 7, SwitchDesktop: 9, CreateDesktop: 10, RemoveDesktop: 12, FindDesktop: 13, SetDesktopName: 15),
    ];

    public static IEnumerable<VirtualDesktopComLayout> For(int build) => Known.Where(l => build >= l.MinBuild && build <= l.MaxBuild);
}

/// <summary>
/// Acciones sobre los escritorios virtuales por la API interna del Explorador (<c>IVirtualDesktopManagerInternal</c>, del servicio
/// <c>CLSID_VirtualDesktopManagerInternal</c> del <c>ImmersiveShell</c>). Es la TERCERA excepción a "P/Invoke solo con CsWin32" (ver CLAUDE.md): la
/// interfaz no está en los metadatos, así que el objeto se crea con <c>CoCreateInstance</c> de CsWin32 y los métodos se llaman por su tabla
/// virtual (<see cref="VirtualDesktopComLayout"/>), como <see cref="PolicyConfig"/>.
/// <list type="bullet">
/// <item>Todo lo COM corre en un hilo STA propio que vive mientras haya instancia (los proxies son de ese hilo); cada llamada tiene un
/// plazo de <see cref="CallTimeout"/>: un Explorador colgado no congela la barra (la llamada se da por fallida y las siguientes se omiten
/// hasta que la colgada vuelva).</item>
/// <item><see cref="ProbeAsync"/> elige la distribución por build, pide la interfaz y verifica con llamadas de solo lectura (cantidad, ids y
/// actual) contra el registro. Si algo falla, quien llama queda en solo lectura.</item>
/// <item>Si el Explorador se reinició (proxy desconectado), la acción vuelve a probar y reintenta una vez.</item>
/// </list>
/// </summary>
internal sealed class VirtualDesktopManager : IDisposable
{
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private static readonly Guid ClsidImmersiveShell = new("C2F03A33-21F5-47FA-B4BB-156362A2F239");
    private static readonly Guid SidVirtualDesktopManagerInternal = new("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B");
    private static readonly Guid IidServiceProvider = new("6D5140C1-7436-11CE-8034-00AA006009FA");

    // IUnknown, IServiceProvider.QueryService, IObjectArray.GetCount/GetAt.
    private const int QueryInterfaceSlot = 0, ReleaseSlot = 2, QueryServiceSlot = 3, ArrayGetCountSlot = 3, ArrayGetAtSlot = 4;

    private readonly int _build;
    private readonly Func<VirtualDesktopRegistryState> _registry;
    private ComThread? _thread;
    private int _hung;

    // Solo del hilo STA.
    private unsafe void* _shell, _manager;
    private VirtualDesktopComLayout? _layout;

    /// <param name="registry">Lee el estado del registro (se llama desde el hilo STA).</param>
    public VirtualDesktopManager(int build, Func<VirtualDesktopRegistryState> registry)
    {
        _build = build;
        _registry = registry;
    }

    /// <summary>La distribución en uso tras una prueba que anduvo (para el log).</summary>
    public string? LayoutName { get; private set; }

    public Task<VirtualDesktopProbeFailure> ProbeAsync() =>
        RunAsync("la prueba", Probe, VirtualDesktopProbeFailure.TimedOut, VirtualDesktopProbeFailure.CallFailed);

    public unsafe Task<bool> SwitchAsync(Guid id) => ActAsync("cambiar de escritorio", () =>
    {
        void* desktop = Find(id);
        try { Check(((delegate* unmanaged[Stdcall]<void*, void*, int>)Slot(_manager, _layout!.SwitchDesktop))(_manager, desktop), "SwitchDesktop"); }
        finally { Release(desktop); }
    });

    public unsafe Task<bool> CreateAsync() => ActAsync("crear un escritorio", () =>
    {
        void* created = null;
        Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_manager, _layout!.CreateDesktop))(_manager, &created), "CreateDesktop");
        Release(created);
    });

    /// <summary>Elimina el escritorio <paramref name="id"/>; sus ventanas pasan al vecino (<see cref="VirtualDesktopRules.RemoveFallbackIndex"/>).</summary>
    public unsafe Task<bool> RemoveAsync(Guid id) => ActAsync("eliminar un escritorio", () =>
    {
        List<nint> desktops = Desktops();
        try
        {
            int index = -1;
            for (int i = 0; i < desktops.Count && index < 0; i++)
                if (IdOf((void*)desktops[i]) == id) index = i;
            int fallback = VirtualDesktopRules.RemoveFallbackIndex(index, desktops.Count);
            if (fallback < 0) throw new InvalidOperationException($"no se puede eliminar {id} (índice {index} de {desktops.Count})");
            Check(((delegate* unmanaged[Stdcall]<void*, void*, void*, int>)Slot(_manager, _layout!.RemoveDesktop))(_manager, (void*)desktops[index], (void*)desktops[fallback]), "RemoveDesktop");
        }
        finally
        {
            foreach (nint d in desktops) Release((void*)d);
        }
    });

    /// <summary>Renombra <paramref name="id"/> (<see cref="Guid.Empty"/> = el actual: con un solo escritorio el registro no da su id). Vacío = nombre por defecto.</summary>
    public unsafe Task<bool> RenameAsync(Guid id, string name) => ActAsync("renombrar un escritorio", () =>
    {
        void* desktop = id == Guid.Empty ? Current() : Find(id);
        HSTRING text = default;
        try
        {
            fixed (char* chars = name)
                Check(PInvoke.WindowsCreateString(chars, (uint)name.Length, &text), "WindowsCreateString");
            Check(((delegate* unmanaged[Stdcall]<void*, void*, HSTRING, int>)Slot(_manager, _layout!.SetDesktopName))(_manager, desktop, text), "SetDesktopName");
        }
        finally
        {
            if (text != default) PInvoke.WindowsDeleteString(text);
            Release(desktop);
        }
    });

    public void Dispose()
    {
        _thread?.Complete(); // el hilo suelta los objetos COM al salir; no se lo espera (puede estar colgado en el Explorador)
        _thread = null;
    }

    // ---- Hilo y plazos ----

    private Task<bool> ActAsync(string what, Action action) => RunAsync(what, () =>
    {
        try
        {
            EnsureAcquired();
            action();
        }
        catch (ComCallException ex) when (IsDisconnected(ex.HResult))
        {
            // El Explorador se reinició: los proxies murieron. Se vuelve a probar (con verificación) y se reintenta una vez.
            Log.Info($"escritorios: el Explorador se desconectó (0x{ex.HResult:X8}); se vuelve a tomar la API");
            ReleaseAll();
            EnsureAcquired();
            action();
        }
        return true;
    }, false, false);

    private async Task<T> RunAsync<T>(string what, Func<T> work, T timedOut, T failed)
    {
        if (Volatile.Read(ref _hung) != 0)
        {
            Log.Warn($"escritorios: {what}: se omite, el Explorador sigue sin responder a la llamada anterior");
            return timedOut;
        }
        ComThread thread = _thread ??= new ComThread(ReleaseAll);
        Task<T> task = thread.Run(work);
        try
        {
            return await task.WaitAsync(CallTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Interlocked.Exchange(ref _hung, 1);
            _ = task.ContinueWith(_ => Volatile.Write(ref _hung, 0), TaskScheduler.Default);
            Log.Warn($"escritorios: {what}: el Explorador no respondió en {CallTimeout.TotalSeconds:0} s");
            return timedOut;
        }
        catch (Exception ex)
        {
            Log.Warn($"escritorios: falló {what}", ex);
            return failed;
        }
    }

    // ---- Prueba (hilo STA) ----

    private unsafe void EnsureAcquired()
    {
        if (_manager is not null) return;
        VirtualDesktopProbeFailure failure = Probe();
        if (failure != VirtualDesktopProbeFailure.None) throw new InvalidOperationException(VirtualDesktopRules.Describe(failure));
    }

    private unsafe VirtualDesktopProbeFailure Probe()
    {
        ReleaseAll();
        VirtualDesktopComLayout[] layouts = [.. VirtualDesktopComLayout.For(_build)];
        if (layouts.Length == 0) return VirtualDesktopProbeFailure.NoLayoutForBuild;

        Guid clsid = ClsidImmersiveShell, iidSp = IidServiceProvider;
        void* shell = null;
        if (PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_LOCAL_SERVER, &iidSp, &shell).Failed || shell is null)
            return VirtualDesktopProbeFailure.ShellUnavailable;
        _shell = shell;

        foreach (VirtualDesktopComLayout layout in layouts)
        {
            Guid sid = SidVirtualDesktopManagerInternal, iid = layout.ManagerIid;
            void* manager = null;
            int hr = ((delegate* unmanaged[Stdcall]<void*, Guid*, Guid*, void**, int>)Slot(shell, QueryServiceSlot))(shell, &sid, &iid, &manager);
            if (hr < 0 || manager is null) continue;
            _manager = manager;
            _layout = layout;
            break;
        }
        if (_manager is null)
        {
            ReleaseAll();
            return VirtualDesktopProbeFailure.InterfaceMissing;
        }

        // Solo lectura: GetCount, GetDesktops (cada uno pedido con el IID de IVirtualDesktop) y el actual, contra el registro.
        try
        {
            int count = 0;
            Check(((delegate* unmanaged[Stdcall]<void*, int*, int>)Slot(_manager, _layout!.GetCount))(_manager, &count), "GetCount");
            var ids = new List<Guid>();
            List<nint> desktops = Desktops();
            foreach (nint d in desktops)
            {
                ids.Add(IdOf((void*)d));
                Release((void*)d);
            }
            void* current = Current();
            Guid currentId = IdOf(current);
            Release(current);
            VirtualDesktopRegistryState registry = _registry();
            if (!VirtualDesktopRules.ComAgrees(registry, count, ids, currentId))
            {
                Log.Warn($"escritorios: la API dice {count} escritorios [{string.Join(", ", ids)}], actual {currentId}; el registro dice " +
                    $"[{string.Join(", ", registry.Ids)}], actual {registry.Current?.ToString() ?? "?"}");
                ReleaseAll();
                return VirtualDesktopProbeFailure.Disagrees;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("escritorios: falló la verificación de la API interna", ex);
            ReleaseAll();
            return VirtualDesktopProbeFailure.CallFailed;
        }
        LayoutName = _layout!.Name;
        return VirtualDesktopProbeFailure.None;
    }

    private unsafe void ReleaseAll()
    {
        Release(_manager);
        _manager = null;
        _layout = null;
        Release(_shell);
        _shell = null;
    }

    // ---- Llamadas (hilo STA) ----

    private unsafe void* Current()
    {
        void* raw = null;
        Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_manager, _layout!.GetCurrentDesktop))(_manager, &raw), "GetCurrentDesktop");
        return AsDesktop(raw);
    }

    private unsafe void* Find(Guid id)
    {
        void* raw = null;
        Check(((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(_manager, _layout!.FindDesktop))(_manager, &id, &raw), "FindDesktop");
        return AsDesktop(raw);
    }

    /// <summary>Los escritorios en orden, ya pedidos como IVirtualDesktop. Quien llama suelta cada uno.</summary>
    private unsafe List<nint> Desktops()
    {
        void* array = null;
        Check(((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(_manager, _layout!.GetDesktops))(_manager, &array), "GetDesktops");
        var list = new List<nint>();
        try
        {
            uint count = 0;
            Check(((delegate* unmanaged[Stdcall]<void*, uint*, int>)Slot(array, ArrayGetCountSlot))(array, &count), "IObjectArray.GetCount");
            Guid iid = _layout.DesktopIid;
            for (uint i = 0; i < count; i++)
            {
                void* desktop = null;
                Check(((delegate* unmanaged[Stdcall]<void*, uint, Guid*, void**, int>)Slot(array, ArrayGetAtSlot))(array, i, &iid, &desktop), "IObjectArray.GetAt");
                list.Add((nint)desktop);
            }
        }
        catch
        {
            foreach (nint d in list) Release((void*)d);
            throw;
        }
        finally
        {
            Release(array);
        }
        return list;
    }

    // El puntero que devuelve el Explorador se vuelve a pedir con el IID de IVirtualDesktop de la distribución: si no es esa interfaz, falla
    // acá (E_NOINTERFACE) en vez de llamar a una posición equivocada.
    private unsafe void* AsDesktop(void* raw)
    {
        if (raw is null) throw new ComCallException(unchecked((int)0x80004003), "escritorio nulo");
        try
        {
            Guid iid = _layout!.DesktopIid;
            void* desktop = null;
            Check(((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(raw, QueryInterfaceSlot))(raw, &iid, &desktop), "QueryInterface(IVirtualDesktop)");
            return desktop;
        }
        finally
        {
            Release(raw);
        }
    }

    private static unsafe Guid IdOf(void* desktop)
    {
        Guid id;
        Check(((delegate* unmanaged[Stdcall]<void*, Guid*, int>)Slot(desktop, VirtualDesktopComLayout.DesktopGetId))(desktop, &id), "IVirtualDesktop.GetId");
        return id;
    }

    private static unsafe void* Slot(void* obj, int slot) => (*(void***)obj)[slot];

    private static unsafe void Release(void* obj)
    {
        if (obj is not null) ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, ReleaseSlot))(obj);
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0) throw new ComCallException(hr, what);
    }

    private static void Check(HRESULT hr, string what) => Check(hr.Value, what);

    // RPC_E_DISCONNECTED, RPC_S_SERVER_UNAVAILABLE, RPC_S_CALL_FAILED, RPC_S_CALL_FAILED_DNE, CO_E_OBJNOTCONNECTED, RPC_E_INVALID_OBJECT.
    private static bool IsDisconnected(int hr) => (uint)hr is 0x80010108 or 0x800706BA or 0x800706BE or 0x800706BF or 0x800401FD or 0x80010114;

    private sealed class ComCallException : Exception
    {
        public ComCallException(int hr, string what) : base($"{what} devolvió 0x{hr:X8}") => HResult = hr;
    }

    /// <summary>Hilo STA con una cola: corre los trabajos de a uno; al completar la cola suelta los objetos COM y termina.</summary>
    private sealed class ComThread
    {
        private readonly BlockingCollection<Action> _queue = [];

        public ComThread(Action onExit)
        {
            var thread = new Thread(() => Loop(onExit)) { IsBackground = true, Name = "ZeroBar.VirtualDesktops" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public Task<T> Run<T>(Func<T> work)
        {
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                _queue.Add(() =>
                {
                    try { tcs.TrySetResult(work()); }
                    catch (Exception ex) { tcs.TrySetException(ex); }
                });
            }
            catch (InvalidOperationException) { tcs.TrySetException(new ObjectDisposedException(nameof(VirtualDesktopManager))); }
            return tcs.Task;
        }

        public void Complete() => _queue.CompleteAdding();

        private void Loop(Action onExit)
        {
            bool com = PInvoke.CoInitializeEx(COINIT.COINIT_APARTMENTTHREADED | COINIT.COINIT_DISABLE_OLE1DDE).Succeeded;
            try
            {
                foreach (Action work in _queue.GetConsumingEnumerable()) work();
            }
            catch (Exception ex) { Log.Error("escritorios: error en el hilo COM", ex); }
            finally
            {
                try { onExit(); } catch (Exception ex) { Log.Warn("escritorios: no se pudo soltar la API interna", ex); }
                if (com) PInvoke.CoUninitialize();
            }
        }
    }
}
