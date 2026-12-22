# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Proyecto nuevo (2026-12-05), hermano de ZeroStart (`..\ZeroStart`). Flujo /savvy-flow: el orquestador revisa,
  los workers savvy-* implementan. Un worker a la vez (dos solo si son independientes y no tocan la pantalla).
- El usuario aprobó SPEC y PLAN y autorizó **commits locales por tarea aceptada** (sin push).
- Decisiones del usuario: base ManagedShell; ZeroBar reemplaza por completo la barra nativa; bordes dinámicos
  propios estilo RoundedTB (sin su código), solo en ZeroBar.
- El usuario tiene RoundedTB y TranslucentTB corriendo: no tocarlos en pruebas (chocan con ZeroBar; SPEC prevé un aviso).
- Pruebas en vivo: PLAN §Reglas (sin SendInput, restaurar la barra nativa al terminar, capturas desde código).
- **Ojo con PowerShell 5.1**: `Get-Content`/`Set-Content` sin `-Encoding utf8` rompe los acentos (mojibake). Editar
  los .md con Edit/Write, o en PowerShell usar `[IO.File]` con `UTF8Encoding($false)`.

## Hecho (commits en master)
- 5ac2d92 docs iniciales · 37b29c8 T1 scaffold (ManagedShell 0.0.379 compila en net10) · 55e0661 T2a spike
  ManagedShell (`docs/SPIKE-managedshell.md`) · 3c579e8 T2b spike de render (`docs/SPIKE-render.md`).
- Decisiones de los dos spikes: PLAN §Decisiones (ManagedShell en parte con ocultado propio y watchdog; render
  híbrido: ventana frontal no layered + ventana trasera de composición solo para Acrílico/Mica; AppBar propio con CsWin32).

- T3 Core (commit "T3: Core…"): `BarSettings` + `SettingsStore` (copiado de ZeroStart), `ZeroTheme`, `BarGeometry`
  (ventana, reservado, superficies, hit-test por isla 1 px afuera con radio + 1, slots de zona, `MaxZoneWidth`),
  `ZoneLayout` (modelo de zonas y compresión de `tasks`), `PipeProtocol`. 94 tests en verde, Release sin warnings.
  Decisiones de geometría en PLAN §Decisiones (T3). Se hizo sin workers: el skill `savvy-flow` no lo puede invocar el
  modelo (solo el usuario tipeando `/savvy-flow`).

- T4 shell host y seguridad (commit "T4: …"): Core `Shell/` (LaunchMode, TaskbarStateFile, SingleInstance, SafeSteps,
  RateLimiter, TaskbarPolicy) y `Diagnostics/Log`; Platform `Shell/` (NativeTaskbar, AppBarRegistration,
  TaskbarShowWatcher, etc.); App `Program.cs` (modos de línea de comandos), `Shell/ShellHost.cs`, `Shell/RescueModes.cs`,
  `Shell/ControlPipe.cs`, `Shell/CrashSimulator.cs` y la ventana provisoria `MainWindow`. 149 tests, Debug/Release sin
  warnings. Verificado en vivo (lista y decisiones en PLAN §Decisiones T4). Log: `%LOCALAPPDATA%\ZeroBar\zerobar.log`.

- T5a ventana de la barra (commit "T5a: …"): `Bar/` (BarWindow, BarController, SurfaceView, ZonePanel, BarContextMenu),
  `Widgets/` (contrato `WidgetView` + rellenos), `Theming/`, `Live/ConfigWatcher`; Core `RegionPlan`, `SurfaceTransitions`,
  `BarPalette`; Platform `Glass`, `WindowRegion`. 196 tests. Verificado en vivo (PLAN §Decisiones T5a).
- Para probar modos en vivo: escribir `%LOCALAPPDATA%\ZeroBar\settings.json` (camelCase, p. ej.
  `{"version":1,"appearance":{"mode":"Islands"}}`) con ZeroBar corriendo; se recarga solo. Borrarlo al terminar.
- T5b fondos Acrílico y Mica (commit "T5b: …", verificado en vivo; 3 correcciones de la revisión en PLAN §Decisiones T5b): Core `BackdropResolver` + `BarPalette.Tint`
  (76 % de la opacidad, 217 tests); Platform `Composition/` (`BackdropCompositor`, `Accent.cs` = única excepción de P/Invoke a mano);
  App `Bar/BackdropWindow` (Window de WPF vacío, dueña de la barra, sigue rect y orden Z desde `WM_WINDOWPOSCHANGED`),
  `BarController` (fondo efectivo, composición en espejo de las animaciones de WPF, región para las dos ventanas),
  `ThemeService.TransparencyEnabled`, paso "cerrar la ventana de fondo" en el apagado limpio. Probado sin la app (experimentos
  descartables): orden Z con dueña/poseída y la composición en una ventana WPF fuera de pantalla (crea, anima, cambia de tipo y se libera sin errores).
- Para probar Acrílico/Mica en vivo: `%LOCALAPPDATA%\Zero\theme.json` con `"backdrop": "Acrylic"` o `"Mica"` (se recarga solo). Borrarlo al
  terminar. Para juzgar el desenfoque hace falta algo colorido debajo de la barra (Mica desenfoca el fondo de pantalla, no las ventanas).
- T5c auto-ocultar (commit "T5c: …", verificado en vivo; mecanismo y lista en PLAN §Decisiones T5c): Core `Geometry/AutoHidePolicy`
  (cuándo ocultar, región por fase, franja de 2 px, desplazamiento, zona y "tocar"; 253 tests); Platform `Shell/WindowTouchWatcher`
  (hooks de eventos acotados, solo en `WhenTouched`), `NativeWindow.CursorPosition/TrackMouseLeave`, `ShellMessages.ClassifyPointer`,
  `BackdropCompositor.Slide/SetVisible`; App `Bar/AutoHideController` (las ventanas no se mueven: se desliza el contenido de WPF y la
  composición, y la región de las dos ventanas pasa a la franja del borde), `BarController` enruta la región por él, `BarContextMenu.OpenChanged`
  retiene la barra, paso "detener el auto-ocultar" en el apagado limpio.
- Para probar auto-ocultar en vivo: `"autoHide": "Always"` o `"WhenTouched"` en `appearance` de `settings.json`; mover el cursor con
  `SetCursorPos` al borde (no es SendInput) y leer la región con `GetWindowRgnBox` (oculta = franja de 2 px). En `WhenTouched` las ventanas
  maximizadas del usuario la ocultan siempre: para ver "nada toca" hay que minimizarlas sin activar (`ShowWindow` 7 y después 4, que las
  devuelve maximizadas sin cambiar el foco), con permiso del usuario.

- T6 widget de tareas (commit "T6: …"; decisiones y lo verificado en PLAN §Decisiones T6): Core `Tasks/` (modelos, identidad,
  lista, acciones, fijadas, métricas; 280 tests), Platform `Apps/` (`AppShell`, `TaskWindowSource`, `StaWorker`, `ShellStrings`),
  App `Tasks/TasksModel` y `Widgets/TasksView` (+ `TaskButtonView`), `WidgetServices` (Tasks, HoldBar con contador,
  BringBarToForeground, RequestRender, Edge), `BarController` (`SyncTasks` + `FitTasks` en `Render`), `ShellHost.ShellStarted`,
  pasos de apagado "soltar las tareas" y "soltar el shell de apps". Arrastre como Windows 11 (abiertas también; soltadas entre las fijadas se fijan). Release sin warnings, 294 tests; clics probados por el usuario.
- Para probar las tareas en vivo sin tocar las apps del usuario: `scratchpad` de la sesión tenía `Many.cs` (N ventanas WinForms
  minimizadas con AUMID propio vía `SHGetPropertyStoreForWindow`, una app distinta por ventana) y `Grab.cs` (`PrintWindow` de la
  ventana de la barra: sirve aunque haya un juego en pantalla completa encima). Rehacerlos si hacen falta.
- T7 botón Zero (commit "T7: …"; PLAN §Decisiones T7): `Widgets/StartView`, `Shell/ZeroStartClient` (toggle-at; sin pipe → Inicio
  nativo al instante con `SC_TASKLIST` a la barra real del Explorador), `Core/Geometry/StartAnchor`, `Assets/zerostart.ico`. 298 tests.
  Para probar el pipe sin ZeroStart: `ZeroStart.exe --quit` (con permiso), un `NamedPipeServerStream("ZeroStart.Show")` de prueba que
  anota la línea, y volver a abrir `%LOCALAPPDATA%\Programs\ZeroStart\ZeroStart.exe --background`.

- T8 bandeja (commit "T8: …"; PLAN §Decisiones T8): Core `Tray/` (`TrayModels`, `TrayPlacement`), Platform `Tray/`, App
  `Tray/TrayModel`, `Widgets/TrayView`, `Widgets/PopupDismiss` (Esc y clic afuera para los popups de widgets). Promoción propia por
  arrastre (`settings.json` → `tray`), porque Windows no escribe a tiempo `NotifyIconSettings` con ZeroBar corriendo; el registro
  queda como default. El log anota cada ícono (clave y barra/desplegable) al arrancar y tras cada cambio. 412 tests.

- T9 reloj, volumen, red y batería (hecho por un worker, SIN commit ni prueba en vivo todavía): Core `Status/` (`ClockText`, `VolumeStatus`,
  `NetworkStatus`, `PowerStatus`: instantáneas, glifos, tooltips, demora al próximo minuto), Platform `Status/` (`StatusWatcher` base con
  suscripción perezosa, `AudioEndpointWatcher` por Core Audio con CsWin32 + objeto COM a mano `ManagedComObject` para los callbacks,
  `NetworkStatusWatcher` y `PowerStatusWatcher` por WinRT), Platform `Shell/ShellLauncher`, App `Widgets/ClickableCellView`,
  `GlyphStatusViews` (volumen, red, batería), `ClockView`; `WidgetServices` trae `Audio`/`Network`/`Power`, pasos de apagado "soltar el
  audio/la red/la batería". Rellenos de red/volumen/batería/reloj borrados. 485 tests. A verificar en vivo: callback de cambio de
  dispositivo predeterminado, ráfagas de la rueda, glifos, resincronización del reloj (hora, suspensión, formato regional), batería en laptop.

## Próximo paso

### 2026-12-22: release v0.4.1 PUBLICADA (commit 92ff418, pusheado) e INSTALADA (Setup silencioso; corre la instalada)
- https://github.com/6402770-sys/ZeroBar/releases/tag/v0.4.1 (Latest): Setup, zip y .sha256 de `dist\`, notas en `dist\notes.md`. Trae la sección
  de abajo. Tras instalar: settings y tema intactos, inicio con Windows en la instalada, log sin errores y bandeja probada otra vez.
- Para instalar una versión: `artifacts\prueba\instalar.ps1 <versión>` desde la terminal del usuario (respalda, Setup, abre y comprueba).
- Siguiente: lo que pida el usuario.

### 2026-12-22: íconos de bandeja duplicados y arrastrar archivos sobre los botones. PROBADO en vivo por Claude y por el usuario ("funciona todo bien")
- **Bandeja** (pedido: Spotify salía 3 veces). Causa: ManagedShell solo saca un ícono con `NIM_DELETE` o al pasarle el mouse con la ventana ya
  destruida. Ahora `TrayOwnerWatcher` espera el fin de cada proceso dueño y `TraySource.RemoveDead` saca los íconos sin ventana (también en cada
  recomputación y al abrir el desplegable). En la barra real, con una app falsa matada 7 veces: el ícono sale solo y el desplegable queda bien.
- **Arrastre** (como la barra de Windows): quedarse 500 ms sobre un botón de tareas trae la ventana al frente; con varias, abre la vista previa y
  quedarse sobre una tarjeta activa esa ventana. Soltar en el botón abre los archivos con esa app (`FileDrop` + `AppShell.OpenFiles`); el
  Explorador solo acepta carpetas. Widget Aplicaciones: soltar en un programa lo abre con él; quedarse 800 ms sobre una carpeta la abre.
  Auto-ocultar: un arrastre en el borde muestra la barra (`BarWindow.DragPresence`).
- Apps de la Tienda: `ActivateForFile` falló con Paint (0x80270254), así que `AppShell.OpenWithPackaged` usa el manejador de "Abrir con"
  (`SHAssocEnumHandlers` → `IAssocHandler` con el mismo AUMID → `Invoke`). Probado con Paint: 1 y 2 imágenes; un tipo que no abre no hace nada
  (queda en el log).
