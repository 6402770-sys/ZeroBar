# Spike T2a: ManagedShell en Windows 11 26300

Fecha: 2026-12-05. Máquina: Windows 11 Pro 26300 (Insider), un monitor 2560×1440 al 100 %, .NET SDK 11.0.100,
runtime 10.0.15. Paquete: **ManagedShell 0.0.379** (lib `net10.0-windows7.0`, commit `da2dfa2`).
Prototipo: `spikes/ManagedShellProbe/` (fuera de `ZeroBar.sln`). Entorno con **RoundedTB** y **TranslucentTB**
corriendo (tocan la barra nativa; pueden influir en los resultados del Explorador).

> Licencia: el paquete es **Apache-2.0**, no MIT como dice SPEC §Stack. Compatible, pero hay que corregir SPEC y
> conservar el aviso de licencia si se copia código.

## Resumen
- Funciona en 26300 y en .NET 10 sin cambios: AppBar abajo de 48 px con espacio reservado, ventanas abiertas con
  ícono y título, bandeja con **todos** los íconos (también los que el Explorador tiene en el desborde), clic izquierdo
  y derecho reenviados, restauración en salida normal.
- Problemas serios: (1) oculta la barra nativa poniéndola en **auto-ocultar** (estado del usuario) y ese estado puede
  quedar persistido; (2) tras un reinicio del Explorador **pierde el espacio reservado** si no se re-registra el AppBar;
  (3) si el hilo de UI se cuelga, se cuelgan también las llamadas de otras apps a `SHAppBarMessage`/`Shell_NotifyIcon`
  (su `Shell_TrayWnd` falso vive en nuestro hilo de UI); (4) dos `DispatcherTimer` de 100 ms (polling) siempre activos;
  (5) el clic izquierdo del ícono de volumen manda **Win+A con `SendInput`**.
- **Recomendación: usar en parte** (detalle al final).

## Pruebas en vivo
Antes de empezar: barra nativa visible, sin auto-ocultar, área de trabajo `0,0,2560,1392`. Al terminar: igual
(verificado también tras un reinicio forzado del Explorador). Sin teclas en ningún momento.

| Prueba | Barra nativa después | AppBar / bandeja / tareas | Qué hay que hacer |
|---|---|---|---|
| Salida normal (evento `Quit`) | Visible, `Default`, área OK | — | Receta de salida normal. |
| Reinicio del Explorador, sin manejo propio | Oculta (la re-oculta el timer de ManagedShell) | Barra visible y topmost, **área de trabajo perdida** (`…,1440`); bandeja 8 íconos y tareas OK | Re-registrar el AppBar en `TaskbarCreated`. |
| Reinicio del Explorador, con manejo de `TaskbarCreated` | Oculta | Área `…,1392` recuperada; bandeja OK (TranslucentTB volvió a los ~3 s) | Ver receta. |
| Excepción en el Dispatcher, **sin** handler | Oculta + auto-ocultar; el proceso quedó colgado ("no responde") y bloqueó `SHAppBarMessage` de otros procesos | — | Handler obligatorio. |
| Excepción en el Dispatcher, con handler | Restaurada a los 27 ms de la excepción | Proceso vivo >70 s sin salir | `Environment.Exit` tras restaurar: sale en ~1 s. |
| `taskkill /f`, sin watchdog | Visible pero **en auto-ocultar**, área completa | Íconos registrados con nosotros se pierden hasta un `TaskbarCreated` | `--restore-taskbar` (restaura + difunde `TaskbarCreated`). |
| `taskkill /f`, con watchdog | Restaurada ~110 ms después | — | Watchdog. |
| Reinicios forzados posteriores del Explorador | Arrancó **en auto-ocultar** aunque el estado en vivo ya estaba en `Default` | — | Salida limpia del Explorador con estado `Default` (ver riesgo 1). |

