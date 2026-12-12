# ZeroBar: plan

Flujo /savvy-flow: el orquestador planifica, diseña y revisa; los workers savvy-* implementan. Un worker a la vez
(dos solo si son independientes). Commit local por tarea aceptada, sin push. Spec: `docs/SPEC.md`.

## Reglas para pruebas en vivo
- Nunca mandar teclas con SendInput durante pruebas (van a la ventana activa del usuario).
- Antes de probar: anotar si la barra nativa está visible. Al terminar: cerrar ZeroBar, correr
  `ZeroBar.exe --restore-taskbar` y verificar que la barra nativa volvió. Backup y restauración de
  `%LOCALAPPDATA%\ZeroBar\settings.json` y `%LOCALAPPDATA%\Zero\theme.json`.
- Si la barra nativa queda oculta y nada la trae: `Stop-Process -Name explorer` (Windows lo reinicia solo).

## Tareas

| # | Tarea | Tier | Depende de | Estado |
|---|---|---|---|---|
| T1 | Scaffold | light | — | hecho |
| T2a | Spike ManagedShell | heavy | T1 | hecho |
| T2b | Spike de render de bordes | heavy | T1 | hecho |
| T3 | Core: settings, tema, geometría | careful | T1 | hecho |
| T4 | Shell host y seguridad de la barra nativa | careful | T2a, T3 | hecho |
| T5a | Ventana de la barra: Sólido, modos, región, animación | careful | T2b, T3, T4 | hecho |
| T5b | Fondos Acrílico y Mica (ventana de composición) | careful | T5a | hecho |
| T5c | Auto-ocultar (Always / WhenTouched) | careful | T5a | hecho |
| T6 | Widget de tareas (fijadas + abiertas) | careful | T5 | hecho |
| T7 | Botón Zero (lado ZeroBar) | medium | T5 | hecho |
| T8 | Widget de bandeja | medium | T5 | hecho |
| T9 | Reloj, volumen, red y batería | medium | T5 | hecho |
| T10 | Multimedia y CPU/RAM | medium | T5 | hecho |
| T11 | Configuración (General, Apariencia, Widgets) | medium | T6–T10 | hecho |
| T12 | ZeroStart: `toggle-at` y tema compartido (repo ZeroStart) | medium | T3 | hecho |
| T13 | Arranque con Windows, README y métricas | medium | T11 | hecha |
| T14a | Botón Zero con ZeroStart cerrado (ajuste) + tecla Win anclada | medium | T13 | hecha |
| T14b | Instalador Inno Setup | light | T14a | hecha (probada en vivo) |
| T15a | Widgets: Disco, GPU, Tráfico de red | medium | T11 | hecho |
| T15b | Widgets: Micrófono, Brillo, Bluetooth, Plan de energía, Idioma | medium | T15a | hecho |
| T15c | Widgets: Título de ventana, Controles de ventana, Escritorios virtuales, Papelera | medium | T15a | hecho |
| T15d | Widgets: Clima, Pomodoro, Notas y pendientes, No molestar | medium | T15a | hecha |
| T15e | Configuración → Widgets: arrastrar del catálogo a cualquier zona (además del clic) | medium | T15d | hecha |
| T16 | Widgets existentes a la par de YASB (más datos y gráficos) | — | T15 | para después |
| T17a | Widgets: Menú de apagado, Selector de ventanas | medium | T15 | hecha (sin prueba en vivo) |
| T17b | Widget Aplicaciones (lanzadores + editor en Configuración) | medium | T17a | hecha (sin prueba en vivo) |
| T17c | Widget Centro de control (maqueta aprobada primero) | careful | T17a | hecha (sin prueba en vivo) |
| T17d | Widget Notificaciones (factibilidad primero) | heavy → careful | T17a | hecha (sin prueba en vivo) |
| T17e | Widgets: Custom (comando), Monitor de servidores | medium | T17a | hecha (sin prueba en vivo) |
| T17f | Widget Actualizaciones (Windows Update, winget, Scoop) | heavy → careful | T17a | hecha (sin prueba en vivo) |
| T17g | Widgets: Fondos de pantalla, VS Code (con Microsoft.Data.Sqlite) | medium | T17a | hecha (sin prueba en vivo) |
| T17h | Grouper (cápsula dentro de la zona: modelo + barra + Configuración) | careful | T17a–g | hecha (sin prueba en vivo) |
| T18 | Vista previa de ventanas al pasar el mouse por un botón de tareas (miniaturas DWM) | careful | T6 | hecha (probada en vivo) |

### T1 Scaffold (light)
`ZeroBar.sln` con `src/ZeroBar.Core`, `src/ZeroBar.Platform`, `src/ZeroBar.App` (WinExe, WPF) y
`tests/ZeroBar.Core.Tests`, igual que ZeroStart (`..\ZeroStart`): copiar y adaptar `Directory.Build.props`,
`runtimeconfig.template.json`, `app.manifest` (PerMonitorV2), CsWin32 con `NativeMethods.txt`, paquetes WPF-UI,
CommunityToolkit.Mvvm, ManagedShell (en Platform), xUnit + FluentAssertions 7. Copiar `L.cs`, `Loc.cs` y `AppPaths`
(→ `%LOCALAPPDATA%\ZeroBar`) con comentario de origen. App abre una ventana vacía y sale. Verifica: build Release
sin warnings, `dotnet test` en verde (un test de humo), `dotnet run` abre y cierra.

### T2a Spike ManagedShell (heavy)
Prototipo descartable en `spikes/ManagedShellProbe/`: con ManagedShell, ocultar la barra nativa, registrar un AppBar
abajo de 48 px, listar ventanas abiertas con íconos y mostrar los íconos de la bandeja (clic izquierdo y derecho
funcionando), en Windows 11 26300. Probar: reinicio del Explorador, salida normal, excepción forzada (¿vuelve la
nativa?), consumo de RAM/CPU en reposo, compatibilidad con .NET 10. Entrega `docs/SPIKE-managedshell.md`: qué
funciona, qué no, APIs a usar, riesgos y recomendación (usar entero, usar en parte o reemplazar una pieza).

### T2b Spike de render de bordes (heavy)
Prototipo descartable en `spikes/BorderRenderProbe/`: comparar las técnicas (a), (b) y (c) de SPEC §Bordes dinámicos
con una barra de 3 islas animando su ancho. Medir: calidad del antialiasing en radio 4/12/24, fondo translúcido con
blur del sistema posible o no, CPU en reposo y durante la animación, RAM, clics sobre el área transparente (deben
pasar a la ventana de abajo). Entrega `docs/SPIKE-render.md` con capturas y la técnica elegida.

