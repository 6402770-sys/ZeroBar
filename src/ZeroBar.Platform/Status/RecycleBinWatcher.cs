using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroBar.Core.Diagnostics;
using ZeroBar.Core.Status;

namespace ZeroBar.Platform.Status;

/// <summary>
/// La Papelera (T15c): cantidad de elementos y bytes de todas las unidades (<c>SHQueryRecycleBin(null, ...)</c>). La consulta puede tardar
/// (papelera grande, unidades lentas), así que corre siempre en el pool y el resultado vuelve al hilo de UI: <see cref="Read"/> solo devuelve
/// lo último que llegó (<see cref="RecycleBinSnapshot.Unknown"/> al principio). Mientras hay un oyente de <see cref="StatusWatcher{T}.Changed"/>:
/// <list type="bullet">
/// <item>una ventana de solo mensajes propia recibe <c>SHChangeNotifyRegister</c> sobre la carpeta virtual de la Papelera
/// (<c>CSIDL_BITBUCKET</c>, recursivo, todos los eventos: lo borrado llega como <c>SHCNE_EXTENDED_EVENT</c>);</item>
/// <item>cada aviso rearma un temporizador de un solo disparo de <see cref="RecycleBinText.CoalesceMs"/> ms: una ráfaga (borrar 1000 archivos)
/// hace una sola consulta, pasados 500 ms desde el último aviso.</item>
/// </list>
/// Sin oyentes no hay ventana, ni registro ni temporizador.
/// </summary>
public sealed unsafe class RecycleBinWatcher : StatusWatcher<RecycleBinSnapshot>
{
    private const string ClassName = "ZeroBarRecycleBinSink";
    private const uint NotifyMessage = PInvoke.WM_APP + 1;

    private static RecycleBinWatcher? s_current;

    private readonly object _gate = new();
    private RecycleBinSnapshot _latest = RecycleBinSnapshot.Unknown;
    private Timer? _debounce;
    private HWND _window;
    private nint _instance;
    private uint _registration;
    private bool _classRegistered;
    private int _querying, _requery; // 0/1: una consulta en vuelo y una pedida mientras tanto

    public RecycleBinWatcher(Action<Action> post) : base(post) { }

    protected override RecycleBinSnapshot Fallback => RecycleBinSnapshot.Unknown;

    protected override void OnStart()
    {
        s_current = this;
        lock (_gate) _debounce = new Timer(_ => Query(), null, Timeout.Infinite, Timeout.Infinite);
        CreateSink();
        Query();
    }

    protected override void OnStop()
    {
        if (ReferenceEquals(s_current, this)) s_current = null;
        lock (_gate)
        {
            _debounce?.Dispose();
            _debounce = null;
        }
        DestroySink();
    }

    protected override RecycleBinSnapshot Read() => Volatile.Read(ref _latest);

    /// <summary>Pide una consulta nueva ya (p. ej. al abrir el panel); el resultado llega con <c>Changed</c>.</summary>
    public void Requery() => Query();

    /// <summary>
    /// Vacía la Papelera con la confirmación y el progreso de Windows (<c>SHEmptyRecycleBin(owner, null, 0)</c>), en un hilo STA propio: la
    /// llamada bloquea hasta que termina y muestra su cuadro con <paramref name="owner"/> de propietaria. Al terminar relee.
    /// </summary>
    public void EmptyWithConfirmation(nint owner)
    {
        var thread = new Thread(() =>
        {
            try
            {
                HRESULT hr = PInvoke.SHEmptyRecycleBin(new HWND(owner), default(PCWSTR), 0);
                // S_OK, o el usuario canceló (E_ABORT / HRESULT_FROM_WIN32(ERROR_CANCELLED)); la Papelera ya vacía devuelve S_FALSE.
                if (hr.Failed && hr != unchecked((int)0x80004004) && hr != unchecked((int)0x800704C7)) Log.Warn($"papelera: SHEmptyRecycleBin falló (0x{(int)hr:X8})");
            }
            catch (Exception ex) { Log.Warn("papelera: no se pudo vaciar", ex); }
            Query();
        }) { IsBackground = true, Name = "ZeroBar.EmptyRecycleBin" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    // ---- Consulta ----

    // Una a la vez; un pedido durante una consulta en vuelo hace otra al terminar (el estado pudo cambiar mientras tanto).
    private void Query()
    {
        if (Interlocked.Exchange(ref _querying, 1) == 1)
        {
            Volatile.Write(ref _requery, 1);
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                do
                {
                    Volatile.Write(ref _requery, 0);
                    RecycleBinSnapshot snapshot = QueryNow();
                    Volatile.Write(ref _latest, snapshot);
                    RequestRefresh();
                } while (Volatile.Read(ref _requery) == 1);
            }
            finally
            {
                Volatile.Write(ref _querying, 0);
            }
        });
    }