- `NativeWindow.ClaimLastInput`: evento de mouse vacío por SendInput (sin teclas) para que Windows deje cambiar el primer plano en medio de un
  arrastre ajeno. Confirmado en vivo.
- En vivo con ventanas de prueba propias: activar (también minimizada), vista previa con 2 ventanas, soltar en el botón, soltar en un lugar vacío
  (no hace nada), auto-ocultar (aparece y se vuelve a esconder). 1663 tests, Release 0 warnings.
- El desborde de tareas no se abre durante un arrastre.
- **Ojo al probar una Release de `bin`**: al abrir, `StartupSync` apunta el inicio con Windows a sí misma. Se repuso la instalada con
  `artifacts\prueba\arranque.ps1`; correrlo después de cada apertura (o abrir la instalada, que se vuelve a anotar sola).

### 2026-12-11: release v0.4.0 PUBLICADA (commit 0119fc4, pusheado) e INSTALADA (Setup silencioso; corre la instalada)
- https://github.com/6402770-sys/ZeroBar/releases/tag/v0.4.0 (Latest): Setup, zip y .sha256 de `dist\`, notas en `dist\notes.md`.
  Trae todo lo de las secciones de abajo del 2026-12-11 (presets, notificaciones, calendario, widgets "de Windows", gris neutro, bandeja).
- Siguiente: borrar `settings.json.bak-trayfix` (respaldo de las pruebas). Bug conocido sin
  arreglar: fijadas de apps empaquetadas sin AUMID (Claude, Terminal) guardadas por ruta versionada de WindowsApps.

### 2026-12-11: panel del reloj rediseñado. Hecho con tests; SIN probar en vivo ni commitear
- Diseño aprobado (boceto + el usuario eligió las 4 partes). `ClockPanel`: segundos chicos (tic de 1 s solo con el panel abierto),
  semana ISO, "Hoy", días elegibles con "en N días", vista de 12 meses, columna de semana, otros relojes (hasta 3, ajuste `zones` del
  reloj = líneas `Id|nombre`, UI en Widgets → Reloj), pie con "Ajustes de fecha y hora" + "Notificaciones de Windows". Core
  `Status/ClockInfo.cs` y `ClockZones.cs`. 1617 tests, Release 0 warnings.
- La "barrita" a la izquierda del panel viejo: no se encontró nada en el panel que la dibuje; probablemente algo de atrás que se
  ve a través del panel translúcido. Ver en vivo si sigue.
- El arrastre para descartar notificaciones (a la derecha, 40 % del ancho) lo probó el usuario: "anda bien".
- Le gustó el panel nuevo. Fondo oscuro de barra y paneles pasado de `#1C1E24` (azulado) a `#202020` (gris neutro), a pedido; `BarPalette.DarkBackground`.
- Widgets "X de Windows" (8: clockwin, volumewin, networkwin, bluetoothwin, controlwin, languagewin, switcherwin, weatherwin): misma celda
  que el propio, clic = lo nativo (`App/Widgets/NativeTwinClick.cs`, `WidgetTypes.NativeTwinOf`). 1639 tests. Falta probar en vivo:
  `ms-availablenetworks:`, Win+W / Win+Espacio por SendInput, y el alternar de Configuración rápida (cierra con Win+A).
- Ronda 2 tras la prueba del usuario: Clima de Windows anda (sin ciudad ahora abre sus ajustes); Configuración rápida es
  `ControlCenterWindow` de ShellHost en 26300 (no ShellExperienceHost): ahora la detecta para cerrarla; Bluetooth de Windows abre
  `ms-settings:bluetooth` (no hay URI a la página de Bluetooth de la Config. rápida); Vista de tareas con Win+Tab (el CLSID no hacía
  nada).
- Idioma de Windows: el panel nativo NO se puede abrir con ZeroBar corriendo (UI Automation ve 0 íconos con la barra nativa oculta;
  `IInputSwitchControl` de InputSwitch.dll da E_ACCESSDENIED con el cliente de escritorio, probablemente exige UIAccess; los otros
  clientes abren el panel viejo de Win10). Decisión del usuario: copia idéntica dibujada por ZeroBar (`Flyouts/InputSwitchPanel.cs`,
  cambia con `InputLanguageWatcher.Request`). Celda ESP/LAA: `Language.AbbreviatedName` + tabla KLID→texto
  (`Core/Status/KeyboardLayoutAbbreviations.cs`). Probada: cambia bien. Arreglado después: logo de Windows dibujado (el glifo
  E782 salía raro), devolver el primer plano ANTES de cerrar el panel, y el objetivo = la ventana del frente al abrir el panel
  (`InputLanguageWatcher.CaptureForeground`; antes era la última ajena del gancho y traía Claude al frente). Probado: anda.
- Config. rápida, segundo clic: abierta por URI NO toma el foco (no se cierra con nada y la detección por primer plano fallaba).
  Ahora Volumen/Red/Config. rápida de Windows abren con Win+A (como la nativa: toma el foco y se cierra sola al clic fuera) y
  `NativeWindow.IsQuickSettingsOpen` anota la `ControlCenterWindow` (invisible para EnumWindows/FindWindow) al verla en primer plano y
  después mira si está visible. Probado por Claude con clics: abre, cierra, y cierra tras salir y volver a la celda.

### 2026-12-11: widget "Notificaciones" con panel propio. Hecho con tests; SIN probar en vivo ni commitear
- Diseño aprobado (boceto). Tipo nuevo `notifcenter` (`NotificationCenterView` + `Flyouts/NotificationCenterPanel`, 360 px): lista de
  `UserNotificationListener` sin identidad (`Platform/Status/NotificationListSource.cs`), releída al abrir y con cada cambio del WNF
  (sin polling); agrupada por app (Core `Status/NotificationList.cs`), ×/"Borrar"/"Borrar todo", clic = abre la app por AUMID
  (`AppShell.LaunchAumid`) y la borra; pie con No molestar y "Centro de Windows". Sin permiso: aviso + `ms-settings:privacy-notifications`.
  El widget viejo (`notifications`) queda igual, renombrado "Notificaciones de Windows". 1604 tests, Release 0 warnings.
- Falta probar en vivo: si borrar funciona sin identidad (si falla, se esconden los controles de borrar), que el clic abra la app,
  logos, permiso la primera vez, y que la lista se actualice con el panel abierto. Nunca se loguea el contenido de las notificaciones.

### 2026-12-11: Presets (sección nueva de Configuración). Hecho con tests; SIN probar en vivo ni commitear
- Diseño aprobado por el usuario (boceto) y decisiones en PLAN §Decisiones 2026-12-11. Core `Presets/` (`BarPreset`, `BuiltInPresets`,
  `PresetApplier`), `BarSettings.Presets` / `PresetBackup`, página `Settings/Pages/PresetsPage`. 1583 tests, Release 0 warnings.
- Corre el build de `bin` (no instalado). Falta que el usuario mire la página: tarjetas y vistas previas, "En uso", diálogo de guardar,
  borrar, aplicar y "Volver a la barra anterior". Después: commit, y armar/instalar la versión con bandeja + presets.

### 2026-12-11: bandeja, clic izquierdo y menú del clic derecho. PROBADO en vivo por el usuario; commit 6841695; NO instalado (el 0.3.1 instalado no lo tiene) (corre el build Release de bin)
- Clic izquierdo (barra y desplegable): nunca llegaba el down a la app, solo el up (visto con un log de diagnóstico, ya sacado). En
  `TrayCellView.OnMouseUp` el `ReleaseMouseCapture` disparaba `OnLostMouseCapture` en el acto, que borraba `_leftPending` antes de
  reenviar el down. Ahora se decide antes de soltar la captura. Probado: Discord, ExitLag y Claude abren.
- Crash visto en la prueba (18:55, `PointToScreen` en `OnMouseMove` con el desplegable ya cerrado y el botón apretado): la celda revisa
  `IsConnected` en move/up y cancela el clic o el arrastre pendiente.
- Lo de abajo (modo menú) también lo probó el usuario: "anda bien".
- Causa: cada celda del desplegable lo cerraba tras cualquier clic (`afterClick`), así que las apps de doble clic nunca recibían el segundo; con
  el derecho, además, el menú de la app se lleva el primer plano y `PopupDismiss` lo cerraba por perder el foco (y `StaysOpen = false` por perder la captura).
- Ahora un clic no cierra el desplegable (se cierra con Esc o al perder el foco, como en Windows 11). Clic derecho en una celda del
  desplegable = "modo menú": `TrayMenuSession` (Core, pura, con tests) + `TrayMenuWatcher` (Platform, hook global temporal
  EVENT_SYSTEM_FOREGROUND..MENUPOPUPEND, fuera de contexto) + `TrayItem.OwnerProcessId`, y `PopupDismiss` con el parámetro `keepOnFocusLoss`.
  En modo menú el popup tiene `StaysOpen = true` y no se cierra por perder el foco. Si el primer plano pasa a un tercer proceso, se cierra.
  Cuando cierra el menú de la dueña (profundidad 0), la barra vuelve al primer plano y el foco al marco; si Windows no lo permite, se cierra.
- Falta probar en vivo: clic izquierdo/doble clic en íconos del desplegable, clic derecho (el menú abre y el desplegable sigue), elegir
  una opción, Esc en el menú, clic afuera con el menú abierto. Sin verificar: qué `idObject` reportan los menús (no se filtra por él) y apps
  con menús propios no Win32 (en ese caso el modo dura hasta que el primer plano pasa a otro proceso). Íconos de la barra: sin cambios.

### 2026-12-11: fijadas duplicadas (Discord y Helium). Arreglado con tests y probado en vivo; INSTALADO como 0.3.1; commit 6841695, sin publicar
- Prueba en vivo (build Release, settings reales): Helium (selector de perfiles abierto) y Discord salen una sola vez, con ícono y marca de abiertos.
  `Directory.Build.props` 0.3.1; `dist\ZeroBar-Setup-0.3.1.exe` y zip armados, Setup silencioso y relanzada con `explorer.exe` (fuera del job).
  Siguiente: commit y, si el usuario quiere, release v0.3.1. Falta probar: abrir Discord desde la fijada estando cerrado.
- Discord: la fijada guarda el exe con la carpeta de la versión (`Discord\app-1.0.9271\Discord.exe`) y Discord la borra al actualizarse: ícono
  vacío, no abre y no empareja. Ahora `VersionedExe` (Core) ignora esa carpeta al comparar (`AppIdentity.ExeKey`, `PinList.IdentityOf`) y
  `AppShell.CurrentPath` abre y saca el ícono del lanzador (`Discord\Discord.exe`), o de la versión más nueva si falta.
  Carpetas reconocidas: `app-x.y.z` y `phoenix-x.y.z` (Discord ya bajó `phoenix-2.0.101321`, todavía sin usar). Si inventa otro nombre, sumarlo al patrón.
  Las dos fijadas de Discord del usuario quedan en una al leer; `settings.json` se limpia recién en el próximo cambio de fijadas.
- Helium: la fijada tenía el AUMID `….UserData.Profile1` y la ventana abierta era el selector de perfiles (`….SystemProfile`). Decisión: una
  fijada a un exe de navegador sin argumentos abre el navegador, no un perfil, así que junta las ventanas de todos sus perfiles
  (`BrowserProfile`, `AppIdentity.MatchesOtherProfile`); gana la fijada con AUMID exacto, y los .lnk y las apps web siguen aparte.
- Visto y NO tocado: una app empaquetada sin AUMID en la ventana (Claude, Terminal) se fija por su ruta de `WindowsApps\…_19.9903.0.0_…`, que
  también cambia con cada actualización: le va a pasar lo mismo. Arreglo: fijarla por el AUMID del paquete (`PackagedApps.AppUserModelIdOf`).

### 2026-12-08 19:36: ZeroBar (y ZeroStart) se cerraron solos: NO es un bug
- Log: `apagado limpio: fin de sesión (Shutdown)`. Causa: Claude se actualizó (AppX `RegisterByPackageFamilyName` con
  `ForceApplicationShutdownOption`, "TerminateApplications"). Las dos apps se habían lanzado desde Claude Code tras instalar, así que
  quedaron dentro del job de Claude y murieron con él (cierre limpio, barra nativa restaurada).
- Regla para pruebas/instalaciones desde Claude: relanzar fuera del job con `explorer.exe "<ruta>\ZeroBar.exe"` (ZeroStart con
  `--background`: un .lnk con argumentos abierto con `explorer.exe`). Comprobar con `IsProcessInJob` (tiene que dar "libre").
  Al iniciar sesión arrancan desde la clave Run, sin este problema. Relanzadas así el 2026-12-08.

