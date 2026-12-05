# Spike T2b: técnica de render de las superficies de la barra

Fecha: 2026-12-05 · Windows 11 Pro 26300 · un monitor 2560×1440 a 100 %, 179 Hz (RTX 5080) · .NET 10, WPF.
Prototipo: `spikes/BorderRenderProbe/` (fuera de `ZeroBar.sln`). Barra de 44 px con 3 islas (izquierda 220 px,
centro 280↔520 px, derecha 260 px) 60 px por encima del borde inferior, sobre una ventana de fondo propia (clara,
oscura o a rayas con texto de colores). Sin AppBar, sin tocar la barra nativa, sin teclas; todas las ventanas
`WS_EX_NOACTIVATE`. Capturas por código (`BitBlt` de la pantalla con `CAPTUREBLT`).

## Resumen
- **Elegida: (d) híbrida "a2 + c2"**. Una ventana WPF **no layered** del ancho del monitor con el marco de DWM
  extendido a todo el cliente (fondo transparente, alfa respetado por DWM) dibuja contorno, contenido y, en `Solid`,
  el relleno con `Border.CornerRadius` (antialiasing en cualquier radio). Una **región de ventana** (unión de las
  superficies, redondeada 1 px hacia afuera) deja pasar los clics fuera de las islas. Para `Acrylic`/`Mica` se suma
  **una ventana de composición detrás** (dueña de la de WPF) con `Windows.UI.Composition`: por superficie, clip
  geométrico redondeado + `HostBackdropBrush` (acrílico) o `BlurredWallpaperBackdropBrush` (Mica) + tinte.
- **Descartadas**: (a) layered: igual de buena para `Solid`, pero no admite blur y la composición detrás complica el
  hit-test (ver §Por qué). (b) una ventana por isla: la animación de ancho mueve/redimensiona ventanas cuadro a
  cuadro: ~2 cuadros > 25 ms por animación, contenido que salta, 3× CPU; (b1) solo radio 4 u 8; (b2) bordes sin
  antialiasing; los backdrops de sistema (`DWMWA_SYSTEMBACKDROP_TYPE`) se ven sólidos en ventanas que nunca se
  activan. (c) composición en la **misma** ventana que WPF: los visuales tapan el contenido de WPF.
- CPU en reposo: ~1 M ciclos/s (≈ 0,02 % de un núcleo) en todas las técnicas; la técnica no cambia el reposo.
  Animación: ventana única 1,5–1,8 % de un núcleo mientras anima (15 animaciones en 30 s), ventanas por isla 4,3–4,9 %.

## Técnicas probadas (`BorderRenderProbe.exe <técnica>`)
| Id | Qué es |
|---|---|
| `a` | Una ventana WPF `AllowsTransparency=true` (layered), islas = `Border` con radio y relleno `#1C1E24` 92 %. |
| `a2` | Una ventana WPF no layered: `HwndSource.CompositionTarget.BackgroundColor = Transparent` + `DwmExtendFrameIntoClientArea(-1)`, `DWMWA_WINDOW_CORNER_PREFERENCE = DONOTROUND`, `DWMWA_BORDER_COLOR = NONE`; mismas `Border`; `SetWindowRgn` = unión de rects de las islas. |
| `b1-*` | Una ventana no layered por isla (con glass), forma por `DWMWA_WINDOW_CORNER_PREFERENCE` (`ROUNDSMALL` = 4 px, `ROUND` = 8 px). |
| `b2-*` | Igual, forma por `SetWindowRgn(CreateRoundRectRgn)` con radio propio. |
| `*-solid` / `-sys` / `-mica` / `-accent` | Relleno WPF 92 % / `DWMWA_SYSTEMBACKDROP_TYPE` 3 (acrílico) / 2 (Mica) / `SetWindowCompositionAttribute` `ACCENT_ENABLE_ACRYLICBLURBEHIND` (tinte ABGR `0x99241E1C`). `-fa`: truco `WM_NCACTIVATE(TRUE)` (ver abajo). |
| `c-*` | `a2` + `DesktopWindowTarget` (Windows.UI.Composition) en la **misma** ventana. No sirve (ver abajo). |
| `c2-host` / `c2-mica` / `c2-solid` | Ventana de composición detrás (dueña) + ventana WPF `a2` delante (solo contorno y contenido). Por isla: `ContainerVisual` con `CompositionGeometricClip(CompositionRoundedRectangleGeometry)`, hijo `HostBackdropBrush` / `TryCreateBlurredWallpaperBackdropBrush()` / nada, + tinte. |

