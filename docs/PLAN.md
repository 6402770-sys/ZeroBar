# ZeroBar: plan

Flujo /savvy-flow: el orquestador planifica, diseÃ±a y revisa; los workers savvy-* implementan. Un worker a la vez
(dos solo si son independientes). Commit local por tarea aceptada, sin push. Spec: `docs/SPEC.md`.

## Reglas para pruebas en vivo
- Nunca mandar teclas con SendInput durante pruebas (van a la ventana activa del usuario).
- Antes de probar: anotar si la barra nativa estÃ¡ visible. Al terminar: cerrar ZeroBar, correr
  `ZeroBar.exe --restore-taskbar` y verificar que la barra nativa volviÃ³. Backup y restauraciÃ³n de
  `%LOCALAPPDATA%\ZeroBar\settings.json` y `%LOCALAPPDATA%\Zero\theme.json`.
- Si la barra nativa queda oculta y nada la trae: `Stop-Process -Name explorer` (Windows lo reinicia solo).

## Tareas

| # | Tarea | Tier | Depende de | Estado |
|---|---|---|---|---|
| T1 | Scaffold | light | â€” | pendiente |
| T2a | Spike ManagedShell | heavy | T1 | hecho |
| T2b | Spike de render de bordes | heavy | T1 | hecho |
| T3 | Core: settings, tema, geometrÃ­a | careful | T1 | pendiente |
| T4 | Shell host y seguridad de la barra nativa | careful | T2a, T3 | pendiente |
| T5 | Ventana de la barra y bordes dinÃ¡micos | careful | T2b, T3, T4 | pendiente |
| T6 | Widget de tareas (fijadas + abiertas) | medium | T5 | pendiente |
| T7 | BotÃ³n Zero (lado ZeroBar) | medium | T5 | pendiente |
| T8 | Widget de bandeja | medium | T5 | pendiente |
| T9 | Reloj, volumen, red y baterÃ­a | medium | T5 | pendiente |
| T10 | Multimedia y CPU/RAM | medium | T5 | pendiente |
| T11 | ConfiguraciÃ³n (General, Apariencia, Widgets) | medium | T6â€“T10 | pendiente |
| T12 | ZeroStart: `toggle-at` y tema compartido (repo ZeroStart) | medium | T3 | pendiente |
| T13 | Arranque con Windows, README y mÃ©tricas | medium | T11 | pendiente |
| T14 | Instalador Inno Setup | light | T13 | pendiente |

### T1 Scaffold (light)
`ZeroBar.sln` con `src/ZeroBar.Core`, `src/ZeroBar.Platform`, `src/ZeroBar.App` (WinExe, WPF) y
`tests/ZeroBar.Core.Tests`, igual que ZeroStart (`..\ZeroStart`): copiar y adaptar `Directory.Build.props`,
`runtimeconfig.template.json`, `app.manifest` (PerMonitorV2), CsWin32 con `NativeMethods.txt`, paquetes WPF-UI,
CommunityToolkit.Mvvm, ManagedShell (en Platform), xUnit + FluentAssertions 7. Copiar `L.cs`, `Loc.cs` y `AppPaths`
(â†’ `%LOCALAPPDATA%\ZeroBar`) con comentario de origen. App abre una ventana vacÃ­a y sale. Verifica: build Release
sin warnings, `dotnet test` en verde (un test de humo), `dotnet run` abre y cierra.

### T2a Spike ManagedShell (heavy)
Prototipo descartable en `spikes/ManagedShellProbe/`: con ManagedShell, ocultar la barra nativa, registrar un AppBar
abajo de 48 px, listar ventanas abiertas con Ã­conos y mostrar los Ã­conos de la bandeja (clic izquierdo y derecho
funcionando), en Windows 11 26300. Probar: reinicio del Explorador, salida normal, excepciÃ³n forzada (Â¿vuelve la
nativa?), consumo de RAM/CPU en reposo, compatibilidad con .NET 10. Entrega `docs/SPIKE-managedshell.md`: quÃ©
funciona, quÃ© no, APIs a usar, riesgos y recomendaciÃ³n (usar entero, usar en parte o reemplazar una pieza).

### T2b Spike de render de bordes (heavy)
Prototipo descartable en `spikes/BorderRenderProbe/`: comparar las tÃ©cnicas (a), (b) y (c) de SPEC Â§Bordes dinÃ¡micos
con una barra de 3 islas animando su ancho. Medir: calidad del antialiasing en radio 4/12/24, fondo translÃºcido con
blur del sistema posible o no, CPU en reposo y durante la animaciÃ³n, RAM, clics sobre el Ã¡rea transparente (deben
pasar a la ventana de abajo). Entrega `docs/SPIKE-render.md` con capturas y la tÃ©cnica elegida.