### 2026-12-08: release v0.3.0 PUBLICADA e instalada (paneles transparentes con opacidad configurable)
- https://github.com/6402770-sys/ZeroBar/releases/tag/v0.3.0 (Setup, zip, .sha256; notas en `dist\notes.md`). Instalada con Setup silencioso. Pareja: ZeroStart v1.3.0.
- Pedido del usuario: los paneles de los widgets (multimedia, Wi-Fi, volumen…) también transparentes, más opacos que la barra, y
  poder subir/bajar su opacidad: toggle "Igual en todos los paneles" o un valor por widget. Decisiones en PLAN §Decisiones 2026-12-08.
- `AppearanceSettings.FlyoutOpacity` (80 %, 30–100), `FlyoutOpacitySame` (true), `FlyoutOpacityByWidget` (tipo → %); solo con fondo
  Transparente (si no, opacos). `FlyoutHost` toma el tipo subiendo hasta la `WidgetView`; bandeja = `tray`, desborde = `tasks`;
  `TaskPreview` opaca (miniaturas DWM). Sombra de legibilidad en el contenido salvo partes vivas (progreso de multimedia, medidor de
  volumen, avance del Pomodoro). Tarjetas nuevas en Apariencia debajo de Fondo (solo con Transparente).
- Crash encontrado por el usuario al abrir Apariencia (NRE: `FlyoutOpacity_Changed` corría durante `InitializeComponent` al fijar
  `Minimum=30`); arreglado con `_loading`. Verificado por el usuario. 1542 tests.
- Configuración del usuario: NO se restauró el respaldo tras la prueba (eligió Transparente y ajustó paneles con la versión nueva).

### 2026-12-08: release v0.2.0 PUBLICADA (fondo Transparente)
- https://github.com/6402770-sys/ZeroBar/releases/tag/v0.2.0: Setup, zip y .sha256 de `dist\` (notas en `dist\notes.md`). `Directory.Build.props` 0.2.0.
  Instalada en la máquina del usuario (Setup silencioso, 2026-12-08; corre desde `%LOCALAPPDATA%ProgramsZeroBar`). Pareja: ZeroStart v1.2.0.
- Antes de la release, prueba con música: la sombra en el `ZonePanel` costaba ~2,5× CPU; pasó a ir por widget (commit 9215fbd).

### 2026-12-08: fondo Transparente (commits "Fondo Transparente" y 9215fbd; probado en vivo)
- Prueba en vivo 2026-12-08 (build Release de desarrollo, luego restaurada la instalada y los 3 json del backup, hash idéntico):
  píxel vacío de la barra con fondo casi negro = (4,4,5) al 0 %, (9,9,11) al 20 %, (23,25,30) al 80 % (cuentas correctas);
  sobre fondo verde de Wallpaper Engine se ve a través, íconos y reloj legibles. CPU del proceso principal en 20 s: Sólido 47 ms,
  Transparente 78 ms (ruido por uso del usuario; sin música sonando). Sin errores en zerobar.log. El onboarding apareció con la build de dev.
- Pedido del usuario: Acrílico/Mica no le convencen; quiere ver el fondo. Decisiones del usuario: se SUMA `Backdrop.Transparent`
  (no se quitan los otros) y es el default de fábrica; tinte `TransparentOpacity` 20 % (0–80); sombra de legibilidad en el contenido.
  ZeroStart tiene su propia opacidad (45 %). Detalle en PLAN §Decisiones 2026-12-08 y SPEC.
- Hecho: Transparente = camino de Sólido (sin `BackdropWindow`) con otra opacidad; `DropShadowEffect` congelado por vista de widget (no en el visualizer de multimedia: en el `ZonePanel` costaba ~2,5× CPU con música);
  slider único en Apariencia (cambia rango/binding según el fondo). 1520 tests en verde, Debug/Release sin warnings.
- Falta: prueba en vivo (requiere cerrar la ZeroBar instalada, correr la de desarrollo con `"backdrop": "Transparent"` en
  `%LOCALAPPDATA%\Zero\theme.json` — hoy dice "Solid" — y restaurar después), medir CPU con la sombra con música sonando (visualizer 20 Hz), release.

### 2026-12-08: release v0.1.1 publicada en GitHub (pedido del usuario)
- https://github.com/6402770-sys/ZeroBar/releases/tag/v0.1.1 (Latest; tag en 44fb1fc): Setup, zip y .sha256 de `dist\`. Notas
  bilingües como la 0.1.0: corrección de la barra nativa que reaparecía + scripts de desarrollo. `main` pusheado.

### 2026-12-08: Setup 0.1.1 armado, instalado por el usuario y commiteado (corre desde `%LOCALAPPDATA%\Programs\ZeroBar`)
- `Directory.Build.props` 0.1.0 → 0.1.1 (no pisar los archivos de la release 0.1.0). `dist\ZeroBar-Setup-0.1.1.exe` (68,6 MB) y
  `dist\ZeroBar-0.1.1-win-x64.zip` con sus .sha256. Incluye el re-ocultado sin rendirse y el arranque más rápido (32).
