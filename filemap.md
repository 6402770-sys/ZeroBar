# filemap

CLAUDE.md — reglas para agentes y comandos
filemap.md — este índice
HANDOFF.md — estado actual para retomar
docs/SPEC.md — especificación del MVP (objetivos, arquitectura, bordes dinámicos, diseño)
docs/PLAN.md — tareas, tiers, estado y decisiones
docs/SPIKE-managedshell.md — resultado del spike T2a (ManagedShell en Win11 26300)
.gitignore — el de ZeroStart + dist/ y spikes/**/bin|obj
ZeroBar.sln — solución (Core, Platform, App, Core.Tests)
Directory.Build.props — propiedades comunes (Nullable, warnings como errores en Release, Version)
src/ZeroBar.Core/ — lógica pura sin WPF/Win32/ManagedShell (net10.0)
src/ZeroBar.Core/AppPaths.cs — rutas de datos en %LOCALAPPDATA%\ZeroBar
src/ZeroBar.Core/Localization/L.cs — textos bilingües L.T(es, en)
src/ZeroBar.Platform/ — código nativo: CsWin32 y ManagedShell
src/ZeroBar.Platform/NativeMethods.txt — APIs Win32 generadas por CsWin32
src/ZeroBar.App/ — app WPF (WinExe)
src/ZeroBar.App/Loc.cs — extensión XAML {l:T 'es', 'en'}
src/ZeroBar.App/MainWindow.xaml — ventana vacía provisional
src/ZeroBar.App/app.manifest — DPI PerMonitorV2
src/ZeroBar.App/runtimeconfig.template.json — ajustes de GC
tests/ZeroBar.Core.Tests/ — pruebas xUnit de Core
spikes/ManagedShellProbe/ — prototipo descartable del spike T2a (fuera de ZeroBar.sln)
