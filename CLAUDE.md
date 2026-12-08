# ZeroBar

Reemplazo de la barra de tareas de Windows 11. C# / .NET 10 / WPF + WPF-UI, ManagedShell, CsWin32.

## Comandos
- Build: `dotnet build ZeroBar.sln`
- Test: `dotnet test ZeroBar.sln`
- Run: `dotnet run --project src/ZeroBar.App`
- Rescate de la barra nativa: `dotnet run --project src/ZeroBar.App -- --restore-taskbar`
- Cazar bugs (los corre el usuario en su terminal; el log real no se ve desde las herramientas): `powershell -NoProfile -ExecutionPolicy Bypass -File tools\log-report.ps1` y `tools\stress.ps1` (este reinicia el Explorador y mata ZeroBar)

## Reglas no obvias
- La barra nativa SIEMPRE vuelve si ZeroBar deja de correr (SPEC §Invariante de seguridad). Todo camino de salida nuevo la restaura.
- `ZeroBar.Core` no referencia WPF, Win32 ni ManagedShell. Lo nativo va en `ZeroBar.Platform` detrás de interfaces de Core.
- P/Invoke solo con CsWin32 (`src/ZeroBar.Platform/NativeMethods.txt`), sin `DllImport` a mano. Cinco excepciones, todas APIs no documentadas que no están en los metadatos de CsWin32: `SetWindowCompositionAttribute`, con `[LibraryImport]` en `Platform/Composition/Accent.cs`; `IPolicyConfig` (cambiar la salida de audio predeterminada), creada con `CoCreateInstance` de CsWin32 y llamada por la tabla virtual en `Platform/Status/PolicyConfig.cs`; `IVirtualDesktopManagerInternal` (escritorios virtuales), igual que `IPolicyConfig`, con IID y posiciones por build en una tabla de `Platform/Status/VirtualDesktopManager.cs` (verificada en 26300; si la prueba falla, solo lectura); `IQuietHoursSettings` (perfil de 'No molestar'), igual que `IPolicyConfig`, en `Platform/Status/QuietHours.cs` (verificada en 26300; si la prueba falla, solo lectura y abrir Configuración); y WNF (`NtQueryWnfStateData`, `RtlSubscribeWnfStateChangeNotification`, `RtlUnsubscribeWnfStateChangeNotification` de `ntdll`), con `[LibraryImport]` en `Platform/Status/NotificationCount.cs`, solo para leer y escuchar `WNF_SHEL_NOTIFICATION_TOTAL` y `WNF_SHEL_NOTIFICATIONS` (verificado en 26300; si falla, el widget va sin número). Nunca `NtUpdateWnfStateData`.
- La geometría de la barra sale solo de `BarGeometry` (Core, pura y testeada); nada calcula rects por su cuenta.
- La barra está siempre visible: nada de polling ni timers salvo los de SPEC §Presupuesto.
- Textos visibles bilingües: `L.T("es", "en")` en C# y `{l:T 'es', 'en'}` en XAML.
- Pruebas en vivo: leer `docs/PLAN.md` §Reglas para pruebas en vivo antes de ejecutar la app.
- Código copiado de ZeroStart (`..\ZeroStart`) lleva un comentario `// Origen: ZeroStart/<ruta>`.

## Docs
- Spec: `docs/SPEC.md` · Plan, decisiones y estado: `docs/PLAN.md` · Estado para retomar: `HANDOFF.md`
- Mapa de archivos: `filemap.md` (actualizarlo al agregar o mover archivos)