- Se cerró la ZeroBar de `artifacts\publish` con `--quit` para poder publicar. El usuario instaló el Setup (0.1.1 verificada
  corriendo, principal + watchdog); commit "Versión 0.1.1". En `dist\` hay un `ZeroBar-Setup-0.0.0.exe` de las 17:45 que no armó el orquestador (ISCC sin AppVersion): se dejó.

### 2026-12-08: herramientas para cazar bugs (commiteado)
- `tools\log-report.ps1` (savvy-medium): probado con una copia del log real (sesiones, grupos WARN/ERROR, ráfagas, bloqueos de UI; ~1 s).
  Ya mostró cosas para mirar: `no se pudo iniciar ManagedShell` ERROR x4 (FileNotFoundException), 35 bloqueos de UI (máx. 687 ms, casi
  todos en `OnFirstRender`), 2 caídas restauradas por el watchdog.
- `tools\stress.ps1` (savvy-careful): NO ejecutado por nadie todavía (reinicia el Explorador, mueve el cursor, mata ZeroBar). Solo
  verificados el parseo y la interop de lectura. Lo corre el usuario; al final llama a log-report con `-Since` y guarda `artifacts\stress-*.txt`.
- Corrido por el usuario con el publish nuevo (2026-12-08 17:41, 101 s): 7/7 PASS. Reinicios: la nativa se ve 110-222 ms tras cada
  reinicio del Explorador (antes de que ZeroBar la detecte) y 0 ms con el cursor en el borde; `--quit` la devuelve en 4 ms; crash →
  watchdog en 73 ms (con ZeroBar recién arrancado, 0,5 s). Tras dos reinicios seguidos Windows no relanza el Explorador solo (el
  script lo arranca a mano a los 10 s): comportamiento de Windows, no de ZeroBar. Commiteado.
- Mejora posible, no pedida: bajar esos ~200 ms de nativa visible tras reiniciar el Explorador.

### 2026-12-08: la barra nativa volvía al tocar el borde inferior (APROBADO por el usuario en vivo con el publish, commiteado)
La versión instalada (0.1.0) no lo tiene hasta armar un Setup nuevo (`installer\build.ps1`).
- Causa (log real): tras un reinicio del Explorador, él mismo mostró su barra ~10 veces en 0.5 s; `TaskbarShowWatcher` pasó el límite
  10/5 s, se rindió para siempre y la nativa quedó en auto-ocultar visible al pasar el cursor abajo.
- Arreglo (worker savvy-careful + 2 ajustes del orquestador): `Core/Shell/RehideThrottle` (gracia 5 s tras Attach, pausas 2/5/15/30 s,
  nunca se rinde; 9 tests), watcher con fin de pausa de un disparo (`ShellHost.ScheduleOnce`), re-oculta al empezar y al terminar la
  pausa, `Detach` cancela e invalida (generación + candado). Detalle en PLAN §Decisiones «2026-12-08 (re-ocultado)». Release 0 warnings, 1486 tests.
- Prueba en vivo pendiente: reiniciar el Explorador con ZeroBar corriendo y comprobar que la nativa no aparece al tocar el borde.
  Primera prueba del usuario (17:27) corrió la INSTALADA 0.1.0 (log con el mensaje viejo "se deja de re-ocultar"), no el arreglo.
  Publish hecho en `artifacts\publish`: cerrar la instalada con `--quit` y lanzar `artifacts\publish\ZeroBar.App.exe`. En el log nuevo
  debe verse "inicio de la pausa" / "fin de la pausa" en vez de "se deja de re-ocultar". Nota del log: la Herramienta Recortes (pantalla
  completa) también hace que el Explorador vuelva a mostrar su barra; el re-ocultado lo cubre.
  Al aprobar: commit "Re-ocultado de la barra nativa sin rendirse".

### 2026-12-07 (27): prueba del usuario, primera vuelta. Grupo y Actualizaciones OK. Dos arreglos SIN commit, publicados, esperando prueba:
- Notificaciones: el clic ahora alterna. `NativeWindow.IsNotificationCenterForeground` (CoreWindow de ShellExperienceHost, verificado con un
  probe) se lee en PreviewMouseLeftButtonDown; si estaba abierto, `BringBarToForeground` (el panel se cierra al perder el foco) en vez de reabrir.
- Fondos: "Elegir carpeta" del panel abre `OpenFolderDialog` ahí mismo (después de cerrar el panel), guarda con `SetWidgetSettings` y reabre
  el panel en la vista reconstruida (`s_reopenId`, como Clima). Antes llevaba a Configuración → Widgets.
Al aprobar: commit "Arreglos T17: notificaciones alterna, fondos elige carpeta".
- (27b) Fondos aprobado por el usuario. Notificaciones NO cerraba (primera versión). Segunda versión publicada: "abierto" = al entrar el mouse a la
  celda, al apretar, o lo abrimos nosotros sin salir de la celda; si sigue en primer plano → BringBarToForeground; si Windows ya lo cerró
  → nada. Una línea por clic en el log: `notificaciones: clic (centro abierto al entrar …, al apretar …, ahora …)`. Si sigue sin andar,
  pedir `Get-Content $env:LOCALAPPDATA\ZeroBar\zerobar.log -Tail 80 | Select-String notificaciones`: "ahora True" y no cierra = la
  activación no lo cierra (buscar otra forma); "al apretar False" = Windows lo cerró antes.
- (27c) El log del usuario dio "al apretar True, ahora True" en cada clic: la detección anda, el cierre no. Probes del orquestador: el centro
  NO se cierra con `ms-actioncenter:` de nuevo, ni con WM_KEYDOWN Esc posteado, y SetForegroundWindow/AttachThreadInput fallan contra
  ShellExperienceHost. Tercera versión publicada: si estaba abierto al apretar y sigue en primer plano → `NativeWindow.SendWinN()` (Win+N en
  un solo SendInput, primer SendInput del producto; la regla de PLAN es solo para pruebas). Detección solo al apretar (se sacó la de "al entrar").
  Riesgo a mirar: que el Win sintético no dispare el Inicio de ZeroStart (tecla Win anclada).
- (27d) APROBADO por el usuario ("Ahora sí funciona") y commiteado ("Arreglos T17: …"). Próximo: seguir con la prueba en vivo del resto de T17
  (lista de riesgos en la (26)); el usuario ya aprobó Grupo, Actualizaciones, Fondos y Notificaciones.

### 2026-12-08 (33) — LEER PRIMERO: ZeroBar PUBLICADO. Repo público https://github.com/6402770-sys/ZeroBar (rama `main`; la local `master` se
renombró a `main`) y release v0.1.0 (Setup, zip y .sha256; notas en `dist\notes.md`, ignorado). Pedido del usuario: "hacé las capturas y
publicá ZeroBar en mi github… no me preguntes por permisos". Hecho: capturas en `docs/images/` (bar.png recortada a la barra, sin nada
personal; settings.png de la página General, abierta por el pipe `show-settings` y cerrada por UI Automation), README con vista previa,
catálogo de widgets y la red que usan Clima/Servidores/Actualizaciones/Custom (antes decía "no envía nada por la red"). Revisado antes de
publicar: sin secretos ni datos personales en archivos ni en el historial (autor = noreply de GitHub; las capturas de spikes/ son fondos
sintéticos). Multimonitor/DPI verificados por el usuario (PLAN §Decisiones). ZeroStart: README enlaza a ZeroBar, todo pusheado.
Desde ahora: commits locales por tarea y push solo con pedido del usuario (igual que ZeroStart). Nada pendiente del plan.

### 2026-12-07 (32): arranque. `StartupTrace` (desglose en el log) + Wpf.Ui fuera del arranque (`App.EnsureControlStyles`, `ThemeService.EnableWpfUi`, App.xaml sin recursos): primer render ~485 → ~440 ms, medido por el usuario; menús verificados por el usuario. Commiteado. La versión instalada (0.1.0) no lo tiene hasta reinstalar con un Setup nuevo (`installerbuild.ps1`).

### 2026-12-07 (31) — LEER PRIMERO: pedido "primero lo más fácil": tabla del PLAN, T14b instalador, reinicio del Explorador. APROBADO por el usuario en vivo ("Todo anduvo") y commiteado.
- Tabla del PLAN corregida (T13 hecha, T14a hecha, T14b nueva).
- T14b (orquestador): `installer/ZeroBar.iss` + `installer/build.ps1` (de ZeroStart; PLAN §T14). `--restore-taskbar` antes de instalar y
  al desinstalar (instalado + exe del valor Run), nunca taskkill/Restart Manager; Run se repunta a `{app}\ZeroBar.exe`. README
  "Instalación". `dist\ZeroBar-Setup-0.1.0.exe` armado. Release en GitHub solo con pedido explícito.
- Reinicio del Explorador (savvy-careful, revisado): `Platform/Shell/ExplorerRestartWatcher` (espera del proceso sin sondeo + hook global
  temporal de EVENT_OBJECT_SHOW ≤ 30 s) y `ShellHost.AdoptNewTray`. 1477 tests, Release 0 warnings.
- Agrupación de apps empaquetadas: verificada en vivo con Terminal fijada + abierta (un solo botón; sin cambios de código).
- ZeroBar ahora corre instalada en `%LOCALAPPDATA%\Programs\ZeroBar` (Run repuntado). Para probar cambios: `installer\build.ps1` y que el
  usuario corra el Setup (o cerrar la instalada con `--quit` y lanzar `artifacts\publish\ZeroBar.App.exe`).
- Siguiente (lo que pida el usuario): arranque de 479 ms, multimonitor/DPI, capturas para el README, release de ZeroBar en GitHub.

### 2026-12-07 (30): T18 vista previa de ventanas, APROBADA por el usuario en vivo y commiteada ("T18: vista previa de ventanas").
Maqueta aprobada (PLAN §T18). Worker savvy-careful; revisada por el orquestador. 1473 tests, Release 0 warnings, publish hecho (ZeroBar
cerrada con `--quit`; la lanza el usuario). Archivos: `App/Widgets/TaskPreview.cs` (controlador + ventana opaca no layered, NOACTIVATE,
topmost, esquinas DWM), `Platform/Shell/WindowThumbnail.cs` (DwmRegisterThumbnail), `Core/Tasks/PreviewLayout.cs` (+ tests),
`Glass.ApplyRoundedFrame`, `WidgetOptions.TaskPreview` (clave `preview`, default on) y su tarjeta en Configuración → Tareas, ganchos en
TasksView. Sin verificar en vivo: que DWM dibuje las miniaturas, foco (no debe robarlo), DPI/posición, esquinas. Si el usuario aprueba:
commit "T18: vista previa de ventanas" y marcar T18 hecha en PLAN.
Tras la primera prueba: las minimizadas mostraban el ícono sin intentar; ahora se registra siempre (DWM da la última imagen, como
Alt+Tab) y el ícono queda para cuando falla o la miniatura es diminuta (< 100 × 60); fallos al log (INFO). Siguiente: lo que pida el
usuario (opciones: T14b instalador, multimonitor/DPI, arranque de 479 ms, reinicio de Explorer).
ZeroStart 1.1.1 armada, instalada por el usuario y probada (Win anclada con ZeroBar); commit 0a1adef en ZeroStart, release v1.1.1 publicada en GitHub.

### 2026-12-07 (29): pedido del usuario antes de la vista previa: scrollear con la rueda mientras se arrastra en Configuración → Widgets.
Causa: el bucle modal de DoDragDrop descarta WM_MOUSEWHEEL. Arreglo SIN commit, publicado: `Platform/Shell/DragWheelHook` (WH_MOUSE del
propio hilo, solo durante el arrastre, [UnmanagedCallersOnly]) + `WidgetsPage.ScrollOnWheel` (ScrollViewer ancestro, WheelScrollLines × 16
px). En los dos arrastres (fichas y catálogo). APROBADO por el usuario y commiteado ("Widgets: rueda …"). Siguiente: vista previa de
ventanas (maqueta primero).

### 2026-12-07 (28): prueba del resto de T17. Aprobados: Selector de ventanas, Centro de control, VS Code ("creo que funciona bien"); Apagado
asumido OK. Aplicaciones, Comando personalizado y Monitor de servidores sin configurar "solo mandan a Widgets" (se abría la página sin elegir
el widget). Arreglo SIN commit, publicado: `WidgetServices.OpenWidgetSettings(id)` → `App.OpenSettings(Widgets, id)` →
`SettingsContext.RequestFocusWidget` (pendiente + evento) → `WidgetsPage` elige la ficha, muestra sus ajustes y la lleva a la vista (al
crearse, al cargarse y si ya estaba abierta). Si el usuario pide configurarlos desde el panel (como Fondos), es trabajo aparte.
APROBADO por el usuario y commiteado ("Widgets sin configurar: …"). El usuario pidió que el orquestador pruebe en vivo los tres (no sabe para qué son).
Probado en vivo por el orquestador con computer-use (acceso por la ruta del exe: `request_access` con `...\artifacts\publish\ZeroBar.App.exe`):
Aplicaciones (lanzador "Bloc de notas" = `notepad`: tooltip y clic abren el Bloc de notas), Comando personalizado (`echo %TIME:~0,8%`, prefijo
"Hora ": muestra "Hora 22:51:00" y el clic lo re-ejecuta), Monitor de servidores (google, 1.1.1.1 y un .invalid: "2/3" en rojo, panel con
latencias, vencimiento del certificado y "Sin respuesta"; después se dejó google + 1.1.1.1 = "2/2"). T17 entero probado en vivo; sin
pendientes conocidos. La config de prueba quedó en la barra del usuario (puede quitarla).

### 2026-12-07 (26) — LEER PRIMERO: T17 COMPLETO (a-h), todo commiteado sin prueba en vivo; publish hecho, esperando al usuario.
Commits: T17d/T17f 1d5590d, T17g c7ef795, T17h c73de02. 1448 tests, Release 0 warnings, publish en `artifacts\publish` sin warnings
(ZeroBar cerrada con `--quit`; la lanza el usuario). Próximo: el usuario prueba TODO T17 en vivo; arreglar lo que reporte.
Riesgos a mirar: primer plano al activar desde el Selector de ventanas; No molestar desde STA y reglas automáticas; alto del Centro de
control (~450 px); certificado del Monitor de servidores; glifo de Hibernar; Scoop sin probar; WNF no documentado (Notificaciones);
VS Code sin datos reales de recientes en esta PC; Fondos (SetWallpaper, rueda, timer); Grupo: bandeja/botón Zero dentro de un grupo,
arrastre de fichas a grupos en Configuración, contraste de la cápsula (pincel Hover 8 %). Unicidad de widgets: por zona (como siempre).

### 2026-12-07 (25): T17d/T17f revisadas y commiteadas ("T17d/T17f: …", sin prueba en vivo). 1349 tests, Release 0 warnings.
Orquestador: WNF con 0 bytes = 0 (no "sin número").
T17g (Fondos de pantalla + VS Code) revisada y commiteada ("T17g: …"; 1415 tests). Orquestador: el panel de fondos muestra hasta 60 miniaturas
("y N más en la carpeta"; la rueda/Aleatorio/automático usan toda la carpeta). Sin probar: recientes de VS Code con datos reales (esta PC no
tiene la clave), SetWallpaper, rueda, timer. **Próximo: T17h Agrupador = cápsula dentro de la zona (decisión del usuario, PLAN §T17).**
Después → publish → prueba del usuario.

### 2026-12-07 (24) — LEER PRIMERO: estado de T17 al acercarse el límite.
Commiteados (sin prueba en vivo): T17a f163f74 (Apagado + Selector de ventanas), T17b f521141 (Aplicaciones), T17c e4d7720 (Centro de
control), T17e 3214a9f (Comando personalizado + Monitor de servidores). 1263 tests, Release 0 warnings.
**En curso al cortar: T17d (Notificaciones) + T17f (Actualizaciones) en UN worker savvy-careful**, brief según los spikes
(`docs/SPIKE-notifications.md` y `docs/SPIKE-updates.md`, todavía sin trackear: van en ese commit). Al retomar: `git status`; si hay
cambios de `notifications`/`updates` → build Release (0 warnings) + tests, revisar contra el brief:
- Notificaciones: `Platform/Status/NotificationCount.cs` con WNF por `[LibraryImport]` (5ª excepción en CLAUDE.md, "Cuatro" → "Cinco"),
  suscripción solo con oyentes, falla → `Available=false`; celda glifo + total (acento si hay sin ver), clic `ms-actioncenter:`.
- Actualizaciones: WU por CsWin32 (offline de rutina, online solo "Buscar ahora"), winget CLI parseado por columnas (fixture en tests),
  Scoop por manifests (si no está instalado, se omite en silencio); servicio de proceso cada 6 h solo con vista activa (primera 2 min tras
  arrancar); el número cuenta software, drivers opcionales aparte sin contar; panel por fuente con botones que abren terminal VISIBLE;
  fila en SPEC §Presupuesto.
Si quedó a medias o roto, terminarlo con un worker. Commit: "T17d/T17f: widgets Notificaciones y Actualizaciones (sin prueba en vivo)"
incluyendo los dos SPIKE; marcar T17d/T17f hechas en PLAN.
Después: T17g (Fondos de pantalla con IDesktopWallpaper desde una carpeta por intervalo/clic + VS Code recientes con Microsoft.Data.Sqlite
leyendo `state.vscdb` → `history.recentlyOpenedPathsList`; el paquete NO está agregado aún) → T17h Agrupador (zonas anidadas; pesado, al
final) → build + tests completos → cerrar ZeroBar (`--quit`) y publish a `artifacts\publish` → el usuario prueba TODO en vivo.
Riesgos a contarle al probar: primer plano tras activar desde el Selector de ventanas; No molestar desde STA y reglas automáticas; alto
del Centro de control (~450 px); callback de certificado del Monitor de servidores; glifo de Hibernar; Scoop sin probar; WNF no documentado.
T16 (llevar los widgets existentes a paridad con YASB + gráficos) es "para después": no empezarlo sin pedido.

### 2026-12-07 (23) — LEER ESTO: T17 en curso (widgets de uso general de YASB; plan y decisiones en PLAN §T17).
**Instrucción del usuario:** implementar TODO T17 seguido, sin parar a probar cada lote; él prueba en vivo al final. Por eso: cada lote
revisado (build Release 0 warnings + tests) se commitea con "(sin prueba en vivo)" en el mensaje, para poder retomar si corta el límite;
publish solo al final. Si la sesión se cortó: `git status` + `git log`, ver qué lote quedó a medias (tabla de PLAN) y seguir.
Spikes hechos: `docs/SPIKE-notifications.md` (T17d: WNF `WNF_SHEL_NOTIFICATION_TOTAL` + `ms-actioncenter:`; 5ª excepción P/Invoke) y
`docs/SPIKE-updates.md` (T17f: WU por CsWin32 `Online=false` + "Buscar ahora" online; winget CLI parseado por columnas; Scoop por
manifests, sin probar). Decisión del orquestador: drivers opcionales se listan aparte y NO cuentan en el número (como "opcionales" de
Windows). Notificaciones: número = total; si hay sin ver (`WNF_SHEL_NOTIFICATIONS` > 0) el número va en acento.
Centro de control (T17c): maqueta APROBADA por el usuario. Panel 300 px: título "Centro de control" + batería (gris 12, derecha);
grilla 2×2 de botones (Wi-Fi con nombre de red, Bluetooth con "N conectados", No molestar, Micrófono; activo = relleno de acento con texto
on-accent, inactivo = relleno gris con estado gris); sliders de volumen y brillo (FlatSlider, glifo izq., valor der.); separador; fila de
multimedia (carátula 36, título/artista·app, anterior/pausa/siguiente; oculta sin sesión); separador; "Plan: Equilibrado" con chevron
(abre la lista de planes en el mismo panel); separador; "Configuración" gris con chevron (ms-settings:). Sin Luz nocturna ni Ahorro de
batería (no hay API documentada). Reusar los servicios existentes (WifiService, BluetoothWatcher, DoNotDisturbWatcher, mic, audio,
BrightnessService, MediaWatcher, PowerPlanWatcher, PowerStatusWatcher).

### 2026-12-07 (22): T15e aprobado por el usuario y commiteado. T15 (todos los widgets) completo. Próximo: ver PLAN.

### 2026-12-07 (21): T15e (historia, ver (22)).
`WidgetsPage.xaml.cs`: los botones del catálogo son origen de arrastre (umbral del sistema, se suelta la captura del botón para que no
haya clic, `DoDragDrop` como Copy); las columnas ya eran destino: `_drag` ahora admite Id/From null (catálogo) y el drop hace
`ZoneLayout.Add(zona, tipo, hueco)` y deja elegido el widget nuevo. Tooltip "Clic para agregar, o arrastralo a una zona". 1152 tests,
0 warnings. Al aprobar: commit "T15e: arrastrar widgets del catálogo a cualquier zona" y marcar T15e hecha en PLAN. Después: T15 completo;
ver PLAN por lo que siga.

### 2026-12-07 (20): T15d3 aprobado por el usuario y commiteado ("T15d3: widget No molestar"). T15d completo.
Siguiente: T15e (Configuración → Widgets: arrastrar del catálogo a cualquier zona, en la posición donde se suelta; PLAN §T15e).

### 2026-12-07 (19): T15d3 No molestar (historia, ver (20)).
Spike (heavy) en `docs/SPIKE-donotdisturb.md`: estado y aviso por WinRT público (`ToastNotificationManager.GetDefault().NotificationMode` +
`NotificationModeChanged`); alternar por `IQuietHoursSettings` (COM interno, 4ª excepción en CLAUDE.md, `Platform/Status/QuietHours.cs`);
WNF y CloudStore no sirven para escribir; FocusSessionManager pide token LAF. Implementación (careful): `DoNotDisturbStatus.cs` (Core),
`DoNotDisturbWatcher` (oyentes contados; confirma el cambio con el evento en 2 s o pasa a solo lectura), `ComThread.cs` (hilo STA con
plazo sacado de VirtualDesktopManager, sin cambio de conducta), `DoNotDisturbView` (solo glifo: campana EA8F / luna E708 en acento; clic
alterna; regla automática, falla o no disponible → `ms-settings:notifications`). 1152 tests, 0 warnings. Sin probar en vivo: las llamadas
COM desde STA (el spike usó MTA), reglas automáticas. Al aprobar: commit "T15d3: widget No molestar" → T15e (arrastrar del catálogo).

### 2026-12-07 (18): T15d2 aprobado por el usuario y commiteado ("T15d2: widgets Pomodoro y Notas y pendientes").
Siguiente: T15d3 No molestar (factibilidad primero: no hay API pública para alternarlo; investigar con un worker heavy antes de prometer) → T15e.

### 2026-12-07 (17): T15d2 (Pomodoro + Notas y pendientes) — historia, ver (18).
Dos workers medium en serie + revisión. Pomodoro (`pomodoro`): `PomodoroStatus.cs` (estado puro), `PomodoroService` (un DispatcherTimer
solo corriendo: 1 s alineado con vista activa, disparo único al final si no), vista con destello de acento + `SystemSounds.Asterisk`,
panel con fase/sesión/tiempo/MeterBar/Iniciar-Pausar-Reanudar/Reiniciar/Saltar, opciones focus/short/long/sessions/sound. Glifo de celda
E916; el del catálogo es E823 porque E916 ya era el del Reloj en el catálogo (test de glifos únicos).
Notas (`notes`): `NotesStatus.cs` (documento puro, JSON tolerante, `TryRead`), `NotesStore` (escrituras en serie, flush al soltar),
panel con pestañas Pendientes/Notas; `FlatTextBox.WithHint` (aviso medido, también lo usa WeatherPanel) y `CreateMultiline`; `FlatCheckBox`
sin texto no agrega etiqueta. El orquestador agregó: notes.json ilegible → copia `.bak-fecha` antes de seguir vacío; si no se puede copiar,
no se guarda en la sesión. 1144 tests, 0 warnings. A mirar en vivo: foco tras tildar, aviso de la caja multilínea, destello del Pomodoro.
Al aprobar: commit "T15d2: widgets Pomodoro y Notas y pendientes" → d3 No molestar (factibilidad primero) → T15e.

### 2026-12-07 (16): "Por hora" + aviso de búsqueda aprobados por el usuario y commiteados ("T15d1b: Clima por hora").
Siguiente: T15d2 Pomodoro + Notas y pendientes (diseño decidido en la (12)) → d3 No molestar (factibilidad) → T15e.

### 2026-12-07 (15): "Por hora" + arreglo del aviso de búsqueda (historia; ver (16)). Aviso "Buscar ciudad…" alineado con el texto (relleno + borde + 2 px internos). Por hora (worker medium):
Open-Meteo `hourly` opcional (cachés viejos siguen sirviendo), `WeatherHour`, `UtcOffset`, `WeatherHourly.Pick` (8 horas de a 3 h: hoy desde
"Ahora", otro día 00-21), tira de 8 columnas entre la línea gris y los días; tocar un día muestra sus horas (fila resaltada), tocarlo de
nuevo vuelve a hoy; al abrir, hoy. El orquestador sacó el alto fijo de la tira (64 px recortaba la lluvia). 1077 tests, 0 warnings.
Aviso de búsqueda: el +2 px NO alcanzó (el usuario lo vio igual: cursor entre la "B" y la "u"). Ahora se mide en vivo con
`box.GetRectFromCharacterIndex(0)` (al cargar y al cambiar de tamaño) y el aviso va a esa X. Publicado, falta que el usuario lo confirme.
Al aprobar: commit "T15d1b: Clima por hora" → T15d2 (diseño en la (12)).

### 2026-12-07 (14): T15d1 + búsqueda de ciudad en el panel (estilo YASB) — commiteado en 193db10.
El usuario pidió hacerlo como YASB. YASB tiene dos widgets: "Weather" (weatherapi.com, pide API key, ubicación como texto en la config;
descartado) y "Open-Meteo" (sin clave; la ciudad se busca DENTRO del panel: ≥3 letras, lista de coincidencias, clic; clic en el nombre
vuelve a buscar; además gráfico por hora y clic en un día cambia ese gráfico — NO hecho, ofrecido como siguiente paso).
Hecho (worker medium + revisión): `WeatherPanel` con modo búsqueda (FlatTextBox compartido con DesktopRenamePanel, espera 400 ms, hasta 5
resultados nombre + "provincia, país", Enter elige el primero, Esc/Cancelar vuelve al pronóstico) y nombre de la ciudad clicable;
sin ciudad el clic abre el panel en modo búsqueda (se quitó `OpenWidgetSettings`/`navigateIfOpen`); elegir escribe los ajustes del widget
con `WidgetServices.SetWidgetSettings`, la vista se reconstruye y la nueva reabre el panel (`WeatherView.s_reopenId`). La búsqueda de
Configuración sigue. 1067 tests, Release 0 warnings, publish hecho. Commit al aprobar: "T15d1: widget Clima".

### 2026-12-07 (13): T15d1 Clima HECHO sin commit, publicado, esperando prueba del usuario.
Revisado por el orquestador contra el brief de la (12): Release 0 warnings, 1060 tests en verde, publish sin IL warnings en `artifacts\publish`
(ZeroBar cerrada con `--quit`; la lanza el usuario). Limitación aceptada: un solo `WeatherService` por proceso, así que dos widgets Clima con
ciudades distintas muestran la misma (la última configurada). A verificar en vivo: que los glifos de Segoe UI Symbol (luna, niebla, lluvia)
se vean y no caigan a otra fuente. Si el usuario aprueba → commit "T15d1: widget Clima" → T15d2 (diseño en la (12)).

### 2026-12-07 (12): T15c aprobado y commiteado (014ee94; las secciones (11)/(10)/(9) de abajo son historia).
**Si la sesión se cortó:** el worker de Clima (T15d1) pudo dejar archivos sin commitear. Al retomar: `git status`; si hay cambios de
`weather` → `dotnet build ZeroBar.sln -c Release` (0 warnings) + `dotnet test`, revisar contra el brief (resumen: celda glifo + "23°";
panel con actual + 7 días + pie "Open-Meteo"; opciones ciudad (búsqueda por geocoding de Open-Meteo, guarda nombre/lat/lon/zona) y °C/°F;
`WeatherService` en Platform con un HttpClient estático, User-Agent "ZeroBar", timeout 10 s; refresco 30 min solo cargada y barra
visible, al abrir el panel si > 10 min, backoff 1→30 min; último dato en `%LOCALAPPDATA%\ZeroBar\weather.json` atómico; tests Core con
un JSON real recortado). Si quedó a medias o roto, terminarlo con un worker medium. Después: publish (cerrar ZeroBar con `--quit`; la
lanza el usuario) → prueba del usuario → commit "T15d1: widget Clima" → T15d2.
T15d partido: d1 Clima (en curso, worker medium) → d2 Pomodoro + Notas y pendientes → d3 No molestar (factibilidad primero:
no hay API pública para alternarlo) → T15e (arrastrar widgets del catálogo). Diseño de d2 decidido por el orquestador (escribir en su brief):
Pomodoro = glifo + "24:59" solo corriendo, panel con tiempo grande/fase/Iniciar-Pausar/Reiniciar/Saltar/"Sesión 2 de 4", opciones de
duraciones, tic de 1 s solo corriendo, al terminar fase: destello de la celda + sonido del sistema (sin toasts). Notas = glifo + cantidad de
pendientes, panel con dos pestañas (Pendientes con FlatCheckBox / Notas con copiar y borrar), JSON atómico en %LOCALAPPDATA%\ZeroBar.

### 2026-12-07 (11): T15c2 HECHO sin commit (Escritorios virtuales, `desktops`; 1033 tests, Release 0 warnings, publish sin IL warnings;
compila junto con los cambios del orquestador de la (10)). Estado por registro (`VirtualDesktopIDs`/`CurrentVirtualDesktop`/`Desktops\{guid}\Name`,
RegNotifyChangeKeyValue solo con oyentes); acciones por `IVirtualDesktopManagerInternal` (tabla de IID/posiciones por build en
`Platform/Status/VirtualDesktopManager.cs`, hilo STA propio, plazo 3 s, solo lectura si la prueba falla). Verificado en 26300 con dos arneses
descartables (crear, cambiar ida y vuelta, renombrar y restaurar, rueda, eliminar; estado del usuario restaurado). OJO: las herramientas de Claude
no reciben los avisos de RegNotifyChangeKeyValue sobre claves que escribe el Explorador (registro virtualizado); desde la terminal del usuario sí.
Sin probar en vivo dentro de ZeroBar: foco de la caja del panel de renombrar y el menú de clic derecho.
### 2026-12-07 (11): T15c2 Escritorios virtuales HECHO (worker heavy): registro (estado) + `IVirtualDesktopManagerInternal` por tabla
de build en `Platform/Status/VirtualDesktopManager.cs` (26300 verificado: crear/cambiar/renombrar/eliminar; si la prueba falla → solo
lectura y clic abre Vista de tareas). Todo compilado junto: 1033 tests, Release sin warnings, publish hecho, ZeroBar cerrada. Esperando
prueba del usuario de: Escritorios, ancho del título y Recortes. Al aprobar: un commit "T15c" (incluye arreglo de Recortes) → T15d.

### 2026-12-07 (10): T15c1 aprobado por el usuario (sin commit aún, junto con T15c2). Cambios del orquestador sin compilar todavía
(esperando al worker de T15c2 que compila en el mismo árbol): Título de ventana con ancho según el texto (escalones de 16 px, tope =
opción "Ancho máximo"; RequestRender solo al cambiar de escalón). Bug Recortes (Win+Shift+S dejaba una isla vacía): `UpdateFullScreen`
movía solo la barra; ahora mueve también a su dueña (BackdropWindow) primero (`NativeWindow.OwnerOf`). Hipótesis sin log que la confirme:
si vuelve a pasar, pedir `Get-Content $env:LOCALAPPDATA\ZeroBar\zerobar.log -Tail 300 | Select-String "pantalla completa|orden Z"`.

### 2026-12-07 (9): T15c1 HECHO sin commit (993 tests, publish hecho, esperando prueba): `wintitle`/`wincontrols`/`recyclebin`,
Platform `Status/ForegroundWindowWatcher` (WinEvents, ignora propias/shell/tool), `Status/RecycleBinWatcher` (SHChangeNotifyRegister con
SHCNE_ALLEVENTS: la papelera avisa por SHCNE_EXTENDED_EVENT; ráfagas → una relectura a 500 ms), `Apps/WindowIcons`. Sin probar en vivo:
"Vaciar" (diálogo de Windows) y clic del título → traer ventana. T15c2 Escritorios virtuales en curso (worker heavy) sobre el mismo árbol.
Las secciones de abajo son historia (la (7) de T15b2 ya está commiteada en abbcbff).

### 2026-12-07 (7b): T15b2 HECHO sin commit (Bluetooth, Plan de energía, Idioma; 969 tests, Release 0 warnings; sin prueba en vivo)
- Tipos `bluetooth`, `powerplan`, `language` registrados de punta a punta (ZoneLayout, WidgetCatalog, BarPreview, WidgetFactory, `WidgetServices`
  Bluetooth/PowerPlan/Language, BarController, App.xaml.cs con 3 pasos "soltar …"). Sin opciones. Commit conjunto "T15b" (T15b1 + T15b2) pendiente de prueba.
- Fuentes de eventos: Bluetooth = 2 `DeviceWatcher` (emparejados clásico + LE, `Aep.IsConnected`) + `Radio.StateChanged`; Plan = `PowerSettingRegisterNotification`
  (GUID_ACTIVE_POWERSCHEME, callback); Idioma = WinEvent `EVENT_SYSTEM_FOREGROUND` + ventana de solo mensajes con `RegisterShellHookWindow` (HSHELL_LANGUAGE,
  NO llega en esta PC: se probó) + `Refresh` al pasar el mouse por la celda. Los tres arrancan solo con un oyente (`StatusWatcher`).
- Esta PC: sin adaptador Bluetooth (celda atenuada "Sin Bluetooth"); 3 planes; 3 distribuciones (ESP/ENG). Idioma: HKL = LANGID idioma (baja) | KLID de la distribución (alta).
- Pendiente de prueba en vivo: Bluetooth con un adaptador real; Win+Space/Alt+Shift (celda de Idioma se corrige al pasar el mouse o cambiar de ventana).

### 2026-12-07 (7): T15b aprobado y commiteado (abbcbff). T15e anotado en PLAN (arrastrar widgets del catálogo a cualquier zona,
pedido del usuario para el final). En curso: T15c1 (Título, Controles de ventana, Papelera; worker medium). Después: T15c2 Escritorios
virtuales (heavy), T15d, T15e.

### 2026-12-07 (6): arreglos del día todos commiteados (menú 385358e). T15b partido en dos workers secuenciales:
T15b1 Micrófono + Brillo (en curso, worker medium) → T15b2 Bluetooth + Plan de energía + Idioma.
- T15b1 HECHO sin commit (933 tests, publish hecho, esperando prueba): `AudioEndpointWatcher(post, AudioFlow)` (captura =
  eCapture/eConsole; volumen igual), `MicView` + `VolumePanel` con `AudioPanelKind.Input` (medidor 20 Hz solo con el panel abierto:
  abre un flujo WASAPI de captura → Windows muestra "micrófono en uso" mientras el panel está abierto), Brillo = `BrightnessService`
  (DDC/CI por dxva2 + WMI por `System.Management` para paneles internos; WMI sin probar: esta PC no tiene panel interno; monitor
  VX2718-2KPC por DDC verificado). T15b2 (Bluetooth, Plan de energía, Idioma) en curso sobre el mismo árbol; commit conjunto "T15b".
- T15b2 HECHO sin commit (969 tests, publish hecho, esperando prueba del usuario de los 5 widgets de T15b): Bluetooth (DeviceWatcher +
  Radio; esta PC no tiene adaptador: sin probar con dispositivos), Plan de energía (PowerSettingRegisterNotification; probado cambiar
  plan), Idioma (foreground WinEvent + shell hook propio, HSHELL_LANGUAGE no llega en 26300 → refresca al pasar el mouse; panel manda
  WM_INPUTLANGCHANGEREQUEST a la ventana previa). Orquestador: `GetModuleHandle` en vez de `Marshal.GetHINSTANCE` (rompía el publish
  single-file) y tests en serie (`tests/.../AssemblyInfo.cs`: `L` global hacía fallar SmokeTests al azar). Al aprobar: commit "T15b" → T15c.

### 2026-12-07 (5): ícono aprobado y commiteado (1523f72). Menú Win+X aprobado; submenú: se sacó la corrección medida (se medía
en plena animación); queda el cálculo con sombra 12/10/12/30 (confirmado con un probe). SIN commit: QuickLinksMenu.cs +
Bar/SubmenuPlacement.cs (filemap ya lo lista). Si el usuario aprueba: commit "Menú Win+X: anclado al botón y submenú alineado" → T15b.

### 2026-12-07 (4): esquinas aprobadas y commiteadas (bbb822e); submenú aprobado ("perfecto"). SIN commit, esperando prueba:
- Ícono de fijadas: causa real = el shell devuelve alfa DIRECTO (medido con un probe: 159/392 píxeles de borde con color > alfa) y
  se dibujaba como Pbgra32 → borde claro serruchado. `AppShell.RenderIcon` ahora premultiplica (`AppShell.Premultiply`). Se pide 2×.
- Menú Win+X: probe en el scratchpad mostró que el borde del menú de Wpf.Ui se anima al abrir (66 px) y que el margen de sombra no
  corre la ubicación: offsets fijos H = 0, V = ∓(Gap + lo que la isla sobresale de la celda). Sin medición tras abrir.
- Si el usuario aprueba: commit "Arreglos: ícono de fijadas y menú Win+X" (QuickLinksMenu, SubmenuPlacement, AppShell, TasksModel,
  TaskServices, TasksTests) y después T15b.

### 2026-12-07 (3): T15a commiteado (36b0c65, aprobado). Arreglos, segunda vuelta SIN commit (el usuario: "mejoró un poco")
- Íconos: ahora se pide 2× (48 px a 100 %). Esquinas: región de ventana 2 px afuera con radio + 2 (la escalera de
  `CreateRoundRectRgn` a 1 px mordía el antialiasing abajo/derecha). Menú Win+X y submenú: tras abrir se mide el borde visible
  (`PopupChrome.VisibleRect`, en `Bar/SubmenuPlacement.cs`) y se corrige el offset; la corrección queda guardada (estática) para las
  siguientes aperturas. Menú a `FlyoutHost.Gap` de la isla (`SurfaceView`), no de la celda. 876 tests, publish hecho.
  Si el usuario lo aprueba: commit de los arreglos; después T15b.

### 2026-12-07 (2): tres arreglos SIN commit esperando prueba en vivo + T15 widgets en curso
- Ícono borroso al fijar: `TaskMetrics.IconRequestPx` pide al shell un tamaño estándar ≥ 4/3 del mostrado (32 a 100 %) y WPF lo
  achica (antes pedía 24 y el shell achicaba mal el de 32). Esquinas serruchadas en Acrílico/Mica: `BackdropCompositor` usa
  `RectangleClip` con radios (antialiasado) en vez de `GeometricClip`. Menú Win+X: anclado arriba/abajo del botón Zero (offsets por la
  sombra de 30 px de Wpf.Ui) y `Bar/SubmenuPlacement` (el submenú de Wpf.Ui se volteaba 40 px arriba del ítem). 817 tests, publish
  hecho (ZeroBar cerrada, la lanza el usuario). Si lo aprueba: commit "Arreglos: ícono de fijadas, esquinas del acrílico y menú Win+X".
- **T15 widgets** (el usuario eligió los 16): plan y reglas en PLAN §T15, lotes T15a-d. T15a hecho por worker (SIN commit, sin prueba en vivo):
  `disk`/`gpu`/`traffic`, base `Widgets/SampledCellView` (timer solo cargada y barra visible), Core `Status/ByteFormat|DiskStatus|
  GpuStatus|TrafficStatus`, Platform `Status/DiskReader|GpuSampler` (PDH en el pool, con lock)`|TrafficSampler` (GetIfTable2), paneles
  `Flyouts/Disk|Gpu|TrafficPanel` + `MeterBar`. Sin temperatura de GPU (D3DKMT no está en CsWin32). 876 tests, publish hecho.
  Siguiente: prueba del usuario → commits (arreglos y T15a por separado) → T15b.

### 2026-12-07: animación al reordenar tareas (pedido 3), commit 00c778d, aprobada por el usuario
- Worker medium. `Core/Tasks/PinList.DragSlot` (lugar final, mismo criterio que al soltar) y `DragShift` (-1/0/+1 por vecino), tests en
  `TasksTests.cs`. `TasksView`: al arrastrar, los botones entre origen y destino se corren una celda (150 ms EaseOut, solo cuando cambia
  el destino); al soltar, el botón se desliza al hueco y recién ahí se llama al modelo (`DropPending` + respaldo de 1 s one-shot si no
  llega la reconstrucción); `Rebuild` hace FLIP (anota la X visual de cada vista y anima de ahí a 0, también al abrir/cerrar apps).
  Una reconstrucción durante un arrastre lo corta. 809 tests, Release sin warnings, publish en `artifacts/publish` (ZeroBar cerrada:
  la lanza el usuario). Si el usuario lo aprueba: commit "Tareas: animación al reordenar". **Siguiente:** vista previa de ventanas (DWM).

### ESTADO AL CIERRE DEL 2026-12-06
- Sesión cerrada normalmente: árbol limpio, nada en curso. Todo commiteado en local (sin remoto en GitHub todavía; no pushear).
- Hechos y commiteados hoy: T13a bienvenida, T13b README/LICENSE, T13c métricas + trim (e07f20e), fix publish WinForms (1905f55,
  sin él no hay tareas ni bandeja en el exe publicado), T14a botón Zero con ZeroStart cerrado (4862251), tecla Win anclada al botón
  (ZeroBar eeb3c9f + ZeroStart 9113a3e, sin release), WhatsApp minimiza (0e4a9c3), menús Win+X y de apps con Finalizar tarea (7003733),
  jump lists (85dec39).
- **HECHO y probado en vivo (commit 85dec39): jump lists en el menú de apps.** `Core/Tasks/JumpList*.cs`, `Platform/Apps/JumpListReader.cs`,
  cambios en `AppShell`, `TasksModel`, `TasksView`, `App.xaml.cs`, `NativeMethods.txt`, tests `JumpListTests.cs`. Lee
  `CustomDestinations` (tareas + categorías personalizadas), AUMID por ventana → paquete del proceso → acceso directo del menú Inicio →
  derivado del exe. Probado en vivo: Helium, WhatsApp, Claude y Terminal muestran opciones (Discord/CapCut/IDM/Spotify/Fotos/Paint no
  tienen jump list). Resuelto también: (a) íconos de entradas de apps empaquetadas salen genéricos → resolver
  `PKEY_AppUserModel_DestListLogoUri` (`ms-appx:///` = carpeta del paquete, `ms-appdata:///local/` = `Packages\<PFN>\LocalState`, con
  variantes de escala); (b) el ítem de abrir otra instancia de Terminal dice "Windows Terminal Host" → usar el DisplayName del
  paquete. 789 tests. Riesgo anotado: ventanas empaquetadas se agrupan por ruta del exe, no por AUMID (una fijada y su ventana podrían verse como dos botones; verificar).