## Comparación
Medido con `--measure`: recortes de esquina a radio 4/12/24 sobre fondo claro y oscuro, franjas sobre los tres
fondos, `WindowFromPoint`, 60 s de reposo y 30 s alternando el ancho de la isla central cada 2 s (150 ms ease-out).
Corridas una a la vez (`run-all.sh`); datos en `spikes/BorderRenderProbe/results/*.json`.

| Técnica | AA r4/r12/r24 ¹ | Blur real | Anim ciclos/s (% de un núcleo) ² | Cuadros > 25 ms / máx ³ | Private / WS MB ⁴ | Clic en hueco / esquina ⁵ | Complejidad |
|---|---|---|---|---|---|---|---|
| a | 5/18/40 sí | no | 70 M (1,49 %) | 1 / 25 ms | 63 / 113 | pasa / pasa | baja |
| a2 | 5/18/40 sí | no | 76 M (1,62 %) | 0 / 24 ms | 59 / 107 | pasa / barra (pasa con región redondeada ⁶) | baja |
| b1-solid | sí, pero solo 4 u 8 px | no | 206 M (4,39 %) | 28 / 50 ms | 58 / 102 | pasa / barra | media |
| b1-accent | ídem | **sí** | 209 M (4,45 %) | 30 / 49 ms | 62 / 107 | pasa / barra | media, API no documentada |
| b1-sys-fa | ídem | **sí** (solo con el truco) | 220 M (4,69 %) | 29 / 51 ms | 59 / 102 | pasa / barra | media, truco |
| b1-mica-fa | ídem | Mica (solo con el truco) | 202 M (4,30 %) | 29 / 50 ms | 60 / 104 | pasa / barra | media, truco |
| b2-solid | **no** (0–5 px intermedios, escalera) | no | 229 M (4,87 %) | 28 / 56 ms | 62 / 106 | pasa / pasa | media |
| b2-accent | **no** | sí | 228 M (4,85 %) | 29 / 56 ms | 58 / 102 | pasa / pasa | media |
| b2-sys-fa | **no** | sí | 228 M (4,85 %) | 28 / 59 ms | 60 / 102 | pasa / pasa | media |
| c2-host | 4/17/34 sí | **sí** | 84 M (1,80 %) | 2 / 26 ms | 61 / 113 | pasa / barra (pasa con región redondeada ⁶) | alta |
| c2-mica | 4/17/36 sí | Mica (fondo de pantalla) | 75 M (1,61 %) | 1 / 25 ms | 67 / 120 | pasa / barra | alta |
| c2-solid | 5/17/34 sí | no | 79 M (1,68 %) | 1 / 26 ms | 64 / 116 | pasa / barra | alta |

1. Píxeles intermedios (ni fondo ni relleno) en el cuadrado de la esquina sobre fondo claro. Un cuarto de círculo
   bien antialiasado da ≈ π·r/2 (6/19/38). En `b1` el radio real es 4/8/8 (no hay radio propio). Sobre oscuro el
   contraste fondo/relleno es < 10 niveles y el número no sirve; ver los recortes.
2. Ciclos del proceso por segundo (`QueryProcessCycleTime`) en 30 s con 15 animaciones; % sobre 4,69 GHz.
   `TotalProcessorTime`: a 375 ms, a2 547 ms, c2 390–500 ms, b 1,2–1,5 s en los 30 s.
3. Intervalos entre cuadros de WPF (`CompositionTarget.Rendering`, `RenderingTime`) durante cada animación; WPF
   renderiza a ~110 fps aquí. En `b` hay ~14 cuadros por animación contra ~27 en la ventana única. Las
   animaciones de composición (c2) corren en DWM y no se miden así; el número de c2 es el del contorno WPF.
