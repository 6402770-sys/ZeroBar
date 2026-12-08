# Spike T17d: widget "Notificaciones" en Windows 11 26300

Fecha: 2026-12-07. Máquina: Windows 11 Pro 26300, usuario estándar sin elevar, proceso **sin empaquetar** y **sin
identidad de paquete** (`GetCurrentPackageFullName` = `APPMODEL_ERROR_NO_PACKAGE`), .NET 10,
`net10.0-windows10.0.22621.0`. Prueba descartable fuera del repo (consola C#). ZeroBar estaba corriendo (barra nativa
oculta). Solo se contaron notificaciones; no se leyó ningún contenido (`Payload`, textos).

## Resumen
- **Conteo y aviso sin polling: WNF `WNF_SHEL_NOTIFICATION_TOTAL`** (`0x0D83063EA3B8D035`). `DWORD` = notificaciones
  en el centro. Se lee con `NtQueryWnfStateData` y avisa con `RtlSubscribeWnfStateChangeNotification` ~10–15 ms después
  de cada alta/baja. Sin admin, sin identidad. Es lo que usa YASB.
- `UserNotificationListener` **funciona sin identidad** para leer (`GetAccessStatus`/`RequestAccessAsync` = `Allowed`,
  `GetNotificationsAsync` da la lista), pero su evento `NotificationChanged` **no**: `0x80070490` (elemento no encontrado)
  sin identidad. Sin evento, solo serviría con polling: no.
- `wpndatabase.db`: se puede abrir en solo lectura mientras Windows la usa, pero es esquema privado, no tiene marca de
  "vista", no avisa cambios de forma fiable y **no coincide con el centro** (le faltaba una notificación visible). Descartada.
- **Abrir el centro: `ms-actioncenter:`** abre el panel de notificaciones + calendario de Win11 aun con la barra nativa
  oculta (verificado con captura). Invocarlo de nuevo con el panel abierto lo cierra. Esto **corrige** la nota de
  SPIKE-donotdisturb §6 ("solo se abre con Win+N").

## Pruebas en vivo
Estado inicial: WNF TOTAL = 15, WNF NOTIFICATIONS = 4, `GetNotificationsAsync(Toast)` = 14, filas `toast` en la base = 14.
Toasts de prueba con el AUMID de PowerShell (`{1AC14E77-…}\WindowsPowerShell\v1.0\powershell.exe`), tag/grupo `zb*`,
borrados al final con `ToastNotificationManager.History.Remove/RemoveGroup`.

| Acción | WNF TOTAL | WNF NOTIFICATIONS | Listener | Base (toast) |
|---|---|---|---|---|
| Inicial | 15 | 4 | 14 | 14 |
| `Show` toast 1 | 16 (aviso a los 12 ms) | 5 | 15 | 15 |
| `Show` toast 2 (misma app) | 17 | 6 | — | — |
| `RemoveGroup` | 15 (aviso a los 2 ms) | 4 | 14 | 14 |
| Abrir `ms-actioncenter:` | 15 (aviso, mismo valor) | **0** | 14 | 14 |
| Badge numérico de una app (set/clear) | sin cambio | sin cambio | 14 | 14 |

Estado final: igual al inicial salvo WNF NOTIFICATIONS en 0 (abrir el centro marca todo como visto, igual que hacerlo a
mano). `NotificationChanged += …` → `0x80070490` en todas las corridas.

## Candidatos

### 1. WNF (no documentado, `ntdll`) — conteo y aviso
- `WNF_SHEL_NOTIFICATION_TOTAL` `0x0D83063EA3B8D035`: total en el centro de notificaciones. Sube y baja con cada
  notificación (no por app); no cambia al abrir el centro.
- `WNF_SHEL_NOTIFICATIONS` `0x0D83063EA3BC1035`: **nuevas sin ver** (vuelve a 0 al abrir el centro). YASB lo usa como
  respaldo en Win10, donde es el conteo de no leídas.
- Datos: 4 bytes, `uint` little-endian. Lectura: `NtQueryWnfStateData(ref name, typeId: 0, scope: 0, out stamp, buf, ref size)`.
  Aviso: `RtlSubscribeWnfStateChangeNotification(out sub, name, stamp_actual, callback, ctx, 0, 0, 0)`; el callback
  (`stdcall`, en un hilo del pool) recibe el buffer con el valor nuevo. Baja: `RtlUnsubscribeWnfStateChangeNotification(sub)`.