### T3 Core: settings, tema, geometría (careful)
En `ZeroBar.Core`: `BarSettings` (todo SPEC §Bordes dinámicos + zonas + widgets) con defaults, `SettingsStore`
atómico (copiado de ZeroStart) con `Changed`, `ZeroTheme` (lectura/escritura atómica de `%LOCALAPPDATA%\Zero\theme.json`,
tolerante a archivo ausente o corrupto), `BarGeometry` (función pura de SPEC §Bordes dinámicos), `ZoneLayout` y
`PipeProtocol` (parseo/formato de `toggle-at`, `show-settings`, `reload-theme`, `quit`). Tests: cada modo × posición,
DPI 100/150 %, contenido que no entra, Docked ignora radio/margen, rect reservado estable al animar, JSON viejo o
roto, ida y vuelta del protocolo.

### T4 Shell host y seguridad (careful, riesgo alto)
Según `docs/SPIKE-managedshell.md`. Instancia única, ocultar/restaurar la nativa con toda la invariante de SPEC
§Invariante de seguridad, registro del AppBar con el rect reservado de `BarGeometry`, `TaskbarCreated`, pantalla
completa, modo `--restore-taskbar`, pipe `ZeroBar.Control`. Verifica en vivo: salida normal, crash simulado
(`ZB_CRASH=1` solo en Debug), reinicio del Explorador, pantalla completa.

### T5 Ventana de la barra y bordes dinámicos (careful)
Con la técnica de `docs/SPIKE-render.md`. Superficies según `BarGeometry`, los cuatro modos, arriba/abajo, contorno,
fondo, animación de ancho de 150 ms (Motion), auto-ocultar (Never/Always/WhenTouched), widgets de placeholder para
medir. Cambios de settings en vivo sin recrear ventanas. Menú de clic derecho del área vacía (SPEC §Diseño).
Se parte en tres (2026-12-05): **T5a** `BarWindow` con fondo Sólido, los cuatro modos arriba/abajo, contorno, región,
animación de ancho, contrato `WidgetView` con widgets de relleno, tema (`theme.json` + sistema) y settings en vivo, menú
del área vacía; **T5b** `BackdropWindow` de composición para Acrílico/Mica (SPIKE-render §Fondos); **T5c** auto-ocultar.

### T6 Tareas (medium) · T7 Botón Zero (medium) · T8 Bandeja (medium) · T9 Reloj/volumen/red/batería (medium) · T10 Multimedia y CPU/RAM (medium)
Cada widget según SPEC §Modelo de la barra y §Diseño, sobre el contrato de T5. T7: `toggle-at` con fallback a
Ctrl+Esc si el pipe no responde en 300 ms. T10: muestreo de CPU/RAM solo con el widget presente;
multimedia con `GlobalSystemMediaTransportControlsSessionManager`.

### T11 Configuración (medium)
SPEC §Diseño → Configuración. Reusar el estilo de ZeroStart (copiar `PageHeader`, `SettingCard`, `ChoiceTile`,
`SettingsStyles.xaml`). La vista previa de Apariencia usa la misma `BarGeometry`.

### T12 ZeroStart (medium, en `..\ZeroStart`)
Agregar `toggle-at <edge> <x> <y>` al pipe `ZeroStart.Show` (posicionar la launcher pegada al anclaje, también con
la barra arriba) y leer/escribir `%LOCALAPPDATA%\Zero\theme.json` (modo, acento, fondo) en su página Apariencia.
Tests en ZeroStart.Core.Tests. Respeta las reglas de `..\ZeroStart\CLAUDE.md`.

### T13 Arranque, README, métricas (medium)
Valor Run "ZeroBar", onboarding mínimo (un diálogo la primera vez: explica que reemplaza la barra y cómo volver),
README (es/en, rescate con el Explorador), medición del presupuesto en Release publicado.

### T14 Instalador (light)
Igual que ZeroStart: Inno Setup por usuario, `--quit` + `--restore-taskbar` al desinstalar, zip portable y .sha256.
Pedido del usuario (2026-12-05): al instalar, elegir qué hace el botón Zero cuando ZeroStart está instalado pero cerrado
(arrancar ZeroStart o abrir el Inicio de Windows). Hoy (T7): si ZeroStart corre → `toggle-at`; si no → Inicio de Windows.
T14b (2026-12-07): `installer/ZeroBar.iss` + `installer/build.ps1` copiados de ZeroStart. Diferencias: se instala como `ZeroBar.exe`;
antes de instalar y al desinstalar corre `--restore-taskbar` (el instalado y el exe de "Iniciar con Windows"), nunca taskkill ni
Restart Manager (matarían al watchdog con la barra nativa oculta); al desinstalar no borra `%LOCALAPPDATA%\Zero\theme.json`
(compartido). Sin página para el botón Zero: el ajuste ya está en Configuración → General (T14a, default arrancar ZeroStart).
Versión 0.1.1 (la de Directory.Build.props; 0.1.0 es la release publicada). Release en GitHub solo con pedido explícito.

### T15 Widgets nuevos (pedido del usuario 2026-12-07: "Todos" de los 16 propuestos)
Reglas comunes (diseño del orquestador): cada widget sigue el patrón de `StatsView`/`GlyphStatusViews` (glifo Segoe Fluent +
texto corto en la celda, tooltip con el detalle, `PressVisual`); el clic abre un panel `Flyouts/FlyoutHost` (300 px, mismo pie y
botones) cuando hay algo que mostrar o elegir; la rueda ajusta cuando hay un nivel (como volumen). Cada tipo nuevo se registra en
`WidgetTypes` (Core `ZoneLayout`), `WidgetCatalog` (nombre bilingüe + glifo), `WidgetFactory`, `BarPreview` (marcador) y, si tiene
opciones, `WidgetOptions` + página Widgets. Lógica pura (formatos, cálculos) en Core con tests; lo nativo en Platform detrás de
interfaces. Presupuesto: muestreo solo con la vista cargada y la barra no oculta (`WidgetServices.IsBarHidden`), por eventos cuando
existan; intervalos en SPEC §Presupuesto. Sin gráficos en la primera versión (se suman después, pasando por el skill dataviz).
Un lote por worker, de a uno; el usuario prueba cada lote antes de commitear.
- **T15a** Disco (unidades fijas: uso %, libre/total; panel con todas y clic = abrir en el Explorador; opción: unidad de la celda),
  GPU (uso % del motor 3D más cargado y VRAM dedicada por contadores PDH "GPU Engine"/"GPU Adapter Memory"; temperatura solo si
  `D3DKMTQueryAdapterInfo` la da), Tráfico (↓/↑ por segundo de todas las interfaces activas, totales de la sesión en el panel).
- **T15b** Micrófono (como volumen sobre el endpoint de captura: mute, nivel, rueda, lista de entradas), Brillo (WMI
  `WmiMonitorBrightness` en laptops, DDC/CI `SetMonitorBrightness` en externos; rueda y slider), Bluetooth (radio on/off y
  dispositivos conectados por WinRT), Plan de energía (nombre y cambio de plan), Idioma (distribución de teclado activa, panel
  para cambiar).
