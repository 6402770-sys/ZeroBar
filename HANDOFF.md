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

## Hecho (commits en master)
- 5ac2d92 docs iniciales · 37b29c8 T1 scaffold (ManagedShell 0.0.379 compila en net10) · 55e0661 T2a spike
  ManagedShell + decisiones en SPEC/PLAN (ver PLAN §Decisiones y `docs/SPIKE-managedshell.md`).

## En curso
- **T2b spike de render de bordes** (savvy-heavy) lanzado: entrega `docs/SPIKE-render.md` + `spikes/BorderRenderProbe/`.
  Si la sesión se cortó antes de revisarlo: ver si existen esos archivos; si están, revisarlos (técnica elegida, números,
  que no quede ningún proceso del probe), anotar la decisión en PLAN §Decisiones, marcar T2b hecho y commitear.
  Si no están o están a medias, relanzar T2b con el brief de PLAN §T2b.

## Próximo paso
- T3 (Core: settings, tema, geometría; careful). Después T4 (shell host y seguridad; careful, riesgo alto: seguir la
  receta de `docs/SPIKE-managedshell.md` §Receta de restauración) y T5 (ventana de la barra con la técnica de T2b).