- **TOTAL coincide con el centro mejor que el listener/base**: había 15 con 14 en listener y base. El centro mostraba un
  grupo de WhatsApp que no tenía filas en la base (su handler existe, sin notificaciones); contando los grupos visibles
  da 15. Inferido (el centro agrupa y virtualiza, no se pudo contar exacto por UI Automation).
- Riesgos: API nativa no documentada; los ids WNF son estables desde Win10 (YASB los usa en 10 y 11), pero nada lo
  garantiza. No están en los metadatos de CsWin32 (ni SDK ni WDK) → **nueva excepción** a la regla de P/Invoke
  (`[LibraryImport]`, como `Accent.cs`). No verificado: si el aviso sobrevive a un reinicio de `WpnUserService` o de
  explorer (re-suscribir si hace falta; la suscripción es por nombre en el kernel, probablemente sí).

### 2. `UserNotificationListener` (WinRT, documentado) — lista
- Sin identidad: `Current`, `GetAccessStatus()`, `RequestAccessAsync()` (no mostró diálogo; devuelve el estado de
  Configuración > Privacidad > Notificaciones, clave `HKCU\…\CapabilityAccessManager\ConsentStore\userNotificationListener\NonPackaged`
  = `Allow`), `GetNotificationsAsync(NotificationKinds.Toast)` → OK.
- `NotificationChanged`: `0x80070490` sin identidad. Para tenerlo haría falta identidad (ver 2b).
- Sirve para un futuro panel con la lista (YASB lo hace así), no para el conteo: si el usuario quita el permiso da
  `Denied` y el conteo por WNF sigue funcionando.

### 2b. Identidad con "packaging with external location" (paquete disperso)
No instalado; estimación: `AppxManifest.xml` con `uap10:AllowExternalContent`, `uap:Capability userNotificationListener`,
MSIX firmado con un certificado que la máquina confíe (autofirmado → importarlo en `LocalMachine\TrustedPeople`, con
admin; o certificado de firma de código comprado), `Add-AppxPackage -ExternalLocation` en cada instalación/actualización,
y el `.exe` con manifiesto `<msix publisher=… packageName=… applicationId=…>`. Además cambia cómo Windows ve a ZeroBar
(AUMID, virtualización de `AppData`). Costo alto para ganar solo un evento que WNF ya da. **No recomendado.**

### 3. `wpndatabase.db` (SQLite, `%LOCALAPPDATA%\Microsoft\Windows\Notifications\`)
- Modo WAL. Se abre en solo lectura con `Microsoft.Data.Sqlite` (`Mode=ReadOnly`) mientras `WpnUserService` la usa; los
  cambios se ven al instante (lee el `-wal`).
- Conteo: `SELECT count(*) FROM Notification WHERE Type = 'toast' AND ExpiryTime > @nowFileTimeUtc`. Tablas:
  `Notification` (`Id`, `HandlerId`, `Type`, `Payload`, `Tag`, `Group`, `ExpiryTime`, `ArrivalTime` en FILETIME,
  `ExpiresOnReboot`, …), `NotificationHandler` (`PrimaryId` = AUMID, `HandlerType`). **No hay columna de "visto"**.
- Aviso: `FileSystemWatcher` sobre `-wal` dio 2 eventos para 2 cambios, pero la fecha de escritura de NTFS es perezosa y
  uno pareció disparado por la propia lectura: no confiable.
- Riesgos: esquema privado (puede cambiar por build), no coincide con el centro (ver 1), y el archivo contiene el
  contenido de las notificaciones (privacidad: aunque solo contemos, abrirlo es acceder a todo). **Descartado.**

### 4. Abrir el centro
- `ms-actioncenter:` por `ShellExecute` (`Process.Start` con `UseShellExecute = true`): abre el panel de notificaciones
  y calendario (`ShellExperienceHost`, `Windows.UI.Core.CoreWindow`, toma el foco) abajo a la derecha, sobre la barra de
  ZeroBar, con la nativa oculta. Una segunda invocación lo cierra. Verificado con capturas.
- Riesgo (no verificado): si un clic en la barra le quita el foco al panel, el panel se cierra al bajar el botón y el
  URI lo vuelve a abrir en vez de cerrarlo. Probar en la implementación; si pasa, recordar si el panel estaba en primer
  plano (`GetForegroundWindow` de `ShellExperienceHost`) al bajar el botón y no relanzar. Tampoco verificado: barra
  arriba o en otro monitor (el panel probablemente sigue abajo a la derecha del monitor principal).