4. Después del reposo, sin trim del working set (el trim de los 30 s lo baja mucho, ver T2a). c2 suma 2–5 MB
   privados y ~25 ms al primer render (`DispatcherQueueController` + `Compositor`: 45–52 ms contra 20–25 ms).
5. `WindowFromPoint` en el hueco entre islas y en el píxel (1,1) de la esquina, fuera de la curva. El margen
   transparente de arriba pasa en todas.
6. `PROBE_RGN_ROUND=1`: región `CreateRoundRectRgn` 1 px más grande que la isla y radio + 1. El antialiasing no se
   corta (5/18/39) y el clic en la esquina pasa al fondo (a2 y c2-host).

### CPU en reposo
El reposo no depende de la técnica. Segunda pasada en tramos de 10 s (`run-idle2.sh`, `*-r2.json`): el piso es
0,7–1,1 M ciclos/s (≈ 0,02 % de un núcleo) en a, a2, b1, b2, c2-host, c2-solid y c2-mica, con picos sueltos de 3–180 M
en algún tramo de cualquier técnica (JIT en segundo plano/GC del proceso de prueba, no render). La primera pasada
de 60 s dio 0,6–40 M según cuándo cayó el pico. Ninguna técnica dibuja en reposo.

### Costo en DWM
`dwm-cost.ps1`: contadores `\Proceso(dwm)\% de tiempo de procesador` y `\GPU Engine(pid_*_engtype_3D)` promediados
20 s, con la técnica quieta (`idle`) y animando cada 2 s (`anim`). Datos en `results/dwm-cost.csv`. La máquina tenía
otras apps abiertas: en "quieto" DWM marcó 0–4 % según lo que pasara en pantalla, así que solo valen diferencias grandes.

| Técnica | DWM CPU quieto / anim (% de un núcleo) | GPU 3D de DWM quieto / anim (%) |
|---|---|---|
| a | 0 / 1,5 | 0 / 0,8 |
| a2 | 0,8 / 1,3 | 1,9 / 2,3 |
| b1-solid | 1,2 / 1,2 | 1,7 / 0,4 |
| b1-accent | 0 / 2,3 | 0 / 0,9 |
| b1-sys (fa) | 1,6 / 2,7 | 1,7 / 2,7 |
| b2-accent | 1,9 / 4,1 | 1,2 / 1,1 |
| c2-host | 2,4 / 3,9 | 0,6 / 4,8 |
| c2-solid | 2,9 / 5,9 | 2,8 / 2,8 |
| c2-mica | 4,3 / 3,7 | 1,7 / 1,2 |

Lectura: con la barra quieta DWM no trabaja por ella (la línea base sin probe dio 0/0 y `a`/`b1-accent` quietos
también 0). Animando sin parar, todas quedan en el mismo rango de ruido (1–6 % CPU, ≤ 5 % GPU); el blur se hace en
GPU dentro de DWM, nada de blur por software en nuestro proceso (GPU del probe ≤ 0,3 %). Una animación real dura 150 ms.

### Antialiasing y fondos claro/oscuro
- Recortes ×6 (fila de arriba fondo claro, abajo oscuro; columnas r 4/12/24): `spikes/BorderRenderProbe/shots/<técnica>_corners.png`
  (`a_`, `a2_`, `a2-rgnround_`, `b1-solid_`, `b1-accent_`, `b2-solid_`, `b2-accent_`, `c2-host_`, `c2-mica_`, …).
  `b2-*_corners.png` muestra la escalera de la región; `b1-*` muestra además la sombra de DWM sobre fondo claro.
- Franjas a radio 12 con contorno: `shots/<técnica>_strip_light.png`, `_strip_dark.png`, `_strip_stripes.png`.
  Con tinte del 60 % (c2-host) sobre fondo blanco la isla queda gris medio y el texto blanco pierde contraste: el
  tinte/opacidad del acrílico tiene que seguir el tema (claro/oscuro), no es un valor fijo.
- Vista de la barra completa sobre rayas: `shots/<técnica>_hold.png`.