- **T15c** Título de la ventana activa (ícono + título, por `EVENT_SYSTEM_FOREGROUND`/`NAMECHANGE`), Controles de ventana
  (minimizar/maximizar/cerrar la ventana activa), Escritorios virtuales (API no documentada: aislar y degradar sin romper),
  Papelera (cantidad y tamaño por `SHQueryRecycleBin`, abrir, vaciar con confirmación).
- **T15d** Clima (Open-Meteo sin clave, ciudad elegida en opciones, refresco cada 30 min), Pomodoro, Notas y pendientes (JSON en
  `%LOCALAPPDATA%\ZeroBar`), No molestar (estado y alternar; factibilidad primero).
- **T15e** (pedido del usuario 2026-12-07, para después de T15d) En Configuración → Widgets, además del clic para agregar, arrastrar
  un widget del catálogo y soltarlo en cualquier zona de la barra (izquierda/centro/derecha), en la posición donde se suelta.
- **T16** (pedido del usuario 2026-12-07: "por ahora dejémoslo como está, después vamos a hacer que hagan más como YASB"). Comparación
  con la lista de widgets de YASB; lo que a los existentes les falta: Batería (voltaje, salud, ciclos), CPU/RAM (frecuencia, swap,
  histograma), Tráfico (totales del día e históricos), GPU (gráfico en el panel), Red (IP, ocultar con cable), Reloj (zonas horarias,
  alarmas), Bluetooth (alias de dispositivos), Título de ventana (reglas de reescritura), Pendientes (categorías); gráficos de CPU, RAM,
  GPU y red pasando por el skill dataviz. No empezar hasta que el usuario lo pida.
- **T17** (pedido del usuario 2026-12-07: "los de uso general" de la lista de YASB que faltan). Mismas reglas comunes que T15.
  Decisiones del usuario: VS Code sí, agregando `Microsoft.Data.Sqlite` (la lista de recientes está en `state.vscdb`); Grouper al final
  como tarea propia; Centro de control con maqueta aprobada antes de implementar. Fuera de T17 (dependen de otra app o servicio):
  GlazeWM, Komorebi, WHKD, Cava, Libre Hardware Monitor, OBS, uso de Claude/Codex, Copilot, GitHub, glucosa. Cubiertos por ZeroStart
  o por widgets existentes: Launchpad, Quick Launch, Home, Weather (WeatherAPI), Media Lite, Audio Visualizer, Taskbar, Systray.
  Polling nuevo (Custom, Monitor de servidores, Actualizaciones, Fondos) solo con la vista cargada y la barra visible, con mínimos
  en SPEC §Presupuesto al hacerlos.
  T17h (decisión del usuario 2026-12-07): el Agrupador es una **cápsula dentro de la zona** (como YASB): contenedor con fondo gris
  sutil y esquinas redondeadas que junta varios widgets; solo visual, todos los modos, no toca BarGeometry. Descartados: isla propia
  y grupo plegable.
  T18 (maqueta aprobada por el usuario 2026-12-07): vista previa con miniaturas DWM en vivo en lugar del tooltip, para apps con
  ventanas. 400 ms de hover; panel con el marco de los flyouts; una tarjeta de 196 px por ventana (encabezado de 28 con ícono 16,
  título 12 y × roja al hover; miniatura de ~104 de alto); minimizada = ícono de 32; más de 6 = lista. Clic activa, × cierra
  (WM_CLOSE). Se cierra 300 ms después de salir del botón y del panel, o con clic, arrastre o menú. Opción "Vista previa de
  ventanas" en el widget Tareas (default sí).
- **Partición real** (2026-12-07): T15b en dos workers (b1 Micrófono+Brillo, b2 Bluetooth+Plan+Idioma); T15c = c1 Título, Controles
  y Papelera (medium) + c2 Escritorios virtuales (heavy: API interna no documentada, degradar sin romper).

## Decisiones
- 2026-12-11: **Widgets "X de Windows"** (pedido del usuario): por cada widget cuyo panel reemplaza uno nativo, un tipo aparte con la
  misma celda que abre lo de Windows (`WidgetTypes.NativeTwinOf`, `App/Widgets/NativeTwinClick.cs`): reloj → `ms-actioncenter:`;
  volumen/red/config. rápida → Win+A (abierta por URI la Config. rápida no toma el foco y no se cierra); bluetooth →
  `ms-settings:bluetooth`; vista de tareas → Win+Tab; clima → Win+W (sin ciudad abre sus ajustes). Idioma: el panel nativo no se
  puede abrir con la barra nativa oculta (UI Automation no ve la bandeja; `IInputSwitchControl` da E_ACCESSDENIED) → copia dibujada
  por ZeroBar (`Flyouts/InputSwitchPanel.cs`). También: fondo oscuro `#1C1E24` → `#202020` (neutro) y panel del reloj rediseñado.
- 2026-12-11: **Notificaciones con panel propio** (pedido del usuario). Widget nuevo `notifcenter`; el `notifications` de T17d queda
  igual y pasa a llamarse "Notificaciones de Windows". Lista por `UserNotificationListener` sin identidad (SPIKE-notifications §2: lee
  sí, `NotificationChanged` no), releída al abrir el panel y con cada cambio del WNF mientras está abierto. Borrar (`RemoveNotification`,
  `ClearNotifications`) se prueba en vivo; si Windows lo rechaza, el panel queda de solo lectura. No se puede disparar la acción propia de
  la notificación: el clic abre la app por AUMID y la borra. El contenido nunca va al log.
