# ZeroBar: especificación

Reemplazo de la barra de tareas de Windows 11, muy personalizable, hermano de ZeroStart (menú Inicio,
`..\ZeroStart`). Mientras ZeroBar está activo, la barra nativa no se ve. Vuelve cuando ZeroBar se cierra,
se desactiva o se desinstala.

## Objetivos (MVP)
1. Reemplazar la barra nativa en el monitor principal: la oculta, reserva su espacio (AppBar) y la restaura siempre al salir.
2. Mostrar y manejar las apps fijadas y abiertas, la bandeja del sistema, el reloj y los controles rápidos.
3. **Bordes dinámicos propios** (inspirados en RoundedTB, sin su código): modos Pegada, Flotante, Islas y
   Dinámica, radio, margen, contorno, auto-ocultar (ver §Bordes dinámicos).
4. Diseño 100 % configurable: zonas con widgets que se mueven entre zonas, temas por tokens y vista previa en vivo.
5. Integración con ZeroStart: el botón Zero abre ZeroStart anclado al botón, y las dos apps comparten el tema.
6. Consumo mínimo: la barra siempre está visible, así que en reposo no puede gastar CPU (§Presupuesto).

## No-objetivos (MVP)
- Varios monitores (solo el principal), barra vertical (izquierda/derecha), perfiles automáticos por contexto.
- Vistas previas de ventanas al pasar el mouse, jump lists, widgets de productividad (notas, pomodoro, portapapeles).
  (Después del MVP el usuario pidió jump lists, hechas, y los widgets de PLAN §T15, notas y pomodoro incluidos.)
- Plugins de terceros, importar/exportar temas, compartir los anclados con ZeroStart.
- Usar código de RoundedTB.

## Stack
- C# 14 / **.NET 10** (`net10.0-windows10.0.22621.0`), **WPF**, igual que ZeroStart.
- `WPF-UI` 4.x (configuración), `CommunityToolkit.Mvvm` 8.x, `Microsoft.Windows.CsWin32` (P/Invoke).
- **`ManagedShell` 0.0.379** (Apache-2.0, cairoshell), en parte según `docs/SPIKE-managedshell.md`: ventanas abiertas
  (`Tasks.GroupedWindows`), bandeja (`NotificationArea`, sin reenviar el clic del ícono de volumen), `FullScreenHelper` y,
  si T2b lo permite, `AppBarWindow` con subclase. El ocultado de la barra nativa es propio (no `HideExplorerTaskbar`).
  Nunca usar `ShellHelper.ShowActionCenter/ShowStartMenu/ShellKeyCombo` (mandan teclas con `SendInput`).
- Tests: xUnit 2.x + FluentAssertions 7, solo sobre `ZeroBar.Core`.
- Se copian de ZeroStart (no se comparte un paquete): `L.cs`/`Loc.cs` (es/en), `ColorMath`, `AppPaths`,
  `SettingsStore` atómico, `WorkingSet`, `Motion`. Cada copia lleva un comentario con su origen.

