# filemap

CLAUDE.md — reglas para agentes y comandos
filemap.md — este índice
HANDOFF.md — estado actual para retomar
README.md — presentación del proyecto (es/en), instalación, cómo volver a la barra de Windows, compilar
installer/ZeroBar.iss — instalador Inno Setup por usuario (origen: ZeroStart); antes de instalar y al desinstalar corre --restore-taskbar
installer/build.ps1 — publish + Setup + zip portable + .sha256 en dist (versión de Directory.Build.props)
tools/log-report.ps1 — resumen de zerobar.log (sesiones, WARN/ERROR agrupados, ráfagas, bloqueos de UI); -Since/-Sessions/-All/-Detailed
tools/stress.ps1 — prueba de estrés en vivo que corre el usuario (reinicios del Explorador, cursor al borde, pantalla completa, --quit, crash) con invariantes de la barra nativa; resumen en artifacts\stress-*.txt
LICENSE — MIT (copia de ZeroStart)
docs/SPEC.md — especificación del MVP (objetivos, arquitectura, bordes dinámicos, diseño)
docs/PLAN.md — tareas, tiers, estado y decisiones
docs/SPIKE-managedshell.md — resultado del spike T2a (ManagedShell en Win11 26300)
docs/SPIKE-render.md — resultado del spike T2b (técnica de render de las superficies de la barra)
docs/SPIKE-donotdisturb.md — resultado del spike T15d3 ("No molestar": leer, avisos y alternar en Win11 26300)
docs/SPIKE-notifications.md — resultado del spike T17d (notificaciones en Win11 26300: conteo y aviso por WNF, abrir con ms-actioncenter:)
docs/SPIKE-updates.md — resultado del spike T17f (actualizaciones: Windows Update por WUA, winget por CLI, Scoop por archivos)
.gitignore — el de ZeroStart + dist/ y spikes/**/bin|obj
ZeroBar.sln — solución (Core, Platform, App, Core.Tests)
Directory.Build.props — propiedades comunes (Nullable, warnings como errores en Release, Version)
src/ZeroBar.Core/ — lógica pura sin WPF/Win32/ManagedShell (net10.0)
src/ZeroBar.Core/AppPaths.cs — rutas de datos en %LOCALAPPDATA%\ZeroBar y del tema compartido %LOCALAPPDATA%\Zero\theme.json; weather.json (último pronóstico del Clima)
src/ZeroBar.Core/Localization/L.cs — textos bilingües L.T(es, en)
src/ZeroBar.Core/IO/AtomicFile.cs — escritura atómica (temp + move) y lectura sin BOM
src/ZeroBar.Core/Settings/BarSettings.cs — settings de ZeroBar con defaults y Normalized() (General, Appearance, Zones, WidgetInstance con Children solo para group (T17h), Pinned, TraySettings)
src/ZeroBar.Core/Settings/AppearanceChoices.cs — reglas de la página Apariencia (T11b): qué ajustes aplican en cada modo, color de contorno ↔ opción (blanco/negro/acento) y acentos ofrecidos
src/ZeroBar.Core/Settings/Enums.cs — BarMode, BarEdge, AutoHideMode, BarZone y lectura tolerante de enums (EnumText, converters)
src/ZeroBar.Core/Settings/SettingsStore.cs — carga/guardado atómico de settings.json con Changed y cuarentena de corruptos
src/ZeroBar.Core/Settings/SettingsJsonContext.cs — source generator de System.Text.Json
src/ZeroBar.Core/Presets/BarPreset.cs — modelos de presets: BarPreset (de fábrica, bilingüe), UserPreset (guardado por el usuario) y PresetSnapshot (respaldo para deshacer)
src/ZeroBar.Core/Presets/BuiltInPresets.cs — los 10 presets de fábrica (apariencia + zonas, widgets sin ajustes)
src/ZeroBar.Core/Presets/PresetApplier.cs — puro: Apply (respaldo, opacidad de paneles, ajustes de widgets por tipo), RestoreBackup, SaveCurrent, Delete, Matches ("En uso") y normalización de la lista/respaldo
src/ZeroBar.Core/Theme/ZeroTheme.cs — tema compartido Zero (modo, acento, fondo): lectura tolerante y escritura atómica
src/ZeroBar.Core/Geometry/BarGeometry.cs — geometría pura: ventana, rect reservado, superficies, regiones de hit-test, slots de zona, MaxZoneWidth
src/ZeroBar.Core/Geometry/BarPreview.cs — vista previa de la Configuración (T11b, pura): BarPreviewLayout.Compute usa BarGeometry (y FitTasks) con anchos aproximados por tipo de widget, escala al ancho de la tarjeta y devuelve superficies, marcadores y grosor del contorno
src/ZeroBar.Core/Geometry/StartAnchor.cs — punto de anclaje de toggle-at (centro del botón, borde de la barra)
src/ZeroBar.Core/Geometry/RegionPlan.cs — qué región de ventana aplicar al empezar y al terminar un cambio (unión durante la animación)
src/ZeroBar.Core/Geometry/SurfaceTransitions.cs — qué hace cada superficie al cambiar el layout (Snap/Resize/Appear/Disappear) y duración de 150 ms
src/ZeroBar.Core/Geometry/AutoHidePolicy.cs — auto-ocultar puro (T5c): cuándo ocultar, región por fase (layout/ventana/franja de 2 px), desplazamiento al borde, zona y qué ventana "toca" la barra
src/ZeroBar.Core/Theme/DesktopPreview.cs — gradiente del escritorio de la vista previa (acento oscurecido → aclarado), copiado de ZeroStart
src/ZeroBar.Core/Theme/Argb.cs — color ARGB sin WPF (hex, ABGR del registro, alfa por porcentaje)
src/ZeroBar.Core/Theme/BarPalette.cs — paleta pura: claro/oscuro, acento y colores derivados de los ajustes (BarPaletteResolver)
src/ZeroBar.Core/Theme/LegibilityShadow.cs — parámetros puros de la sombra del contenido con el fondo Transparente (negra en oscuro, blanca en claro)
src/ZeroBar.Core/Theme/BackdropResolver.cs — fondo efectivo (Transparent/Solid/Acrylic/Mica) según el pedido, la transparencia del sistema y si Mica existe; EnableTransparency del registro
src/ZeroBar.Core/Layout/ZoneLayout.cs — tipos de widget, layout por defecto, agregar/mover (Move, MoveToSlot)/quitar, SetWidgetSetting, IsPresent, SameWidgets (compara ajustes e hijos por contenido), compresión de tasks (FitTasks). Grupos (T17h): Normalize aplana un nivel y saca tasks, Flatten, Remove desagrupa, Move/SetWidgetSetting/IsPresent/CanAdd ven los hijos, MoveIntoGroup(ToSlot), AddToGroup, CanAddToGroup
src/ZeroBar.Core/Layout/WidgetOptions.cs — claves y lectura con default de los ajustes por widget (visualizer, date, show) y sus enums y width (T15c)
src/ZeroBar.Core/Layout/WidgetCatalog.cs — nombre bilingüe y glifo Segoe Fluent de cada tipo de widget (página Widgets) · los "X de Windows" (WidgetTypes.NativeTwinOf) toman el glifo de su widget propio
src/ZeroBar.Core/Ipc/PipeProtocol.cs — comandos de los pipes (toggle-at, show-settings, reload-theme, quit, get-start-anchor y su respuesta anchor/none)
src/ZeroBar.Core/Diagnostics/Log.cs — log a %LOCALAPPDATA%\ZeroBar\zerobar.log (rota a 1 MB, nunca lanza)
src/ZeroBar.Core/Diagnostics/StallTracker.cs — mide tareas anidadas del hilo de UI y dice cuáles pasaron el umbral sin bombear mensajes (lo usa UiStallMonitor)
src/ZeroBar.Core/Diagnostics/BurstDetector.cs — detecta ráfagas de un evento (avisa una vez, se rearma tras calma); ráfagas de orden Z de la barra en ShellHost
src/ZeroBar.Core/Shell/LaunchMode.cs — parseo de argumentos (barra, --restore-taskbar [--deep], --watchdog, --watchdog-launch, --quit)
src/ZeroBar.Core/Shell/TaskbarStateFile.cs — estado original de la barra nativa en disco (escribe si no existe, borra tras restaurar)
src/ZeroBar.Core/Shell/SingleInstance.cs — mutex de instancia única Local\ZeroBar.Instance
src/ZeroBar.Core/Shell/SafeSteps.cs — corre pasos nombrados, cada uno en su try/catch
src/ZeroBar.Core/Shell/RateLimiter.cs — ventana deslizante (límite de re-ocultados)
src/ZeroBar.Core/Shell/RehideThrottle.cs — cadencia pura del re-ocultado: gracia de 5 s tras Attach, 10 en 5 s, pausas 2/5/15/30 s (nunca se rinde), reset tras 60 s de calma
src/ZeroBar.Core/Shell/TaskbarPolicy.cs — decisiones puras: qué estado restaurar y si un TaskbarCreated es un reinicio del Explorador
src/ZeroBar.Core/Startup/StartupEntry.cs — lógica pura del valor Run "ZeroBar" (comando sin argumentos; qué hacer: nada / escribir / borrar)
src/ZeroBar.Core/Tasks/TaskModels.cs — modelos del widget de tareas: PinnedApp, ResolvedPin, TaskWindow, TaskButton, IconPixels
src/ZeroBar.Core/Tasks/AppIdentity.cs — identidad de una app (AUMID efectivo, explorer.exe, claves) y emparejar fijada con ventana
src/ZeroBar.Core/Tasks/VersionedExe.cs — exe en carpeta por versión (Squirrel, Discord\app-x.y.z): ruta del lanzador y con qué archivo abrir hoy la app
src/ZeroBar.Core/Tasks/BrowserProfile.cs — si dos AUMID de un navegador Chromium son la misma app con distinto perfil
src/ZeroBar.Core/Tasks/TaskList.cs — arma los botones: fijadas primero y después las abiertas, un botón por app
src/ZeroBar.Core/Tasks/TaskActions.cs — clic (lanzar, activar, minimizar, ciclar), arrastre quieto encima (OnDragHover) y menú de clic derecho de un botón; PinFor y LaunchTarget
src/ZeroBar.Core/Tasks/FileDrop.cs — soltar archivos sobre un botón (puro): con qué se abren (el Explorador solo carpetas), argumentos entre comillas y qué rutas son programas
src/ZeroBar.Core/Tasks/PinList.cs — operaciones puras sobre las fijadas (normalizar, agregar, quitar, mover, destino del arrastre)
src/ZeroBar.Core/Tasks/PreviewLayout.cs — cuentas puras de la vista previa de ventanas (T18): tarjetas o lista (más de 6), cómo entra la miniatura en su hueco (FitThumbnail) y dónde va el panel (Place: centrado en el botón, arriba o abajo de la barra, dentro del área de trabajo)
src/ZeroBar.Core/Tasks/TaskServices.cs — interfaces ITaskWindows e IAppShell y TaskMetrics (celdas de 40, desborde de 32, reparto visibles/escondidos)
src/ZeroBar.Core/Tasks/JumpListFile.cs — recorre un .customDestinations-ms (encabezado, categorías personalizada/conocida/tareas, entradas CLSID + blob, marca 0xBABFFBAB) y mide un ShellLink (MS-SHLLINK)
src/ZeroBar.Core/Tasks/JumpListAppId.cs — hash CRC-64 del AUMID = nombre del archivo de CustomDestinations, AUMID implícito de un exe (carpetas conocidas → GUID), AUMID de un acceso directo del Inicio (FromShortcuts) y AUMID candidatos de un botón
src/ZeroBar.Core/Tasks/JumpList.cs — modelos de la jump list (JumpListItem/Category/JumpList), interfaz IJumpLists y JumpListMenu (filas del menú: encabezados, entradas, separadores)
src/ZeroBar.Core/Tasks/PackageAssets.cs — imágenes de apps empaquetadas: familia del AUMID, ms-appx/ms-appdata/file → ruta y variante con calificadores (scale, targetsize, tema, contraste) más cercana
src/ZeroBar.Core/Tray/TrayModels.cs — bandeja pura: NotifyIconSetting, TrayMetrics, TrayFilter (GUID de volumen/red/energía), TrayPaths (rutas con carpetas conocidas) y PromotedIcons (emparejar por GUID o ruta)
src/ZeroBar.Core/Tray/TrayPlacement.cs — reparto de la bandeja por arrastre (puro): clave de ícono, Split barra/desplegable (Shown/Hidden de settings + registro), MoveToBar, MoveToFlyout (con orden del desplegable), DropIndex, FlyoutGap e InsertIndex
src/ZeroBar.Core/Tray/TrayMenuSession.cs — modo menú del desplegable de la bandeja (puro): anidación de menús emergentes de la app dueña y cambio de primer plano → TrayMenuAction (None / Close / Reclaim)
src/ZeroBar.Platform/ — código nativo: CsWin32 y ManagedShell
src/ZeroBar.Platform/NativeMethods.txt — APIs Win32 generadas por CsWin32
src/ZeroBar.Platform/Shell/NativeTaskbar.cs — barra nativa del Explorador en Win32 puro: buscar, estado, ocultar, restaurar, TaskbarCreated
src/ZeroBar.Platform/Shell/AppBarRegistration.cs — AppBar propio (ABM_NEW/QUERYPOS/SETPOS/REMOVE) con el rect reservado
src/ZeroBar.Platform/Shell/TaskbarShowWatcher.cs — re-oculta la nativa por EVENT_OBJECT_SHOW con pausas escalonadas (RehideThrottle) y fin de pausa de un solo disparo; Detach lo invalida
src/ZeroBar.Platform/Shell/ExplorerRestartWatcher.cs — espera la muerte del Explorador vigilado (sin polling) y, solo desde entonces y hasta 30 s, un hook global temporal de EVENT_OBJECT_SHOW que avisa del Shell_TrayWnd nuevo antes de TaskbarCreated
src/ZeroBar.Platform/Shell/WindowTouchWatcher.cs — auto-ocultar WhenTouched (T5c): hooks de eventos acotados + EnumWindows por tanda; avisa si alguna ventana toca la barra
src/ZeroBar.Platform/Shell/ShellMessages.cs — clasifica los mensajes de ventana que le importan al shell host
src/ZeroBar.Platform/Shell/NativeWindow.cs — estilos, bounds en px físicos, topmost / al fondo · SendInput de Win+N / Win+A / Win+W / Win+Tab (SendWinKey) y detección del panel del shell en primer plano
src/ZeroBar.Platform/Shell/DragWheelHook.cs — hook WH_MOUSE del propio hilo solo mientras dura un DoDragDrop: avisa la rueda (el bucle de arrastre de OLE la descarta) para scrollear la página Widgets arrastrando
src/ZeroBar.Platform/Shell/Glass.cs — marco de DWM extendido, sin esquinas ni borde del sistema; ApplyRoundedFrame: esquinas de Windows 11 y sin borde del sistema para ventanas opacas (CsWin32)
src/ZeroBar.Platform/Shell/WindowThumbnail.cs — miniatura en vivo de DWM de otra ventana (T18): DwmRegisterThumbnail / QuerySourceSize / UpdateProperties / Unregister (IDisposable), IsMinimized (CsWin32)
src/ZeroBar.Platform/Startup/RunKey.cs — escribe/borra HKCU...RunZeroBar según StartupEntry
src/ZeroBar.Platform/Composition/BackdropCompositor.cs — Windows.UI.Composition detrás de la barra (T5b): cola de despacho y Compositor únicos, DesktopWindowTarget, backdrop + tinte + contorno por superficie y animación de Offset/Size/Opacity (datos planos, sin WPF)
src/ZeroBar.Platform/Composition/Accent.cs — única excepción de P/Invoke a mano: SetWindowCompositionAttribute (ACCENT_ENABLE_HOSTBACKDROP)
src/ZeroBar.Platform/Composition/ActiveLook.cs — WM_NCACTIVATE siempre activo para que DWM no pase el backdrop a su color de reserva
src/ZeroBar.Platform/Shell/WindowRegion.cs — SetWindowRgn con la unión de HitRegion (CreateRoundRectRgn + CombineRgn)
src/ZeroBar.Platform/Shell/PrimaryMonitor.cs — rect (px físicos) y escala del monitor principal
src/ZeroBar.Platform/Shell/ProcessWait.cs — espera a que un proceso termine (OpenProcess + WaitForSingleObject)
src/ZeroBar.Platform/Shell/ConflictingTools.cs — detecta RoundedTB/TranslucentTB corriendo
src/ZeroBar.Platform/Shell/PipeInfo.cs — PID del servidor de un pipe
src/ZeroBar.Platform/Apps/AppShell.cs — IAppShell con el shell de Windows: fijadas de User Pinned/TaskBar, resolver .lnk, íconos, nombre de una app por su AUMID y lanzar apps (todo COM en un hilo STA)
src/ZeroBar.Platform/Apps/StaWorker.cs — hilo STA con cola que termina solo tras 30 s ocioso (copiado de ZeroStart)
src/ZeroBar.Platform/Apps/ShellStrings.cs — textos de IShellItem2 (copiado de ZeroStart)
src/ZeroBar.Platform/Apps/TaskWindowSource.cs — ITaskWindows sobre ManagedShell Tasks.GroupedWindows, por eventos; íconos de ventana, rect del botón para minimizar y nombre del Inicio de las apps empaquetadas
src/ZeroBar.Platform/Apps/TaskEnder.cs — "Finalizar tarea": mata el proceso dueño de cada ventana (CoreWindow para apps de la Store; nunca Explorador, ApplicationFrameHost ni ZeroBar)
src/ZeroBar.Platform/Apps/JumpListReader.cs — IJumpLists: resuelve el AUMID (paquete del proceso, índice de accesos directos del Inicio), lee CustomDestinations con caché por fecha (IPersistStream.Load de cada link, título/separador de IPropertyStore, ícono 16 px) y ejecuta entradas (ShellExecuteEx del IDList o activación de app empaquetada)
src/ZeroBar.Platform/Apps/PackagedApps.cs — AUMID de la app empaquetada dueña de una ventana (GetApplicationUserModelId) y carpeta de instalación de un paquete
src/ZeroBar.Platform/Tray/TraySource.cs — TrayItem (con OwnerProcessId) y TraySource sobre ManagedShell NotificationArea.TrayIcons (íconos en vivo, Placement y reenvío de mouse down/up/enter/leave/move)
src/ZeroBar.Platform/Tray/TrayOwnerWatcher.cs — avisa cuando termina un proceso dueño de un ícono de la bandeja (OpenProcess(SYNCHRONIZE) + espera del pool, sin polling); lo usa TraySource.RemoveDead
src/ZeroBar.Platform/Tray/NotifyIconSettingsWatcher.cs — lee y vigila HKCU\Control Panel\NotifyIconSettings (RegNotifyChangeKeyValue + RegisterWaitForSingleObject, sin polling)
src/ZeroBar.Platform/Tray/TrayMenuWatcher.cs — hook global temporal (EVENT_SYSTEM_FOREGROUND..MENUPOPUPEND, fuera de contexto, sin polling) que solo vive durante el modo menú del desplegable: avisa primer plano e inicio/fin de menús por proceso
src/ZeroBar.Platform/Tray/KnownFolders.cs — carpetas conocidas por GUID (SHGetKnownFolderPath) con caché
src/ZeroBar.Platform/Status/StatusWatcher.cs — base de los vigilantes de estado (T9): suscripción al sistema solo mientras hay oyentes, relecturas agrupadas en el hilo de UI, aviso solo si la instantánea cambió
src/ZeroBar.Platform/Status/AudioEndpointWatcher.cs — volumen del dispositivo predeterminado de un flujo (AudioFlow.Render = volumen, Capture = micrófono T15b, con StartMetering/StopMetering que abre un flujo de captura para que el medidor funcione) por Core Audio (CsWin32): IAudioEndpointVolume + IMMNotificationClient; ReadPeak (IAudioMeterInformation, para el visualizer); ChangeVolume (rueda), SetLevel/SetMuted, ListOutputs, SetDefaultOutput (con plan B a ms-settings:sound) y OutputsChanged
src/ZeroBar.Platform/Status/PolicyConfig.cs — IPolicyConfig (COM no documentado, 2.ª excepción a "solo CsWin32"): SetDefaultEndpoint para los tres roles por la tabla virtual
src/ZeroBar.Platform/Status/ManagedComObject.cs — objeto COM mínimo a mano (tabla virtual con UnmanagedCallersOnly) para los callbacks de Core Audio
src/ZeroBar.Platform/Status/NetworkStatusWatcher.cs — red por WinRT (NetworkInformation.NetworkStatusChanged): tipo, SSID, barras de señal, acceso a Internet
src/ZeroBar.Platform/Status/PowerStatusWatcher.cs — batería y ahorro de energía por WinRT (PowerManager)
src/ZeroBar.Platform/Shell/ShellLauncher.cs — abre URIs del shell (ms-actioncenter:, ms-settings:) sin SendInput; AvailableNetworksUri
src/ZeroBar.Platform/Shell/PowerActions.cs — acciones de energía y sesión (T17a), la definición única del menú Win+X y del widget Menú de apagado: Lock (LockWorkStation), Suspend/Hibernate (SetSuspendState), IsHibernateAvailable (GetPwrCapabilities.HiberFilePresent), shutdown.exe /l /r /s y Run(PowerAction)
src/ZeroBar.Platform/Status/WifiService.cs — Wi-Fi por WinRT bajo demanda (F3): acceso/adaptador/radio, Cached, ScanAsync, ConnectAsync (nunca guarda ni loguea la contraseña), Disconnect
src/ZeroBar.Platform/Status/MediaWatcher.cs — multimedia por WinRT (GlobalSystemMediaTransportControlsSessionManager, T10a): sesión elegida (la actual o la que el usuario fija por AUMID), instantánea Core por eventos, comandos PlayPause/Next/Previous/Seek, miniatura aparte (ReadThumbnailAsync), nombre de la app por el shell
src/ZeroBar.Platform/Status/SystemStatsSampler.cs — CPU (GetSystemTimes, delta entre llamadas) y memoria (GlobalMemoryStatusEx) por CsWin32; sin hilo ni timer propios (T10b)
src/ZeroBar.Platform/Status/DiskReader.cs — unidades fijas con DriveInfo (letra, etiqueta, total, libre) y %SystemDrive%; sin P/Invoke (T15a)
src/ZeroBar.Platform/Status/GpuSampler.cs — GPU por PDH ("GPU Engine"/"GPU Adapter Memory" con comodín, consulta abierta entre muestras, candado) y DXGI (nombre y VRAM dedicada por LUID); sin temperatura (D3DKMT no está en CsWin32) (T15a)
src/ZeroBar.Platform/Status/TrafficSampler.cs — tráfico por GetIfTable2 (interfaces activas, de hardware, sin loopback) con TrafficMeter; instancia compartida con los totales de la sesión (T15a)
src/ZeroBar.Platform/Status/BrightnessService.cs — brillo (T15b): panel interno por WMI y externos por DDC/CI, sin vigilancia ni timers (lee al cargar, al abrir el panel y tras escribir), llamadas nativas en el pool serializadas, escrituras coalescidas por pantalla (BrightnessWriteGate)
src/ZeroBar.Platform/Status/DdcMonitors.cs — DdcMonitors (EnumDisplayMonitors + dxva2 por CsWin32, nombre del EDID por WmiMonitorID; el manejador físico puede ser 0) y WmiBrightness (System.Management, root\wmi) (T15b)
src/ZeroBar.Platform/Status/BluetoothWatcher.cs — Bluetooth (T15b2): StatusWatcher con 2 DeviceWatcher (emparejados clásicos y LE, Aep.IsConnected) y Radio.StateChanged por WinRT; SetRadioAsync y ReloadRadioAsync
src/ZeroBar.Platform/Status/PowerPlanWatcher.cs — plan de energía (T15b2): powrprof por CsWin32 (PowerEnumerate/ReadFriendlyName/GetActiveScheme/SetActiveScheme) y aviso con PowerSettingRegisterNotification (callback)
src/ZeroBar.Platform/Status/InputLanguageWatcher.cs — idioma de entrada (T15b2): HKL del hilo de la ventana en primer plano; WinEvent EVENT_SYSTEM_FOREGROUND + ventana de solo mensajes con RegisterShellHookWindow (HSHELL_LANGUAGE); Request = WM_INPUTLANGCHANGEREQUEST
src/ZeroBar.Platform/Status/ForegroundWindowWatcher.cs — última ventana de aplicación en primer plano (T15c): StatusWatcher con SetWinEventHook FOREGROUND (global) y NAMECHANGE/LOCATIONCHANGE/DESTROY de la ventana objetivo (por proceso, filtrados por hwnd y OBJID_WINDOW), todos SKIPOWNPROCESS; Activate y PostSysCommand
src/ZeroBar.Platform/Status/RecycleBinWatcher.cs — Papelera (T15c): SHQueryRecycleBin en el pool, aviso SHChangeNotifyRegister (CSIDL_BITBUCKET, todos los eventos) en ventana de solo mensajes, coalescido 500 ms con un Timer de un disparo; EmptyWithConfirmation (SHEmptyRecycleBin en un hilo STA)
src/ZeroBar.Platform/Status/WeatherService.cs — Clima (T15d1): WeatherHttp (un HttpClient, 10 s, User-Agent "ZeroBar", búsqueda de ciudades y pronóstico) y WeatherService (estado en el hilo de UI, Timer de un disparo solo con dueños activos, retroceso, caché atómico en weather.json)
src/ZeroBar.Platform/Status/CustomCommandRunner.cs — ejecuta el comando del widget Comando personalizado (T17e): cmd.exe /d /s /c sin ventana, stdout y stderr en UTF-8 (hasta 64 KB), 10 s y mata el árbol de procesos
src/ZeroBar.Platform/Status/ServerMonitor.cs — Monitor de servidores (T17e): ServerChecker (HEAD con GET de respaldo, ping, un HttpClient sin reutilizar conexiones, vencimiento del certificado en el handshake) y ServerMonitor (estado de la vista en el hilo de UI, tandas en paralelo sin solaparse, sin timer)
src/ZeroBar.Platform/Status/NotificationCount.cs — Notificaciones (T17d): NotificationCountWatcher, StatusWatcher con WNF_SHEL_NOTIFICATION_TOTAL y WNF_SHEL_NOTIFICATIONS (NtQueryWnfStateData + RtlSubscribe/UnsubscribeWnfStateChangeNotification por [LibraryImport], 5.ª excepción de P/Invoke), suscripción solo con oyentes, callback estático [UnmanagedCallersOnly] que pide una relectura en el hilo de UI; falla = sin número
src/ZeroBar.Platform/Status/NotificationListSource.cs — lista de notificaciones (T17d2): UserNotificationListener sin identidad (permiso, lectura de toasts con título/cuerpo/app, logos congelados por AUMID, borrar con CanRemove que se apaga al primer fallo, activar = AppShell.LaunchAumid + quitar); sin eventos ni timers
src/ZeroBar.Platform/Status/UpdateSources.cs — fuentes de Actualizaciones (T17f): WindowsUpdateSource (WUA por CsWin32, Online false o true, drivers = opcionales), WingetSource (CLI redirigido sin ventana + WingetTable) y ScoopSource (manifests de apps y buckets, omite retenidas y nightly)
src/ZeroBar.Platform/Status/UpdateService.cs — UpdateService (T17f): estado en el hilo de UI, las tres fuentes en paralelo con plazo, Timer de un disparo cada 6 h solo con dueños activos, CheckNow en línea; y UpdateTerminal (wt.exe o cmd.exe /k, conhost si se actualiza la terminal, PowerShell para Scoop)
src/ZeroBar.Platform/Status/WallpaperService.cs — Fondos de pantalla (T17g): WallpaperService (IDesktopWallpaper por CsWin32 en un ComThread con plazo de 3 s: SetWallpaper(null, ruta) a todos los monitores, GetWallpaper(null) o desconocido) y ListAsync (imágenes de primer nivel de la carpeta, fuera del hilo de UI)
src/ZeroBar.Platform/Status/VsCodeRecents.cs — VS Code (T17g): VsCodeRecents.Locate (Code.exe de usuario, de sistema, Insiders solo sin estable), ReadAsync (state.vscdb por Microsoft.Data.Sqlite en solo lectura, sin pool; BUSY/LOCKED: reintento a los 200 ms y copia temporal; tope de 2 s, fallo en el log una vez) y Launch (ArgumentList, sin ventana)
src/ZeroBar.Platform/Status/VirtualDesktopWatcher.cs — Escritorios virtuales (T15c): estado del registro (VirtualDesktopIDs, CurrentVirtualDesktop, Desktops\{guid}\Name; SessionInfo de respaldo) con RegNotifyChangeKeyValue + espera del pool solo con oyentes; prueba la API interna y queda en solo lectura si falla (reintento con el próximo cambio si fue pasajero); SwitchTo/Step/Create/Remove/Rename
src/ZeroBar.Platform/Status/VirtualDesktopManager.cs — API interna IVirtualDesktopManagerInternal (excepción de P/Invoke, ver CLAUDE.md): tabla VirtualDesktopComLayout de IID/posiciones por build, prueba con verificación contra el registro, llamadas por la tabla virtual en un hilo STA propio con plazo de 3 s y reintento tras reiniciarse el Explorador
src/ZeroBar.Platform/Status/ComThread.cs — hilo STA con cola y plazo por llamada (RunAsync; omite mientras la anterior sigue colgada), compartido por VirtualDesktopManager y QuietHours
src/ZeroBar.Platform/Status/QuietHours.cs — IQuietHoursSettings (COM no documentado, 4.ª excepción a "solo CsWin32"): leer/poner el perfil de No molestar por la tabla virtual (posiciones 3 y 4) en un ComThread, con la prueba de lectura
src/ZeroBar.Platform/Status/DoNotDisturbWatcher.cs — No molestar (T15d3): modo efectivo por ToastNotificationManager.NotificationMode + NotificationModeChanged (solo con oyentes), perfil elegido por QuietHours (ByRule), ToggleAsync con confirmación por el evento en 2 s y degradación a solo lectura
src/ZeroBar.Platform/Apps/WindowIcons.cs — ícono pequeño de una ventana ajena (WM_GETICON con tope de espera, ícono de la clase), decodificado al tamaño final y congelado (T15c)
src/ZeroBar.Platform/Status/KeyboardLayouts.cs — distribuciones instaladas (GetKeyboardLayoutList), idioma nativo por LANGID con su abreviatura de Windows (Windows.Globalization.Language.AbbreviatedName) y nombre y KLID de la distribución del registro (Layout Display Name con SHLoadIndirectString)
src/ZeroBar.Platform/Memory/WorkingSet.cs — recorte del working set (SetProcessWorkingSetSizeEx -1,-1) por CsWin32 (T13c)
src/ZeroBar.Core/Status/ClockText.cs — reloj puro: demora al próximo minuto (+20 ms), textos regionales y muestras para medir el ancho
src/ZeroBar.Core/Status/CalendarMonth.cs — grilla pura del calendario (42 celdas, orden de días, navegación de meses acotada)
src/ZeroBar.Core/Status/ClockInfo.cs — textos puros del panel del reloj: hora con segundos y designador, semana ISO, distancia relativa a hoy y línea del día elegido
src/ZeroBar.Core/Status/ClockZones.cs — otros relojes del panel (ajuste zones, hasta 3): parseo/serializado robusto, etiqueta por defecto, diferencia horaria y "mañana/ayer"
src/ZeroBar.Core/Status/VolumeStatus.cs — VolumeSnapshot, glifo, tooltip y paso de la rueda del volumen; AudioOutput y su orden
src/ZeroBar.Core/Status/SliderMath.cs — valor (0-100 o con otro máximo) ↔ posición del slider, acotado y redondeado
src/ZeroBar.Core/Status/NetworkStatus.cs — NetworkSnapshot, glifo y tooltip de la red
src/ZeroBar.Core/Status/WifiStatus.cs — WifiNetwork, WifiAccess, WifiConnectResult, WifiList.Arrange (dedupe/orden/excluye la conectada) y WifiText (glifo y textos bilingües)
src/ZeroBar.Core/Status/PowerStatus.cs — PowerSnapshot, glifo y tooltip de la batería
src/ZeroBar.Core/Status/MediaStatus.cs — MediaSnapshot (igualdad con la lista de fuentes), MediaTimeline (posición extrapolada, m:ss), Visualizer (4 barras: onda por barra, ataque rápido / caída lenta) y MediaText (textos bilingües, nombre limpio del AUMID)
src/ZeroBar.Core/Status/SystemStats.cs — CpuTimes, CpuUsage.FromTimes (1 - Δidle/Δtotal), StatsSnapshot y StatsText (valores "n %", tooltip es/en, peor caso) (T10b)
src/ZeroBar.Core/Status/ByteFormat.cs — tamaños (1024, truncados como el Explorador), GB con decimal, velocidades (1000, <= 4 cifras) y velocidad de enlace, con la cultura del idioma (T15a)
src/ZeroBar.Core/Status/DiskStatus.cs — DiskInfo y DiskText: % usado, nombre, detalle, tooltip, crítico (>= 90 %), unidad de la celda y normalización de la letra (T15a)
src/ZeroBar.Core/Status/GpuStatus.cs — GpuUsage (instancias PDH -> adaptador, máximo entre tipos de motor de las sumas), GpuSnapshot y GpuText (T15a)
src/ZeroBar.Core/Status/TrafficStatus.cs — TrafficMath, TrafficMeter (diferencias por interfaz, totales de la sesión) y TrafficText (T15a)
src/ZeroBar.Core/Status/MicStatus.cs — MicText (T15b): glifos E720/EC54, tooltip es/en, rueda como el volumen, medidor de nivel (pico lineal a dB, ataque instantáneo y caída lenta)
src/ZeroBar.Core/Status/BrightnessStatus.cs — BrightnessSnapshot/BrightnessMonitor, BrightnessMath (rueda ±5, rango crudo DDC/CI <-> %), BrightnessWriteGate (coalescencia: una en vuelo + la última pendiente) y BrightnessText (T15b)
src/ZeroBar.Core/Status/BluetoothStatus.cs — PairedDevice/BluetoothSnapshot (igualdad por contenido) y BluetoothText (T15b2): glifo E702, tooltip es/en, orden y unión clásico+LE por nombre
src/ZeroBar.Core/Status/PowerPlanStatus.cs — PowerPlan/PowerPlanSnapshot y PowerPlanText (T15b2): glifo E945, texto de la celda, tooltip, orden
src/ZeroBar.Core/Status/LanguageStatus.cs — InputLayout/LanguageSnapshot y LanguageText (T15b2): código y etiqueta como el indicador de Windows (con respaldo heurístico: 3 letras sin diacríticos, etiqueta corta), cuándo va la segunda línea (propio / "de Windows"), tooltip, agrupación por idioma, reconocer el nombre UIA del indicador nativo
src/ZeroBar.Core/Status/KeyboardLayoutAbbreviations.cs — tabla KLID → etiqueta corta de la distribución que muestra el indicador de Windows (copiada de windowsudk.shellcommon.dll de 26300: 0000080A → LAA, 00000409 → US)
src/ZeroBar.Core/Status/ForegroundWindowStatus.cs — ForegroundWindowSnapshot, ForegroundRules (decisión pura Track/Keep/Clear por clase, estilos y proceso), WindowTitleText y WindowControlsText (T15c)
src/ZeroBar.Core/Status/RecycleBinStatus.cs — RecycleBinSnapshot y RecycleBinText (T15c): glifo E74D, tooltip, textos del panel, espera de 500 ms
src/ZeroBar.Core/Status/WeatherStatus.cs — Clima (T15d1): modelos, WeatherApi (URLs y parseo de Open-Meteo con JsonDocument), WeatherCache (respuesta cruda + ciudad/unidades/hora), WeatherRefreshPolicy (30 min, retroceso 1-30 min, vejez), WeatherSearch (mínimo 3 letras, espera 400 ms), WeatherCodes (WMO a descripción bilingüe y glifo), WeatherHourly (qué 8 horas de a 3 h muestra la tira; hora local de la ciudad) y WeatherText
src/ZeroBar.Core/Status/PomodoroStatus.cs — Pomodoro (T15d2): PomodoroState (transiciones puras con now: Start/Pause/Resume/Reset/Skip/Tick, retardo del timer alineado al segundo), PomodoroDurations, PomodoroOptions (opciones elegibles) y PomodoroText (reloj mm:ss, fases, sesión, tooltip)
src/ZeroBar.Core/Status/NotesStatus.cs — Notas y pendientes (T15d2b): NoteItem/TodoItem, NotesDocument (operaciones puras con límites 500/4000 caracteres y 200 por lista, orden de la vista), NotesFile (notes.json, lectura tolerante) y NotesText (tooltip, pestañas, fecha de nota)
src/ZeroBar.Core/Status/DoNotDisturbStatus.cs — No molestar (T15d3): DoNotDisturbState, DoNotDisturbText (glifos E708/EA8F, tooltip bilingüe, ClickAction Toggle/OpenSettings, Resolve con ByRule) y QuietHoursProfiles (ids de perfil y validación de la prueba)
src/ZeroBar.Core/Status/PowerMenuStatus.cs — Menú de apagado (T17a): PowerAction, PowerMenuState (armar con el primer clic y ejecutar con el segundo; un clic en otra fila desarma) y PowerMenuText (filas según hibernación, glifos, textos y "¿Apagar? Clic de nuevo para confirmar")
src/ZeroBar.Core/Status/WindowSwitcherStatus.cs — Selector de ventanas (T17a): SwitcherEntry y WindowSwitcherText (orden por última activación, filtro sin mayúsculas ni tildes, fila resaltada con vuelta, textos y glifos)
src/ZeroBar.Core/Status/AppLauncherStatus.cs — Aplicaciones (T17b): LauncherItem, LauncherKind (Url, Program, Command por el destino), AppLauncherText (lista JSON en el ajuste items: leer tolerante, serializar, agregar, quitar, mover; nombre por defecto; separar comando y argumentos; glifos)
src/ZeroBar.Core/Status/ControlCenterStatus.cs — Centro de control (T17c): ControlTileState y ControlCenterText (glifos, textos y estados de los mosaicos Wi-Fi, Bluetooth, No molestar y Micrófono a partir de las instantáneas existentes, batería del encabezado, subtítulo de multimedia y fila del plan)
src/ZeroBar.Core/Status/CustomCommandStatus.cs — Comando personalizado (T17e): CommandOutcome, CustomCommandText (intervalos y anchos, ruta JSON con puntos por JsonDocument, primera línea, prefijo, tooltip de hasta 20 líneas, errores por código de salida, tiempo agotado o ruta ausente)
src/ZeroBar.Core/Status/ServerMonitorStatus.cs — Monitor de servidores (T17e): ServerTarget, ServerCheck, ServerSnapshot y ServerMonitorText (leer la lista: URL, host o IP, sin duplicados, máximo 10, líneas inválidas; textos de conteo, tooltip, latencia, motivo, certificado y hora)
src/ZeroBar.Core/Status/NotificationStatus.cs — Notificaciones (T17d): NotificationSnapshot (total, nuevas, disponible) y NotificationText (glifo E91C, número con tope 99+, tooltip es/en con plurales)
src/ZeroBar.Core/Status/NotificationList.cs — lista de notificaciones (T17d2): NotificationAccess, NotificationItem, NotificationGroup y NotificationListText (agrupar por app, título de respaldo, hora relativa es/en, etiquetas del panel; todo puro)
src/ZeroBar.Core/Status/UpdatesStatus.cs — Actualizaciones (T17f): UpdateEntry/UpdateSourceResult/UpdatesSnapshot (cuenta solo software; drivers opcionales aparte), UpdatesRefreshPolicy (6 h, primera a los 2 min, plazos), UpdateCommands (id seguro, comandos y armado de la terminal) y UpdatesText
src/ZeroBar.Core/Status/WallpaperStatus.cs — Fondos de pantalla (T17g): WallpaperText (ajustes carpeta, intervalo y orden; filtro de extensiones, orden por nombre y tope de 500; siguiente fondo aleatorio sin repetir o en orden con vuelta; tooltip y mensajes)
src/ZeroBar.Core/Status/VsCodeStatus.cs — VS Code (T17g): VsCodeRecent y VsCodeText (JSON de history.recentlyOpenedPathsList: carpeta, archivo y workspace, local o remoto; nombre, ruta decodificada, tope por opción; argumentos de Code.exe como lista; glifos y textos)
src/ZeroBar.Core/Status/UpdateParsers.cs — WingetTable (tabla de winget upgrade por posición de columnas, sin comparar la cabecera) y ScoopVersions (comparar versiones, leer manifest.json e install.json, partes de ruta seguras)
src/ZeroBar.Core/Status/VirtualDesktopStatus.cs — VirtualDesktopSnapshot/Entry/RegistryState, VirtualDesktopRules (blob de ids, actual, coincidencia API-registro, solo lectura, rueda, vecino al eliminar) y VirtualDesktopText (T15c)
src/ZeroBar.App/ — app WPF (WinExe)
src/ZeroBar.App/Loc.cs — extensión XAML {l:T 'es', 'en'}
src/ZeroBar.App/AppIcon.cs — ícono de la app (Assets/zerostart.ico) al tamaño pedido; lo usa la ventana de Configuración
src/ZeroBar.App/Program.cs — entrada propia: modos de rescate sin WPF y arranque de la barra
src/ZeroBar.App/App.xaml.cs — arranque, caminos de salida (limpio, excepciones, fin de sesión) y pipe de control
src/ZeroBar.App/StartupTrace.cs — marcas de tiempo del arranque: una línea "arranque (ms …)" al log en el primer render
src/ZeroBar.App/Bar/BarWindow.xaml(.cs) — ventana definitiva de la barra (T5a): WPF sin AllowsTransparency + vidrio de DWM, dos capas (superficies y contenido), hook de ImmersiveColorSet; evento PositionChanged (WM_WINDOWPOSCHANGED)
src/ZeroBar.App/Bar/BackdropWindow.cs — ventana de atrás con Acrílico/Mica (T5b): Window de WPF vacío, dueña de la barra, sigue su rect y orden Z, misma región
src/ZeroBar.App/Bar/AutoHideController.cs — auto-ocultar (T5c): desliza el contenido de WPF y la composición hacia el borde, región por fase, mouse (franja + WM_MOUSELEAVE con gracia), menú que la retiene, WhenTouched
src/ZeroBar.App/Bar/BarController.cs — arma superficies, contenido, región y animación de ancho desde ajustes + tema + anchos medidos; menú del área vacía; elige el fondo efectivo y crea/destruye la BackdropWindow, y le pasa los mismos cambios de superficie a la composición
src/ZeroBar.App/Bar/SurfaceView.cs — una superficie (Border con radio, contorno y relleno) y SurfaceKeys
src/ZeroBar.App/Bar/ZonePanel.cs — panel horizontal con las vistas de widgets de una zona; AllViews() incluye las de adentro de los grupos
src/ZeroBar.App/Bar/BarContextMenu.cs — menú de clic derecho del área vacía (configuración, Administrador de tareas, restaurar la barra)
src/ZeroBar.App/Bar/QuickLinksMenu.cs — menú de clic derecho del botón Zero (tipo Win+X): ítems como datos (Entries, ShutdownEntries) y su ejecución
src/ZeroBar.App/Bar/SubmenuPlacement.cs — ubica los submenús de un ContextMenu de Wpf.Ui (popup Custom: tope con tope o fondo con fondo, derecha/izquierda)
src/ZeroBar.App/Widgets/WidgetView.cs — contrato de las vistas de widget (WidgetView, WidgetContext, WidgetServices)
src/ZeroBar.App/Widgets/WidgetFactory.cs — tipo de widget → vista (todas reales)
src/ZeroBar.App/Widgets/GroupView.cs — Grupo (T17h): cápsula gris (pincel Hover, radio 6, detrás de las vistas) con las vistas hijas creadas por WidgetFactory; sin hijos queda colapsado; Views expone las hijas
src/ZeroBar.App/Widgets/FillerWidgets.cs — vistas de relleno de T5a que quedan (espaciador, separador)
src/ZeroBar.App/Widgets/ClickableCellView.cs — base de los widgets de estado (T9): celda con hover, tooltip y clic izquierdo (el derecho sube a la barra)
src/ZeroBar.App/Widgets/NativeTwinClick.cs — clic de los widgets "X de Windows" (clockwin, volumewin, networkwin, bluetoothwin, controlwin, languagewin, switcherwin, weatherwin): abre la interfaz nativa (URI, Win+tecla, Vista de tareas; languagewin lo resuelve LanguageView con InputSwitchPanel) y alterna como la barra de Windows; ClickableCellView lo usa en vez de OnClick y la vista no crea su panel
src/ZeroBar.App/Widgets/GlyphStatusViews.cs — VolumeView (rueda ±2, clic = panel de volumen), NetworkView (relee al pasar el mouse; clic = panel de Wi-Fi) y BatteryView (colapsa sin batería): glifo de 16 px cambiado en el lugar, suscritos al vigilante entre Loaded y Unloaded
src/ZeroBar.App/Widgets/MediaView.cs — multimedia en la barra (T10a): portada, visualizer de 4 barras (ajuste visualizer off = sin barras ni timer) (timer de 50 ms solo reproduciendo, visible y con animaciones), título/artista, anterior · play/pausa · siguiente, rueda = volumen; colapsa sin sesión
src/ZeroBar.App/Widgets/MediaArt.cs — portada decodificada al tamaño final (DecodePixelWidth), congelada, como ImageBrush UniformToFill
src/ZeroBar.App/Widgets/StatsView.cs — CPU/RAM en la barra (T10b; ajuste show: ambos/solo CPU/solo RAM): dos columnas (o una línea con barra baja), ancho de "100 %" reservado, DispatcherTimer de 2 s solo cargada, clic = Administrador de tareas
src/ZeroBar.App/Widgets/SampledCellView.cs — base de las celdas con timer propio: corre solo cargada y con la barra visible, muestreo inmediato al arrancar (T15a)
src/ZeroBar.App/Widgets/LabelValueContent.cs — contenido etiqueta gris + valor SemiBold (dos columnas o una línea) con el ancho del peor caso reservado (T15a)
src/ZeroBar.App/Widgets/DiskView.cs — Disco en la barra (opción drive): "C:" + % usado, cada 60 s en el pool, clic = DiskPanel (T15a)
src/ZeroBar.App/Widgets/GpuView.cs — GPU en la barra: uso % por PDH cada 2 s en el pool, consulta abierta solo cargada, clic = GpuPanel (T15a)
src/ZeroBar.App/Widgets/TrafficView.cs — Tráfico en la barra: "↓"/"↑" por segundo cada 2 s (GetIfTable2), tooltip con totales, clic = TrafficPanel (T15a)
src/ZeroBar.App/Widgets/MicView.cs — Micrófono en la barra (T15b): como VolumeView sobre la captura (tachado si está silenciado, atenuado sin micrófono), rueda ±2, clic = VolumePanel en modo entrada
src/ZeroBar.App/Widgets/BrightnessView.cs — Brillo en la barra (T15b): glifo E706, tooltip, rueda ±5 % (coalescida), pide una lectura al cargarse, clic = BrightnessPanel
src/ZeroBar.App/Widgets/BluetoothView.cs — Bluetooth en la barra (T15b2): glifo E702 atenuado sin radio, tooltip con conectados, clic = BluetoothPanel
src/ZeroBar.App/Widgets/PowerPlanView.cs — Plan de energía en la barra (T15b2): glifo + nombre del plan (12 px, elipsis a 120 px), clic = PowerPlanPanel
src/ZeroBar.App/Widgets/LanguageView.cs — Idioma en la barra (T15b2): 3 letras y, con barra >= 44 y varias distribuciones, etiqueta gris de la distribución; clic = LanguagePanel (el "Idioma de Windows": InputSwitchPanel)
src/ZeroBar.App/Widgets/WindowTitleView.cs — Título de ventana en la barra (T15c): ícono 16 px + título 12 px, ancho fijo por la opción width, clic = activar la ventana
src/ZeroBar.App/Widgets/WindowControlsView.cs — Controles de ventana (T15c): minimizar/maximizar-restaurar/cerrar con WM_SYSCOMMAND, cerrar rojo #C42B1C al pasar el mouse, atenuados sin ventana o sin la caja de estilo
src/ZeroBar.App/Widgets/RecycleBinView.cs — Papelera en la barra (T15c): glifo E74D atenuado si está vacía, tooltip con cantidad y tamaño
src/ZeroBar.App/Widgets/VirtualDesktopsView.cs — Escritorios virtuales en la barra (T15c): píldoras 24×24 (actual con acento), "+" para crear, clic = cambiar, rueda = anterior/siguiente, menú Cambiar nombre/Eliminar; en solo lectura el clic abre la Vista de tareas
src/ZeroBar.App/Widgets/WeatherView.cs — Clima en la barra (T15d1): glifo de Segoe UI Symbol + temperatura (ancho variable), tooltip con ciudad/sensación/antigüedad, el clic abre WeatherPanel (también sin ciudad); al elegir ciudad guarda por SetWidgetSettings y reabre el panel en la vista nueva; activa el servicio solo con la vista cargada y la barra visible
src/ZeroBar.App/Widgets/PomodoroService.cs — Pomodoro (T15d2): un servicio por proceso (hilo de UI) con el PomodoroState; un DispatcherTimer solo corriendo (cada segundo con vista activa, un disparo al final si no), sonido del sistema y PhaseFinished
src/ZeroBar.App/Widgets/PomodoroView.cs — Pomodoro en la barra (T15d2): glifo E916 y "24:59" (cifras tabulares, gris en descansos, atenuado en pausa), destello de acento de 3 pulsos al terminar una fase, tooltip; el clic abre PomodoroPanel
src/ZeroBar.App/Widgets/NotesStore.cs — Notas (T15d2b): un almacén por proceso (hilo de UI), lee notes.json al primer uso, evento Changed y guardado en segundo plano serializado (gana el último; al soltarlo escribe lo pendiente); sin timers
src/ZeroBar.App/Widgets/NotesView.cs — Notas en la barra (T15d2b): glifo E70B y cantidad de pendientes solo si hay, tooltip; el clic abre NotesPanel
src/ZeroBar.App/Widgets/DoNotDisturbView.cs — No molestar en la barra (T15d3): solo glifo (campana / luna en acento / campana atenuada), sin panel; clic = alternar o abrir ms-settings:notifications, ignora clics mientras alterna; DoNotDisturbView.ClickAsync(watcher) es el clic compartido con el Centro de control
src/ZeroBar.App/Widgets/PowerMenuView.cs — Menú de apagado en la barra (T17a): solo el glifo de encendido y el tooltip; el clic abre PowerMenuPanel; la opción confirm se lee al crear la vistasrc/ZeroBar.App/Widgets/WindowSwitcherView.cs — Selector de ventanas en la barra (T17a): solo el glifo de ventana y el tooltip; el clic abre WindowSwitcherPanel
src/ZeroBar.App/Widgets/AppLauncherView.cs — Aplicaciones en la barra (T17b): un botón de 32 px por ítem con el ícono del shell a 20 px (TasksModel.LoadFileIconAsync), globo para URL, símbolo para comando; sin ítems una celda que abre Configuración → Widgets; lanza con ProcessStartInfo en un hilo aparte
src/ZeroBar.App/Widgets/ControlCenterView.cs — Centro de control en la barra (T17c): solo el glifo de ajustes rápidos y el tooltip; el clic abre ControlCenterPanel; la celda no escucha a ningún vigilante
src/ZeroBar.App/Widgets/CustomCommandView.cs — Comando personalizado en la barra (T17e): SampledCellView con intervalo propio; ejecuta CustomCommandRunner fuera de la UI sin solaparse; texto con prefijo y puntos suspensivos, glifo atenuado sin comando, advertencia con error; el clic ejecuta ya
src/ZeroBar.App/Widgets/ServerMonitorView.cs — Monitor de servidores en la barra (T17e): SampledCellView con intervalo propio y un ServerMonitor por vista; "3/3" en rojo crítico si hay caídos; el clic abre ServersPanel
src/ZeroBar.App/Widgets/NotificationsView.cs — Notificaciones de Windows en la barra (T17d; antes "Notificaciones"): NotificationBellView con clic = ms-actioncenter: (alterna con Win+N), solo se redibuja la barra si cambia el número
src/ZeroBar.App/Widgets/NotificationBellView.cs — base de las celdas de notificaciones (T17d): glifo + total por WNF (acento si hay nuevas sin ver); el clic lo define cada widget
src/ZeroBar.App/Widgets/NotificationCenterView.cs — widget "Notificaciones" (T17d2, tipo notifcenter): la celda de NotificationBellView con clic = NotificationCenterPanel
src/ZeroBar.App/Widgets/UpdatesView.cs — Actualizaciones en la barra (T17f): glifo + cantidad de software pendiente, atenuado si nada respondió, SetActive del servicio con la vista cargada y la barra visible; clic = panel
src/ZeroBar.App/Widgets/WallpaperView.cs — Fondos de pantalla en la barra (T17g): WallpaperController (carpeta, orden, fondo actual, un cambio a la vez) y WallpaperView (glifo, tooltip, rueda = siguiente, clic = panel, DispatcherTimer de un disparo para el cambio automático solo con la vista cargada)
src/ZeroBar.App/Widgets/VsCodeView.cs — VS Code en la barra (T17g): ícono de Code.exe a 20 px por TasksModel.LoadFileIconAsync, glifo atenuado si no está instalado; el clic abre VsCodePanel
src/ZeroBar.App/Widgets/Flyouts/ServersPanel.cs — panel del Monitor de servidores (T17e): fila de 36 por destino (punto, nombre, latencia o motivo, vencimiento del certificado https) y "Comprobar ahora"; escucha al monitor solo abierto
src/ZeroBar.App/Widgets/Flyouts/UpdatesPanel.cs — panel de Actualizaciones (T17f): secciones por fuente y Opcionales en un ThinScrollViewer, botón de acción por fuente (Configuración o terminal visible), fila de winget = actualizar ese paquete, "Buscar ahora"
src/ZeroBar.App/Widgets/Flyouts/WallpaperPanel.cs — panel de Fondos de pantalla (T17g): grilla de miniaturas 16:9 de 3 columnas en un ThinScrollViewer, borde de acento en el fondo actual, decodificación fuera del hilo de UI (3 a la vez), pie Aleatorio / Abrir carpeta; mensaje y "Elegir carpeta" si la carpeta falta o está vacía; suelta las miniaturas al cerrar
src/ZeroBar.App/Widgets/Flyouts/VsCodePanel.cs — panel de VS Code (T17g): filas de 36 por reciente (glifo, nombre, ruta gris, tooltip con la ruta), "Nueva ventana", lectura al abrir fuera del hilo de UI; lanza Code.exe y cierra
src/ZeroBar.App/Widgets/ClockView.cs — reloj (T9; ajuste date: auto/siempre/nunca): hora y fecha corta regionales, DispatcherTimer de un disparo al próximo minuto, resincroniza con SystemEvents (hora, suspensión, formato regional), ancho estable
src/ZeroBar.App/Widgets/Cells.cs — piezas de las vistas de relleno (celda con hover y apretado, cajas grises, textos, glifos)
src/ZeroBar.App/Widgets/Motion.cs — movimiento de la interfaz: Animate (animación que suelta el reloj al terminar y respeta los ajustes), entradas (fundido/desplazamiento/escala), PressVisual (hover y apretado: ícono = se achica, fila = se atenúa) y PopupMotion (aparición y cierre animados de popups)
src/ZeroBar.App/Widgets/PopupDismiss.cs — cierre de los popups de los widgets: foco al abrir, Esc (con gancho opcional onEscape para que el contenido lo atienda primero) y pérdida de foco (clic en otra app) lo cierran (con gancho opcional close para cerrar animado)
src/ZeroBar.App/Widgets/Flyouts/FlyoutHost.cs — base de los paneles flotantes (F1): Popup anclado a la celda, arriba/abajo según el borde, HoldBar, toggle con guarda de 250 ms, pie y botón-glifo compartidos; FlyoutContent es el contrato del contenido
src/ZeroBar.App/Widgets/Flyouts/NotificationCenterPanel.cs — panel de Notificaciones (T17d2, 360 px): lista agrupada por app (logo, Borrar, tarjetas con título/cuerpo/hora y ×), estados vacío / sin permiso / no disponible, pie con No molestar y centro de Windows; relee al abrir y cuando WNF avisa, sin timers
src/ZeroBar.App/Widgets/Flyouts/ClockPanel.cs — panel del reloj: hora con segundos (tic de 1 s solo abierto), fecha larga + semana ISO, encabezado (mes/año con vista de meses, Hoy, flechas), calendario con columna de semana y días clicables, línea del día elegido, otros relojes y pie doble (Fecha y hora / notificaciones)
src/ZeroBar.App/Widgets/Flyouts/FlatSlider.cs — slider plano propio (F2): pista 4 px, pulgar 18 px, clic/arrastre con captura/rueda/teclado; ValueChanged solo por el usuario; Maximum, pasos, ReadOnly y DragCompleted (progreso de multimedia)
src/ZeroBar.App/Widgets/Flyouts/VolumePanel.cs — panel del volumen (F2): silencio + slider + nivel, lista de salidas (clic = predeterminada), pie al mezclador; con AudioPanelKind.Input es el panel del micrófono (T15b): lista de entradas, medidor de nivel bajo el slider (timer de 50 ms y flujo de captura solo abierto), pie a Configuración de sonido
src/ZeroBar.App/Widgets/Flyouts/MeterBar.cs — medidor de 4 px (riel + relleno acento o rojo crítico) de los paneles de Disco y GPU (T15a)
src/ZeroBar.App/Widgets/Flyouts/DiskPanel.cs — panel de Disco: fila por unidad fija con medidor (clic = abrir en el Explorador), lectura nueva al abrir, pie a Almacenamiento (T15a)
src/ZeroBar.App/Widgets/Flyouts/GpuPanel.cs — panel de GPU: adaptador, uso, VRAM dedicada con medidor, pie al Administrador de tareas (T15a)
src/ZeroBar.App/Widgets/Flyouts/TrafficPanel.cs — panel de Tráfico: bajada/subida actuales, totales de la sesión, interfaces activas con su velocidad, pie a Estado de la red (T15a)
src/ZeroBar.App/Widgets/Flyouts/BrightnessPanel.cs — panel de Brillo (T15b): una fila por pantalla ajustable (nombre + FlatSlider), mensaje gris sin pantallas, lectura nueva al abrir, pie a Configuración de pantalla
src/ZeroBar.App/Widgets/Flyouts/BluetoothPanel.cs — panel de Bluetooth (T15b2): interruptor del radio, dispositivos emparejados (Conectado en gris, informativos), pie a ms-settings:bluetooth
src/ZeroBar.App/Widgets/Flyouts/PowerPlanPanel.cs — panel de Plan de energía (T15b2): esquemas con marca en el activo, clic = activar sin cerrar, pie a ms-settings:powersleep
src/ZeroBar.App/Widgets/Flyouts/LanguagePanel.cs — panel de Idioma (T15b2): distribuciones agrupadas por idioma con marca, clic = WM_INPUTLANGCHANGEREQUEST a la ventana de antes del panel, pie a ms-settings:regionlanguage
src/ZeroBar.App/Widgets/Flyouts/InputSwitchPanel.cs — réplica dibujada del panel "Distribución del teclado" de Windows 11 (clic de languagewin): encabezado con Win + Barra espaciadora, una fila de 56 px por perfil de entrada (abreviatura, idioma, distribución; la activa con pastilla de acento), clic = cambiar como LanguagePanel, pie "Más opciones de teclado"
src/ZeroBar.App/Widgets/Flyouts/RecycleBinPanel.cs — panel de la Papelera (T15c): cantidad y tamaño, Abrir (shell:RecycleBinFolder) y Vaciar (confirmación propia de Windows, la barra de propietaria), pie de almacenamiento
src/ZeroBar.App/Widgets/Flyouts/WeatherPanel.cs — panel del Clima (T15d1): ciudad y "Actualizado", tiempo actual en grande, sensación/humedad/viento, tira "Por hora" (8 horas de a 3 h del día elegido), 7 días clicables en columnas fijas (tocar uno cambia la tira; el elegido queda con el fondo de hover), pie de atribución a Open-Meteo; modo búsqueda de ciudad (caja con espera de 400 ms, hasta 5 resultados) y nombre clicable para cambiarla; pide dato nuevo al abrir si tiene más de 10 min
src/ZeroBar.App/Widgets/Flyouts/PomodoroPanel.cs — panel del Pomodoro (T15d2): fase y sesión, tiempo en 40 px, MeterBar de avance, Iniciar/Pausar/Reanudar, Reiniciar (oculto sin empezar) y Saltar; Espacio/Enter = botón principal
src/ZeroBar.App/Widgets/Flyouts/NotesPanel.cs — panel de Notas (T15d2b): pestañas Pendientes/Notas (la última queda en la sesión), caja + lista de pendientes (casilla, borrar al pasar el mouse, Borrar completados) y caja de varias líneas + lista de notas (copiar/borrar al pasar el mouse; Ctrl+Enter guarda)
src/ZeroBar.App/Widgets/Flyouts/PowerMenuPanel.cs — panel del Menú de apagado (T17a): filas de 36 px (bloquear, cerrar sesión, suspender, hibernar si hay, reiniciar, apagar), fila armada con relleno de acento y DispatcherTimer de 3 s solo armada; cierra el panel antes de ejecutarsrc/ZeroBar.App/Widgets/Flyouts/WindowSwitcherPanel.cs — panel del Selector de ventanas (T17a): búsqueda con foco, filas de 40 px (ícono, título, app, cerrar al pasar el mouse), Arriba/Abajo/Enter, clic activa, rueda cierra; se rearma con TasksModel.Changed solo abierto
src/ZeroBar.App/Widgets/Flyouts/ControlCenterPanel.cs — panel del Centro de control (T17c): mosaicos 2×2 (Wi-Fi, Bluetooth, No molestar, Micrófono), sliders de volumen y brillo (FlatSlider), fila de multimedia con portada de 36, fila del plan (cambia el cuerpo por la lista de PowerPlanPanel; Esc vuelve) y pie a Configuración; se engancha a los nueve vigilantes solo abierto y reutiliza las acciones de los widgets sueltos
src/ZeroBar.App/Widgets/Flyouts/DesktopRenamePanel.cs — panel chico para renombrar un escritorio virtual (T15c): caja de texto con foco, Guardar/Cancelar, Enter guarda
src/ZeroBar.App/Widgets/Flyouts/FlatTextBox.cs — caja de texto plana de los paneles (alto 32, borde del marco, radio 4); la usan DesktopRenamePanel, WeatherPanel y NotesPanel; CreateMultiline (alto 72) y WithHint (aviso gris alineado con el cursor medido)
src/ZeroBar.App/Widgets/Flyouts/WifiPanel.cs — panel de Wi-Fi (F3): interruptor del radio, tarjeta de la conexión actual, redes cercanas (fila que se expande con contraseña; Esc y foco resueltos adentro), estados sin permiso/sin adaptador/radio apagado, pie a Configuración
src/ZeroBar.App/Widgets/Flyouts/MediaPanel.cs — panel de multimedia (T10a): portada 274×154, título, progreso con FlatSlider (Seek al soltar; tick de 1 s solo abierto y reproduciendo), controles, pie con la app y lista de fuentes desplegable, Espacio = play/pausa
src/ZeroBar.App/Widgets/Flyouts/ToggleSwitch.cs — interruptor plano propio (F3): píldora 40×20, acento al encender, Clicked sin cambiar IsOn
src/ZeroBar.App/Widgets/Flyouts/ThinScrollViewer.cs — lista con barra de desplazamiento fina propia superpuesta (pulgar 4 px, hover, arrastre, rueda de 3 filas animada); la usan Wi-Fi y Volumen
src/ZeroBar.App/Widgets/Flyouts/FlatCheckBox.cs — casilla plana propia (caja 18×18, acento al marcar, Pop del check, Toggled solo por el usuario); "Conectar automáticamente" del panel de Wi-Fi
src/ZeroBar.App/Widgets/TasksView.cs — widget de tareas (T6): TasksView (ajuste, desborde con popup) y TaskButtonView (clics, menú, arrastre de fijadas)
src/ZeroBar.App/Widgets/DragHover.cs — arrastres de otra ventana sobre la barra: DragSpring (espera de un disparo: 500 ms activar, 800 ms abrir carpeta) y DragPayload (archivos del arrastre, efecto a devolver: nunca Move)
src/ZeroBar.App/Widgets/TaskPreview.cs — vista previa de ventanas de Tareas (T18): TaskPreviewController (espera de 400 ms, cierre 300 ms, un panel por TasksView, retiene la barra) y TaskPreviewWindow (ventana WPF opaca NOACTIVATE con tarjetas, miniaturas DWM, lista si hay más de 6)
src/ZeroBar.App/Widgets/TrayView.cs — widget de bandeja (T8): TrayView (chevron, íconos de la barra, desplegable con popup, resolución del soltado), ITrayDragOwner y TrayCellView (reenvío de clics y hover a la app dueña, arrastre con fantasma)
src/ZeroBar.App/Widgets/StartView.cs — botón Zero (T7): ícono de ZeroStart, clic → toggle-at (o Inicio nativo si no responde); publica su anclaje en StartAnchorCache tras cada render; clic derecho abre QuickLinksMenu
src/ZeroBar.App/Tasks/TasksModel.cs — estado del widget de tareas: fijadas (settings o Windows), resolución e íconos con generación, ventanas abiertas, botones y acciones
src/ZeroBar.App/Tray/TrayModel.cs — estado del widget de bandeja: íconos de NotificationArea sin ocultos ni volumen/red/energía, repartidos barra/desplegable (arrastre en settings.json + registro de Windows), por eventos y agrupado
src/ZeroBar.App/Theming/ThemeService.cs — tema vigente (theme.json + claro/oscuro y acento de Windows) aplicado a recursos y a Wpf.Ui; transparencia del sistema
src/ZeroBar.App/Theming/BarResources.cs — pinceles de la paleta como recursos de la aplicación
src/ZeroBar.App/Live/ConfigWatcher.cs — vigila settings.json y theme.json con debounce de 200 ms; ignora los guardados propios
src/ZeroBar.App/Settings/SettingsWindow.xaml(.cs) — ventana de Configuración (T11a): FluentWindow normal con NavigationView (General, Apariencia, Widgets, Presets, Acerca de), BringToFront, guarda al cerrar
src/ZeroBar.App/Onboarding/OnboardingWindow.xaml(.cs) — bienvenida del primer arranque (T13a): iniciar con Windows y cómo volver a la barra de Windows; guarda OnboardingShown, no modal
src/ZeroBar.App/Settings/SettingsContext.cs — contexto de las páginas: Current, Theme (ThemeService), Monitor, Update (aplica en vivo con SettingsStore.Apply y guarda diferido 300 ms), Flush, DialogHost, Reopen, RestoreAndExit
src/ZeroBar.App/Settings/SettingsPage.cs — enum de páginas de la Configuración
src/ZeroBar.App/Settings/PageHeader.xaml(.cs) — encabezado de página (baldosa de glifo, título, subtítulo)
src/ZeroBar.App/Settings/SettingCard.cs — CardControl con título, descripción y baldosa de glifo opcional
src/ZeroBar.App/Settings/GlyphTile.cs — baldosa 36×36 con glifo Fluent y tinte del acento vigente
src/ZeroBar.App/Settings/SettingsStyles.xaml — estilos compartidos de las páginas (GroupHeader, Secondary, ErrorText, ChoiceTile, listas)
src/ZeroBar.App/Settings/Pages/GeneralPage.xaml(.cs) — Iniciar con Windows, Idioma (reabre la ventana), Restaurar la barra de Windows y salir (con confirmación)
src/ZeroBar.App/Settings/Pages/AboutPage.xaml(.cs) — nombre, descripción, versión y carpeta de datos
src/ZeroBar.App/Settings/Pages/AppearancePage.xaml(.cs) — Apariencia (T11b): vista previa, modo (4 tiles), posición, tamaño y forma, contorno, fondo, auto-ocultar, animaciones y tema compartido (theme.json por ZeroTheme.Save + ThemeService.Reload)
src/ZeroBar.App/Settings/BarPreviewView.cs — vista previa en vivo: dibuja con DrawingContext el escritorio, las superficies de BarPreviewLayout (paleta, fondo efectivo, contorno) y los marcadores de widgets
src/ZeroBar.App/Settings/SettingSlider.cs — slider entero con valor numérico a la derecha; ValueChanged solo por el usuario
src/ZeroBar.App/Settings/DesktopBrush.cs — escritorio de la vista previa: fondo de pantalla del usuario (registro o TranscodedWallpaper) o gradiente del acento
src/ZeroBar.App/Settings/Pages/WidgetsPage.xaml(.cs) — Widgets (T11c): tres columnas de fichas con arrastrar y soltar (DragDrop de WPF + línea de inserción), ajustes del widget elegido y catálogo para agregar
src/ZeroBar.App/Settings/Pages/PresetsPage.xaml(.cs) — Presets: tarjeta de deshacer, tarjetas de los presets de fábrica y de los guardados (vista previa con BarPreviewView en un monitor virtual de 1000×450, nombre, descripción, Aplicar, insignia "En uso", borrar) y diálogo para guardar la barra actual; todo por PresetApplier + SettingsContext.Update
src/ZeroBar.App/Settings/WidgetCard.cs — ficha de un widget (agarradera, glifo, nombre, × al hover, borde de acento si está elegida; GroupId si está dentro de un grupo)
src/ZeroBar.App/Settings/GroupContainer.cs — recuadro sangrado bajo la ficha de un grupo con las fichas de sus widgets, texto de vacío e indicador de inserción; destino del arrastre
src/ZeroBar.App/Shell/ShellHost.cs — oculta la nativa, registra el AppBar, ManagedShell, pantalla completa, TaskbarCreated y restauración
src/ZeroBar.App/Shell/RescueModes.cs — --restore-taskbar [--deep], --quit, --watchdog, --watchdog-launch
src/ZeroBar.App/Shell/ControlPipe.cs — cliente y servidor del pipe ZeroBar.Control (dúplex; responde get-start-anchor desde StartAnchorCache)
src/ZeroBar.App/Shell/StartAnchorCache.cs — último anclaje del Inicio publicado por el botón Zero (referencia inmutable, sin locks; lo lee el hilo del pipe)
src/ZeroBar.App/Shell/ZeroStartClient.cs — cliente del pipe ZeroStart.Show (toggle-at, 300 ms, fuera del hilo de UI; si está instalado y cerrado lo lanza con --background según el ajuste; fallback al Inicio nativo)
src/ZeroBar.App/Shell/StartupSync.cs — sincroniza el valor Run "ZeroBar" con LaunchAtStartup (Debug no toca el registro)
src/ZeroBar.App/Assets/zerostart.ico — ícono del botón Zero (copia de ZeroStart, Resource)
src/ZeroBar.App/Shell/SelfProcess.cs — relanza el propio exe con otros argumentos
src/ZeroBar.App/Shell/UiStallMonitor.cs — diagnóstico: Dispatcher.Hooks, al log las tareas del hilo de UI de ≥ 200 ms sin bombear (otras apps esperan a ese hilo) y una vez los módulos ajenos cargados
src/ZeroBar.App/Shell/MemoryTrimmer.cs — GC compactante + recorte del working set 30 s después de la última interacción (BarController.BusyChanged, ventanas propias) (T13c)
src/ZeroBar.App/Shell/CrashSimulator.cs — solo Debug: ZB_CRASH=1|2|3 simula crashes a los 3 s
src/ZeroBar.App/app.manifest — DPI PerMonitorV2
src/ZeroBar.App/runtimeconfig.template.json — ajustes de GC
tests/ZeroBar.Core.Tests/ — pruebas xUnit de Core (humo, BarGeometry, AutoHidePolicy, RegionPlan, SurfaceTransitions, BarPalette, BackdropResolver, ZoneLayout, SettingsStore (Apply/Flush), ZeroTheme, PipeProtocol, LaunchMode, TaskbarStateFile, SafeSteps, RateLimiter, RehideThrottle, TaskbarPolicy, Tasks)
tests/ZeroBar.Core.Tests/TasksTests.cs — pruebas del widget de tareas: AppIdentity, TaskList, TaskActions, PinList, TaskMetrics y BarSettings.Pinned
tests/ZeroBar.Core.Tests/PreviewLayoutTests.cs — pruebas de T18: FitThumbnail (proporción, centrado, tamaños 0), Place (arriba/abajo, límites del área de trabajo), UseList y el ajuste preview
tests/ZeroBar.Core.Tests/JumpListTests.cs — pruebas de jump lists con bytes armados a mano: ShellLinkSize, Parse, hash/AUMID candidatos, PackageAssets y filas del menú
tests/ZeroBar.Core.Tests/TrayTests.cs — pruebas de la bandeja: normalización de rutas, emparejamiento por GUID y por ruta, filtro de GUID del sistema, medidas, claves, Split, mover, hueco de soltado y TraySettings
tests/ZeroBar.Core.Tests/StartAnchorTests.cs — pruebas de StartAnchor
tests/ZeroBar.Core.Tests/StatusTests.cs — pruebas de T9: demora del reloj, glifos por rango (volumen, red, batería), tooltips es/en e igualdad de instantáneas
tests/ZeroBar.Core.Tests/CalendarTests.cs — pruebas de F1: grilla del calendario (inicio de semana, bisiesto, hoy), navegación de meses y límites, color de contraste
tests/ZeroBar.Core.Tests/ClockPanelTests.cs — panel del reloj: semana ISO, día relativo es/en, línea del día, hora con segundos, otros relojes (diferencia, mañana/ayer, parseo y límites)
tests/ZeroBar.Core.Tests/SliderTests.cs — pruebas de F2: SliderMath (bordes, clamp, redondeo, ida y vuelta) y orden de AudioOutput
tests/ZeroBar.Core.Tests/WifiTests.cs — pruebas de F3: WifiList.Arrange (dedupe, orden, conectada excluida, SSID vacío) y textos/glifos de WifiText es/en
tests/ZeroBar.Core.Tests/MediaTests.cs — pruebas de T10a: MediaSnapshot (igualdad con lista), MediaTimeline (extrapolación, tope, m:ss / h:mm:ss), Visualizer (silencio, desfase por barra, ataque/caída), MediaText (es/en, nombre limpio del AUMID) y SliderMath con otro máximo
tests/ZeroBar.Core.Tests/StatsTests.cs — pruebas de T10b: CpuUsage.FromTimes (reposo, carga, tope, delta 0, contadores que retroceden) y StatsText (valores, tooltip es/en con decimales de cada cultura)
tests/ZeroBar.Core.Tests/SystemWidgetsTests.cs — pruebas de T15a: ByteFormat, DiskText y la opción drive, GpuUsage/GpuText, TrafficMath/TrafficMeter/TrafficText
tests/ZeroBar.Core.Tests/MicBrightnessTests.cs — pruebas de T15b: MicText (glifos, tooltips, rueda, medidor), BrightnessMath, BrightnessWriteGate (coalescencia), BrightnessText (nombres, orden, tooltip), BrightnessSnapshot y el registro de los dos tipos
tests/ZeroBar.Core.Tests/BluetoothPowerLanguageTests.cs — pruebas de T15b2: BluetoothText, PowerPlanText, LanguageText (abreviaturas con diacríticos, etiquetas, tooltip, agrupación), igualdad de instantáneas y registro de los 3 tipos
tests/ZeroBar.Core.Tests/LanguageIndicatorTests.cs — pruebas del Idioma como el indicador de Windows: ESP/LAA y ENG/US de las tres distribuciones verificadas, tabla KLID → etiqueta, respaldo heurístico, segunda línea del "Idioma de Windows" y reconocimiento del nombre UIA del indicador nativo
tests/ZeroBar.Core.Tests/WindowAndRecycleBinTests.cs — pruebas de T15c: ForegroundRules, WindowTitleText, WindowControlsText, RecycleBinText, opción width y registro de los tipos
tests/ZeroBar.Core.Tests/WeatherTests.cs — pruebas del Clima (T15d1): parseo de las respuestas guardadas, códigos WMO (descripción y glifo día/noche), formatos, pronóstico por hora (parseo, caché vieja sin hourly, Pick, etiquetas), tooltip, decisiones de refresco y retroceso, caché, opciones y registro
tests/ZeroBar.Core.Tests/PomodoroTests.cs — pruebas del Pomodoro (T15d2): ciclo y numeración de sesiones, pausa/reanudar, reiniciar, saltar, tick, cambio de duraciones, retardo del timer, reloj, textos, opciones y registro
tests/ZeroBar.Core.Tests/NotesTests.cs — pruebas de Notas (T15d2b): operaciones y límites del documento, orden, notes.json (ida y vuelta, lectura tolerante), textos y registro
tests/ZeroBar.Core.Tests/DoNotDisturbTests.cs — pruebas de No molestar (T15d3): glifo, atenuado, acción del clic, tooltips, Resolve/ByRule, validación de ids de perfil y registro
tests/ZeroBar.Core.Tests/PowerMenuSwitcherTests.cs — pruebas de T17a: filas del menú de apagado, máquina de confirmación, opción confirm, registro de los dos widgets; orden, filtro y resaltado del selector de ventanas
tests/ZeroBar.Core.Tests/AppLauncherTests.cs — pruebas de T17b: clase de destino, nombre por defecto, JSON tolerante, agregar/quitar/mover, máximo 12, separar comando
tests/ZeroBar.Core.Tests/ControlCenterTests.cs — pruebas de T17c: estados y textos de los mosaicos (Wi-Fi, Bluetooth con plural, No molestar, Micrófono), batería, subtítulo de multimedia, fila del plan y registro del widget
tests/ZeroBar.Core.Tests/WallpaperTests.cs — pruebas de T17g: extensiones, filtro y tope, siguiente (aleatorio sin repetir, en orden con vuelta, actual desconocido), intervalo y orden, tooltip, opciones y registro del widget
tests/ZeroBar.Core.Tests/GroupTests.cs — pruebas de T17h: tipo group y catálogo, settings con y sin children, Normalize (un nivel, tasks afuera, tipos y ids únicos con hijos), Remove/desagrupar, SetWidgetSetting, Move, MoveIntoGroup, AddToGroup, SameWidgets y vista previa
tests/ZeroBar.Core.Tests/PresetsTests.cs — pruebas de presets: los 10 de fábrica (normalizan igual, ids únicos), Apply/RestoreBackup/SaveCurrent/Delete, ajustes de widgets por tipo, normalización, JSON viejo y de ida y vuelta, Matches
tests/ZeroBar.Core.Tests/VsCodeTests.cs — pruebas de T17g: recientes de VS Code desde Fixtures/vscode-recents.json (local, remoto, UNC, workspace, entradas mal formadas, tope), argumentos de lanzamiento, glifos, opción y registro del widget
tests/ZeroBar.Core.Tests/Fixtures/vscode-recents.json — muestra del valor history.recentlyOpenedPathsList de state.vscdb (hecha a mano con el formato conocido)
tests/ZeroBar.Core.Tests/CustomCommandTests.cs — pruebas de T17e: ruta JSON, primera línea, prefijo, intervalos y anchos, errores y tooltip, registro del widget
tests/ZeroBar.Core.Tests/ServerMonitorTests.cs — pruebas de T17e: lista de destinos (válidos, inválidos, duplicados, máximo 10), conteo, tooltip, latencia y motivos, certificado, hora y registro del widget
tests/ZeroBar.Core.Tests/NotificationTests.cs — pruebas de T17d: número y tope, tooltip es/en (plurales, nuevas, sin conteo), HasUnseen y registro del widget
tests/ZeroBar.Core.Tests/NativeTwinTests.cs — pruebas de los "X de Windows": registro junto a su widget propio, mapeo NativeTwinOf, nombres es/en, glifo y ancho de preview del propio, sin panel, normalizar los deja junto al propio
tests/ZeroBar.Core.Tests/NotificationListTests.cs — pruebas de T17d2: agrupación por app (orden de grupos y de ítems, empates, sin AUMID, mayúsculas), limpieza de textos y título de respaldo, hora relativa es/en (ahora, minutos, hoy, ayer, fecha corta con año, desfase), etiquetas y registro del widget "notifcenter"
tests/ZeroBar.Core.Tests/UpdatesTests.cs — pruebas de T17f: WingetTable (salida real del spike, ids con espacios, 2.ª tabla, spinner, nombres anchos), ScoopVersions, conteo y textos, política de 6 h, ids seguros y comandos de terminal, registro del widget
tests/ZeroBar.Core.Tests/Fixtures/ — respuestas reales recortadas de Open-Meteo (pronóstico en °C y °F, geocodificación de Córdoba) y la salida real de winget upgrade (winget-upgrade.txt), copiadas a la salida del test
tests/ZeroBar.Core.Tests/VirtualDesktopTests.cs — pruebas de T15c (escritorios): blob de ids, actual, nombres por defecto, rueda, vecino al eliminar, coincidencia API-registro, solo lectura y registro del tipo
tests/ZeroBar.Core.Tests/BarPreviewTests.cs — pruebas de T11b: BarPreviewLayout (superficies = BarGeometry escaladas, modos, marcadores dentro de su superficie, tareas comprimidas, contorno, DPI), DesktopPreview y AppearanceChoices
tests/ZeroBar.Core.Tests/WidgetOptionsTests.cs — pruebas de T11c: lectura de ajustes por widget con default, nombres y glifos del catálogo (las de MoveToSlot, SetWidgetSetting, IsPresent y SameWidgets están en ZoneLayoutTests)
tests/ZeroBar.Core.Tests/Startup/StartupEntryTests.cs — pruebas de StartupEntry (comando, escribir/borrar/nada, mayúsculas, argumento de más)
spikes/ManagedShellProbe/ — prototipo descartable del spike T2a (fuera de ZeroBar.sln)
spikes/BorderRenderProbe/ — prototipo descartable del spike T2b (fuera de ZeroBar.sln): técnicas a/a2/b1/b2/c2
spikes/BorderRenderProbe/Surfaces.cs — las técnicas (ventana layered, ventana glass + región, ventana por isla, composición detrás)
spikes/BorderRenderProbe/Program.cs — fondo de prueba, capturas, hit-test y mediciones (--measure, --hold, --midshots)
spikes/BorderRenderProbe/run-all.sh · run-idle2.sh · dwm-cost.ps1 · summarize.ps1 — corridas de medición y resumen
spikes/BorderRenderProbe/shots/ — recortes de esquinas ×6, franjas sobre fondo claro/oscuro/rayas, cuadros de la animación
spikes/BorderRenderProbe/results/ — JSON por técnica, dwm-cost.csv, run.log