## Qué funciona (con la API exacta)
| Necesidad | API de ManagedShell | Resultado |
|---|---|---|
| Inicializar | `new ShellManager(ShellManager.DefaultShellConfig)` (struct `ShellConfig`) en el hilo de UI, con `Application.Current` ya creado (lo usa `FullScreenHelper`) | OK. Ctor 82–123 ms (Debug, JIT). |
| AppBar | subclase de `ManagedShell.AppBar.AppBarWindow(appBarManager, explorerHelper, fullScreenHelper, AppBarScreen.FromPrimaryScreen(), AppBarEdge.Bottom, AppBarMode.Normal, 48)` | OK: rect `0,1392,2560,1440`, área de trabajo `0,0,2560,1392`. |
| Ocultar/mostrar nativa | `shellManager.ExplorerHelper.HideExplorerTaskbar = true/false` | OK en salida normal (ver riesgos). |
| Ventanas abiertas | `shellManager.Tasks.GroupedWindows` (`ICollectionView` filtrada por `ShowInTaskbar`, agrupada por `Category`); ítem `ApplicationWindow` (`Title`, `Icon`, `State`, `AppUserModelID`, `Handle`) | OK: 5–6 ventanas con ícono y título. `TasksService.Windows` es `internal`: solo se accede por `GroupedWindows`/`CreateGroupedWindowsCollection()`. |
| Activar ventana | `ApplicationWindow.BringToFront()`; si `State == Active` → `Minimize()` | OK con **clic real** (Explorador de archivos pasó al frente). Invocado sin input del usuario, Windows lo bloquea (la ventana parpadea: `State = Flashing`), como es esperable. |
| Bandeja | `shellManager.NotificationArea.AllIcons` / `PinnedIcons` / `UnpinnedIcons` (`ICollectionView`) o `TrayIcons` (`ObservableCollection<NotifyIcon>`); `NotifyIcon.Icon`, `Title`, `Path`, `GUID`, `IsPinned` | OK: 8 íconos (IDM, TranslucentTB, Quitar hardware, Claude, Discord, RoundedTB, Volumen, Wallpaper Engine). |
| Clics de bandeja | `NotifyIcon.IconMouseDown/IconMouseUp(MouseButton, MouseHelper.GetCursorPositionParam(), GetDoubleClickTime())`; también `IconMouseEnter/Leave/Move` y `Placement` | OK: derecho en TranslucentTB abrió su menú; izquierdo en "Quitar hardware" abrió el menú del Explorador (`#32768`). |
| Pantalla completa | `AppBarWindow` escucha `FullScreenHelper.FullScreenApps` y baja de topmost (`OnFullScreenEnter/Leave`, virtuales) | Ver §Pantalla completa. |

**Íconos ocultos/desborde**: en el registro (`HKCU\Control Panel\NotifyIconSettings`) ninguna app tiene `IsPromoted`,
o sea que en la barra nativa todos estaban en el desborde, y ManagedShell los recibe todos: al arrancar crea su propio
`Shell_TrayWnd` topmost y difunde `TaskbarCreated`, así que cada app vuelve a registrar sus íconos con nosotros.
**No** aparecen red ni batería (en Win11 no son íconos de notificación): ZeroBar los necesita como widgets propios
(ya previsto en T9). El de volumen sí aparece (GUID `7820ae73-…`).