### T3 Core: settings, tema, geometrÃ­a (careful)
En `ZeroBar.Core`: `BarSettings` (todo SPEC Â§Bordes dinÃ¡micos + zonas + widgets) con defaults, `SettingsStore`
atÃ³mico (copiado de ZeroStart) con `Changed`, `ZeroTheme` (lectura/escritura atÃ³mica de `%LOCALAPPDATA%\Zero\theme.json`,
tolerante a archivo ausente o corrupto), `BarGeometry` (funciÃ³n pura de SPEC Â§Bordes dinÃ¡micos), `ZoneLayout` y
`PipeProtocol` (parseo/formato de `toggle-at`, `show-settings`, `reload-theme`, `quit`). Tests: cada modo Ã— posiciÃ³n,
DPI 100/150 %, contenido que no entra, Docked ignora radio/margen, rect reservado estable al animar, JSON viejo o
roto, ida y vuelta del protocolo.

### T4 Shell host y seguridad (careful, riesgo alto)
SegÃºn `docs/SPIKE-managedshell.md`. Instancia Ãºnica, ocultar/restaurar la nativa con toda la invariante de SPEC
Â§Invariante de seguridad, registro del AppBar con el rect reservado de `BarGeometry`, `TaskbarCreated`, pantalla
completa, modo `--restore-taskbar`, pipe `ZeroBar.Control`. Verifica en vivo: salida normal, crash simulado
(`ZB_CRASH=1` solo en Debug), reinicio del Explorador, pantalla completa.

### T5 Ventana de la barra y bordes dinÃ¡micos (careful)
Con la tÃ©cnica de `docs/SPIKE-render.md`. Superficies segÃºn `BarGeometry`, los cuatro modos, arriba/abajo, contorno,
fondo, animaciÃ³n de ancho de 150 ms (Motion), auto-ocultar (Never/Always/WhenTouched), widgets de placeholder para
medir. Cambios de settings en vivo sin recrear ventanas. MenÃº de clic derecho del Ã¡rea vacÃ­a (SPEC Â§DiseÃ±o).

### T6 Tareas (medium) Â· T7 BotÃ³n Zero (medium) Â· T8 Bandeja (medium) Â· T9 Reloj/volumen/red/baterÃ­a (medium) Â· T10 Multimedia y CPU/RAM (medium)
Cada widget segÃºn SPEC Â§Modelo de la barra y Â§DiseÃ±o, sobre el contrato de T5. T7: `toggle-at` con fallback a
Ctrl+Esc si el pipe no responde en 300 ms. T10: muestreo de CPU/RAM solo con el widget presente;
multimedia con `GlobalSystemMediaTransportControlsSessionManager`.

### T11 ConfiguraciÃ³n (medium)
SPEC Â§DiseÃ±o â†’ ConfiguraciÃ³n. Reusar el estilo de ZeroStart (copiar `PageHeader`, `SettingCard`, `ChoiceTile`,
`SettingsStyles.xaml`). La vista previa de Apariencia usa la misma `BarGeometry`.

### T12 ZeroStart (medium, en `..\ZeroStart`)
Agregar `toggle-at <edge> <x> <y>` al pipe `ZeroStart.Show` (posicionar la launcher pegada al anclaje, tambiÃ©n con
la barra arriba) y leer/escribir `%LOCALAPPDATA%\Zero\theme.json` (modo, acento, fondo) en su pÃ¡gina Apariencia.
Tests en ZeroStart.Core.Tests. Respeta las reglas de `..\ZeroStart\CLAUDE.md`.

### T13 Arranque, README, mÃ©tricas (medium)
Valor Run "ZeroBar", onboarding mÃ­nimo (un diÃ¡logo la primera vez: explica que reemplaza la barra y cÃ³mo volver),
README (es/en, rescate con el Explorador), mediciÃ³n del presupuesto en Release publicado.

### T14 Instalador (light)
Igual que ZeroStart: Inno Setup por usuario, `--quit` + `--restore-taskbar` al desinstalar, zip portable y .sha256.

## Decisiones
- 2026-12-05: base ManagedShell (usuario). ZeroBar reemplaza por completo la barra nativa; los bordes dinÃ¡micos son
  solo de ZeroBar, sin modo "solo bordes" sobre la nativa (usuario). CÃ³digo de ZeroStart copiado, no compartido.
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