- 2026-12-08: **Fondo Transparente** (`Backdrop.Transparent`, fondo de fábrica; pedido del usuario). Es el camino de Sólido (WPF dibuja relleno y contorno, sin `BackdropWindow` ni composición) con otra opacidad: `AppearanceSettings.TransparentOpacity` (0–80 %, default 20); `BackgroundOpacity` queda para Sólido y el tinte de Acrílico/Mica. `BackdropResolver`: cae a Sólido sin transparencia del sistema (mismo motivo que Acrílico), no depende de Mica. `BarPaletteResolver.Resolve(..., effective)` pone el alfa de `Background` (con 0 % el color sigue, alfa 0: el `Border` sigue recibiendo clics). Sombra de legibilidad (`LegibilityShadow` en Core; `DropShadowEffect` congelado, uno por tema) por vista de widget (`WidgetView.SetLegibilityShadow`; `GroupView` la reparte entre sus hijos para no sombrear la cápsula; `MediaView` la pone en portada, texto y botones pero NO en el visualizer) y no en los `SurfaceView` (fondo y contorno), solo con Transparente. Primero iba en cada `ZonePanel`: con música, cada cuadro del visualizer (20 Hz) re-renderizaba toda la zona a través del efecto y la CPU subía ~2,5× respecto de Sólido (297 → 734 ms cada 20 s); por vista queda igual o por debajo de Sólido (547 vs 422–438 ms). `theme.json` sin `backdrop` o con valor desconocido ahora da Transparent; los que ya dicen Solid/Acrylic/Mica se respetan. Configuración: el slider de opacidad del fondo cambia de rango y de ajuste según el fondo elegido. Probado en vivo 2026-12-08: transparencia medida por píxel (0/20/80 %), scroll de ZeroStart y CPU con música.
- 2026-12-11: **Presets** (pedido del usuario; sección propia en Configuración, entre Widgets y Acerca de). Un preset cambia
  apariencia + widgets (zonas); nunca General, fijadas, bandeja ni el tema compartido. Core `Presets/`: 10 de fábrica
  (`BuiltInPresets`: Clásica, Flotante, Islas, Minimalista, Barra superior, Gamer, Productividad, Desarrollo, Portátil, Dinámica; sin
  ajustes de widget; sin clima porque sin ciudad solo muestra un ícono atenuado), propios en `settings.json` → `presets` (tope 50) y un
  solo respaldo `presetBackup` para "Volver a la barra anterior" (cada aplicar lo pisa). Al aplicar, los widgets sin ajustes toman los
  del primer widget del mismo tipo que los tenía (ciudad, notas…); los de fábrica conservan la opacidad de los paneles del usuario.
  "En uso" = misma apariencia normalizada y mismos tipos por zona (sin ids ni ajustes). Sin cambio de `Version` (solo campos nuevos).
  Vistas previas con `BarPreviewView` sobre un monitor virtual de 1000×450 (con el real la barra queda de 4 px en la tarjeta).
- 2026-12-08: **Paneles translúcidos con el fondo Transparente** (pedido del usuario). `BarPalette.FlyoutBackground` (Core): con el fondo efectivo Transparente = color de fondo del tema con la opacidad propia de los paneles (ver abajo); con cualquier otro, el de antes (opaco). Ya no depende de `TransparentOpacity`: un panel con texto, listas y sliders no se lee con 20 %. `BarResources.Flyout` toma ese color: `BarController.Render` llama `BarResources.ApplyFlyout(palette, effective, appearance)` en cada dibujo (el recurso solo se reescribe si el color cambió; `Apply` del `ThemeService` no ve el fondo efectivo ni los ajustes). Sombra de legibilidad: `FlyoutHost` aplica la misma instancia congelada (`BarResources.FlyoutShadow`, null salvo con Transparente) al abrir (`Open`, leyendo el estado actual: los paneles se construyen una vez), sobre el contenido y no sobre el marco que pinta fondo y borde. `FlyoutContent.ShadowTargets(built)` decide dónde: por defecto el contenido entero; los paneles con partes vivas (más de ~2 redibujos por segundo, o barras que se mueven) las dejan afuera por la regla del visualizer (un efecto sobre algo que se redibuja re-renderiza todo su subárbol en cada cuadro): `VolumePanel` sin el medidor de entrada (50 ms), `MediaPanel` sin portada ni fila de progreso (solo los textos de tiempo, 1 Hz, llevan sombra), `PomodoroPanel` sin la barra de avance; el resto (reloj, Wi-Fi, tráfico, disco, GPU, etc.: a lo sumo un cambio cada 2 s) lleva el contenido entero. Opaco siempre (`BarResources.FlyoutOpaque`, color de fondo del tema sin transparencia): la vista previa de ventanas (`TaskPreviewWindow`: ventana sin `AllowsTransparency` con miniaturas de DWM `DwmRegisterThumbnail` pintadas por encima, que no se pueden combinar con una ventana en capas ni mostrarse translúcidas), el disco del `FlatSlider` y el fondo de los botones de una nota (tapan lo de abajo). La bandeja desplegada y el desborde de tareas toman `Flyout` (translúcidos) sin sombra: solo tienen íconos. Sin cambios: menú contextual de la barra, Configuración y onboarding.
- 2026-12-08: **Opacidad propia de los paneles** (pedido del usuario: "subir la opacidad de los paneles", global o por widget). `AppearanceSettings.FlyoutOpacity` (30–100 %, default 80), `FlyoutOpacitySame` (default true: todos iguales) y `FlyoutOpacityByWidget` (tipo de widget → %, 30–100; vacío por defecto; se reemplaza entero, no se muta). Se quitó `MinFlyoutTransparentOpacity` y el `max(TransparentOpacity, 60)`. Core puro: `BarPaletteResolver.FlyoutOpacityPercent(a, tipo)` (general si `Same`, tipo null o sin valor propio) y `FlyoutBackgroundFor(dark, a, effective, tipo)` (color del tema con ese alfa solo con fondo Transparente; opaco con los demás); `BarPalette.FlyoutBackground` es el general. App: `BarResources.ApplyFlyout` guarda los ajustes normalizados, `dark` y el fondo efectivo; `FlyoutBrushFor(tipo)` da un pincel congelado (uno por color) solo si el tipo tiene opacidad propia efectiva (Transparente + `Same` apagado + valor propio), si no null y el marco sigue el recurso `Flyout` por `SetResourceReference`; `ApplyFlyoutBackground(frame, tipo)` elige entre los dos y se llama en cada apertura (los paneles se construyen una vez). `FlyoutHost` saca el tipo de la primera `WidgetView` ancestra de su celda (sin tocar las 23 llamadas); la bandeja desplegada usa `tray` y el desborde de tareas `tasks`. `WidgetCatalog.HasPanel(tipo)` lista los tipos con panel. Configuración → Apariencia, debajo de la tarjeta Fondo y solo con fondo Transparente: «Opacidad de los paneles» (slider 30–100), «Igual en todos los paneles» (toggle) y, con el toggle apagado, «Panel de un widget» (combo con los widgets con panel que hay en la barra, slider propio y «Usar el general»).
- 2026-12-08: **DPI ≠ 100 % y multi-monitor verificados en vivo por el usuario** ("funciona bien"); cierra los "Sin verificar" de abajo.
- 2026-12-07 (arranque): `StartupTrace` loguea el desglose del arranque (una línea al primer render). Medido: ~190 ms hasta `App` por cargar y aplicar Wpf.Ui (ThemesDictionary + ControlsDictionary + ApplicationThemeManager). Wpf.Ui ya no está en App.xaml: lo carga `App.EnsureControlStyles` en reposo tras el primer render (o antes si se abre Configuración o la bienvenida) y `ThemeService.EnableWpfUi` le aplica el tema desde entonces. Primer render: ~485 → ~440 ms; parte del costo se corrió a crear la ventana (carga de WPF). Bajar más pediría rediseñar el arranque de widgets: no se hace.
- 2026-12-05: base ManagedShell (usuario). ZeroBar reemplaza por completo la barra nativa; los bordes dinámicos son
  solo de ZeroBar, sin modo "solo bordes" sobre la nativa (usuario). Código de ZeroStart copiado, no compartido.