## Lo que no funciona o hay que corregir
1. **Auto-ocultar como mecanismo de ocultado.** `ExplorerHelper.HideTaskbar()` hace `ABM_SETSTATE(AutoHide)` +
   `SWP_HIDEWINDOW` sobre la barra nativa, y guarda el estado original solo en un `static` en memoria. Observado:
   - Salida normal: vuelve a `Default`, bien.
   - `taskkill /f`: la nativa queda **en auto-ocultar** (aparece solo al pasar el mouse) y el área de trabajo ocupa
     toda la pantalla.
   - Tras un reinicio forzado del Explorador con ZeroBar corriendo, el Explorador nuevo **siguió arrancando en
     auto-ocultar** en reinicios forzados posteriores aunque el estado en vivo se había devuelto a `Default`
     (`StuckRects3` seguía diciendo "no auto-ocultar"). Solo se corrigió con una **salida limpia del Explorador**
     (`PostMessage(Shell_TrayWnd, 0x5B4)` y relanzar `explorer.exe`) con el estado en `Default`. O sea: el Explorador
     persiste ese estado en algún lado al salir y lo recupera; un `ABM_SETSTATE(Default)` en vivo no alcanza para
     dejar limpio lo persistido si el Explorador se mata antes de guardar.
   - Consecuencia: el estado original del usuario hay que **guardarlo en disco** (settings de ZeroBar) antes de
     ocultar, y restaurarlo en todos los caminos (incluido `--restore-taskbar` y un watchdog).
2. **Reinicio del Explorador.** ManagedShell re-oculta la barra nativa sola (timer de 100 ms) y la bandeja y las tareas
   sobreviven, pero **no re-registra el AppBar**: el área de trabajo vuelve a `0,0,2560,1440` y las ventanas
   maximizadas tapan la barra. Hay que manejar `TaskbarCreated` (ver receta).
3. **Bloqueo del sistema si se cuelga el hilo de UI.** El `Shell_TrayWnd` falso de `TrayService` procesa mensajes en
   nuestro hilo de UI. Con el proceso colgado (excepción sin handler), cualquier `SHAppBarMessage` de otra app quedó
   bloqueado (mi script de diagnóstico se colgó hasta matar el proceso). Con el handler que hace `Dispose()` primero,
   no pasa.
4. **El proceso no termina tras una excepción no manejada**: con o sin handler, siguió vivo >70 s sin ventanas después
   de `DispatcherUnhandledException` (se terminó a mano). Con `e.Handled = true; Environment.Exit(3)` tras restaurar,
   sale en ~1 s.
5. **Polling.** `ExplorerHelper.taskbarMonitor` y `TrayService.trayMonitor` son `DispatcherTimer` de 100 ms, privados
   y siempre activos mientras la barra está oculta. Choca con la regla "nada de polling" de CLAUDE.md/SPEC.
   Costo medido en §Números (pequeño, pero no cero).
6. **`SendInput`.** `NotifyIcon.IconMouseUp` sobre el ícono de volumen en Win11 llama `ShellHelper.ShowActionCenter()`,
   que manda **Win+A con `SendInput`**; `ShellHelper.ShowStartMenu()` también usa `SendInput`. ZeroBar no debe
   reenviar clics al ícono de volumen (tiene su widget) ni usar esos helpers. No se probó ese clic por la regla de
   seguridad.
7. **Minimizado externo.** Una herramienta que minimiza ventanas minimizó la barra (quedó como título de ventana
   minimizada de 146×28 en la esquina). `AppBarWindow` no lo impide: ZeroBar debe interceptar `SC_MINIMIZE` /
   restaurar en `StateChanged`.
8. `TasksService` llama `SetTaskmanWindow` y toma `ITaskbarList` (progreso, overlay, thumbbar) y cambia
   `SPI_SETMINIMIZEDMETRICS` (sin persistir). Es lo esperado de un reemplazo de barra; tras `taskkill /f` el Explorador
   recupera `ITaskbarList` recién al reiniciarse.

## Conflictos con nuestro plan
- **Estilo de ventana**: `AppBarWindow` fuerza `WindowStyle.None`, `ResizeMode.NoResize`, `Topmost = true`,
  `UseLayoutRounding = true`, quita `WS_EX_APPWINDOW`. **No** fuerza `AllowsTransparency`: con
  `AllowsTransparency = true` (en el ctor), fondo transparente y un `Border` con margen 8 y radio 12, la cápsula se ve
  con antialiasing y el margen transparente **deja pasar los clics** (`WindowFromPoint` en el margen → Explorador).
