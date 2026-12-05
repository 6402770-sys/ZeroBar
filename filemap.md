# filemap

CLAUDE.md — reglas para agentes y comandos
filemap.md — este índice
HANDOFF.md — estado actual para retomar
docs/SPEC.md — especificación del MVP (objetivos, arquitectura, bordes dinámicos, diseño)
docs/PLAN.md — tareas, tiers, estado y decisiones
docs/SPIKE-managedshell.md — resultado del spike T2a (ManagedShell en Win11 26300)
docs/SPIKE-render.md — resultado del spike T2b (técnica de render de las superficies de la barra)
.gitignore — el de ZeroStart + dist/ y spikes/**/bin|obj
ZeroBar.sln — solución (Core, Platform, App, Core.Tests)
Directory.Build.props — propiedades comunes (Nullable, warnings como errores en Release, Version)
src/ZeroBar.Core/ — lógica pura sin WPF/Win32/ManagedShell (net10.0)
src/ZeroBar.Core/AppPaths.cs — rutas de datos en %LOCALAPPDATA%\ZeroBar y del tema compartido %LOCALAPPDATA%\Zero\theme.json
src/ZeroBar.Core/Localization/L.cs — textos bilingües L.T(es, en)
src/ZeroBar.Core/IO/AtomicFile.cs — escritura atómica (temp + move) y lectura sin BOM
src/ZeroBar.Core/Settings/BarSettings.cs — settings de ZeroBar con defaults y Normalized() (General, Appearance, Zones, WidgetInstance)
src/ZeroBar.Core/Settings/Enums.cs — BarMode, BarEdge, AutoHideMode, BarZone y lectura tolerante de enums (EnumText, converters)
src/ZeroBar.Core/Settings/SettingsStore.cs — carga/guardado atómico de settings.json con Changed y cuarentena de corruptos
src/ZeroBar.Core/Settings/SettingsJsonContext.cs — source generator de System.Text.Json
src/ZeroBar.Core/Theme/ZeroTheme.cs — tema compartido Zero (modo, acento, fondo): lectura tolerante y escritura atómica
src/ZeroBar.Core/Geometry/BarGeometry.cs — geometría pura: ventana, rect reservado, superficies, regiones de hit-test, slots de zona, MaxZoneWidth
src/ZeroBar.Core/Layout/ZoneLayout.cs — tipos de widget, layout por defecto, agregar/mover/quitar, compresión de tasks (FitTasks)
src/ZeroBar.Core/Ipc/PipeProtocol.cs — comandos de los pipes (toggle-at, show-settings, reload-theme, quit)
src/ZeroBar.Platform/ — código nativo: CsWin32 y ManagedShell
src/ZeroBar.Platform/NativeMethods.txt — APIs Win32 generadas por CsWin32
src/ZeroBar.App/ — app WPF (WinExe)
src/ZeroBar.App/Loc.cs — extensión XAML {l:T 'es', 'en'}
src/ZeroBar.App/MainWindow.xaml — ventana vacía provisional
src/ZeroBar.App/app.manifest — DPI PerMonitorV2
src/ZeroBar.App/runtimeconfig.template.json — ajustes de GC
tests/ZeroBar.Core.Tests/ — pruebas xUnit de Core (humo, BarGeometry, ZoneLayout, SettingsStore, ZeroTheme, PipeProtocol)
spikes/ManagedShellProbe/ — prototipo descartable del spike T2a (fuera de ZeroBar.sln)
spikes/BorderRenderProbe/ — prototipo descartable del spike T2b (fuera de ZeroBar.sln): técnicas a/a2/b1/b2/c2
spikes/BorderRenderProbe/Surfaces.cs — las técnicas (ventana layered, ventana glass + región, ventana por isla, composición detrás)
spikes/BorderRenderProbe/Program.cs — fondo de prueba, capturas, hit-test y mediciones (--measure, --hold, --midshots)
spikes/BorderRenderProbe/run-all.sh · run-idle2.sh · dwm-cost.ps1 · summarize.ps1 — corridas de medición y resumen
spikes/BorderRenderProbe/shots/ — recortes de esquinas ×6, franjas sobre fondo claro/oscuro/rayas, cuadros de la animación
spikes/BorderRenderProbe/results/ — JSON por técnica, dwm-cost.csv, run.log
