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

## En curso
- Nada.

## Próximo paso
- Verificar el menú del área vacía con un clic derecho real (no se pudo simular).
- T5b (careful): `BackdropWindow` de Acrílico/Mica (`docs/SPIKE-render.md` §Técnica elegida, punto 4 y §Fondos);
  hoy Acrylic/Mica se dibujan como Sólido y se loguea "pendiente de T5b". Después T5c (auto-ocultar).
- Mejora anotada en PLAN (T4): detectar antes el reinicio del Explorador (hoy la nativa queda visible 6 a 11 s).
