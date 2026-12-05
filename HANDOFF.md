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

## En curso
- Nada.

## Próximo paso
- T3 (Core: settings, tema, geometría; careful). Agregar a `BarGeometry` la región de hit-test por isla (redondeada
  1 px hacia afuera) que pide `docs/SPIKE-render.md`. Después T4 (shell host y seguridad; careful, riesgo alto: seguir
  `docs/SPIKE-managedshell.md` §Receta de restauración) y T5 (ventana de la barra según `docs/SPIKE-render.md` §Técnica elegida).
