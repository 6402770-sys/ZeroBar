# Spike T17f: widget "Actualizaciones" (Windows Update, winget, Scoop)

Fecha: 2026-12-07. Máquina: Windows 11 Pro 26300, usuario administrador **sin elevar** (integridad media), proceso sin
empaquetar, .NET 10. Pruebas descartables fuera del repo (consolas C# + PowerShell 5.1). **No se instaló, descargó ni
aplicó nada**: solo búsquedas/listados. ZeroBar no se ejecutó.

## Resumen
| Fuente | Sin elevar | Tiempo | Cómo | Recomendación |
|---|---|---|---|---|
| Windows Update | Sí | `Online=false` ~0,35 s · en línea ~4 s | WUA COM (`UpdateSession`) por CsWin32 | **Sí**, `Online=false` |
| winget | Sí | ~0,3 s con índice fresco · ~2,3 s si refresca el índice | CLI `winget upgrade` redirigido + tabla por columnas | **Sí**, CLI |
| Scoop | (no instalado aquí) | lectura de archivos, ms | comparar `manifest.json` instalado vs bucket | **Sí**, archivos (inferido) |

Ninguna consulta abrió ventanas ni pidió UAC (proceso con `CreateNoWindow`, COM fuera de proceso a servicios).
`PublishTrimmed`/AOT no están activos en `ZeroBar.App.csproj` (solo `PublishReadyToRun`), pero igual se recomienda CsWin32
para WUA (cumple la regla de P/Invoke y es seguro ante trimming).

## 1. Windows Update (WUA COM)
- Estado aquí: 1 pendiente, un driver opcional (`ViewSonic - Monitor - 1.5.0.0`, `Type=2`, `IsDownloaded=True`,
  `AutoSelectOnWebSites=False`, sin KB ni severidad). `Type='Software'` → 0.
- Tiempos medidos (servicio `wuauserv` ya corriendo; es `DEMAND_START`, COM lo arranca solo):

  | Llamada | Tiempo |
  |---|---|
  | `Online=false`, 1.ª en el proceso (incluye crear sesión) | 0,35–0,42 s (1,3 s la 1.ª vez en PowerShell) |
  | `Online=false`, siguientes | 0,3 s |
  | `Online=true` (escanea contra el servidor; no descarga) | 3,9–4,5 s |
  | `Microsoft.Update.SystemInfo.RebootRequired` | 60 ms |
- `Online=false` responde desde el almacén local del último escaneo de Windows (los automáticos diarios o el botón de
  Configuración). Es lo correcto para la barra: rápido, sin red. Queda tan fresco como el último escaneo; el botón
  "Buscar" del panel puede hacer `Online=true` a pedido (4 s, en segundo plano).
- Criterio: `IsInstalled=0 and IsHidden=0` (software + drivers) y clasificar por `Type` (1 software, 2 driver).
  `Type='Software'` solo, si no se quieren drivers. Opcionales (drivers sobre todo): `AutoSelectOnWebSites=false`.
  **Decisión de UX abierta**: ¿los drivers opcionales cuentan en el número o solo se listan?
- Campos útiles de `IUpdate`: `Title`, `KBArticleIDs` (colección de strings, sin "KB"), `MsrcSeverity` (puede ser null),
  `IsDownloaded`, `MaxDownloadSize` (decimal, bytes), `Type`, `AutoSelectOnWebSites`, `Identity.UpdateID`,
  `InstallationBehavior.RebootBehavior`. Aparte: `SystemInfo.RebootRequired` = "reinicio pendiente".
- **Llamada desde .NET 10, dos caminos (ambos verificados):**
  - `dynamic`: `Type.GetTypeFromProgID("Microsoft.Update.Session")` + `Activator.CreateInstance`, todo por `IDispatch`.
    Funciona sin paquetes (`Microsoft.CSharp` viene en el framework), desde hilo MTA. Se rompe con trimming/AOT
    (`BuiltInComInteropSupported=false`).
  - **CsWin32 (recomendado)**: `UpdateSession`, `IUpdateSession`, `IUpdateSearcher`, `ISearchResult`,
    `IUpdateCollection`, `IUpdate`, `IStringCollection` están en los metadatos (`Windows.Win32.System.UpdateAgent`).
    Con la config del repo (`allowMarshaling: false`) se generan como structs con punteros; probado:
    `CoCreateInstance(UpdateSession, CLSCTX_INPROC_SERVER|CLSCTX_LOCAL_SERVER, IUpdateSession)` →
    `CreateUpdateSearcher()` → `Online = false` → `Search(bstr)` → `Updates` → `Count`/`get_Item(i)` → `Title`
    (`BSTR`, liberar con `SysFreeString`), `IsDownloaded`, `Type`. 348 ms. Pasar el criterio con `SysAllocString`
    (en la prueba se usó un puntero fijado, que no es un BSTR válido). `Release()` de cada puntero.
- Hilo: `Search` es bloqueante; en un hilo MTA de fondo (`Task.Run`). Hay `BeginSearch/EndSearch` pero no hace falta.
- Acción "Instalar": abrir `ms-settings:windowsupdate` (página) o `ms-settings:windowsupdate-action` (página + buscar);
  drivers opcionales: `ms-settings:windowsupdate-optionalupdates`. No instalar desde ZeroBar (WUA instalar requiere
  admin). URIs inferidas de la documentación, no abiertas en esta prueba.
- "No disponible": `CoCreateInstance` falla o `Search` lanza (p. ej. `0x8024402C` sin red con `Online=true`,
  `WU_E_*` 0x8024xxxx) → ocultar la sección, no es error de la barra. Con GPO/WSUS, `ServerSelection` lo resuelve WUA.
- Riesgos: la 1.ª búsqueda tras arrancar Windows puede tardar más (arranque del servicio); timeout blando de ~60 s.

## 2. winget
- Presente: `%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe` (alias de App Installer 1.29.379, CLI v1.29.380).
- **(a) CLI — recomendado.** `winget upgrade --include-unknown --disable-interactivity` (idéntico a
  `winget list --upgrade-available --include-unknown --disable-interactivity`). 8 pendientes aquí.
  - Tiempos: 0,32 s con el índice de la fuente al día; 2,3 s la primera vez (refrescó el índice de `winget`, ~cada 15 min
    por defecto). Sin red: sale con lo que tenga en caché o falla rápido.
  - Redirigido (`UseShellExecute=false`, `CreateNoWindow=true`, `RedirectStandardOutput`, `StandardOutputEncoding=UTF8`):
    **sin spinner ni secuencias VT**, UTF-8 correcto ("Extensión de imágenes HEIF"), sin BOM, `exit=0`, stderr vacío.
  - No hay `--output json` para `list`/`upgrade` (solo tabla). `winget export` no da versión disponible.
  - **Reglas de parseo** (probado, 8/8 correctos):
    1. Normalizar `\r\n`; por las dudas quedarse con lo que sigue al último `\r` de cada línea (spinner en consola).
    2. Buscar la línea que es solo `-` (≥10). La línea anterior es la cabecera; **no comparar textos** (localizada:
       aquí salió en inglés con UI es-MX, en otras máquinas no).
    3. Inicio de cada columna = posición de cada palabra de la cabecera tras un espacio. Orden fijo:
       Nombre, Id, Versión, Disponible, Origen (5 columnas).
    4. Filas hasta línea vacía o más corta que el inicio de la última columna (el pie "N upgrades available." está
       localizado; no usarlo).
    5. Cortar por posiciones, **no por espacios**: hay Ids con espacios (`ARP\Machine\X64\Steam App 431960`) y
       versiones como `< 1.2.3`/`Unknown`.
    6. Puede haber **una segunda tabla** (paquetes que requieren objetivo explícito / anclados): repetir desde 2.
    7. Riesgos: nombres largos se truncan con `…` (el Id no); nombres con caracteres anchos (CJK) corren columnas
       → si el carácter antes de `starts[1]` no es espacio, descartar la fila o anclar desde la derecha. Sin
       pendientes: no aparece línea de guiones → 0 (no confiar en el código de salida).
  - "No instalado": `Process.Start` lanza `Win32Exception` (2) → ocultar la sección.
  - `--disable-interactivity` evita prompts (p. ej. acuerdos de la fuente `msstore`); **no** pasar
    `--accept-source-agreements` en la consulta (sería aceptar términos por el usuario).
- **(b) COM `Microsoft.Management.Deployment`**: `PackageManager` fuera de proceso
  (CLSID `C53A4F16-787E-42A4-B304-29EFFB4BF597`) **se activa** sin elevar y sin empaquetar (74 ms; levanta
  `WindowsPackageManagerServer.exe` del paquete de App Installer). Para usarlo hace falta la proyección
  (NuGet `Microsoft.WindowsPackageManager.ComInterop` + CsWinRT) o llamar vtables WinRT a mano: **no se probó** más allá
  de la activación (no se descargó el paquete). Datos estructurados (`IsUpdateAvailable`, `AvailableVersions`), pero
  suma CsWinRT y una dependencia que cambia con App Installer. No compensa frente al CLI.
- **(c) `Microsoft.WinGet.Client` (PowerShell)**: **no instalado** aquí (ni `pwsh`). Requiere instalar un módulo y
  arrancar PowerShell (~0,5–1 s extra). Descartado.
- Comando de actualización (terminal visible): `winget upgrade --id <Id> --exact` / `winget upgrade --all
  --include-unknown`. Sin `--silent` ni `--accept-*`: el usuario ve y decide. Los instaladores de máquina piden UAC por
  su cuenta. Cuidados: `Microsoft.AppInstaller` (actualiza el propio winget) y `Microsoft.WindowsTerminal` (si el
  comando corre dentro de Windows Terminal, lo cierra a mitad); conviene correrlos en `conhost`/`cmd` o avisar.

## 3. Scoop
- **No instalado aquí** (`%USERPROFILE%\scoop`, `%ProgramData%\scoop`, `SCOOP`/`SCOOP_GLOBAL` ausentes). Todo lo de esta
  sección es **inferido** del formato conocido de Scoop, sin verificar en vivo.
- Detección: raíz = `%SCOOP%` o `%USERPROFILE%\scoop`; global = `%SCOOP_GLOBAL%` o `%ProgramData%\scoop`. Sin
  `apps\scoop\current` → no instalado → ocultar.
- **Recomendado: leer archivos** (sin red, sin PowerShell, milisegundos):
  - por cada `apps\<app>\current\` (junction): `manifest.json` → `version`; `install.json` → `bucket` (y `hold: true`
    = retenida: no contar). Saltar `apps\scoop`.
  - disponible: `buckets\<bucket>\bucket\<app>.json` → `version` (algunos buckets usan la raíz del repo en vez de
    `bucket\`: probar ambas). Sin bucket (instalada desde URL) → no se puede saber, saltar.
  - pendiente si versiones distintas (Scoop compara con su `Compare-Version`; para el conteo basta `!=`, excepto
    `nightly`, que se ignora).
  - Frescura = último `scoop update` (git pull de los buckets). La barra no lo ejecuta.
- Alternativa: `scoop status --local` (sin red) vía `powershell -NoProfile`; tabla de `Format-Table` con columnas
  Name/Installed Version/Latest Version/…; arranque de PowerShell + carga de Scoop ~1–2 s. Peor que leer los archivos.
- Comando de actualización: `scoop update; scoop update *` (todo; el primero refresca buckets) /
  `scoop update; scoop update <app>`.

## 4. Presupuesto y ejecución
- Refresco: al arrancar + 2 min, cada 6 h y a pedido desde el panel; solo con la vista cargada; todo en `Task.Run`
  (MTA), con las tres fuentes en paralelo y timeout por fuente. Costo total de una pasada: < 1 s típico (WUA offline
  0,35 s + winget 0,3–2,3 s + Scoop ms). Fuera de ese timer, nada de polling (SPEC §Presupuesto).
- Ninguna consulta mostró ventana ni UAC (winget con `CreateNoWindow`; WUA y `PackageManager` son servidores COM).
- Terminal visible para actualizar: `wt.exe` existe aquí (Windows Terminal instalado). Ej.:
  `wt.exe new-tab --title "Actualizar" cmd /k winget upgrade --id Git.Git --exact`; si no hay `wt.exe`,
  `cmd.exe /k …` con `UseShellExecute=true` (ventana de consola). Para Scoop: `powershell -NoExit -Command "scoop update; scoop update *"`.
  `cmd /k`/`-NoExit` dejan la ventana abierta para ver el resultado.

## Recomendación
- Windows Update: WUA por CsWin32, `Online=false` en el refresco periódico, `Online=true` solo con "Buscar ahora";
  "Instalar" abre `ms-settings:windowsupdate`. Confianza alta.
- winget: CLI redirigido + parser por columnas de la línea de guiones (función pura en Core, testeable con salidas
  capturadas). Confianza alta para listar; media sobre filas con nombres anchos/truncados.
- Scoop: lectura de archivos. Confianza media (no verificado en vivo).
- Prueba: `%TEMP%\claude\…\scratchpad\UpdatesProbe` (consola `dynamic` + parser winget + activación COM) y
  `UpdatesProbe\CsWin32Wua` (WUA por CsWin32).