- 2026-12-05 (T2a, `docs/SPIKE-managedshell.md`): ManagedShell en parte. Se usan `Tasks`, `NotificationArea` y
  `FullScreenHelper`. El ocultado de la nativa es propio en Platform: estado original en disco, `ABM_SETSTATE(AutoHide)` +
  ocultar, re-ocultar por `TaskbarCreated`/`EVENT_OBJECT_SHOW` (sin timer), watchdog `--watchdog <pid>` y
  `--restore-taskbar [--deep]`. `AppBarWindow` solo si T2b elige una sola ventana; si no, registro AppBar propio con
  CsWin32. `ShellLogger.Severity = Warning`. El `trayMonitor` de 100 ms de `TrayService` (privado, ~0,1 % de un núcleo)
  se acepta en el MVP; fork mínimo del paquete después si hace falta CPU 0 estricto. En pantalla completa la barra baja
  del orden Z en vez de ocultarse. La licencia de ManagedShell es Apache-2.0: conservar su aviso (README/Acerca de).
- 2026-12-05 (T2b, `docs/SPIKE-render.md` §Técnica elegida): híbrido. Ventana frontal única no layered (frame DWM
  extendido, fondo transparente, esquinas DONOTROUND) que dibuja las islas como `Border` con `CornerRadius` y una
  región de ventana para que los clics pasen entre islas. Solo con Acrílico/Mica, una ventana trasera dueña de la
  frontal con clip redondeado de composición + `HostBackdropBrush`/fondo de pantalla difuminado, tinte y contorno.
  `ACCENT_ENABLE_HOSTBACKDROP` es API no documentada: si falla, volver a Sólido y avisar. Registro AppBar **propio**
  con CsWin32 (no `AppBarWindow`) para soportar "Reservar el margen = no". Tinte de Acrílico en claro: `#F3F3F3` al 70 %
  (oscuro: `#1C1E24` al 70 %).
- 2026-12-05 (T3): la ventana de la barra mide alto + 2 × margen al borde (simétrica: arriba y abajo quedan iguales
  dentro de la ventana). Reservar el margen = sí → se reserva la ventana entera (las maximizadas quedan a un margen de la
  barra); = no → margen al borde + alto (las maximizadas llegan hasta la barra sin taparla; se aparta de la lectura
  literal "solo el alto" para que nunca queden debajo). Auto-ocultar `Always`/`WhenTouched` → no se reserva nada.
  El tipo de fondo (Solid/Acrylic/Mica) vive solo en el tema compartido; `BarSettings` guarda la opacidad. Relleno
  interno de cada superficie: 4 px lógicos; dentro de una superficie las zonas se separan con la separación entre islas.
  Si aun así no entra, `BarGeometry` recorta (las laterales tienen prioridad sobre el centro), pero antes
  `ZoneLayout.FitTasks` comprime `tasks` con `BarGeometry.MaxZoneWidth`. `spacer` y `separator` pueden repetirse en una
  zona. `theme.json` corrupto no se renombra (es de las dos apps) y al guardar se conservan propiedades desconocidas.
  Enums de settings tolerantes: un valor desconocido cae al default sin invalidar el archivo.
- 2026-12-05 (T4): estado original de la nativa en `%LOCALAPPDATA%\ZeroBar\taskbar-state.json` (se escribe solo si no
  existe; lo borran solo la salida limpia, el watchdog y `--restore-taskbar` tras restaurar bien; los caminos de crash
  restauran pero no lo borran). Si no se puede guardar, no se oculta la nativa. Solo se oculta el `Shell_TrayWnd`
  principal. Re-ocultado por `EVENT_OBJECT_SHOW` del proceso del Explorador, máx. 10 en 5 s (después pausa y vuelve:
  ver la entrada «re-ocultado» de 2026-12-08). Watchdog con doble salto (`--watchdog-launch` → `--watchdog`, sin padre vivo); no hace nada si ya corre otra
  instancia o si no hay archivo de estado. La toma de control corre tras el primer render con `Loaded` + `ContextIdle`
  (`ContentRendered` no se dispara en una ventana sin contenido). `ShellManager` se crea después de ocultar y registrar el
  AppBar. Pantalla completa: la barra baja al fondo si hay una app en el monitor principal (`FullScreenApps`). `ZB_CRASH`
  solo en Debug. Log en `%LOCALAPPDATA%\ZeroBar\zerobar.log`.
  Verificado en vivo: salida normal, `--quit`, `ZB_CRASH=1` y `2` (restaura y sale con 3), `ZB_CRASH=3` (sigue vivo),
  `taskkill /f` (el watchdog restaura en ~50 ms), reinicio del Explorador (dos veces), pantalla completa y
  `--restore-taskbar` con una instancia corriendo. Sin probar en vivo: `--restore-taskbar --deep` y el aviso de
  RoundedTB/TranslucentTB (no estaban corriendo).
  Mejora hecha (2026-12-07, falta probarla en vivo): el Explorador difunde `TaskbarCreated` 6 a 11 s después de reiniciarse y
  en ese intervalo la nativa quedaba visible. Ahora `Platform/Shell/ExplorerRestartWatcher` espera sin sondeo la muerte del
  Explorador vigilado (`OpenProcess(SYNCHRONIZE)` + `RegisterWaitForSingleObject`) y, solo desde entonces, engancha un hook
  global de `EVENT_OBJECT_SHOW` (fuera de contexto, `SKIPOWNPROCESS`) que reconoce el `Shell_TrayWnd` nuevo por su clase. Al
  primer acierto se suelta y `ShellHost.AdoptNewTray` hace lo mismo que con `TaskbarCreated` (ocultar, AppBar, layout, watcher);
  cuando ese mensaje llega ya no es un reinicio (misma barra y pid) y solo reafirma una vez el ocultado y el AppBar. Si en
  30 s no aparece barra, el hook se suelta y manda `TaskbarCreated`. `RestoreAll` desmonta espera y hook antes de devolver la nativa.