### Animación (capturas durante el movimiento)
`--midshots`: franja de la isla central a t = 0/30/60/90/120/200 ms al crecer y al achicar.
- `shots/a2_midanim.png`: limpio, contorno y relleno juntos.
- `shots/b1-accent_midanim.png`: el contenido WPF salta de lado y queda un borde viejo un cuadro (la ventana se mueve
  antes de que WPF vuelva a pintar). Es el defecto propio de mover ventanas por cuadro.
- `shots/c2-host_midanim.png`: el backdrop (animación de composición, en DWM) va 1–2 cuadros por delante del
  contorno WPF.
- `shots/c2-host-follow_midanim.png` (`PROBE_COMP_FOLLOW=1`): copiar a la composición los valores animados de WPF en
  cada `CompositionTarget.Rendering` **no** lo arregla (WPF presenta desde su hilo de render 1–2 cuadros después
  del commit de composición).
- `shots/c2-host-compstroke_midanim.png` (`PROBE_COMP_STROKE=1`): con el contorno también en composición
  (`ShapeVisual` + `CompositionSpriteShape` sobre la misma `CompositionRoundedRectangleGeometry`, grosor 2 y el clip
  deja 1 px adentro), backdrop y contorno se mueven juntos y queda limpio. El contenido WPF de la isla central no se
  mueve (crece hacia los dos lados), así que el desfase no se ve.

## Hallazgos que deciden
- **Backdrops de sistema en ventanas que nunca se activan**: `DWMWA_SYSTEMBACKDROP_TYPE` acrílico y Mica pintan el
  color sólido de "inactiva" (`shots/b1-sys_hold.png`, `shots/b1-mica_hold.png`). Con el truco de responder
  `WM_NCACTIVATE` siempre con `DefWindowProc(..., TRUE)` y mandarlo al crear, DWM pinta el backdrop activo
  (`b1-sys-fa_hold.png`, `b1-mica-fa_hold.png`). Funciona, pero depende de un comportamiento no documentado y solo da
  radio 4/8 (b1) o bordes serruchados (b2).
- `SetWindowCompositionAttribute` + `ACCENT_ENABLE_ACRYLICBLURBEHIND` da blur sin truco (`b1-accent_hold.png`), pero
  es API no documentada y sigue atada a la forma de la ventana.
- **Composición en la misma ventana que WPF no sirve**: con `CreateDesktopWindowTarget(hwnd, isTopmost: false)` y
  también con `true`, los visuales quedan **encima** del contenido de WPF (`shots/c-solid_hold.png`,
  `c-solid-tm_hold.png`: el relleno del 92 % tapa cuadrados y texto). WPF presenta su superficie de D3D por debajo del
  árbol de composición. Por eso c2 usa otra ventana detrás.
- **`HostBackdropBrush` en Win32 necesita `ACCENT_ENABLE_HOSTBACKDROP` (5)** en la ventana de composición; sin eso
  pinta negro (`shots/c2-hostna_hold.png`). Es el mismo `SetWindowCompositionAttribute` no documentado (lo usan
  Windows Terminal y otros), pero solo como interruptor: la forma y el radio los da el clip de composición.
- `Compositor.TryCreateBlurredWallpaperBackdropBrush()` (Windows 11) da Mica real sin activar la ventana
  (`c2-mica_hold.png`).
- `DWMWA_WINDOW_CORNER_PREFERENCE` en ventanas popup sí redondea (con antialiasing) y DWM agrega sombra.

## Técnica elegida para T5 (exacto)
**Estructura de ventanas**
1. `BarWindow` (WPF, `AllowsTransparency = false`, `WindowStyle.None`, `ShowInTaskbar = false`, `Topmost`,
   `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`). En `SourceInitialized`: `CompositionTarget.BackgroundColor = Transparent`,
   `DwmExtendFrameIntoClientArea(-1)`, `DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_DONOTROUND`,
   `DWMWA_BORDER_COLOR = DWMWA_COLOR_NONE` (todo por CsWin32). Rect = ancho del monitor × (alto + márgenes que
   correspondan); **no cambia al animar**, solo con alto, margen, modo, posición o monitor.
2. Dentro, un `Canvas` con una `SurfaceView` por superficie de `BarGeometry` (`Border` con `CornerRadius`, contorno
   0–2 px, y en `Solid` el relleno con la opacidad elegida). El contenido de cada zona va dentro de su superficie.