- Para probar en vivo: el orquestador puede cerrar y republicar (`artifacts\publish\ZeroBar.App.exe --quit`, esperar que no quede el
  proceso, `dotnet publish src/ZeroBar.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o artifacts/publish`),
  pero lo LANZA EL USUARIO (`Start-Process "...\artifacts\publish\ZeroBar.App.exe"`): lanzado desde las herramientas de Claude corre
  con `%LOCALAPPDATA%` virtualizado. No usar `Assembly.Location` (rompe el publish single-file). Al medir, pausar la música.
- ZeroStart 1.1.1 (tecla Win anclada al botón) armada e instalada el 2026-12-07 (commit 0a1adef en ZeroStart; release v1.1.1 publicada en GitHub):
  ZeroStart vuelve a correr la versión instalada.
- **Próximos pasos, en orden** (acordado con el usuario: bugs → menús → resto): 1) animación al reordenar tareas (pedido 3);
  2) vista previa de ventanas al pasar el mouse (miniaturas DWM); 3) T14b instalador (Inno Setup por usuario como ZeroStart, página
  para el ajuste del botón Zero, zip portable + .sha256, README "Instalación"); 4) widget de notificaciones (factibilidad de
  `UserNotificationListener` sin paquete primero, luego diseño); 5) investigar arranque 479 ms. Menores: verificar agrupación por AUMID
  de apps empaquetadas (fijada vs. ventana), recientes/frecuentes (AutomaticDestinations) si alguna app los usa, multi-monitor/DPI,
  capturas para el README. ZeroStart 1.1.1 solo si el usuario la pide.