- **Rect reservado = rect de la ventana.** `AppBarManager.ABSetPos` hace `ABM_QUERYPOS/SETPOS` con
  `GetDesiredRect()` y después mueve la ventana a ese mismo rect. Sirve para "Reservar el margen = sí" (ventana =
  alto + margen, cápsula dibujada adentro). Para "Reservar el margen = no" o para `Islands`/`Dynamic` con ventanas
  separadas, la ventana tiene que ser distinta del rect reservado: `GetDesiredRect`/`SetWindowPosition` no son
  virtuales (solo `UpdatePosition`, `SetScreenProperties`, `OnFullScreenEnter/Leave`, `WndProc`, `CustomClosing`).
  Además, si alguien mueve la ventana, `WM_WINDOWPOSCHANGED` la devuelve al rect deseado.
- **Alto**: `DesiredHeight` es `protected`; cambiarlo + `UpdatePosition()` re-registra. Auto-ocultar propio existe
  (`AppBarMode.AutoHide`, `AutoHideElement`, animación fija con `SineEase` 300/150 ms) pero no cubre `WhenTouched`.
- **Hilos**: todo en el hilo de UI STA (`NotificationArea` y `TasksService` son `DependencyObject`; los timers son del
  dispatcher actual). Un trabajo largo en la UI frena a las apps que notifican íconos.
- **Logging**: `ShellLogger` emite Debug por defecto (~175 mensajes en 3 min, sobre todo `TrayService: Handled AppBar
  message …`); sin suscriptores no escribe nada, pero los strings interpolados se arman igual. Poner
  `ShellLogger.Severity = LogSeverity.Warning`.
