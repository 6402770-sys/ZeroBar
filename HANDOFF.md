# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Proyecto nuevo (2026-12-05), hermano de ZeroStart (`..\ZeroStart`). Flujo /savvy-flow: el orquestador revisa,
  los workers savvy-* implementan. Un worker a la vez (dos solo si son independientes y no tocan la pantalla).
- El usuario aprobÃ³ SPEC y PLAN y autorizÃ³ **commits locales por tarea aceptada** (sin push).
- Decisiones del usuario: base ManagedShell; ZeroBar reemplaza por completo la barra nativa; bordes dinÃ¡micos
  propios estilo RoundedTB (sin su cÃ³digo), solo en ZeroBar.
- El usuario tiene RoundedTB y TranslucentTB corriendo: no tocarlos en pruebas (chocan con ZeroBar; SPEC prevÃ© un aviso).
- Pruebas en vivo: PLAN Â§Reglas (sin SendInput, restaurar la barra nativa al terminar, capturas desde cÃ³digo).

## Hecho (commits en master)
- 5ac2d92 docs iniciales Â· 37b29c8 T1 scaffold (ManagedShell 0.0.379 compila en net10) Â· 55e0661 T2a spike
  ManagedShell + decisiones en SPEC/PLAN (ver PLAN Â§Decisiones y `docs/SPIKE-managedshell.md`).

## En curso
- **T2b spike de render de bordes** (savvy-heavy) lanzado: entrega `docs/SPIKE-render.md` + `spikes/BorderRenderProbe/`.
  Si la sesiÃ³n se cortÃ³ antes de revisarlo: ver si existen esos archivos; si estÃ¡n, revisarlos (tÃ©cnica elegida, nÃºmeros,
  que no quede ningÃºn proceso del probe), anotar la decisiÃ³n en PLAN Â§Decisiones, marcar T2b hecho y commitear.
  Si no estÃ¡n o estÃ¡n a medias, relanzar T2b con el brief de PLAN Â§T2b.

## PrÃ³ximo paso
- T3 (Core: settings, tema, geometrÃ­a; careful). DespuÃ©s T4 (shell host y seguridad; careful, riesgo alto: seguir la
  receta de `docs/SPIKE-managedshell.md` Â§Receta de restauraciÃ³n) y T5 (ventana de la barra con la tÃ©cnica de T2b).