## Presupuesto de recursos
| Métrica | Objetivo |
|---|---|
| CPU en reposo con los widgets por defecto | ~0 % (todo por eventos; el reloj hace un tick alineado al minuto) |
| CPU con el widget de CPU/RAM activo | ≤ 0,2 % (un muestreo cada 2 s, solo si el widget está en la barra) |
| RAM en reposo (> 30 s sin interacción) | ≤ 60 MB de working set y ≤ 90 MB de private bytes (T13c: 22-30 MB y 84-88 MB sin música; con música sonando el visualizer los sube, ver PLAN) |
| Arranque hasta barra visible | ≤ 500 ms hasta el primer render (era 400; en T13c se midieron 479 ms; 2026-12-07: ~440 ms tras sacar Wpf.Ui (tema y estilos) del arranque, el resto es la carga de WPF; `StartupTrace` deja el desglose en el log; ReadyToRun; la barra se muestra antes de crear `ShellManager`, bandeja y tareas llegan después del primer render) |
| Animación de ancho (modo Dinámica / Islas) | 150 ms, sin caer frames, sin blur por software |
| Visualizer de multimedia | Muestreo de 20 Hz (timer de 50 ms) solo mientras suena algo; detenido en pausa, sin sesión, con animaciones apagadas, con la vista descargada o con la barra auto-ocultada |
| Widgets de PLAN §T15 | Disco cada 60 s; GPU y tráfico cada 2 s; resto por eventos (clima cada 30 min); todo solo con la vista cargada y la barra visible; nivel del micrófono: 20 Hz (timer de 50 ms) y flujo de captura solo con el panel abierto; brillo sin timers (lecturas al cargar, al abrir el panel y tras escribir) |
| Widgets de PLAN §T17 | Comando personalizado: una ejecución cada intervalo elegido (10 s a 1 h, mínimo 10 s; máximo 10 s por ejecución, nunca dos a la vez); Monitor de servidores: una tanda cada intervalo elegido (30 s a 15 min, mínimo 30 s; 5 s por destino, en paralelo); ambos solo con la vista cargada y la barra visible, fuera del hilo de UI, y el panel de servidores solo escucha abierto; el resto de los widgets de T17 no tienen timers |
| Actualizaciones (T17f) | Cada 6 h (sin red: Windows Update `Online=false`, winget y Scoop locales; la primera, 2 min después de arrancar), solo con la vista cargada y la barra visible, en hilos del pool con plazo por fuente (Windows Update 10 s, winget 30 s, Scoop 10 s) y sin solaparse; en línea solo a pedido del botón "Buscar ahora" (60 s). Notificaciones (T17d): sin timers, suscripción WNF solo con la vista cargada |
| Fondos de pantalla (T17g) | Un DispatcherTimer de un disparo con el intervalo elegido (15 min a 24 h) solo si "Cambiar solo" no es Nunca y la vista está cargada (no necesita la barra visible: es una acción, no un sondeo); se rearma tras cada cambio, también los manuales; el cambio corre fuera del hilo de UI (COM en su STA, plazo de 3 s). VS Code (T17g): sin timers ni vigilantes, la lista se lee al abrir el panel (máx. 2 s, fuera del hilo de UI) |
| Arrastres sobre la barra | Un DispatcherTimer de un disparo (500 ms; 800 ms para una carpeta) solo mientras se arrastra algo encima de un botón. Bandeja: una espera del pool por proceso dueño de un ícono, sin polling |
| Reinicio del Explorador | Sin polling: la muerte del Explorador vigilado se espera con una espera del pool (sin hilo ni timer propios). El hook global de `EVENT_OBJECT_SHOW` existe solo entre esa muerte y la aparición del `Shell_TrayWnd` nuevo (tope de 30 s, un timer de un disparo); el resto del tiempo no hay hook global |
| Progreso del panel de multimedia | Un tick de 1 s solo con el panel abierto y la sesión reproduciendo; detenido al pausar y al cerrar el panel |
| Vista previa de ventanas (T18) | Sin polling: solo dos timers de un disparo (400 ms de espera con el mouse quieto y 300 ms de cierre al salir) y solo con el mouse sobre un botón con ventanas; abierta, DWM actualiza las miniaturas en vivo (nosotros no capturamos nada ni hay tick); al cerrar se desregistran y la ventana (opaca, reusada) queda oculta |

Reglas: sin Generic Host, GC como ZeroStart (`ConserveMemory=7`, sin server GC), listas virtualizadas, íconos
decodificados al tamaño final y congelados, trim del working set a los 30 s sin interacción. Ventana de
Configuración creada al abrirla y destruida al cerrarla.

## Arquitectura
Un proceso de instancia única (mutex `ZeroBar.Instance`).

```
src/
  ZeroBar.Core/       sin WPF ni Win32: settings, tema, geometría de bordes, layout de zonas, protocolo de pipes
  ZeroBar.Platform/   Win32 y ManagedShell: ocultar/restaurar la barra nativa, AppBar, ventanas, bandeja, audio, red, energía
  ZeroBar.App/        WPF: ventana(s) de la barra, widgets, configuración, composición (DI), pipe
tests/
  ZeroBar.Core.Tests/
```
Dependencias: App → Core y Platform. Platform → Core. Core no depende de nada de Windows UI.

### Invariante de seguridad (la más importante)
La barra nativa **siempre** vuelve si ZeroBar deja de correr:
- Salida normal, `Application.Exit`, fin de sesión (`SessionEnding`), excepción no manejada (Dispatcher,
  AppDomain, TaskScheduler) → restaurar antes de morir.