    /// <summary>Lee la Papelera de todas las unidades (bloquea; llamar fuera del hilo de UI).</summary>
    public static RecycleBinSnapshot QueryNow()
    {
        try
        {
            var info = new SHQUERYRBINFO { cbSize = (uint)sizeof(SHQUERYRBINFO) };
            HRESULT hr = PInvoke.SHQueryRecycleBin(null, ref info);
            if (hr.Failed)
            {
                Log.Warn($"papelera: SHQueryRecycleBin falló (0x{(int)hr:X8})");
                return RecycleBinSnapshot.Unknown;
            }
            return new RecycleBinSnapshot(true, Math.Max(0, info.i64NumItems), (ulong)Math.Max(0, info.i64Size));
        }
        catch (Exception ex)
        {
            Log.Warn("papelera: no se pudo leer", ex);
            return RecycleBinSnapshot.Unknown;
        }
    }

    // ---- Avisos del shell ----

    private void CreateSink()
    {
        ITEMIDLIST* pidl = null;
        try
        {
            _instance = (nint)PInvoke.GetModuleHandle(default(PCWSTR)).Value; // el exe; GetHINSTANCE da -1 en el publish de un solo archivo
            fixed (char* className = ClassName)
            {
                var wc = new WNDCLASSW { lpfnWndProc = &SinkProc, hInstance = new HINSTANCE(_instance), lpszClassName = className };
                _classRegistered = PInvoke.RegisterClass(&wc) != 0 || Marshal.GetLastWin32Error() == 1410; // 1410 = la clase ya existe
                if (!_classRegistered) throw new InvalidOperationException($"RegisterClass falló ({Marshal.GetLastWin32Error()})");
                _window = PInvoke.CreateWindowEx(0, className, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, default, new HINSTANCE(_instance), null);
            }
            if (_window.IsNull) throw new InvalidOperationException($"CreateWindowEx falló ({Marshal.GetLastWin32Error()})");

            HRESULT hr = PInvoke.SHGetSpecialFolderLocation(default, (int)PInvoke.CSIDL_BITBUCKET, &pidl);
            if (hr.Failed || pidl is null) throw new InvalidOperationException($"SHGetSpecialFolderLocation falló (0x{(int)hr:X8})");
            var entry = new SHChangeNotifyEntry { pidl = pidl, fRecursive = true };
            // Todos los eventos: sobre la carpeta virtual de la Papelera llegan pocos y el que avisa de lo borrado desde el Explorador o SHFileOperation
            // es SHCNE_EXTENDED_EVENT (0x04000000), no crear/borrar (esos solo salen para las carpetas reales $Recycle.Bin).
            const int events = (int)SHCNE_ID.SHCNE_ALLEVENTS;
            _registration = PInvoke.SHChangeNotifyRegister(_window, SHCNRF_SOURCE.SHCNRF_ShellLevel | SHCNRF_SOURCE.SHCNRF_InterruptLevel, events, NotifyMessage, 1, &entry);
            if (_registration == 0) Log.Warn("papelera: SHChangeNotifyRegister falló; la Papelera no se actualiza sola");
        }
        catch (Exception ex)
        {
            Log.Warn("papelera: no se pudo registrar el aviso del shell", ex);
            DestroySink();
        }
        finally
        {
            if (pidl is not null) PInvoke.CoTaskMemFree(pidl);
        }
    }

    private void DestroySink()
    {
        if (_registration != 0) PInvoke.SHChangeNotifyDeregister(_registration);
        _registration = 0;
        if (!_window.IsNull) PInvoke.DestroyWindow(_window);
        _window = default;
        if (_classRegistered)
        {
            fixed (char* className = ClassName) PInvoke.UnregisterClass(className, new HINSTANCE(_instance));
        }
        _classRegistered = false;
    }

    // Cada aviso rearma el disparo único: la consulta corre CoalesceMs después del último.
    private void OnShellEvent()
    {
        lock (_gate) _debounce?.Change(RecycleBinText.CoalesceMs, Timeout.Infinite);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT SinkProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (msg == NotifyMessage) s_current?.OnShellEvent();
        }
        catch (Exception ex) { Log.Error("papelera: error en la ventana de avisos", ex); }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}
