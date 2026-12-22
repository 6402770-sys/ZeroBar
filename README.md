# ZeroBar

Un reemplazo completo de la barra de tareas de Windows 11, con bordes dinámicos (pegada, flotante, islas o dinámica) y muy personalizable. Hecho en C# / .NET 10 / WPF, con prioridad en gastar poca CPU y poca RAM. Es el hermano de [ZeroStart](https://github.com/6402770-sys/ZeroStart): el botón Zero abre ZeroStart si está instalado y, si no, el Inicio de Windows.

[English below](#english)

![La barra en modo islas: botón Zero, apps, widgets y bandeja](docs/images/bar.png)

![Configuración de ZeroBar](docs/images/settings.png)

## Features

- **Barra y modos:** bordes dinámicos propios con cuatro modos (Pegada, Flotante, Islas y Dinámica), arriba o abajo, con alto, radio de esquinas, margen, contorno y fondo (Sólido, Acrílico o Mica) configurables. Los cambios de ancho se animan.
- **Auto-ocultar:** nunca, siempre, o cuando una ventana la toca; vuelve al llevar el mouse al borde.
- **Tareas:** apps fijadas y abiertas; clic activa o minimiza, clic del medio abre otra instancia, clic derecho abre el menú, y arrastrar reordena (una abierta soltada entre las fijadas queda fijada). Un archivo arrastrado sobre un botón trae la ventana al frente, y soltado en el botón se abre con esa app.
- **Vista previa de ventanas:** al dejar el mouse sobre una app abierta aparecen miniaturas en vivo de sus ventanas; clic para traerla, × para cerrarla.
- **Widgets:** más de 30 para elegir y acomodar arrastrando en Configuración → Widgets: disco, GPU, tráfico de red, micrófono, brillo, Bluetooth, plan de energía, idioma, título y controles de ventana, escritorios virtuales, papelera, clima, Pomodoro, notas, No molestar, notificaciones, actualizaciones (Windows Update, winget, Scoop), fondos de pantalla, VS Code, lanzadores de apps, comandos propios, monitor de servidores, centro de control, menú de apagado, selector de ventanas y grupos.
- **Botón Zero:** abre ZeroStart anclado al botón, o el Inicio de Windows si ZeroStart no responde.
- **Bandeja:** íconos del área de notificación, con promoción de íconos por arrastre.
- **Reloj, volumen, red y batería:** con paneles propios (volumen y salidas de audio, Wi-Fi con lista de redes y conexión automática).
- **Multimedia:** widget con visualizer y panel de reproducción.
- **CPU/RAM:** widget opcional, con muestreo solo mientras está en la barra.
- **Configuración:** ventana propia con vista previa en vivo; todo se aplica al instante.
- **Bienvenida:** pantalla en el primer arranque.
- **Idiomas:** español e inglés.
- **Tema compartido con ZeroStart:** modo, acento y fondo en `%LOCALAPPDATA%\Zero\theme.json`; cambiarlo en una app lo cambia en la otra.

## Requisitos

Windows 11 23H2 o posterior (x64), igual que ZeroStart.

## Instalación

Descargá `ZeroBar-Setup-<versión>.exe` de [Releases](https://github.com/6402770-sys/ZeroBar/releases) y ejecutalo. Instala para tu usuario, sin pedir permisos de administrador, en `%LOCALAPPDATA%\Programs\ZeroBar`, y agrega ZeroBar al menú Inicio y a Configuración → Aplicaciones.

- **Actualizar:** ejecutá el Setup nuevo. Cierra ZeroBar (dejando la barra de Windows visible) y conserva tu configuración. Si "Iniciar con Windows" apuntaba a una copia suelta, pasa a apuntar a la instalada.
- **Desinstalar:** desde Configuración → Aplicaciones. Cierra ZeroBar, restaura la barra de Windows, quita "Iniciar con Windows" y pregunta si borrar tus datos (`%LOCALAPPDATA%\ZeroBar`).
- **Portable:** `ZeroBar-<versión>-win-x64.zip`: descomprimir y ejecutar `ZeroBar.exe`.

Para armar el instalador desde el código: `installer\build.ps1` (requiere Inno Setup 6: `winget install JRSoftware.InnoSetup`). Deja el Setup, el zip y sus `.sha256` en `dist\`.

## Volver a la barra de Windows

La barra nativa **siempre** vuelve si ZeroBar deja de correr. Si ZeroBar se cierra o se cae (incluso con `taskkill /f`), un watchdog la restaura solo. Si hace falta hacerlo a mano:

1. **Desde la barra:** clic derecho en un lugar vacío de la barra → "Restaurar la barra de Windows".
2. **Por línea de comandos:** `ZeroBar.exe --restore-taskbar`. Cierra la ZeroBar que corre y restaura la barra nativa. Con `ZeroBar.exe --restore-taskbar --deep` además reinicia el Explorador de Windows, para borrar un auto-ocultar que haya quedado guardado.
3. **Si nada responde:** Administrador de tareas (Ctrl+Shift+Esc) → Explorador de Windows → Reiniciar.

## Configuración

Clic derecho en un lugar vacío de la barra → "Configuración de ZeroBar". Tiene cuatro páginas: General, Apariencia, Widgets y Acerca de.

Los datos están en `%LOCALAPPDATA%\ZeroBar`: `settings.json` y `zerobar.log`. ZeroBar recarga `settings.json` solo cuando lo editás.

## Datos y privacidad

Todo es local. ZeroBar no tiene telemetría ni cuentas. Solo usa la red en los widgets que la necesitan, y solo si los agregás: **Clima** (consulta [Open-Meteo](https://open-meteo.com) con la ciudad que elegís), **Monitor de servidores** (prueba las direcciones que cargás), **Actualizaciones** (winget y Scoop consultan sus fuentes; Windows Update lo hace el sistema) y **Comando personalizado** (lo que haga tu comando). El panel de Wi-Fi conecta redes con el propio Windows.

## Compilar

```powershell
dotnet build ZeroBar.sln
dotnet test ZeroBar.sln
dotnet run --project src/ZeroBar.App
```

Rescate de la barra nativa:

```powershell
dotnet run --project src/ZeroBar.App -- --restore-taskbar
```

## Rendimiento

Medido con el exe publicado (Release, ReadyToRun), en reposo y con la barra visible:

| Métrica | Medido | Objetivo |
|---|---|---|
| CPU en reposo | 0,025 % de la máquina | ~0 % |
| Working set tras 30 s sin interacción | 22-30 MB | ≤ 60 MB |
| Private bytes | 84-88 MB | ≤ 90 MB |
| Arranque hasta el primer render | ~440 ms | ≤ 500 ms |

Con música sonando, el visualizer del widget de multimedia se redibuja a 20 Hz: la CPU sube a ~0,3 % y el working set crece mientras suena.

30 s después de la última interacción, ZeroBar compacta la memoria y recorta su working set (una sola vez, sin timers en reposo).

## English

ZeroBar is a complete replacement for the Windows 11 taskbar, with dynamic borders (docked, floating, islands or dynamic) and heavy customization. Built with C# / .NET 10 / WPF, focused on very low CPU and RAM use. It is the sibling of [ZeroStart](https://github.com/6402770-sys/ZeroStart): the Zero button opens ZeroStart if installed, otherwise the Windows Start menu.

- **Features:** four border modes (docked, floating, islands, dynamic), auto-hide, pinned and open apps with live window previews on hover, dragging files onto app buttons, the Zero button for ZeroStart, tray, and 30+ widgets you drag into place (clock, volume, Wi-Fi, media, CPU/RAM, disk, GPU, weather, Pomodoro, notes, notifications, updates, wallpapers, VS Code, app launchers, custom commands, server monitor, control center, groups and more).
- **Install:** run `ZeroBar-Setup-<version>.exe` from Releases (per user, no admin, in `%LOCALAPPDATA%\Programs\ZeroBar`). Run a newer Setup to update; uninstalling restores the Windows taskbar and asks whether to delete your data. A portable zip is also available. Build the installer with `installer\build.ps1` (Inno Setup 6). Windows 11 23H2+ x64.
- **Getting the Windows taskbar back:** it returns on its own if ZeroBar closes or crashes (watchdog). Manually: right-click an empty spot on the bar → "Restore the Windows taskbar"; or run `ZeroBar.App.exe --restore-taskbar` (add `--deep` to also restart Explorer); if nothing responds, Task Manager → Windows Explorer → Restart.
- **Settings:** right-click an empty spot on the bar → ZeroBar settings (General, Appearance, Widgets, About). Data lives in `%LOCALAPPDATA%\ZeroBar` (`settings.json`, `zerobar.log`) and reloads when edited. The theme is shared with ZeroStart via `%LOCALAPPDATA%\Zero\theme.json`.
- **Privacy:** everything stays local; no telemetry, no accounts. Only the widgets that need it use the network, and only if you add them: Weather (Open-Meteo, with the city you pick), Server monitor (the addresses you enter), Updates (winget and Scoop sources) and Custom command (whatever your command does).

## Licencia / License

[MIT](LICENSE)

Usa [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache-2.0) / Uses ManagedShell (Apache-2.0).
