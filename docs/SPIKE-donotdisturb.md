# Spike T15d3: "No molestar" en Windows 11 26300

Fecha: 2026-12-07. Máquina: Windows 11 Pro 26300, usuario estándar sin elevar, proceso **sin empaquetar** (.NET 10,
`net10.0-windows10.0.26100.0`, MTA). Prueba descartable fuera del repo (consola C#). ZeroBar estaba corriendo, así que la
barra nativa estaba oculta y **no se pudo mirar la campana**; el reflejo en la UI se verificó leyendo por UI Automation
(solo lectura, sin clics) el interruptor `SystemSettings_Notifications_QuietHours_MuteNotification_Enabled_ToggleSwitch`
de `ms-settings:notifications` con la ventana abierta.

## Resumen
- "No molestar" de Win11 es el **perfil de horas tranquilas** de siempre: apagado = `Microsoft.QuietHoursProfile.Unrestricted`,
  encendido = `PriorityOnly` (lo que pone el interruptor de Win11) o `AlarmsOnly` (Configuración también lo muestra encendido).
- **Leer y escuchar cambios: API pública y documentada.** `ToastNotificationManager.GetDefault().NotificationMode` +
  evento `NotificationModeChanged` (`ToastNotificationManagerForUser`, Win10 2004+). Funciona sin identidad de paquete;
  el evento llega ~10–20 ms después del cambio. Sin polling.
- **Cambiarlo: solo por COM no documentado**, `IQuietHoursSettings` del servicio `WpnUserService` (el mismo que usa
  Configuración). Verificado en vivo: Configuración se actualiza al instante, el evento público dispara, se persiste.
  Sin permisos de administrador.
- WNF: lectura y aviso funcionan, pero escribir **solo falsea el valor publicado** (no cambia el estado real). CloudStore:
  es donde se persiste, pero escribirlo **no se aplica en vivo**. FocusSessionManager: leer sí; iniciar/detener exige un
  token de Limited Access Feature.

## Pruebas en vivo
Estado inicial: `Unrestricted`, WNF `00000000`, `NotificationMode = Unrestricted`. Cada cambio se revirtió enseguida y se
verificó el estado final (los tres valores de nuevo en `Unrestricted`/`0`, interruptor de Configuración en Off).

| Prueba | WNF | COM `get_UserSelectedProfile` | `NotificationMode` | Configuración |
|---|---|---|---|---|
| COM `put_UserSelectedProfile(PriorityOnly)` | `01000000` (aviso al instante) | PriorityOnly | PriorityOnly + evento | **On** |
| COM `put(Unrestricted)` | `00000000` | Unrestricted | Unrestricted + evento | **Off** (actualizado en vivo, sin reabrir) |
| COM `put(AlarmsOnly)` | `02000000` | AlarmsOnly | AlarmsOnly | **On** |
| `NtUpdateWnfStateData(…, 1)` | `01000000` (aceptado, sin admin) | Unrestricted | Unrestricted | Off — **no se aplica**; el WNF queda falso (nadie lo corrige) hasta escribir `0` |
| Escribir el blob de CloudStore con `PriorityOnly` | sin cambio | Unrestricted | Unrestricted | Off — **no se aplica** (blob restaurado byte a byte) |
| `FocusSessionManager.TryStartFocusSession` / `DeactivateFocus` | — | — | — | `E_ACCESSDENIED`: "Feature com.microsoft.windows.focussessionmanager.1 is not available" |

Residuo de las pruebas (mismo que dejaría usar el interruptor de Configuración): el blob de CloudStore
`…quiethourssettings` pasó de vacío (default) a `Unrestricted` explícito, y apareció la clave
`CloudStore\SystemMetaData\DefaultAccount\RetrySave\{1b3b11a6-…}$windows.data.donotdisturb.quiethourssettings`
(reintento de sincronización). El estado efectivo es el mismo que antes.

## Candidatos

### 1. `ToastNotificationManagerForUser` (WinRT, documentado) — lectura y aviso
- `Windows.UI.Notifications.ToastNotificationManager.GetDefault()` → `NotificationMode` (`ToastNotificationMode`:
  `Unrestricted`, `PriorityOnly`, `AlarmsOnly`) y `NotificationModeChanged` (`TypedEventHandler<ToastNotificationManagerForUser, object>`).
- Lectura: sí. Aviso: sí (sin polling). Escritura: no existe.
- Riesgos: ninguno de plataforma (API pública de `UniversalApiContract`). El evento llega en un hilo del pool: pasar al
  dispatcher. No verificado: si sobrevive a un reinicio de `WpnUserService`; si `NotificationMode` refleja también las
  reglas automáticas (pantalla completa, juego, duplicar pantalla) — probablemente sí ("modo efectivo"), ver §Riesgos.

### 2. `IQuietHoursSettings` (COM no documentado) — escritura
- `CLSID_QuietHoursSettings` `{F53321FA-34F8-4B7F-B9A3-361877CB94CF}`, servidor local (`AppID {AB7BDC53-…}`,
  `LocalService = WpnUserService`), `CLSCTX_LOCAL_SERVER`.
- `IQuietHoursSettings` `{6BFF4732-81EC-4FFB-AE67-B6C1BC29631F}` (registrada con proxy en `HKCR\Interface`). Posiciones
  en la tabla virtual verificadas en 26300:
  - 3: `HRESULT get_UserSelectedProfile([out] LPWSTR* profileId)` (liberar con `CoTaskMemFree`)
  - 4: `HRESULT put_UserSelectedProfile([in] LPCWSTR profileId)`
- Ids: `Microsoft.QuietHoursProfile.Unrestricted` / `.PriorityOnly` / `.AlarmsOnly`.
- Lectura: sí. Aviso: no (usar el 1). Escritura: **sí, aplicada en vivo** (Configuración, `NotificationMode`, WNF y
  CloudStore cambian juntos).
- Riesgos: no documentado (según herramientas de terceros existe desde Win10 1803 con el mismo IID y posiciones; aquí
  solo se verificó 26300, y nada garantiza el futuro); llamada entre procesos (puede tardar o colgarse si el servicio está
  ocupado); no se ve cómo interactúa con una regla automática activa.

### 3. WNF `WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED` (`0x0D83063EA3BF1C75`)
- Datos: `DWORD` 0 = Unrestricted, 1 = PriorityOnly, 2 = AlarmsOnly. `NtQueryWnfStateData` y
  `RtlSubscribeWnfStateChangeNotification` funcionan (aviso al instante).
- Escritura: `NtUpdateWnfStateData` **lo acepta sin admin pero solo cambia el valor publicado**; el estado real no
  cambia y el valor falso queda hasta que algo lo vuelva a publicar. Peligroso: otros consumidores podrían creerlo.
- Riesgos: API nativa no documentada de `ntdll`, no está en los metadatos de CsWin32 (haría falta `DllImport`/`LibraryImport`
  a mano). Sin ventaja sobre el 1. **Descartado.**
- Barrido de los ~1430 nombres WNF conocidos antes/después: no hay otro específico de "No molestar" (cambiaron este y
  algunos contadores sin relación aparente).

### 4. CloudStore
- `HKCU\…\CloudStore\Store\DefaultAccount\Current\{1b3b11a6-bab2-4fbc-a740-86802378c5a8}$windows.data.donotdisturb.quiethourssettings\windows.data.donotdisturb.quiethourssettings`,
  valor `Data`: cabecera `43 42 01 00` + marca de tiempo + el id del perfil en UTF-16 (`…d2 14 28` + cadena + `ca 28 00 00 00 00 00`).
  Vacío (`43 42 01 00 0a 02 01 00 2a 2a 00 00 00`) = default (Unrestricted). No existe la clave
  `windows.data.notifications.quiethourssettings` en este build.
- Lectura: sí (parseando un formato propio). Aviso: `RegNotifyChangeKeyValue` serviría, pero se escribe después del
  cambio y con más ruido. Escritura: **no se aplica en vivo** (el servicio no relee). **Descartado.**

### 5. `Windows.UI.Shell.FocusSessionManager`
- `IsSupported = true`, `GetDefault().IsFocusActive` e `IsFocusActiveChanged` funcionan sin token. `TryStartFocusSession`
  y `DeactivateFocus` fallan con `E_ACCESSDENIED` (Limited Access Feature `com.microsoft.windows.focussessionmanager.1`,
  token de Microsoft). Además es "sesión de concentración" (temporizador), no el interruptor de "No molestar".
  **No sirve para escribir.** Podría mostrarse aparte si algún día se quiere un widget de concentración.

### 6. Abrir Configuración
- `ms-settings:notifications` abre la página con el interruptor "No molestar" arriba. Siempre funciona. Es la degradación.
  (El centro de notificaciones solo se abre con Win+N = `SendInput`: no.)

## Recomendación
**Leer con la API pública, escribir con `IQuietHoursSettings`, degradar a solo lectura + abrir Configuración.**

- **Estado y cambios** (Platform, sin excepción a CsWin32: es WinRT, como `BluetoothWatcher`):
  `ToastNotificationManager.GetDefault()`, leer `NotificationMode` al iniciar y suscribirse a `NotificationModeChanged`
  (marshalear al dispatcher). Encendido = `!= Unrestricted`. Si `GetDefault()` falla, el widget no se muestra.
- **Alternar** (cuarta excepción de CLAUDE.md, mismo patrón que `PolicyConfig`): `CoCreateInstance` de CsWin32 con
  `CLSCTX_LOCAL_SERVER` y llamada por la tabla virtual (posiciones 3 y 4). Correr en un hilo propio con plazo (como
  `VirtualDesktopManager.CallTimeout`); no en el hilo de UI. Encender = `PriorityOnly` (lo que hace Win11); apagar =
  `Unrestricted`.
- **Prueba y degradación** (sin tabla por build mientras se conozca una sola distribución):
  al primer uso, `CoCreateInstance` + `get_UserSelectedProfile`; es válida si da `S_OK` y una cadena que empieza con
  `Microsoft.QuietHoursProfile.`. Si falla (`REGDB_E_CLASSNOTREG`, `E_NOINTERFACE`, `RPC_E_*`, plazo vencido, cadena
  rara) → **solo lectura**: el clic abre `ms-settings:notifications`. Tras cada `put`, confirmar con el evento público
  (o `NotificationMode`) dentro del plazo; si no llega, pasar a solo lectura y abrir Configuración.
- Texto para CLAUDE.md (excepción nueva): "`IQuietHoursSettings` (perfil de 'No molestar'), igual que `IPolicyConfig`,
  en `Platform/Status/QuietHours.cs` (verificada en 26300; si la prueba falla, solo lectura y abrir Configuración)."

Fragmento esencial (de la prueba; en el repo, `CoCreateInstance`/`CoTaskMemFree` salen de CsWin32):

```csharp
Guid clsid = new("F53321FA-34F8-4B7F-B9A3-361877CB94CF"), iid = new("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F");
CoCreateInstance(ref clsid, 0, CLSCTX_LOCAL_SERVER, ref iid, out IntPtr p);
var get = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(void***)p)[3];   // get_UserSelectedProfile
var put = (delegate* unmanaged[Stdcall]<IntPtr, char*, int>)(*(void***)p)[4];     // put_UserSelectedProfile
fixed (char* id = "Microsoft.QuietHoursProfile.PriorityOnly") hr = put(p, id);
// Lectura/aviso: ToastNotificationManager.GetDefault().NotificationMode / .NotificationModeChanged
```

## Riesgos
- **Reglas automáticas** ("Activar No molestar automáticamente": horario, pantalla completa, juego, duplicar pantalla):
  no probadas. Probable: `NotificationMode`/WNF dan el modo **efectivo** y `UserSelectedProfile` el elegido a mano; con
  una regla activa el widget mostraría encendido y apagarlo con `put(Unrestricted)` podría no apagarlo. Verificar en
  la implementación (p. ej. con un juego en pantalla completa) y, si pasa, mostrar el estado efectivo sin prometer el apagado.
- No verificado: la campana de la barra nativa (oculta por ZeroBar durante el spike) ni el centro de notificaciones;
  sí Configuración en vivo y el modo de las notificaciones del sistema.
- `IQuietHoursSettings` es interna: un build futuro puede cambiar IID o posiciones; la prueba de lectura detecta un IID
  distinto, pero no un intercambio de posiciones 3/4 que mantenga firmas compatibles (poco probable: firmas distintas).