- Recortes (pedido 5): esperar a que vuelva a pasar. Si pasa: en resmon "Analizar cadena de espera" sobre el proceso colgado, leer
  `zerobar.log` (cuelgues del hilo de UI, ráfagas de orden Z, pantalla completa) y probar con TranslucentTB/RoundedTB cerrados.

### Pedidos del usuario tras probar el publish (2026-12-06; 1, 2 y 4 hechos; 3, 5 y 6 pendientes)
1. Menú contextual de tareas como Windows 11 (captura del usuario): jump list de la app (p. ej. "Nueva ventana de incógnito"), nombre de
   la app, fijar/desfijar, **Finalizar tarea**, cerrar ventana. Hoy `TasksView.cs:576` tiene Abrir, Abrir nueva ventana, Fijar/Desfijar,
   Cerrar ventana, Cerrar todas. Leer jump lists de otras apps = investigar (CustomDestinations/AutomaticDestinations).
2. Clic derecho en el botón Zero → menú tipo Win+X (Aplicaciones instaladas, Opciones de energía, Visor de eventos, Sistema,
   Administrador de dispositivos, Conexiones de red, Administración de discos/equipos, Terminal (+admin), Administrador de tareas,
   Configuración, Explorador, Buscar, Ejecutar, Apagar o cerrar sesión ▸, Escritorio). Va en ZeroBar (`StartView`), no hace falta ZeroStart.