### 5. YASB (amnweb/yasb, `src/core/services/notifications/windows_notification.py`)
Conteo: suscripción WNF a `WNF_SHEL_NOTIFICATION_TOTAL` (Win11) con respaldo a `WNF_SHEL_NOTIFICATIONS` (Win10), leyendo
el `u32` del buffer en el callback. Lista: `UserNotificationListener` sin identidad, refrescada cuando llega el WNF (no
usa `NotificationChanged`). Abrir: `ms-actioncenter:`. No usa la base SQLite. Mismo diseño que el recomendado aquí.

## Recomendación
**Conteo por WNF `WNF_SHEL_NOTIFICATION_TOTAL`, abrir con `ms-actioncenter:`, degradar a botón sin número.**

- Platform (`Platform/Status/NotificationCount.cs`, por ejemplo) detrás de una interfaz de Core
  (`INotificationCountSource`: `int? Count`, evento `Changed`). Al iniciar: `NtQueryWnfStateData(TOTAL)`; si da
  `STATUS_SUCCESS` y 4 bytes → valor inicial y `RtlSubscribeWnfStateChangeNotification(TOTAL, stamp)`. Callback: leer el
  `uint`, ignorar si no cambió, pasar al dispatcher. Mantener vivo el delegado (o usar un puntero `[UnmanagedCallersOnly]`)
  y desuscribir al cerrar. Sin timers.
- Mostrar el total (lo que el usuario ve en el centro). Opcional, decisión de diseño pendiente: resaltar si
  `WNF_SHEL_NOTIFICATIONS` > 0 (hay nuevas sin ver), como el punto de la campana nativa.
- Clic: `Process.Start(new ProcessStartInfo("ms-actioncenter:") { UseShellExecute = true })`.
- **Degradación**: si la consulta WNF falla (`STATUS_OBJECT_NAME_NOT_FOUND` u otro), o la suscripción no da `S_OK`,
  `Count = null` → el widget queda como botón que abre el centro, sin número (sin polling). Sin dependencia de
  `Microsoft.Data.Sqlite` ni de permisos de privacidad para el conteo.
- Texto para CLAUDE.md (excepción nueva): "WNF (`NtQueryWnfStateData`, `RtlSubscribeWnfStateChangeNotification`,
  `RtlUnsubscribeWnfStateChangeNotification` de `ntdll`, no están en los metadatos de CsWin32), con `[LibraryImport]` en
  `Platform/Status/NotificationCount.cs`, solo para leer/escuchar `WNF_SHEL_NOTIFICATION_TOTAL` (verificado en 26300; si
  falla, el widget va sin número). Nunca `NtUpdateWnfStateData`."

Fragmento esencial (de la prueba):

```csharp
const ulong WNF_SHEL_NOTIFICATION_TOTAL = 0x0D83063EA3B8D035;
[LibraryImport("ntdll.dll")] static partial int NtQueryWnfStateData(ref ulong name, nint typeId, nint scope, out uint changeStamp, byte* buf, ref uint size);
[LibraryImport("ntdll.dll")] static partial int RtlSubscribeWnfStateChangeNotification(out nint sub, ulong name, uint changeStamp,
    delegate* unmanaged[Stdcall]<ulong, uint, nint, nint, byte*, uint, int> cb, nint ctx, nint typeId, uint serialization, uint flags);
[LibraryImport("ntdll.dll")] static partial int RtlUnsubscribeWnfStateChangeNotification(nint sub);
// callback(name, stamp, typeId, ctx, buffer, size): size >= 4 → count = *(uint*)buffer
```

## Confianza
- Verificado en vivo: valores y avisos WNF (alta, baja, abrir el centro), listener sin identidad (lectura sí, evento no),
  lectura de la base en uso, apertura/cierre del panel con `ms-actioncenter:` con la barra nativa oculta.
- Inferido: que TOTAL = lo que muestra el centro en todos los casos (coincidió con el recuento de grupos visibles; la
  diferencia con listener/base fue una notificación de WhatsApp ausente de la base); estabilidad de los ids WNF en otros
  builds (respaldada por YASB en 10 y 11); comportamiento con varios monitores o barra arriba; el ida y vuelta del foco
  al hacer clic con el panel abierto.
