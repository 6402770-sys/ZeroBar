using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;
using ZeroBar.Core.Settings;
using ZeroBar.Platform.Status;

namespace ZeroBar.App.Widgets;

/// <summary>Datos de la barra que un widget necesita al crearse; si cambia algo (el alto), la barra recrea las vistas.</summary>
/// <param name="BarHeight">Alto de la barra en píxeles lógicos (<c>Appearance.Height</c>).</param>
/// <param name="Services">Servicios compartidos (los mismos para todas las vistas).</param>
public sealed record WidgetContext(int BarHeight, WidgetServices Services)
{
    /// <summary>Alto de las celdas de los widgets: 40 (SPEC §Diseño), o el de la barra si es menor.</summary>
    public int CellHeight => Math.Min(40, BarHeight);
}

/// <summary>
/// Lo que la barra les presta a los widgets. Un widget con menú o popup propio llama a <see cref="BringBarToForeground"/> antes de
/// abrirlo (si no, no se cierra con Esc ni con un clic afuera: la barra es <c>WS_EX_NOACTIVATE</c>) y a <see cref="HoldBar"/>
/// mientras está abierto (el auto-ocultar no la esconde).
/// </summary>
public sealed class WidgetServices
{
    public required Tasks.TasksModel Tasks { get; init; }

    public required Tray.TrayModel Tray { get; init; }

    /// <summary>Volumen, red y batería (T9): una instancia por proceso; cada una vigila al sistema solo mientras algún widget la escucha.</summary>
    public required AudioEndpointWatcher Audio { get; init; }

    /// <summary>Micrófono (T15b): el mismo vigilante que el volumen sobre el dispositivo de captura predeterminado.</summary>
    public required AudioEndpointWatcher Mic { get; init; }

    /// <summary>Brillo (T15b): no vigila nada; lee al cargar el widget, al abrir su panel y tras escribir.</summary>
    public required BrightnessService Brightness { get; init; }

    /// <summary>Bluetooth, Plan de energía e Idioma (T15b): vigilantes por eventos que solo escuchan al sistema mientras algún widget o panel los escucha.</summary>
    public required BluetoothWatcher Bluetooth { get; init; }

    public required PowerPlanWatcher PowerPlan { get; init; }

    public required InputLanguageWatcher Language { get; init; }

    /// <summary>Título y Controles de ventana (T15c): la última ventana de aplicación en primer plano; ganchos WinEvent solo mientras algún widget la escucha.</summary>
    public required ForegroundWindowWatcher Foreground { get; init; }

    /// <summary>Papelera (T15c): consulta fuera del hilo de UI y aviso del shell solo mientras el widget o su panel escuchan.</summary>
    public required RecycleBinWatcher RecycleBin { get; init; }

    /// <summary>Escritorios virtuales (T15c): estado del registro y acciones por la API interna (solo lectura si no anda), solo mientras el widget escucha.</summary>
    public required VirtualDesktopWatcher Desktops { get; init; }

    /// <summary>Handle de la ventana de la barra (propietaria de los cuadros del sistema, p. ej. la confirmación de vaciar la Papelera).</summary>
    public required Func<nint> BarHandle { get; init; }

    /// <summary>Clima (T15d): pide a Open-Meteo solo mientras alguna vista del clima está cargada y la barra visible; sin timers si no.</summary>
    public required WeatherService Weather { get; init; }

    /// <summary>Pomodoro (T15d2): un servicio por proceso con el temporizador; late solo corriendo, así reconstruir las vistas no lo reinicia.</summary>
    public required PomodoroService Pomodoro { get; init; }

    /// <summary>Notas y pendientes (T15d2b): documento único del proceso, cargado al primer uso y guardado en segundo plano.</summary>
    public required NotesStore Notes { get; init; }

    /// <summary>"No molestar" (T15d3): modo efectivo por WinRT y perfil por la API interna; vigila solo mientras alguna vista está cargada.</summary>
    public required DoNotDisturbWatcher DoNotDisturb { get; init; }

    /// <summary>Notificaciones (T17d): conteo del centro de notificaciones por WNF; escucha al sistema solo mientras alguna vista está cargada.</summary>
    public required NotificationCountWatcher Notifications { get; init; }

    /// <summary>Lista de notificaciones (T17d2): <c>UserNotificationListener</c> sin identidad; sin estado en el sistema (lee al abrir el panel y cuando WNF avisa un cambio). Una por proceso.</summary>
    public NotificationListSource NotificationList { get; } = new();

    /// <summary>Actualizaciones (T17f): un servicio por proceso (Windows Update, winget, Scoop); comprueba solo con alguna vista activa (cargada y barra visible) y a pedido del panel.</summary>
    public required UpdateService Updates { get; init; }