3. Animación al reordenar tareas arrastrando (hoy los botones no se corren).
4. **Hecho y probado en vivo** (commit "Tareas: …"): WhatsApp tenía una ventana "Voice call" sin WS_MINIMIZEBOX en el grupo y el clic ciclaba hacia ella. Regla nueva en `TaskActions.OnClick`: solo deciden/ciclan las ventanas con botón de minimizar (`TaskWindow.CanMinimize`); al frente = activa en ManagedShell o == primer plano real. Log por clic ("clic en …").
5. Recortes (Win+Shift+S) se colgó un par de veces con ZeroBar (hubo que cerrarlo desde el Administrador de tareas); intermitente.
   Investigado (2026-12-06, commit "Tareas: …"): sin causa con evidencia fuerte en ZeroBar ni en ManagedShell (sin hooks `WH_*`, sin
   `Invoke`/`.Result` entre hilos, sin bucle de orden Z). Riesgo estructural conocido (SPIKE-managedshell §3): el `Shell_TrayWnd`
   falso, el `TaskbandHWND` de `ITaskbarList` y `MarkFullscreenWindow` se atienden en nuestro hilo de UI, y el reenvío al Explorador
   es un `SendMessage` sin timeout. Se agregó solo diagnóstico: `App/Shell/UiStallMonitor` (tareas del dispatcher ≥ 200 ms sin bombear
   + módulos ajenos una vez), log de quién entra/sale de pantalla completa y cuánto tarda bajar/subir la barra, ráfagas de orden Z
   (`Core/Diagnostics/BurstDetector`, `StallTracker`) y tiempos del recorte de memoria. Si vuelve a pasar: "Analizar cadena de espera"
   en el Monitor de recursos sobre el proceso de Recortes colgado + `zerobar.log` de ese minuto.
6. Idea: widget de notificaciones con diseño propio (ver factibilidad: `UserNotificationListener` en app sin empaquetar).
Sugerencias del orquestador: vista previa de ventanas al pasar el mouse (DWM thumbnails, hoy no existe), T14b instalador, release
ZeroStart 1.1.1, multi-monitor/DPI.

### Plan para la próxima sesión (escrito 2026-12-06 al cerrar; T1-T12 hechas, quedan T13 y T14)
Arrancar con `/savvy-flow` "Seguí el plan". Orden y tiers (un worker a la vez):
0. **T13a hecha y aprobada en vivo por el usuario ("se ve piola como está"), commit "T13a: …"** (2026-12-06): `App/Onboarding/OnboardingWindow` (diseño aprobado
   en el chat: título, "Iniciar con Windows", tres formas de volver a la barra con botón de copiar el comando, "Abrir Configuración" y
   "Entendido"), `GeneralSettings.OnboardingShown`, se abre en `ApplicationIdle` tras `OnFirstRender`, el apagado la cierra sin marcarla
   vista. Guardar al cerrar atrapa IO y solo pisa `LaunchAtStartup` si se cambió en el diálogo. 688 tests, Release sin warnings. El
   usuario la vio con el Release recompilado (ojo: si queda una ZeroBar vieja corriendo, `dotnet run` sale al instante por instancia
   única y bloquea `bin\Release`; cerrarla antes con `--quit`). **Próximo: T13b README.**
1. **T13a onboarding** (medium, ver punto 0): diálogo la primera vez (FluentWindow chico o `ContentDialog`, estilo de `App/Settings/`): explica
   que ZeroBar reemplaza la barra de Windows y cómo volver (clic derecho en la barra → "Restaurar la barra de Windows";
   `ZeroBar.exe --restore-taskbar`; si todo falla, reiniciar el Explorador). Botones "Entendido" y "Abrir Configuración". Bandera
   nueva en `GeneralSettings` (p. ej. `OnboardingShown`), con test de lectura/compatibilidad. Mirar `..\ZeroStart\src\ZeroStart.App\
   Onboarding\` para copiar (con `// Origen`). Se muestra tras el primer render, no bloquea la toma de control. Diseño: describirlo en
   el chat y pedir OK antes de delegar (es UI nueva).
2. **T13b hecha** (commit "T13b: …"): `README.md` es/en (sin capturas: dos comentarios `<!-- Captura -->` de lugar; Instalación =
   compilar hasta T14; Rendimiento = "pendientes (T13c)", completarlo en T13c), `LICENSE` MIT copiada de ZeroStart, card ManagedShell
   (Apache-2.0, botón "Ver proyecto") en Acerca de. Al hacer T14 actualizar Instalación. **Próximo: T13c métricas.** Brief original:
   **T13b README** (light): `README.md` es/en con la estructura del de ZeroStart: qué es, capturas (pedírselas al usuario o
   dejar lugar), instalar, rescate (`--restore-taskbar`, Explorador), configuración, compilar, licencia y aviso de ManagedShell
   (Apache-2.0; también en Acerca de si no está).
3. **T13c hecha** (commit "T13c: …"; resultados en PLAN §Decisiones T13c y README §Rendimiento): trim nuevo
   `App/Shell/MemoryTrimmer` (WS 199 → 36-49 MB), arreglo IL3000 en `SelfProcess`, línea "primer render (N ms…)" en el log. **El
   usuario aceptó provisoriamente** el arranque de 479 ms (SPEC ≤ 500 ms, "a investigar": qué demora el primer render). **Corregido
   después:** el publish no traía WinForms y ManagedShell no arrancaba (sin tareas ni bandeja); arreglado con `UseWindowsForms` en
   el csproj (commit "Publish: …"). Re-medido sin música: CPU 0,025 %, WS 22-30 MB, private 84-88 MB (cumple; SPEC volvió a ≤ 90 MB).
   Con música el visualizer sube CPU/WS (PLAN §T13c). **Ojo al medir: pausar la música.** El publish está en `artifacts/publish` y el valor Run del usuario apunta ahí. **Próximo: T14a.** Brief original:
   **T13c métricas** (orquestador + light): `dotnet publish src/ZeroBar.App -c Release` (ReadyToRun, como ZeroStart) a una carpeta
   del repo ignorada (`artifacts/`); **el usuario lanza el exe publicado desde SU terminal** (las herramientas de Claude ven un
   `%LOCALAPPDATA%` virtualizado: ver la nota de T10 abajo); medir desde las herramientas con `Get-Process`/contadores sobre su
   PID: CPU en reposo 60 s (objetivo ~0 %), con CPU/RAM visible (≤ 0,2 %), working set y private bytes tras 30 s sin interacción
   (≤ 60 / 90 MB), arranque hasta barra visible (timestamps del log real: pedirle al usuario `Get-Content … -Tail`). Anotar
   resultados en PLAN §Decisiones (T13) y corregir lo que no cumpla (p. ej. trim del working set a los 30 s, SPEC §Presupuesto).
4. **T14a hecha y probada en vivo** (commit "T14a: …"): `GeneralSettings.WhenZeroStartClosed` (`LaunchZeroStart` default /
   `WindowsStart`), `ZeroStartClient` lanza `ZeroStart.exe --background` y espera el pipe hasta 5 s (sondeo de 100 ms solo tras el clic),
   `ZeroStartClient.ExePath/IsInstalled`, grupo "Botón Zero" en General. El usuario vio ZeroStart abrirse pegado al botón tras lanzarlo.
   **Tecla Win anclada al botón (pedido del usuario), hecho y probado en vivo** (commit "Tecla Win: …" + ZeroStart Z2 sin release):
   pipe `ZeroBar.Control` ahora InOut con `get-start-anchor` → `anchor <edge> <x> <y>`/`none` desde `App/Shell/StartAnchorCache`
   (lo publica `StartView.RefreshAnchor` tras cada `BarController.Render`, prioridad Loaded; se retira en Unloaded). 711 tests. Para
   que le llegue al ZeroStart instalado hace falta su release 1.1.1 (pedirla). Brief original:
   **T14a comportamiento del botón Zero** (medium): pedido del usuario del 2026-12-05 (PLAN §T14): ajuste nuevo en `GeneralSettings`
   (si ZeroStart está instalado pero cerrado: arrancarlo y abrirlo, o abrir el Inicio de Windows), implementado en
   `App/Shell/ZeroStartClient` (lanzar `%LOCALAPPDATA%\Programs\ZeroStart\ZeroStart.exe` y reenviar `toggle-at` cuando el pipe
   aparezca) y expuesto en Configuración → General.