- 2026-12-08 (re-ocultado): el watcher ya no se rinde. Bug visto en el log: tras reiniciar el Explorador, él mismo mostró su barra
  ~10 veces en 0.5 s mientras se inicializaba, el watcher superó el límite, se rindió y la nativa (en auto-ocultar) quedó
  deslizándose al tocar el borde inferior toda la sesión. Ahora `Core/Shell/RehideThrottle` (pura, testeada) decide: 5 s de gracia
  tras cada `Attach` (se re-oculta sin contar contra el límite: el Explorador iniciándose no es otra herramienta peleando); luego
  máx. 10 re-ocultados en 5 s y, al pasarse, una pausa de 2 s, 5 s, 15 s y 30 s (tope) según la insistencia, en la que los avisos
  se ignoran; al empezar y al terminar la pausa se vuelve a ocultar una vez y el conteo empieza de cero. Más de 60 s de calma tras una pausa
  devuelven la escalera a 2 s. El fin de pausa es un aviso de un solo disparo (`DispatcherTimer` que se detiene al disparar,
  inyectado desde `ShellHost`; no es sondeo). `Detach` cancela el aviso pendiente y sube un contador de generación, así que un
  aviso que dispare igual no hace nada; todo bajo un candado porque `RestoreAll` puede correr fuera del hilo de UI y nada debe
  re-ocultar la nativa después de restaurarla. Probado en vivo por el usuario (reinicio del Explorador + cursor en el borde inferior).
- 2026-12-05 (T5a): `Bar/BarWindow` (vidrio de DWM, sin layered) + `Bar/BarController` (superficies, contenido anclado,
  región y animación). `ShellHost` sigue siendo el único que mueve la ventana y el AppBar; avisa con `LayoutApplied` y
  la barra se redibuja. Un cambio de ajustes que no mueve ventana/reservado/borde no repite `ABM_SETPOS`. Animación
  interrumpida: región = unión de la aplicada y la nueva, y sigue desde donde está. Celdas de `min(40, alto)`. Paleta y
  plan de región como funciones puras en Core (`BarPalette`, `RegionPlan`, `SurfaceTransitions`). `ConfigWatcher` vigila
  `settings.json` y `theme.json` (debounce de 200 ms con un timer de un tiro, ignora los guardados propios).
  Verificado en vivo: los cuatro modos abajo, Flotante arriba con alto 32, áreas reservadas, antialiasing de esquinas,
  recarga en vivo de `settings.json` y animación de ancho en Dinámica (~120 ms, sin saltos). En la revisión se corrigió
  que una superficie que volvía con la misma clave no se dibujaba. CPU en reposo 0; 69,5 MB privados en Debug.
  Menú del área vacía verificado con un clic real del usuario (tema oscuro de WPF-UI; "Configuración" loguea y
  "Restaurar la barra de Windows" hace la salida limpia). Por `PostMessage` no abre: WPF lo ubica con el cursor real.
  Sin verificar:
  DPI ≠ 100 % y multi-monitor.