- **DPI**: `ShellConfig.EnableWin11DpiWorkaround` (default `false`) existe por un bug de WPF con `WM_DPICHANGED` en
  ventanas tool en Win11 (dotnet/wpf#10422). Con un solo monitor no se vio; revisar en multi-monitor.

## Receta de restauración (para T4)
Estado original: leer `ExplorerHelper.GetTaskbarState()` **antes** del primer `HideExplorerTaskbar = true` y
guardarlo en settings (sobrevive a crashes).

```csharp
// Salida normal / SessionEnding / comando quit (hilo de UI)
shell.AppBarManager.SignalGracefulShutdown();
shell.ExplorerHelper.HideExplorerTaskbar = false;   // ABM_SETSTATE(original) + SWP_SHOWWINDOW
bar.AllowClose = true; bar.Close();                 // ABM_REMOVE
shell.Dispose();                                    // destruye el Shell_TrayWnd falso + difunde TaskbarCreated

// DispatcherUnhandledException (hilo de UI): lo mismo en try/catch por paso, después Win32 puro, y salir
EmergencyRestore(); NativeRestore(savedState); e.Handled = true; Environment.Exit(1);
// AppDomain.UnhandledException (cualquier hilo): si Dispatcher.CheckAccess() lo mismo; si no, solo NativeRestore
// (Win32 directo al Shell_TrayWnd del Explorador: buscar el que NO es de nuestro PID).

// NativeRestore (también para --restore-taskbar y el watchdog), sin ManagedShell:
hwnd = primer Shell_TrayWnd cuyo PID != el nuestro;
SHAppBarMessage(ABM_SETSTATE, { hWnd = hwnd, lParam = savedState });
ShowWindow(hwnd, SW_SHOW); y lo mismo para cada Shell_SecondaryTrayWnd;
SendNotifyMessage(HWND_BROADCAST, RegisterWindowMessage("TaskbarCreated"), 0, 0); // las apps re-registran íconos
```
- **`taskkill /f`**: no corre código. Probado un **watchdog** (`ZeroBar.exe --watchdog <pid>`: `OpenProcess(SYNCHRONIZE)`
  + `WaitForSingleObject`, luego `NativeRestore`): restauró la nativa ~110 ms después del kill. Ojo: en este modo
  `Process.WaitForExit()` **no volvía nunca** (Main `[STAThread]`); usar la API Win32. "Finalizar árbol de procesos"
  lo mataría también: lanzarlo sin relación padre-hijo o aceptar ese caso (queda `--restore-taskbar`).
- **Reinicio del Explorador** (en `WndProc` de la barra): al recibir `TaskbarCreated` y si cambió el PID del
  `Shell_TrayWnd` del Explorador (el propio `TrayService` también difunde ese mensaje al arrancar):
  `ExplorerHelper.SetTaskbarState(ABState.AutoHide)`, `SetTaskbarVisibility(SWP_HIDEWINDOW)`, `UnregisterAppBar()`,
  `RegisterAppBar()`. Probado: área de trabajo vuelve a `0,0,2560,1392`.
- **Auto-ocultar persistido** (el Explorador arranca en auto-ocultar después de reinicios forzados): con el estado ya en
  `Default`, salida limpia del Explorador `PostMessage(Shell_TrayWnd, 0x5B4 /* WM_USER+436, "Salir del Explorador" */)`
  y relanzar `explorer.exe`. Probado dos veces: después, un reinicio forzado arranca sin auto-ocultar. Es invasivo
  (cierra el shell ~1 s): solo como rescate manual (`--restore-taskbar --deep` o README), no automático.

## Números
Build Release con ReadyToRun (`dotnet publish -c Release -r win-x64 -p:PublishReadyToRun=true`), GC
`ConserveMemory=7`, workstation no concurrente. Barra simple (tareas + bandeja, sin widgets).

| Métrica | ManagedShell tal cual | Con sus 2 timers de 100 ms detenidos (reflexión) | Presupuesto SPEC |
|---|---|---|---|
| Inicio del proceso → primer render | 541 ms | 517 ms | ≤ 400 ms |
| `new ShellManager(...)` | 71 ms | 91 ms | — |
| CPU en reposo, 60 s (`QueryProcessCycleTime`) | 4,8 M ciclos/s ≈ 0,10 % de un núcleo (≈ 0,006 % de los 16) | 37 k ciclos/s ≈ 0,001 % de un núcleo | ~0 % |
| `TotalProcessorTime` en 60 s | 0 ms (por debajo de la resolución) | 0 ms | — |
| Working set a 30 s, sin trim | 119 MB | 118 MB | ≤ 60 MB |
| Working set, `EmptyWorkingSet` + 30 s | 12 MB | 23 MB | ≤ 60 MB |
| Private bytes | 71 MB | 68–70 MB | ≤ 90 MB |
| Watchdog (`--watchdog`, mismo exe, Debug) | WS 22 MB, private 7 MB | | — |

- Los dos timers son ~99 % del CPU en reposo de la barra. El resto de ManagedShell trabaja por eventos (shell hook,
  `SetWinEventHook` de cloak, mensajes de la bandeja).
- El working set alto sin trim es de WPF (render/D3D), no de ManagedShell; con el trim de los 30 s (como ZeroStart)
  queda muy por debajo del tope. Private bytes entra en el presupuesto.
- El arranque se pasa del presupuesto: ~300 ms van de `Show()` de la barra al ocultado de la nativa (registro del
  AppBar, `ABM_QUERYPOS/SETPOS`, primer layout). Debug/JIT: 880–980 ms. Hay que medir de nuevo en T4/T13 con la app
  real; un camino es mostrar la barra antes de crear `ShellManager` completo (bandeja y tareas después del primer
  render).
- `ShellLogger`: ~93–98 mensajes Debug en 2 min de uso tranquilo; 0 de Info/Warning/Error.
- Compatibilidad .NET 10: el paquete trae `lib/net10.0-windows7.0`; compila sin advertencias en
  `net10.0-windows10.0.22621.0` y corre en el runtime 10.0.15. STA obligatorio (corre en el hilo de UI de WPF).

## Pantalla completa
Probado con una ventana sin bordes del tamaño exacto del monitor durante 5 s (se cerraba sola): `FullScreenHelper`
la detectó al activarse (`Adding full screen app`), la barra pasó a no-topmost y quedó debajo
(`conceding to full-screen app`; `WindowFromPoint` en la barra devolvía la ventana de pantalla completa) y al cerrarla
volvió a topmost (`returning to normal state`), todo en el mismo milisegundo del evento, sin polling (en Win8+ usa
`TasksService.FullScreenChanged`). La barra **no se oculta**: baja en el orden Z y su espacio sigue reservado. SPEC
dice "la barra se oculta"; con este comportamiento alcanza, o se puede ocultar en `OnFullScreenEnter` (virtual).
No probado: juegos en pantalla completa exclusiva ni video en el navegador.

## Riesgos
- Estado de auto-ocultar persistido por el Explorador (ver punto 1): si ZeroBar muere sin restaurar y el Explorador
  sale limpio (cierre de sesión), el usuario queda con auto-ocultar hasta que algo lo restaure. Mitigación: estado
  original en disco, watchdog, `--restore-taskbar` en el desinstalador y en el README.
- Colgar el hilo de UI cuelga a otras apps (punto 3).
- Biblioteca de un solo mantenedor, versiones 0.0.x; el fork o el copiado de piezas es viable (Apache-2.0).
- Resultados con RoundedTB y TranslucentTB corriendo: tocan la barra nativa (en un arranque se vio la nativa
  re-mostrarse varias veces y ManagedShell volver a ocultarla).

## Recomendación: usar en parte
- **Usar**: `TasksService`/`Tasks` (ventanas, íconos, estados, `ITaskbarList`), `NotificationArea`/`TrayService`/
  `NotifyIcon` (bandeja completa y reenvío de clics, salvo el de volumen), `FullScreenHelper`.
- **Usar con subclase y parches**: `AppBarWindow` + `AppBarManager` para el modo de una ventana con margen reservado
  (`Docked`/`Floating`): agregar manejo de `TaskbarCreated`, bloqueo de minimizado, `ShellLogger.Severity = Warning`.
  Si T2b elige ventanas separadas por isla o reservar menos que la ventana, **reemplazar** `AppBarWindow` por un
  registro propio (`ABM_NEW/QUERYPOS/SETPOS/REMOVE` con CsWin32), ~150 líneas, porque su rect = rect reservado.
- **Reemplazar**: el ocultado de la barra nativa (`ExplorerHelper.HideExplorerTaskbar`) por una pieza propia en
  Platform que guarde el estado original en disco, oculte/restaure, re-oculte por `TaskbarCreated` (evento, sin
  timer de 100 ms) y comparta código con `--restore-taskbar` y el watchdog. Sigue usando `ABM_SETSTATE(AutoHide)`:
  es lo que libera el área que reserva la barra nativa oculta (sin parchear el Explorador no hay otra vía conocida);
  lo que cambia es la persistencia del estado original y los caminos de restauración. `ShellManager` crea
  `ExplorerHelper` siempre; basta con no poner `HideExplorerTaskbar = true` (su timer solo arranca al ocultar).
  Pendiente de verificar en T4: si la nativa se re-muestra sola sin el timer (en este equipo RoundedTB/TranslucentTB
  la re-mostraron varias veces al arrancar); si pasa, reaccionar con `SetWinEventHook(EVENT_OBJECT_SHOW)` filtrado
  al `Shell_TrayWnd` del Explorador, no con polling. El `trayMonitor` de
  `TrayService` sigue corriendo (privado); si se quiere CPU 0 estricto, fork mínimo del paquete para reemplazarlo por
  un `SetWinEventHook`/`TaskbarCreated`.
- **No usar**: `ShellHelper.ShowActionCenter/ShowStartMenu/ShellKeyCombo` (usan `SendInput`).