3. **Región** = unión de los rects de las superficies, cada uno `CreateRoundRectRgn` 1 px hacia afuera con radio + 1
   (rect simple en `Docked`). Se actualiza al cambiar la geometría; durante una animación, al empezar si la superficie
   crece y al terminar si se achica. Fuera de las islas los clics van a la ventana de abajo.
4. Solo con `Acrylic`/`Mica`: `BackdropWindow` (no layered, mismo rect y misma región, glass, sin contenido WPF),
   **dueña** de `BarWindow` (`BarWindow.Owner = backdrop`, así queda siempre justo debajo en el orden Z). En ella:
   `CreateDispatcherQueueController` (una vez por hilo de UI), `Compositor`, `ICompositorDesktopInterop.CreateDesktopWindowTarget`,
   `ACCENT_ENABLE_HOSTBACKDROP` y por superficie un `ContainerVisual` (Offset/Size de la superficie) con
   `CompositionGeometricClip` de una `CompositionRoundedRectangleGeometry` (radio del ajuste, `Size` atada al
   contenedor por `ExpressionAnimation`), hijos con `RelativeSizeAdjustment = 1`: backdrop + `SpriteVisual` de tinte
   (color del tema, opacidad del ajuste). La `BackdropWindow` se crea al elegir Acrylic/Mica y se destruye al volver a Solid.

**Modos de borde → superficies** (todas en la misma `BarWindow`)
| Modo | Superficies | Radio / margen |
|---|---|---|
| Docked | 1, toda la ventana (ventana = alto, sin márgenes) | radio 0, región = rect de la ventana |
| Floating | 1, ancho completo menos márgenes laterales | radio y márgenes del ajuste |
| Islands | 1 por zona no vacía (Left/Center/Right), ancho = contenido | ídem, separación entre islas del ajuste |
| Dynamic | 1 centrada, ancho = contenido | ídem |
Arriba/abajo solo cambia la posición de la ventana y el lado del margen (lo calcula `BarGeometry`).

**Fondos**
| Fondo | Cómo |
|---|---|
| Solid | `Border.Background` = color del tema × opacidad 40–100 %. Sin `BackdropWindow`. |
| Acrylic | `BackdropWindow` + `HostBackdropBrush` + tinte (opacidad del ajuste). `BarWindow` sin relleno. |
| Mica | `BackdropWindow` + `TryCreateBlurredWallpaperBackdropBrush()` + tinte. Si devuelve `null`, caer a Solid. |
Contorno: en WPF (`Border.BorderBrush`) con `Solid`; en composición (`CompositionSpriteShape` con `StrokeBrush`
sobre la misma geometría) con `Acrylic`/`Mica`, para que se mueva junto con el backdrop.

**Animación de ancho (Islands/Dynamic)**
- WPF: `DoubleAnimation` de 150 ms con `CubicEase` EaseOut (el `Motion` de ZeroStart) sobre `Width` y
  `Canvas.Left` de la `SurfaceView`, desde el ancho anterior. Nada de `SetWindowPos` por cuadro.
- Composición (Acrylic/Mica): `Vector3KeyFrameAnimation` en `Offset` y `Vector2KeyFrameAnimation` en `Size` del
  `ContainerVisual`, 150 ms, `CubicBezierEasingFunction((0.33, 1), (0.68, 1))`, lanzadas en el mismo momento que la de
  WPF. Corren en DWM, sin costo en el hilo de UI. El **contorno va en composición** en estos fondos (ver
  §Animación); WPF dibuja el contorno solo en `Solid`. El contenido no se anima: queda anclado (centro en
  Dynamic/isla central, borde fijo en las islas izquierda/derecha), así que no se nota que WPF va 1–2 cuadros atrás.
- Con "Efectos de animación" de Windows apagados (`SPI_GETCLIENTAREAANIMATION`), duración 0.
- La región se actualiza al empezar (crece) o al terminar (se achica), no por cuadro.

**AppBar**
- El AppBar se registra sobre `BarWindow` (la `BackdropWindow` es solo visual y la sigue).
- Con "Reservar el margen = sí", rect reservado = rect de `BarWindow`: encaja en `ManagedShell.AppBarWindow`
  (subclase con `AllowsTransparency = false` y el glass de arriba; T2a ya vio que no fuerza layered).