5. **T14b instalador** (light): copiar `..\ZeroStart\installer\` (Inno Setup por usuario): instala en
   `%LOCALAPPDATA%\Programs\ZeroBar`, al desinstalar `--quit` + `--restore-taskbar`, página del instalador para el ajuste de T14a,
   zip portable y `.sha256` como ZeroStart. No publicar release sin pedido explícito del usuario.

Pendientes conocidos (no bloquean): detectar antes el reinicio del Explorador (PLAN §Decisiones T4); DPI ≠ 100 % y multi-monitor
sin verificar en ninguna tarea; `Normalize`/`CanAdd` aceptan el mismo widget no repetible en dos zonas si se edita
`settings.json` a mano (decidir si se fuerza uno por barra); en la página Widgets algunos glifos elegidos de memoria (el usuario
no reportó problemas).
- T12 hecha en ZeroStart (commits Z1: `toggle-at`, tecla Win con la barra arriba y tema compartido `theme.json`), con release:
  publicada como ZeroStart v1.1.0 e instalada en la máquina del usuario (2026-12-05).
- **T11 Configuración hecha y probada por el usuario ("todo anda de maravilla")** (2026-12-06; detalle aprobado en SPEC §Diseño → Configuración,
  commit e24f7a2). `App/Settings/` (copiado de ZeroStart): `SettingsWindow` (una instancia, se abre desde el menú del área vacía y el
  pipe `show-settings`, se cierra en el apagado), `SettingsContext` (`Update` aplica en memoria con `SettingsStore.Apply` y guarda
  diferido 300 ms con `Flush`; `ConfigWatcher` trata ese guardado como propio vía `Persisted`). Páginas: General (iniciar con Windows =
  `Core/Startup/StartupEntry` + `Platform/Startup/RunKey`, sincronizado al arrancar, valor Run sin `--background`; idioma reabre la
  ventana; restaurar y salir), Apariencia (vista previa `BarPreviewView` con `Core/Geometry/BarPreview` sobre `BarGeometry`, modos,
  sliders, contorno, fondo, auto-ocultar, animaciones, tema compartido escrito con `ZeroTheme.Save` + `ThemeService.Reload`), Widgets
  (columnas con DragDrop, catálogo, ajustes `visualizer`/`date`/`show` vía `Core/Layout/WidgetOptions`), Acerca de. `BarController`
  recrea vistas por `ZoneLayout.SameWidgets` (incluye ajustes) y por cambio de idioma o alto; no por sliders. 686 tests, Release sin
  warnings. Commit "T11: …". **Próximo: T13** (arranque con Windows, README y métricas; el arranque con Windows ya quedó hecho en T11a), después T14 (instalador).
- **T10 hecho y probado por el usuario** (2026-12-06; diseño aprobado por el usuario, con visualizer pedido por él).
  **Multimedia**: `Platform/Status/MediaWatcher` (SMTC; relecturas agrupadas por ráfaga, miniatura aparte por versión, elección de
  fuente por AUMID), `AudioEndpointWatcher.ReadPeak` (`IAudioMeterInformation`), Core `Status/MediaStatus` (`MediaSnapshot`,
  `MediaTimeline`, `Visualizer`, `MediaText`), App `Widgets/MediaView` (tapa 28, visualizer de 4 barras a 20 Hz solo reproduciendo,
  título/artista 120 px, anterior/play/siguiente, rueda = volumen), `Widgets/MediaArt`, `Flyouts/MediaPanel` (tapa 16:9, progreso con
  seek y tic de 1 s solo abierto y reproduciendo, controles, lista de fuentes). Excepciones de presupuesto anotadas en SPEC §Presupuesto.
  `AutoHideController.HiddenChanged` + `WidgetServices.IsBarHidden` (el visualizer para con la barra oculta). **CPU/RAM**: Core
  `Status/SystemStats`, Platform `Status/SystemStatsSampler` (GetSystemTimes/GlobalMemoryStatusEx), App `Widgets/StatsView` (muestreo
  cada 2 s solo cargado; clic = Administrador de tareas). `CollapsedFillerView` borrado. 633 tests, Release sin warnings. Multimedia
  probado por el usuario (le gustó, "dejalo así"). **Ojo**: las herramientas de Claude corren dentro del contenedor MSIX de la app de
  Claude y ven un `%LOCALAPPDATA%\ZeroBar` virtualizado (copias en `%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Local\ZeroBar`):
  editar `settings.json` o leer `zerobar.log` desde ahí no llega a la app real. Cambiar los ajustes reales con un comando que corre el
  usuario en su terminal; ver la barra con UI Automation (solo lectura). CPU/RAM probado tras agregar `stats` con un comando del usuario. Commit "T10: …". **Próximo: T11 (Configuración).**
- **Wi-Fi con más redes y "Conectar automáticamente": hecho y probado por el usuario** (2026-12-06, pedido del usuario). Lista de 8 filas con
  `Flyouts/ThinScrollViewer` (barra fina propia, rueda de 3 filas animada; también en la lista de salidas de volumen); clic en una red
  la expande con `Flyouts/FlatCheckBox` "Conectar automáticamente" (default marcada, se recuerda mientras corre la app) + "Conectar";
  `WifiService.ConnectAsync(ssid, password, automatic)` = `WiFiReconnectionKind.Automatic/Manual`. El log anota cuántas redes trae cada
  escaneo (para ver si faltan redes). 562 tests. Commit "Wi-Fi: más redes y conectar automáticamente". Próximo: T10.
- **Animaciones y feedback de clic: hecho y probado por el usuario** (2026-12-06, pedido del usuario tras probar los paneles: "que se sienta
  clickable"). `Widgets/Motion.cs` (`Motion` = duraciones/curvas y gate `Animations` = ajuste de la barra + "Efectos de animación" de
  Windows; `PressVisual` = hover/apretado, ícono a escala 0,88 y opacidad 0,8, filas a opacidad 0,7, fondo `BarResources.Pressed` =
  texto al 5 %; `PopupMotion` = paneles con fundido + 12 px al abrir (200 ms) y 8 px al cerrar (120 ms), margen transparente de 12 px
  compensado en el offset). Cierre animado por `PopupDismiss.Attach(..., close)`. Interruptor, slider, calendario, fila de contraseña y
  check de salida animados. Tareas/bandeja: el apretado es solo visual, se suprime al empezar a arrastrar. 562 tests, Release sin
  warnings. Commit "Animaciones y feedback de clic".
- T9 + paneles commiteados (0011e3b, probados por el usuario). Resumen de los paneles (2026-12-06; decisión del usuario: reemplazan
  `ms-actioncenter:` y Configuración rápida; diseño aprobado en el chat). Base `Widgets/Flyouts/FlyoutHost` (popup de 300 px con el
  marco de la barra, toggle con guarda de 250 ms, HoldBar, `PopupDismiss` con `onEscape`, pie y botones compartidos). **Reloj** =
  `ClockPanel` (hora, fecha larga, calendario 7×6 de `Core/Status/CalendarMonth`, flechas y rueda, pie a `ms-actioncenter:`).
  **Volumen** = `VolumePanel` + `FlatSlider` (mute, nivel, lista de salidas; cambio de salida por `Platform/Status/PolicyConfig` =
  IPolicyConfig, segunda excepción a "solo CsWin32" anotada en CLAUDE.md; plan B `ms-settings:sound`). **Wi-Fi** = `WifiPanel` +
  `ToggleSwitch` + `Platform/Status/WifiService` (WinRT WiFi/Radios: radio, un escaneo por apertura, conectar con contraseña en el
  panel, desconectar; empresariales a Configuración; sin acceso a la ubicación muestra un aviso con link a `ms-settings:privacy-location`).
  La batería sigue abriendo Configuración rápida (sin panel propio). Probado sin la app: `SetDefaultEndpoint` al mismo dispositivo
  (HRESULT 0); WiFi acceso Allowed, 1 adaptador, 3 redes. Release sin warnings, 562 tests.
- Después, T10 (multimedia y CPU/RAM, medium). Un widget con menú o popup propio usa
  `WidgetServices`: `BringBarToForeground()` antes de abrirlo (si no, no se cierra con Esc ni con un clic afuera) y `HoldBar(true/false)`
  mientras está abierto (una vez por transición; `TasksView` es el ejemplo). `WidgetContext.Services` sirve para agregar servicios nuevos.
- Mejora anotada en PLAN (T4): detectar antes el reinicio del Explorador (hoy la nativa queda visible 6 a 11 s).
- Menús (sin commitear, sin probar en vivo; 724 tests, build y publish single-file sin warnings): clic derecho del botón Zero =
  `App/Bar/QuickLinksMenu` (tipo Win+X; ítems como datos, "Buscar" reusa `toggle-at` si ZeroStart corre o está instalado, si no `search-ms:`;
  suspender por `Platform/Shell/PowerActions`). Menú de tareas como Windows 11: `TaskMenuItem` = OpenApp (nombre + ícono de la app), Pin/Unpin,
  EndTask (`TaskActions.CanEndTask`, `Platform/Apps/TaskEnder`: kill sin árbol, CoreWindow para apps de la Store), CloseWindow/CloseAll.
  Siguiente paso: que el usuario pruebe ambos menús (íconos Segoe Fluent dentro del estilo Wpf.Ui) y commitear.
- Jump lists en el menú de tareas (2026-12-06, worker; SIN commit ni prueba en vivo; 751 tests, build sin warnings, publish single-file OK):
  solo las listas personalizadas (`%APPDATA%\Microsoft\Windows\Recent\CustomDestinations\<hash>.customDestinations-ms`: tareas y
  categorías propias). Core `Tasks/JumpListFile` (formato: versión 2, categorías 0 = personalizada con nombre / 1 = conocida / 2 = tareas,
  entradas CLSID + blob de IPersistStream medido como ShellLink MS-SHLLINK, marca 0xBABFFBAB por categoría), `Tasks/JumpListAppId` (hash =
  CRC-64 reflejado poly 0x92C64265D32139A4, init ~0, sin XOR final, sobre el AUMID en mayúsculas UTF-16LE, hex sin ceros a la izquierda;
  AUMID implícito = ruta del exe con System/SysWOW64/Windows/Program Files/(x86) cambiadas por su GUID), `Tasks/JumpList` (modelos, `IJumpLists`,
  `JumpListMenu.Rows`: personalizadas primero, tareas al final). Platform `Apps/JumpListReader` (STA propio, caché ruta + fecha, título de
  PKEY_Title o PKEY_AppUserModel_DestListProvidedTitle para apps empaquetadas, `@...` con SHLoadIndirectString, ícono de IconLocation con
  SHDefExtractIcon o del IDList; ejecutar = ShellExecuteEx del IDList + args + carpeta + "runas" si SLDF_RUNAS_USER, o
  IApplicationActivationManager con el ActivationContext para apps empaquetadas). App: `TasksModel.JumpListFor/IconFor/Launch`,
  `TaskButtonView.OpenMenu` espera la lectura hasta 150 ms (si no, abre sin jump list; queda en caché). Encabezado = MenuItem deshabilitado.
  Verificado leyendo los 22 archivos reales (Helium, Edge, Steam con separador, PowerShell "Ejecutar como administrador", Store, WhatsApp,
  Calculadora, Terminal, Claude, VS Code, Spotify) y lanzando un link propio hacia un probe.exe (args y carpeta llegan bien).
  Pendiente: prueba en vivo del usuario; recientes/frecuentes (`AutomaticDestinations`, compound file OLE + DestList) como siguiente paso;
  apps que ponen el AUMID solo al proceso (no a la ventana) quedan con el implícito y pueden no encontrarse.
  **Corrección tras la prueba del usuario** ("faltan las de las otras apps"): el AUMID ahora sale de `JumpListAppId.Candidates`
  (explícito de fijada/ventana → app empaquetada del proceso con `GetApplicationUserModelId` → acceso directo del Inicio que lanza el exe,
  exacto o lanzador de Squirrel en una carpeta superior, `FromShortcuts` → implícito) y se usa el primero que tenga archivo. Índice del
  Inicio (destino → AUMID, ~250-310 ms) en segundo plano en su propio STA al primer uso, sin bloquear el menú; se rearma si cambia la
  fecha de las carpetas raíz o si un exe no aparece y el índice tiene más de 1 min. Diagnóstico (2026-12-06): ahora ven opciones WhatsApp,
  Claude y Terminal (antes no: no ponen AUMID en la ventana) además de Helium. Discord (com.squirrel.Discord.Discord), CapCut
  (Bytedance.CapCut), IDM, Spotify (solo categoría conocida vacía), Fotos y Paint NO tienen ni .customDestinations-ms ni
  .automaticDestinations-ms: no hay nada que mostrar (Windows tampoco). 761 tests.
  **Segunda corrección (íconos y nombre, sin probar en vivo):** las entradas de apps empaquetadas traen su imagen en
  `PKEY_AppUserModel_DestListLogoUri` (pid 29); Core `Tasks/PackageAssets` la resuelve (`ms-appx:///` → carpeta del paquete por
  `Platform/Apps/PackagedApps.InstallPath`, `ms-appdata:///local|roaming|temp/` → `%LOCALAPPDATA%\Packages\<familia>\*State`, variante
  más cercana por scale/targetsize y por tema: oscuro = theme-dark/contrast-black) y App la decodifica a 16 px congelada
  (`TasksModel.IconFor(JumpListItem)`); sin imagen, el ícono de la app. Terminal: `ms-appx:///ProfileIcons/{guid}.png` → `.scale-100`;
  WhatsApp: fotos en LocalState\ContactPictures y NewChat/NewCall `.scale-200`. `IJumpLists.ReadAsync` recibe `darkTheme`
  (`ThemeService.IsDark`). Nombre: `TaskWindowSource` usa el nombre del Inicio (`IAppShell.ResolveAppNameAsync`, nuevo en la interfaz)
  para ventanas sin AUMID de apps empaquetadas ("Terminal" en vez de "Windows Terminal Host"). 789 tests.

- T17h widget Grupo (sin commit ni prueba en vivo; build Release 0 warnings, 1448 tests): cápsula dentro de una zona, un solo nivel.
  Core: `WidgetInstance.Children` (solo `group`), `ZoneLayout` (Normalize aplana/saca tasks, `Flatten`, Remove = desagrupar, Move/SetWidgetSetting/IsPresent/CanAdd/SameWidgets ven hijos,
  `MoveIntoGroup(ToSlot)`, `AddToGroup`, `CanAddToGroup`), catálogo, vista previa (+4 px por lado). App: `Widgets/GroupView` (fondo Hover detrás de las vistas hijas),
  `ZonePanel.AllViews()` (bandeja y botón Zero pueden estar en un grupo), `Settings/GroupContainer` + `WidgetsPage` (fichas anidadas, arrastre a grupos). Regla de unicidad: por zona (incluye lo que hay en sus grupos), como siempre. Siguiente: prueba en vivo.