- 2026-12-05 (T5b): `Bar/BackdropWindow` (WPF vacía, dueña de `BarWindow`) + `Platform/Composition/BackdropCompositor`
  (HostBackdropBrush / BlurredWallpaperBackdropBrush, tinte, contorno en composición, animación en DWM a la par de WPF).
  Tinte = `BackgroundOpacity` × 0,76 (92 → 70). Con `EnableTransparency` = 0 o sin Mica → Sólido. Única excepción a CsWin32:
  `SetWindowCompositionAttribute` (`Composition/Accent.cs`). Corregido en la revisión en vivo:
  (1) la app no tiene `MainWindow` (`App.xaml.cs`): Wpf.Ui `ApplicationThemeManager.Apply` le pintaba a la ventana principal
  su fondo opaco (#202020 / #FAFAFA) en cada cambio de tema, tapaba el Acrílico y dejaba el Sólido opaco;
  (2) `NativeWindow.PlaceBehind`: con la barra topmost se sube a la dueña a `HWND_TOPMOST` (con insertAfter = la poseída otra
  ventana topmost quedaba en el medio); (3) `ActiveLook`: `WM_NCACTIVATE` siempre activo en la ventana de fondo (truco del spike).
  Verificado en vivo sobre franjas de colores: Acrílico oscuro y claro con desenfoque real, Mica (desenfoca el fondo de pantalla),
  Islas con animación en composición (contorno y desenfoque se mueven juntos), cambio en vivo Sólido ↔ Acrílico ↔ Mica,
  orden Z al subir la barra y en pantalla completa, crash simulado con Acrílico activo. Sin verificar: DPI ≠ 100 % y
  multi-monitor, `EnableTransparency` = 0.
- 2026-12-05 (T5c): auto-ocultar sin mover ventanas. `Bar/AutoHideController` desliza el contenido (RenderTransform de la raíz
  de WPF + `BackdropCompositor.Slide`, Offset de la raíz de composición) el alto entero de la ventana hacia el borde, 150 ms
  ease-out (0 sin animaciones), y la región de **las dos ventanas** (la aplica `BarController`, que ya la copiaba a la de fondo)
  pasa por fases (`AutoHidePolicy.RegionFor`): oculta = franja de 2 px pegada al borde; deslizando = la ventana entera (para no
  recortar el movimiento); visible por auto-ocultar (`Always`, o `WhenTouched` con algo tocándola) = la ventana entera, así
  "salir" es salir de la banda y no de una isla (con `Always` los huecos entre islas no dejan pasar clics mientras se ve, como
  la nativa); si no, la del layout. Como nada se mueve ni cambia de orden Z, `NativeWindow.PlaceBehind` y el seguimiento desde
  `WM_WINDOWPOSCHANGED` no se tocan; oculta, la composición queda con `IsVisible = false`.
  Mouse: `WM_MOUSEMOVE` en la franja muestra; `WM_MOUSELEAVE` (`TrackMouseEvent`) arranca una gracia de un tiro de 400 ms
  (`DispatcherTimer` que se detiene al vencer; no es permanente) y después oculta. El menú del área vacía la mantiene visible
  mientras está abierto (al cerrarse se mira una vez `GetCursorPos`). Al cambiar de modo también se lee una vez el cursor.
  `WhenTouched` (`Platform/Shell/WindowTouchWatcher`): `SetWinEventHook` fuera de contexto con `SKIPOWNPROCESS` para foreground,
  fin de mover/redimensionar, minimizar/restaurar, show/hide y cloak/uncloak (filtrados a ventanas de nivel superior; un
  hide/cloak/minimizar solo cuenta si la ventana estaba tocando, porque puede estar destruida), más
  `EVENT_OBJECT_LOCATIONCHANGE` solo del proceso en primer plano (se re-engancha en cada cambio de foreground). Cada evento
  relevante pide un `EnumWindows`, uno por tanda. Los hooks existen solo en `WhenTouched`. "Tocar" (`AutoHidePolicy.Touches`):
  rect visible (DWM `EXTENDED_FRAME_BOUNDS`) que pisa la banda de la ventana de la barra, en ancho limitada a las superficies +
  el margen al borde; no cuentan ventanas propias, del shell (Progman, WorkerW, Shell_TrayWnd), minimizadas, cloaked,
  herramienta, sin activar, transparentes al clic ni siempre visibles (Inicio, menús, overlays). Reservado = 0 con auto-ocultar
  (T3): `ShellHost` hace un `ABM_SETPOS` de alto 0 y el área de trabajo queda entera; sin cambios en `ShellHost`. Apagado
  limpio: paso nuevo "detener el auto-ocultar" (suelta los hooks).
  Verificado en vivo (2560×1440 al 100 %, cursor con `SetCursorPos`, sin `SendInput`): Sólido y Acrílico × abajo y arriba ×
  Never/Always/WhenTouched con cambio en vivo de `settings.json` (área de trabajo 0,0,2560,1380 / 0,60,2560,1440 con Never y
  pantalla entera con auto-ocultar; las dos ventanas con la misma región y juntas en el orden Z); cuadros de la animación al
  mostrar y ocultar (el desenfoque y el contenido se deslizan juntos); `WhenTouched` con ventanas reales maximizadas (se oculta),
  minimizándolas (vuelve) y con una ventana de prueba: show/hide, minimizar/restaurar, terminando 10 px arriba de la banda (no toca), proceso
  cerrado; vuelta a Never; `--quit` con `WhenTouched` activo. CPU en reposo con `WhenTouched` + Acrílico: 0 ms en 15 s.
  Observado: al pasar entre Never y auto-ocultar cambia el área de trabajo y el Explorador vuelve a mostrar su barra 3 veces
  (el re-ocultado de T4 lo corrige; queda lejos del límite de 10 en 5 s). Probado a mano por el usuario: el menú abierto
  retiene la barra en `Always` y al cerrarlo se oculta; `WhenTouched` con la ventana activa (restaurar Chrome la muestra,
  arrastrarlo sobre la barra la oculta y la vuelve a mostrar en vivo, maximizarlo la oculta). En esa prueba apareció un bug de
  T5a: el menú del área vacía no se cerraba con Esc ni con un clic afuera porque la barra (`WS_EX_NOACTIVATE`) nunca está en
  primer plano y la captura del mouse de un hilo que no es el del primer plano no ve clics en otras ventanas. Corregido como
  con `TrackPopupMenu` en la bandeja: `NativeWindow.BringToForeground` (`SetForegroundWindow`) antes de abrir el menú; si se
  cierra con Esc, el foco queda en la barra (igual que la nativa). Verificado por el usuario (Esc y clic afuera). Sin
  verificar: DPI ≠ 100 % y multi-monitor. Limitación conocida: una ventana que no
  está en primer plano y otra app la mueve por código no se detecta hasta el próximo evento.
- 2026-12-05 (T6): widget de tareas. Fijadas propias en `settings.json` (`BarSettings.Pinned`): null = mostrar las de Windows
  (`User Pinned\TaskBar`, en orden alfabético porque el orden real está en un blob del registro) sin escribir nada; al fijar,
  desfijar o reordenar se guarda la lista entera y desde ahí es del usuario. Un botón por app (AUMID si fijada y ventana lo
  tienen, si no exe); clic en un grupo cicla sus ventanas (no hay vistas previas); sin etiquetas, así que la compresión pasa
  directo de íconos a desborde (botón de 32 con popup `StaysOpen=false`, máx. 8 columnas); el botón activo nunca queda en el
  desborde (`TaskMetrics.Split`). `App/Tasks/TasksModel` agrupa los cambios de `TaskWindowSource` en una recomputación por
  tanda (Background + flag) y descarta cargas viejas con un contador de generación; los cambios de estructura los aplica
  `BarController.Render` (`SyncTasks` → `MeasureZones` → `ZoneLayout.FitTasks` → `ApplyFit`) para no dibujar un cuadro con el
  ajuste viejo. Menús y popups de widgets: `WidgetServices.HoldBar` con contador (el menú del área vacía también pasa por él)
  y `BringBarToForeground` antes de abrir. Mayús se lee con `GetAsyncKeyState` (la barra `NOACTIVATE` no tiene el teclado al
  día). Apagado: pasos "soltar las tareas" y "soltar el shell de apps" antes de restaurar. Limitación: apps con AUMID solo de
  proceso (p. ej. Discord) pueden no emparejarse con su fijada.
  Verificado en vivo (2560×1440 al 100 %, capturas de la barra con `PrintWindow`, sin `SendInput`): fijadas y abiertas con
  íconos; raya de acento + fondo en la activa y gris en las abiertas; abrir y cerrar una ventana (el botón aparece y se va);
  53 apps (ventanas de prueba con AUMID propio) → desborde en Floating, Islands y Docked arriba, sin desborde en Dynamic
  (entran todas; la flecha solo aparece al superar el límite, como confirmó el usuario); el botón activo sigue visible. Corregido en la revisión: el chevron del desborde no cambiaba al pasar de
  abajo a arriba sin recrear las vistas (ahora se actualiza en `Sync`). Arrastre como Windows 11 (pedido del usuario tras
  probarlo): las fijadas se reordenan entre ellas y se guarda; las abiertas sin fijar se reordenan entre ellas (orden solo en
  memoria, `TaskList.Build(..., openOrder)`), y soltadas en la zona de fijadas se fijan ahí (`PinList.OpenDragTarget`,
  `TasksModel.PinAt`). Probado a mano por el usuario: clics, menú (Esc y clic afuera, fijar/desfijar, cerrar), clic del medio y
  Mayús+clic, minimizar, arrastre de fijadas y abiertas, popup de desborde. Sin verificar: DPI ≠ 100 % y multi-monitor.
- 2026-12-05 (T7): botón Zero (`Widgets/StartView`): ícono de ZeroStart (`Assets/zerostart.ico`, copia) a 24 en celda 40, hover 8 %.
  Clic → `toggle-at <edge> <x> <y>` por `ZeroStart.Show` (`Shell/ZeroStartClient`, fuera del hilo de UI, un envío a la vez);
  anclaje de `Core/Geometry/StartAnchor` (X = centro del botón, Y = borde interno de la superficie, en físicos). Antes de escribir,
  `AllowSetForegroundWindow` al pid del servidor del pipe (ZeroBar tiene el último clic; si no, Windows no deja que ZeroStart pase
  al frente). Inicio nativo sin `SendInput`: `WM_SYSCOMMAND/SC_TASKLIST` a la barra **real** del Explorador
  (`NativeTaskbar.FindExplorerTray`; `FindWindow` da la falsa de ManagedShell). Si el pipe no existe (búsqueda por nombre en
  `\\.\pipe\`, menos de 1 ms) se abre el nativo en el acto: `NamedPipeClientStream.Connect` reintenta hasta el timeout aunque no
  exista, y el usuario notó la demora de 300 ms (`WaitNamedPipe` + `GetLastPInvokeError` de CsWin32 no la cortaba; no se
  investigó por qué). Los 300 ms quedan solo para un ZeroStart que existe y no contesta. El log anota los ms desde el clic.
  Verificado en vivo: el ícono; con un servidor de prueba en lugar de ZeroStart llega `toggle-at bottom 1200 1388` (centro del
  botón; 1388 = borde de arriba de la superficie flotante); sin ZeroStart el usuario ve abrir el Inicio nativo al instante (0 ms
  en el log). Pendiente de T12: el ZeroStart actual ignora `toggle-at` (solo entiende `show`/`quit`), así que con ZeroStart
  corriendo el clic no hace nada visible hasta T12.
- 2026-12-05 (T12a, en `..\ZeroStart`, commit "Z1"): ZeroStart entiende `toggle-at` (se ancla al botón Zero, 12 DIP, clampeada al
  work area; si está abierta se cierra) y la tecla Win/tray/`show` eligen arriba o abajo según el work area reservado (o el último
  `toggle-at`). Probado en vivo con el usuario con la build de desarrollo: clic y tecla Win, barra arriba y abajo. La versión
  instalada del usuario (1.0.2) todavía no lo tiene: falta una release de ZeroStart. Falta T12b: tema compartido `theme.json` en
  ZeroStart. En la prueba apareció un bug de T5a en `Live/ConfigWatcher`: borrar `settings.json` con ZeroBar corriendo se tomaba
  como cambio propio (sin guardado propio previo, null == null) y no volvía a los valores por defecto; corregido.
- 2026-12-05 (T12b, en `..\ZeroStart`, commit "Z1: tema compartido"): ZeroStart lee/escribe `%LOCALAPPDATA%\Zero\theme.json`
  (el archivo manda al arrancar; Apariencia de ZeroStart lo escribe si cambia modo o fondo, conservando el acento; cambios
  externos se aplican en vivo; sin bucles). Acento hex → acento propio en ZeroStart. Probado en vivo con el usuario: archivo →
  las dos apps (claro + rojo) y Apariencia de ZeroStart → archivo → ZeroBar (oscuro, acento conservado).
- 2026-12-06 (T8, commit "T8: …"): widget de bandeja. Core `Tray/` (`TrayModels`: filtro de ocultos y de volumen/red/energía,
  métricas, rutas con carpetas conocidas, `PromotedIcons`; `TrayPlacement`: claves, reparto barra/desplegable, mover, huecos),
  Platform `Tray/` (`TraySource` sobre `NotificationArea` de ManagedShell, `NotifyIconSettingsWatcher`, `KnownFolders`), App
  `Tray/TrayModel` y `Widgets/TrayView` (+ `TrayCellView`), `Widgets/PopupDismiss`. Decisiones:
  - Promoción propia, como Windows 11, por arrastre: del desplegable a la barra, de la barra al chevron o al desplegable, y
    reordenar en los dos. Se guarda en `settings.json` → `tray` (`shown`, `hidden`, `flyoutOrder`). Motivo: con ZeroBar en lugar
    de la barra nativa, Windows escribe los cambios de Configuración → Otros íconos de la bandeja (`HKCU\Control Panel\
    NotifyIconSettings\*\IsPromoted`) tarde o nunca (medido: apagado a las 23:48, el registro seguía en 1 a las 23:51). El registro
    sigue siendo el valor por defecto de los íconos que el usuario nunca movió, y se vigila con `RegNotifyChangeKeyValue`.
  - Clave de un ícono: GUID si lo trae; si no, la ruta del exe (los íconos del mismo exe sin GUID se mueven juntos).
  - Clic izquierdo: se reenvía a la app al soltar (down + up), para poder distinguir el arrastre. Derecho y medio, como antes.
  - Los popups de los widgets (desplegables de tareas y bandeja) se cierran con Esc y al perder el foco (`PopupDismiss`): el
    Popup de WPF con `StaysOpen = false` solo veía clics sobre las ventanas de la barra.
  - Limitaciones aceptadas: con el desplegable abierto, apretar un ícono de la barra lo cierra (se suelta sobre el chevron); sin
    íconos en el desplegable no hay chevron, así que el último ícono de la barra no se puede devolver arrastrando; no se respeta
    el interruptor "Menú de íconos ocultos" de Windows (mejora futura).
  - Probado en vivo por el usuario: clics, Esc y clic afuera, arrastre en los tres sentidos, reordenar en barra y desplegable,
    persistencia al reiniciar. 412 tests, Release sin warnings.
- 2026-12-06 (T13c, métricas del Release publicado; `dotnet publish src/ZeroBar.App -c Release -r win-x64 --self-contained
  -p:PublishSingleFile=true -o artifacts/publish`, exe de 237 MB como ZeroStart). Medido con `Get-Process` sobre el PID (16 núcleos,
  config real del usuario):
  - Antes del trim: CPU en reposo 0,036 % de la máquina (344 ms/min); WS 199 MB, private 118 MB. Watchdog: WS 40 MB, private 22 MB.
  - Trim nuevo (`App/Shell/MemoryTrimmer` + `Platform/Memory/WorkingSet`, copiado de ZeroStart): un disparo de GC compactante +
    `SetProcessWorkingSetSizeEx(-1,-1)` 30 s después del arranque, de sacar el puntero de la barra, de cerrar un popup/menú
    (`BarController.BusyChanged`) o de cerrar Configuración/bienvenida; nunca mientras hay interacción.
  - Con el trim: a los 40 s WS 36 MB y private 94 MB; a los 100 s WS 49 MB (vuelve a subir con lo periódico) y private 99 MB;
    CPU 0,068 % de la máquina (656 ms/min).
  - Arranque: 479 ms del inicio del proceso al primer render (`Loaded` + `ContextIdle`, línea "primer render" del log).
  - Arreglado para publicar en un archivo: `SelfProcess` usaba `Assembly.Location` (IL3000).
  - **Corrección (misma sesión):** el exe publicado en un archivo no traía WinForms y ManagedShell fallaba al arrancar
    (`FileNotFoundException` en `TasksService.Initialize`: su `NativeWindowEx` hereda de `System.Windows.Forms.NativeWindow`); la barra
    seguía sin tareas ni bandeja. `bin\Release` andaba porque toma WinForms del runtime compartido. Arreglo: `UseWindowsForms` en
    `ZeroBar.App.csproj` sin sus usings globales (exe de 272 MB). Las cifras de arriba se midieron sin tareas ni bandeja y con música.
  - Re-medido con tareas y bandeja: **en reposo sin música** CPU 0,025 % (240 ms/min), WS 22-30 MB, private 84-88 MB (cumple
    SPEC; private vuelve a ≤ 90 MB). **Con música** (visualizer a 20 Hz, excepción de SPEC): CPU 0,30 % (2,9 s/min), WS sube de 59 a
    129 MB en un minuto, private 103-108 MB. Arranque: 479 ms al primer render (medido antes del arreglo; ManagedShell arranca
    después del primer render, así que no lo cambia); sigue aceptado provisorio (≤ 500 ms).