- `ZeroBar.exe --restore-taskbar`: restaura sin abrir la barra (lo usa el instalador y sirve de rescate).
- El estado original de la barra nativa (auto-ocultar o no) se guarda **en disco** antes de ocultarla; todos los caminos
  restauran ese estado (el Explorador persiste el auto-ocultar si se lo mata sin restaurar).
- Handlers de excepción: restaurar paso por paso en try/catch y después `Environment.Exit` (si no, el proceso queda
  vivo y su `Shell_TrayWnd` falso cuelga las llamadas `SHAppBarMessage` de otras apps).
- Si el proceso muere sin poder ejecutar código (taskkill /f): un **watchdog** (`ZeroBar.exe --watchdog <pid>`, mismo exe,
  sin relación padre-hijo, espera con `WaitForSingleObject`) restaura la nativa. Rescate manual: `--restore-taskbar`
  (y `--restore-taskbar --deep`, que además hace una salida limpia del Explorador para borrar un auto-ocultar persistido).
- Reinicio del Explorador (`TaskbarCreated`): volver a ocultar la nativa y a registrar el AppBar.
- Apps en pantalla completa (`FullScreenHelper`): la barra deja de ser topmost y queda debajo; vuelve al salir.
- Otras herramientas que tocan la barra nativa (RoundedTB, TranslucentTB…) chocan con ZeroBar: al arrancar se detectan
  por nombre de proceso y se avisa una vez (no se cierran solas).
- Si alguien minimiza la barra (`SC_MINIMIZE`, "minimizar todo"), se bloquea o se restaura en el acto.

### Pipes
- `ZeroBar.Control` (servidor en ZeroBar, una línea por comando): `show-settings`, `reload-theme`, `quit`, y
  `get-start-anchor` (pedido/respuesta, el único con respuesta). El pipe es dúplex: los clientes de solo escritura
  siguen funcionando. ZeroStart lo usa para abrirse en el mismo lugar que con el botón Zero cuando lo abre la tecla
  Windows, el atajo alternativo o el pipe `show`: escribe `get-start-anchor` y ZeroBar responde una línea,
  `anchor <edge> <x> <y>` (mismo formato y mismo punto que `toggle-at`) o `none` si la barra no tiene botón Zero (o
  todavía no se midió). La respuesta sale de un caché que el botón Zero actualiza tras cada render de la barra y
  vacía al descargarse (no pasa por el hilo de UI ni hay timers). ZeroStart espera como máximo ~50 ms; ante cualquier
  error, timeout o `none` abre sin anclaje como siempre.
- `ZeroStart.Show` (existe en ZeroStart, se extiende en T12): se agrega `toggle-at <edge> <x> <y>` (edge =
  `bottom|top`, x/y = punto de anclaje en píxeles físicos: centro del botón y borde de la barra). ZeroStart abre su
  ventana pegada a ese punto (12 px de separación, del lado opuesto al borde). Si el pipe no responde en 300 ms,
  ZeroBar abre el Inicio nativo (Ctrl+Esc). Si el pipe no existe y ZeroStart está instalado
  (`%LOCALAPPDATA%\Programs\ZeroStart\ZeroStart.exe`), el ajuste `general.whenZeroStartClosed` decide: `LaunchZeroStart`
  (por defecto) lo lanza con `--background`, espera su pipe (cada 100 ms, hasta 5 s, solo tras el clic) y envía `toggle-at`
  (si vence el plazo, Inicio nativo); `WindowsStart` abre el Inicio nativo al instante.

### Tema compartido Zero
`%LOCALAPPDATA%\Zero\theme.json`, escrito de forma atómica por cualquiera de las dos apps y vigilado por ambas
(FileSystemWatcher con debounce de 200 ms). Contiene solo lo común:
`{ "version": 1, "mode": "System|Light|Dark", "accent": "#RRGGBB|System", "backdrop": "Transparent|Solid|Acrylic|Mica" }`.
`backdrop` ausente o con un valor desconocido = `Transparent` (el fondo de fábrica desde 2026-12-08); un archivo con
`Solid`, `Acrylic` o `Mica` se respeta tal cual. `Transparent` = sin backdrop del sistema: la barra deja ver lo de atrás con
un tinte del color del tema. Igual que Acrílico y Mica, cae a Sólido si la transparencia de Windows está desactivada.
Cada app conserva sus settings propios en `%LOCALAPPDATA%\ZeroBar\settings.json` / `...\ZeroStart\settings.json`.