- Con "Reservar el margen = no", el rect reservado (solo el alto) es menor que la ventana (alto + márgenes), y
  `AppBarWindow` fuerza ventana = reservado (`GetDesiredRect`/`SetWindowPosition` no son virtuales). **Recomendación:
  registro AppBar propio** en Platform con CsWin32 (`ABM_NEW/QUERYPOS/SETPOS/REMOVE/ACTIVATE/WINDOWPOSCHANGED`,
  callback `ABN_POSCHANGED/FULLSCREENAPP/STATECHANGE`), con rect reservado y rect de ventana separados, ambos de
  `BarGeometry`. También simplifica `WhenTouched`. La `BackdropWindow` se mueve en el mismo `WM_WINDOWPOSCHANGED`
  de `BarWindow` (`SetWindowPos` sin activar).

## Por qué no (a) para Solid
Para `Solid` solo, (a) y (a2) empatan en AA, reposo y animación, y (a) hace el hit-test por píxel sin región. Se elige
a2 porque: (1) es la misma ventana que se usa encima de la composición en Acrylic/Mica, sin dos caminos de render;
(2) con (a) delante de la `BackdropWindow`, el interior de la isla sin relleno (alfa 0) dejaría pasar el clic a la
ventana de atrás y habría que meter un relleno de alfa 1; (3) las ventanas layered de WPF copian la superficie de
GPU a memoria en cada cuadro (`UpdateLayeredWindow`) y no tienen aceleración en RDP; con 2560×60 px no se notó, pero
crece con el alto y con multi-monitor.

## Riesgos
- **APIs no documentadas**: `SetWindowCompositionAttribute(ACCENT_ENABLE_HOSTBACKDROP)` es necesario para el acrílico de
  c2. Si una build futura lo rompe, Acrylic se ve negro: detectar al aplicar (no hay forma de leerlo; tener la opción
  de caer a Solid en Configuración) y probar en cada build de Insider.
- **Sincronía composición/WPF** en la animación: el contenido WPF va 1–2 cuadros detrás del backdrop. Resuelto para
  el contorno (va en composición); si T5 animara contenido pegado al borde que se mueve, se vería.
- **Dos ventanas en Acrylic/Mica**: orden Z (resuelto con dueño), mover juntas, DPI por monitor y cambio de monitor
  en las dos, auto-ocultar ocultando las dos. Más código en T5 que solo a2.
- **Región**: cada cambio de geometría hace `SetWindowRgn` (barato, no por cuadro). En la esquina queda ≤ 1 px que
  atrapa clics fuera de la curva.
- **Tinte**: con 60 % de tinte sobre fondo blanco el texto blanco pierde contraste; el tinte debe venir del tema.
- **Medición de DWM**: `OpenProcess` sobre `dwm.exe` está denegado sin elevar; el costo de DWM se midió con contadores
  de rendimiento (ruidosos, la máquina tenía otras apps). Las animaciones de composición no tienen contador de
  cuadros perdidos propio.
- Solo se probó un monitor a 100 %; DPI ≠ 100 % y multi-monitor quedan para T5.
- RoundedTB y TranslucentTB estaban corriendo (no se tocaron); no afectan a ventanas propias.

## Cómo reproducir
`dotnet build -c Release` en `spikes/BorderRenderProbe/`, después `sh run-all.sh` (≈ 20 min, una técnica a la vez),
`sh run-idle2.sh`, `powershell -File dwm-cost.ps1`, `BorderRenderProbe.exe <técnica> --midshots` y
`powershell -File summarize.ps1` para la tabla. `--hold N` muestra N s y guarda la franja; `--animate` o
`PROBE_ANIMATE=1` anima cada 2 s; `PROBE_FORCEACTIVE=1`, `PROBE_RGN_ROUND=1`, `PROBE_COMP_TOPMOST=1`,
`PROBE_COMP_FOLLOW=1`, `PROBE_COMP_STROKE=1` activan las variantes; `PROBE_TAG` cambia el nombre de los archivos.