    /// <summary>Fondos de pantalla (T17g): un servicio por proceso (IDesktopWallpaper en un hilo STA con plazo); sin timers ni vigilantes.</summary>
    public required WallpaperService Wallpaper { get; init; }

    /// <summary>Abre Configuración en la página Widgets (si ya está abierta, la lleva ahí) con ese widget elegido y sus ajustes a la vista. Lo usan los widgets sin configurar (Aplicaciones, Comando personalizado, Monitor de servidores).</summary>
    public required Action<string> OpenWidgetSettings { get; init; }

    /// <summary>Escribe opciones del widget con ese id en un solo cambio de configuración (valor nulo = quitar la clave). Reconstruye las vistas del widget.</summary>
    public required Action<string, IReadOnlyList<(string Key, string? Value)>> SetWidgetSettings { get; init; }

    public required NetworkStatusWatcher Network { get; init; }

    public required PowerStatusWatcher Power { get; init; }

    /// <summary>Wi-Fi bajo demanda (F3): lo usa el panel de red al abrirse; no vigila nada por su cuenta.</summary>
    public required WifiService Wifi { get; init; }

    /// <summary>Multimedia (T10a): como los otros vigilantes, solo escucha al sistema mientras algún widget o panel lo escucha.</summary>
    public required MediaWatcher Media { get; init; }

    /// <summary>¿La barra está auto-ocultada (oculta u ocultándose)? Lo usa el visualizer para no animar lo que nadie ve.</summary>
    public required Func<bool> IsBarHidden { get; init; }

    /// <summary>La barra pasó de visible a auto-ocultada o al revés (hilo de UI). Quien se engancha se suelta al descargarse.</summary>
    public event Action? BarHiddenChanged;

    public void RaiseBarHiddenChanged() => BarHiddenChanged?.Invoke();

    /// <summary>true al abrir un menú o popup, false al cerrarlo (lleva la cuenta: puede haber más de uno).</summary>
    public required Action<bool> HoldBar { get; init; }

    public required Action BringBarToForeground { get; init; }

    /// <summary>Pide redibujar la barra (una vez por tanda): para un widget cuya medida cambió por algo que no es su tamaño actual.</summary>
    public required Action RequestRender { get; init; }

    /// <summary>Borde de la pantalla donde está la barra (los popups se abren hacia el otro lado).</summary>
    public required Func<BarEdge> Edge { get; init; }

    /// <summary>Qué hace el botón Zero si ZeroStart está instalado pero cerrado; se lee en cada clic, no se guarda.</summary>
    public required Func<ZeroStartClosedAction> WhenZeroStartClosed { get; init; }

    /// <summary>
    /// ¿Se anima la interfaz? false si el ajuste de animaciones de la barra o el de Windows están apagados: entonces los estados
    /// (paneles, apretado, interruptores) cambian al instante. Lo leen las animaciones al empezar, no se guarda.
    /// </summary>
    public required Func<bool> Animations { get; init; }
}

/// <summary>
/// Contrato de las vistas de widgets (T6-T10 las implementan; quedan vistas de relleno en FillerWidgets.cs para espaciador, separador y los widgets de T10).
/// <list type="bullet">
/// <item>Alto = alto de la barra; el contenido se centra vertical.</item>
/// <item>Medida estable: el ancho solo cambia cuando cambia el contenido del widget (nunca por hover, tema o posición), porque
/// la geometría de la barra se recalcula con el ancho natural de cada zona.</item>
/// <item>Sin timers ni polling propios salvo los del presupuesto de SPEC.</item>
/// <item>Colores: pinceles de <see cref="Theming.BarResources"/> con <c>SetResourceReference</c> (cambian solos con el tema).</item>
/// <item>Clic derecho: si el widget maneja el suyo, marca <c>e.Handled = true</c> en <c>MouseRightButtonUp</c>; si no, sube hasta
/// la barra y se abre el menú del área vacía.</item>
/// </list>
/// </summary>
public abstract class WidgetView : Border
{
    /// <summary>
    /// Sombra de legibilidad del fondo Transparente (null = sin sombra). Por defecto va en toda la vista; una vista con algo que se
    /// redibuja seguido (el visualizer de <see cref="MediaView"/>) la pone solo en sus partes quietas, porque un efecto vuelve a
    /// renderizar todo lo que tiene debajo en cada cuadro. Asignar la misma instancia no hace nada.
    /// </summary>
    public virtual void SetLegibilityShadow(Effect? shadow)
    {
        if (!ReferenceEquals(Effect, shadow)) Effect = shadow;
    }

    protected WidgetView(WidgetInstance instance, WidgetContext context)
    {
        Instance = instance;
        Context = context;
        Height = context.BarHeight;
        VerticalAlignment = VerticalAlignment.Center;
        UseLayoutRounding = true;
    }

    public WidgetInstance Instance { get; }

    public WidgetContext Context { get; }
}