### Modelo de la barra
- **Zonas**: `Left`, `Center`, `Right`. Cada una es una lista ordenada de instancias de widget
  (`{ id, type, settings }`). Un widget puede estar una sola vez por zona.
- **Widget**: contrato en Core (`IWidgetDescriptor`: tipo, nombre es/en, glifo, settings por defecto) y vista en App
  (`WidgetView` con `Measure` estable). Tipos del MVP: `start`, `tasks` (fijadas + abiertas), `tray`, `clock`,
  `volume`, `network`, `battery`, `media`, `stats` (CPU/RAM), `spacer`, `separator`.
- **Layout por defecto**: Left = [] · Center = [start, tasks] · Right = [tray, media, network, volume, battery, clock].

## Bordes dinámicos
Geometría pura en Core (`BarGeometry`): entra el rect del monitor (px físicos), DPI, settings y el ancho medido de
cada zona; sale el rect de cada superficie visible, el rect que se reserva como AppBar y la región de hit-test.

| Ajuste | Valores | Default |
|---|---|---|
| Modo | `Docked` (Pegada: ancho completo, sin esquinas ni margen) · `Floating` (Flotante: ancho completo con margen y esquinas) · `Islands` (Islas: cada zona es una cápsula del ancho de su contenido, ancladas izquierda/centro/derecha) · `Dynamic` (Dinámica: una sola cápsula del ancho del contenido, centrada) | Floating |
| Posición | `Bottom`, `Top` | Bottom |
| Alto | 32–64 px (lógicos) | 44 |
| Radio de esquinas | 0–24 px, antialiasing obligatorio | 12 |
| Margen | 0–24 px (lateral y al borde de la pantalla, por separado en "Avanzado") | 8 |
| Separación entre islas | 4–24 px | 8 |
| Contorno | 0–2 px, color (acento o propio) y opacidad | 1 px, blanco 8 % |
| Fondo | `Transparent` (se ve a través, sin desenfoque; tinte de `transparentOpacity` 0–80 %, con sombra de legibilidad en el contenido: negra en oscuro, blanca en claro) · `Solid` · `Acrylic` · `Mica`; el tipo va en `theme.json`. Opacidad de `Solid` (y base del tinte de Acrílico/Mica) `backgroundOpacity` 40–100 % | Transparent 20 % (Solid 92 %) |
| Reservar el margen | sí: las ventanas maximizadas paran antes del margen · no: solo se reserva el alto de la barra | sí |
| Auto-ocultar | `Never` · `Always` · `WhenTouched` (se oculta cuando una ventana maximizada o cercana la toca; vuelve al llevar el mouse al borde) | Never |
| Animaciones | ancho y aparición en 150 ms ease-out; respetan "Efectos de animación" de Windows | sí |

Reglas: en `Docked` se ignoran radio y margen. Si el contenido no entra, `tasks` es el único widget que se
comprime (íconos solos, luego desborde con flecha). Los cambios de ancho en `Islands`/`Dynamic` se animan desde
el ancho anterior, y el rect reservado no cambia al animar (solo cambia con alto, margen o modo).
**Técnica de render**: la elige el spike T2 entre (a) ventana WPF transparente (por píxel, antialiasing, sin blur
del sistema), (b) una ventana por isla con forma y backdrop de DWM, (c) Windows.UI.Composition con clip
redondeado y backdrop del host. Criterios: antialiasing en cualquier radio, fondo translúcido real si se elige
Acrílico, CPU 0 en reposo y animación fluida. La decisión se anota en §Decisiones de PLAN.md.

## Diseño (UI)
- Mockup aprobado en el chat del 2026-12-05: desktop con la barra flotante oscura; modos Pegada / Flotante / Islas / Dinámica.
- Barra: fondo `#202020` al 92 % en oscuro (gris neutro; hasta 2026-12-11 era `#1C1E24`, azulado) (en claro `#F3F3F3` al 92 %), texto 13 px, íconos de app de 24 px dentro de
  celdas de 40×40, indicador de app abierta (raya de 3×16 px abajo, acento si está en primer plano, gris si no).
- Botón Zero: glifo de ZeroStart, 40×40, hover con relleno 8 %. Clic → `toggle-at`.
- Tareas: clic activa / minimiza si ya está activa; clic del medio abre otra instancia; clic derecho → menú
  (Abrir nueva ventana, Fijar/Desfijar, Cerrar ventana[s]). Arrastrar reordena las fijadas. Arrastrar algo de otra ventana y quedarse
  500 ms sobre un botón trae su ventana al frente (con varias, la vista previa para elegir); soltar archivos en el botón los abre con esa app.
- Reloj: hora (y fecha si el alto ≥ 44); clic abre el centro de notificaciones (`ms-actioncenter:`).
- Clic derecho en un lugar vacío: Configuración de ZeroBar, Administrador de tareas, Restaurar barra de Windows (sale).
- **Configuración**: ventana FluentWindow como la de ZeroStart (mismo NavigationView, `PageHeader`, `SettingCard`,
  tiles de elección). Páginas: General (iniciar con Windows, idioma, salir y restaurar la barra nativa), Apariencia
  (vista previa en vivo del escritorio con la barra arriba de todo, después Modo con 4 tiles dibujados, sliders de
  alto/radio/margen/separación, contorno, fondo, auto-ocultar, tema compartido), Widgets (tres columnas Izquierda/Centro/
  Derecha con arrastrar y soltar, catálogo de widgets para agregar, ajustes del widget elegido), Acerca de.
  Detalle aprobado el 2026-12-06: todo se aplica en vivo (sin botón Guardar); una sola ventana a la vez, creada al abrirla y
  destruida al cerrarla; se abre desde el menú del área vacía. **General**: iniciar con Windows, idioma (Sistema / Español /
  English), "Restaurar la barra de Windows y salir". **Apariencia**: vista previa (fondo de pantalla + barra dibujada con
  `BarGeometry`), Modo (4 tiles: Pegada, Flotante, Islas, Dinámica), Posición (Abajo / Arriba), sliders de alto, radio, margen
  lateral, margen al borde y separación entre islas, contorno (grosor, color, opacidad), opacidad del fondo, reservar espacio,
  auto-ocultar (Nunca / Siempre / Cuando una ventana la toca), animaciones, y una tarjeta del tema compartido (`theme.json`:
  claro/oscuro/sistema, acento, fondo Transparente/Sólido/Acrílico/Mica; el slider de opacidad del fondo edita `transparentOpacity` con Transparente y `backgroundOpacity` con los demás; con Transparente aparecen además la opacidad de los paneles de los widgets `flyoutOpacity` 30–100 %, el toggle `flyoutOpacitySame` y, con él apagado, un valor por widget en `flyoutOpacityByWidget`). **Widgets**: tres columnas con fichas (agarradera, ícono, nombre, ×
  para quitar), arrastrar dentro y entre columnas, zona vacía con "Soltá widgets acá"; catálogo "Agregar widget" (los que ya están
  muestran check y no se agregan; espaciador y separador se repiten); al elegir una ficha, sus ajustes abajo: Multimedia →
  visualizer sí/no (`visualizer`: `on`/`off`); Reloj → fecha automática/siempre/nunca (`date`: `auto`/`always`/`never`); CPU/RAM →
  ambos/solo CPU/solo RAM (`show`: `both`/`cpu`/`ram`); el resto "Este widget no tiene ajustes". Los ajustes van en
  `WidgetInstance.Settings`.
- Textos bilingües es/en como ZeroStart (`L.T("…", "…")`, `{l:T '…', '…'}`).

## Definición de "hecho" (MVP)
- `dotnet build -c Release` sin warnings y `dotnet test` en verde.
- Con ZeroBar corriendo no se ve la barra nativa; al salir (normal, por crash simulado y con `--restore-taskbar`) vuelve.
- Reiniciar el Explorador con ZeroBar abierto deja todo bien (nativa oculta, espacio reservado).
- Los cuatro modos de borde funcionan arriba y abajo, con radio y margen en vivo desde la Configuración.
- Fijadas, abiertas, bandeja, reloj, volumen, red, batería, multimedia y CPU/RAM funcionan con mouse.
- El botón Zero abre ZeroStart anclado (abajo y arriba) y el tema cambia en las dos apps al cambiarlo en una.
- Se cumple el presupuesto de recursos medido en Release publicado.
