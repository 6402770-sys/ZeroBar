<#
.SYNOPSIS
Prueba de estrés en vivo de ZeroBar: provoca reinicios de Explorer, pantalla completa, salida limpia y caída, y comprueba los invariantes después de cada una.

.DESCRIPTION
El error que motivó esta prueba: tras reiniciar Explorer, la barra nativa (Shell_TrayWnd de explorer.exe) quedaba sin ocultar y
se deslizaba al tocar el borde inferior con el cursor.

Escenarios (por nombre, se eligen con -Scenarios):
  reinicio           Mata Explorer (x -Restarts), espera su vuelta, vigila 15 s la barra nativa, lleva el cursor al borde
                     inferior 4 s (la repro exacta del error) y comprueba que sigue oculta y que el área de trabajo no cambió.
  reinicio-doble     Mata Explorer, y apenas reaparece la barra lo mata otra vez; mismas comprobaciones.
  pantalla-completa  Ventana negra sin bordes, TopMost, sobre todo el monitor principal durante 3 s; vigila antes y 5 s después.
  salida-limpia      '<exe> --quit': en 3 s la barra nativa debe estar VISIBLE (invariante de seguridad); relanza ZeroBar.
  crash              Mata el proceso principal (no el watchdog): en 3 s la barra nativa debe estar VISIBLE; relanza ZeroBar.

Criterio de fallo: la barra nativa visible de forma continua mas de 1000 ms mientras ZeroBar corre.
Solo mira el Shell_TrayWnd que pertenece a explorer.exe (el que ManagedShell crea dentro de ZeroBar es falso y se ignora).
No envia teclas ni clics (nada de SendInput); solo mueve el cursor con SetCursorPos. No edita archivos de configuracion.
Red de seguridad (try/finally, tambien con Ctrl+C): devuelve el cursor, cierra la ventana negra y, si ZeroBar no esta corriendo,
ejecuta '--restore-taskbar' (y si la barra nativa sigue oculta, reinicia Explorer). Si ZeroBar corria al empezar, lo deja corriendo.

Codigo de salida: 0 todo PASS, 1 algun FAIL, 2 abortado / cancelado.

.PARAMETER ExePath
Ejecutable de ZeroBar. Por defecto: el del proceso principal en ejecucion; si no hay, artifacts\publish\ZeroBar.App.exe
(relativo a la raiz del repo) y si no existe, %LOCALAPPDATA%\Programs\ZeroBar\ZeroBar.exe.

.PARAMETER Scenarios
Subconjunto de escenarios a correr (por defecto todos, en el orden de arriba).

.PARAMETER Restarts
Cuantas veces repite el escenario 'reinicio' (por defecto 3).

.PARAMETER Yes
No pide la confirmacion S/N.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools\stress.ps1 -Scenarios reinicio,crash -Restarts 5 -Yes
#>
[CmdletBinding()]
param(
    [string]$ExePath = '',
    [ValidateSet('reinicio', 'reinicio-doble', 'pantalla-completa', 'salida-limpia', 'crash')]
    [string[]]$Scenarios = @('reinicio', 'reinicio-doble', 'pantalla-completa', 'salida-limpia', 'crash'),
    [ValidateRange(1, 20)]
    [int]$Restarts = 3,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'

$AllScenarios = @('reinicio', 'reinicio-doble', 'pantalla-completa', 'salida-limpia', 'crash')
$script:MaxVisibleMs = 1000      # racha visible tolerada mientras ZeroBar corre
$script:Log = New-Object System.Collections.Generic.List[string]
$script:Results = New-Object System.Collections.Generic.List[object]
$script:Exe = $null
$script:BaseWa = ''
$script:Cur = $null
$script:EdgeX = 0
$script:EdgeY = 0
$script:FsForm = $null
$script:WasRunning = $false
$script:MayHaveChanged = $false
$script:Aborted = $false
$script:Completed = $false
$script:Start = Get-Date

# ---------------------------------------------------------------------------------------------------------------
# Win32 (solo para esta prueba; el repo usa CsWin32 en el producto). Sin SendInput / keybd_event / mouse_event.
# ---------------------------------------------------------------------------------------------------------------
$ZbSource = @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class ZbNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")]
    static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);
    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")]
    public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    const uint SPI_GETWORKAREA = 0x0030;

    static bool IsExplorer(uint pid)
    {
        try
        {
            using (Process p = Process.GetProcessById((int)pid))
            {
                return string.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch { return false; }
    }

    // Primer Shell_TrayWnd de nivel superior cuyo dueno es explorer.exe (se ignora el falso de ZeroBar/ManagedShell).
    static IntPtr FindTray(out uint pid)
    {
        pid = 0;
        IntPtr h = IntPtr.Zero;
        for (int i = 0; i < 64; i++)
        {
            h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null);
            if (h == IntPtr.Zero) return IntPtr.Zero;
            uint p;
            GetWindowThreadProcessId(h, out p);
            if (IsExplorer(p)) { pid = p; return h; }
        }
        return IntPtr.Zero;
    }

    public static void InitDpi() { try { SetProcessDPIAware(); } catch { } }

    // PID del explorer que posee la barra nativa; 0 si no hay.
    public static uint TrayPid() { uint p; FindTray(out p); return p; }

    // -1 no existe, 0 oculta, 1 visible.
    public static int TrayVisibility()
    {
        uint p;
        IntPtr h = FindTray(out p);
        if (h == IntPtr.Zero) return -1;
        return IsWindowVisible(h) ? 1 : 0;
    }

    public static string TrayRect()
    {
        uint p;
        IntPtr h = FindTray(out p);
        RECT r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return "";
        return r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom;
    }

    public static string WorkArea()
    {
        RECT r = new RECT();
        if (!SystemParametersInfo(SPI_GETWORKAREA, 0, ref r, 0)) return "?";
        return r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom;
    }

    public static int[] PrimarySize() { return new int[] { GetSystemMetrics(0), GetSystemMetrics(1) }; }

    public static int[] CursorPos()
    {
        POINT p;
        if (!GetCursorPos(out p)) return null;
        return new int[] { p.X, p.Y };
    }
}
'@

# ---------------------------------------------------------------------------------------------------------------
# Utilidades
# ---------------------------------------------------------------------------------------------------------------
function Say {
    param([string]$Text = '', [string]$Color = '')
    $script:Log.Add($Text)
    if ($Color) { Write-Host $Text -ForegroundColor $Color } else { Write-Host $Text }
}

function Add-Result {
    param([string]$Name, [bool]$Pass, [string]$Detail, [int]$WorstMs = 0)
    $script:Results.Add([pscustomobject]@{ Scenario = $Name; Pass = $Pass; Detail = $Detail; WorstMs = $WorstMs })
    if ($Pass) { Say ('[PASS] {0}: {1}' -f $Name, $Detail) 'Green' }
    else { Say ('[FAIL] {0}: {1}' -f $Name, $Detail) 'Red' }
}

function Get-ZbProcs {
    @(Get-CimInstance -ClassName Win32_Process -Filter "Name='ZeroBar.exe' OR Name='ZeroBar.App.exe'" -ErrorAction SilentlyContinue)
}

# Proceso principal = el que no es watchdog (--watchdog, --watchdog-launch) ni una invocacion transitoria (--quit, --restore-taskbar).
function Get-ZbMain {
    @(Get-ZbProcs | Where-Object { ([string]$_.CommandLine) -notmatch '--(watchdog|quit|restore-taskbar)' }) | Select-Object -First 1
}

function Get-ZbWatchdogs {
    @(Get-ZbProcs | Where-Object { ([string]$_.CommandLine) -match '--watchdog' })
}

function Get-ExplorerPids {
    @(Get-Process -Name explorer -ErrorAction SilentlyContinue | ForEach-Object { [uint32]$_.Id })
}

function Stop-Explorer {
    Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
}

function Get-WorkArea { [ZbNative]::WorkArea() }

function Format-Vis {
    param([int]$V)
    if ($V -eq 1) { return 'visible' }
    if ($V -eq 0) { return 'oculta' }
    return 'inexistente'
}

# Espera (acotada) a que exista / este oculta / este visible la barra nativa de Explorer, ignorando los PIDs de $ExcludePids.
# Devuelve los ms que tardo, o -1 si vencio el plazo (ojo: 0 es un exito, comparar con -ge 0).
function Wait-Tray {
    param([string]$State, [int]$TimeoutMs, [uint32[]]$ExcludePids = @())
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $tp = [ZbNative]::TrayPid()
        if ($tp -ne 0 -and ($ExcludePids -notcontains $tp)) {
            $vis = [ZbNative]::TrayVisibility()
            if ($State -eq 'exists' -or ($State -eq 'hidden' -and $vis -eq 0) -or ($State -eq 'visible' -and $vis -eq 1)) {
                return [int]$sw.ElapsedMilliseconds
            }
        }
        if ($sw.ElapsedMilliseconds -ge $TimeoutMs) { return -1 }
        Start-Sleep -Milliseconds 50
    }
}

# Espera (acotada) a que Explorer vuelva con una barra nueva (PID fuera de $Exclude). Si Windows no lo reinicia en 10 s, lo arranca a mano.
function Wait-ExplorerBack {
    param([uint32[]]$Exclude = @())
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $manual = $false
    $r = Wait-Tray -State 'exists' -TimeoutMs 10000 -ExcludePids $Exclude
    if ($r -lt 0) {
        $manual = $true
        Say '    Windows no reinicio Explorer en 10 s; lo inicio a mano.' 'Yellow'
        Start-Process -FilePath 'explorer.exe' | Out-Null
        $r = Wait-Tray -State 'exists' -TimeoutMs 15000 -ExcludePids $Exclude
    }
    [pscustomobject]@{ Ok = ($r -ge 0); Ms = [int]$sw.ElapsedMilliseconds; Manual = $manual }
}

# Espera (acotada) a que no quede ningun watchdog de ZeroBar.
function Wait-WatchdogsGone {
    param([int]$TimeoutMs = 5000)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        if (@(Get-ZbWatchdogs).Count -eq 0) { return $true }
        if ($sw.ElapsedMilliseconds -ge $TimeoutMs) { return $false }
        Start-Sleep -Milliseconds 250
    }
}

# Lanza ZeroBar (si no corre) y espera <= $TimeoutMs a que haya proceso principal Y la barra nativa este oculta.
# Devuelve los ms hasta la barra oculta, o -1.
function Start-ZeroBar {
    param([int]$TimeoutMs = 15000)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    if (-not (Get-ZbMain)) {
        Start-Process -FilePath $script:Exe | Out-Null
        while (-not (Get-ZbMain)) {
            if ($sw.ElapsedMilliseconds -ge $TimeoutMs) { return -1 }
            Start-Sleep -Milliseconds 250
        }
    }
    $left = $TimeoutMs - [int]$sw.ElapsedMilliseconds
    if ($left -lt 1000) { $left = 1000 }
    $r = Wait-Tray -State 'hidden' -TimeoutMs $left
    if ($r -lt 0) { return -1 }
    return [int]$sw.ElapsedMilliseconds
}

# Devuelve el proceso principal en ejecucion, arrancandolo si hace falta (o $null).
function Get-MainOrStart {
    $m = Get-ZbMain
    if ($m) { return $m }
    Say '    ZeroBar no estaba corriendo; lo inicio.' 'Yellow'
    if ((Start-ZeroBar 15000) -lt 0) { return $null }
    Get-ZbMain
}

# Ejecuta '<exe> <arg>' y espera <= 10 s a que termine ese proceso auxiliar.
function Invoke-ExeArg {
    param([string]$Arg)
    $p = Start-Process -FilePath $script:Exe -ArgumentList $Arg -PassThru
    [void]$p.WaitForExit(10000)
}

# Vigila la barra nativa cada 100 ms durante $Seconds segundos mientras el proceso $MainPid siga vivo.
# $Tick (opcional) se ejecuta en cada muestra (bombeo de mensajes, mantener el cursor...).
function Watch-Tray {
    param([int]$Seconds, [string]$Label, [int]$MainPid, [scriptblock]$Tick)
    $proc = $null
    try { $proc = [Diagnostics.Process]::GetProcessById($MainPid) } catch { $proc = $null }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $inStreak = $false; $streakStart = 0; $worst = 0; $total = 0
    $lastT = 0; $lastVis = $false; $died = $false; $n = 0
    $limit = $Seconds * 1000
    while ($sw.ElapsedMilliseconds -lt $limit) {
        $now = [int]$sw.ElapsedMilliseconds
        if ($null -eq $proc -or $proc.HasExited) { $died = $true; break }
        $vis = ([ZbNative]::TrayVisibility() -eq 1)
        $n++
        if ($lastVis) { $total += ($now - $lastT) }
        if ($vis -and -not $inStreak) { $inStreak = $true; $streakStart = $now }
        elseif (-not $vis -and $inStreak) {
            $inStreak = $false
            if (($now - $streakStart) -gt $worst) { $worst = $now - $streakStart }
        }
        $lastT = $now; $lastVis = $vis
        if ($Tick) { & $Tick }
        Start-Sleep -Milliseconds 100
    }
    $end = [int]$sw.ElapsedMilliseconds
    if ($died) { $end = $lastT }
    if ($lastVis) { $total += ($end - $lastT) }
    if ($inStreak -and (($end - $streakStart) -gt $worst)) { $worst = $end - $streakStart }
    $res = [pscustomobject]@{ Label = $Label; WorstMs = $worst; TotalMs = $total; Died = $died; Samples = $n; Fail = ($worst -gt $script:MaxVisibleMs) }
    $line = '    {0}: peor racha visible {1} ms, visible en total {2} ms ({3} muestras)' -f $Label, $worst, $total, $n
    if ($died) { $line += ' - ZeroBar murio durante la vigilancia' }
    if ($res.Fail) { Say $line 'Red' } else { Say $line }
    $res
}

function Invoke-Guarded {
    param([string]$Name, [scriptblock]$Body)
    Say ''
    Say ('--- {0} ---' -f $Name) 'Cyan'
    try { & $Body }
    catch { Add-Result $Name $false ('excepcion: ' + $_.Exception.Message) }
}

# ---------------------------------------------------------------------------------------------------------------
# Escenarios
# ---------------------------------------------------------------------------------------------------------------
function Test-AfterExplorer {
    # Comprobaciones comunes tras cualquier reinicio de Explorer; devuelve la lista de problemas.
    param($Watches)
    $problems = @()
    foreach ($w in $Watches) {
        if ($w.Died) { $problems += ('ZeroBar murio durante "{0}"' -f $w.Label) }
        if ($w.Fail) { $problems += ('barra nativa visible {0} ms seguidos ({1})' -f $w.WorstMs, $w.Label) }
    }
    $v = [ZbNative]::TrayVisibility()
    if ($v -ne 0) { $problems += ('al final la barra nativa esta ' + (Format-Vis $v)) }
    $wa = Get-WorkArea
    if ($wa -ne $script:BaseWa) { $problems += ('area de trabajo {0} distinta de la base {1}' -f $wa, $script:BaseWa) }
    $problems
}

function Invoke-ExplorerScenario {
    param([string]$Name, [int]$Kills)
    $mainRow = Get-MainOrStart
    if (-not $mainRow) { Add-Result $Name $false 'ZeroBar no esta corriendo y no logre iniciarlo'; return }
    $mainPid = [int]$mainRow.ProcessId

    $exclude = New-Object System.Collections.Generic.List[uint32]
    foreach ($p in (Get-ExplorerPids)) { $exclude.Add($p) }
    Say '    Matando Explorer...'
    Stop-Explorer
    $back = Wait-ExplorerBack -Exclude $exclude.ToArray()
    if (-not $back.Ok) { Add-Result $Name $false 'Explorer no volvio (barra nativa inexistente tras 25 s)'; return }
    $totalBack = $back.Ms
    if ($Kills -ge 2) {
        foreach ($p in (Get-ExplorerPids)) { if (-not $exclude.Contains($p)) { $exclude.Add($p) } }
        Say '    Barra nueva detectada; matando Explorer otra vez...'
        Stop-Explorer
        $back = Wait-ExplorerBack -Exclude $exclude.ToArray()
        if (-not $back.Ok) { Add-Result $Name $false 'Explorer no volvio tras el segundo cierre (25 s)'; return }
        $totalBack += $back.Ms
    }
    Say ('    Explorer volvio ({0} ms{1}).' -f $totalBack, $(if ($back.Manual) { ', a mano' } else { '' }))

    $w1 = Watch-Tray -Seconds 15 -Label 'tras el reinicio' -MainPid $mainPid

    # Repro exacta del error: cursor en el borde inferior, centro del monitor principal.
    $size = [ZbNative]::PrimarySize()
    $script:EdgeX = [int]($size[0] / 2)
    $script:EdgeY = [int]($size[1] - 1)
    Say ('    Cursor al borde inferior ({0},{1}) durante 4 s...' -f $script:EdgeX, $script:EdgeY)
    $tick = { [void][ZbNative]::SetCursorPos($script:EdgeX, $script:EdgeY) }
    $w2 = Watch-Tray -Seconds 4 -Label 'cursor en el borde inferior' -MainPid $mainPid -Tick $tick
    if ($script:Cur) { [void][ZbNative]::SetCursorPos($script:Cur[0], $script:Cur[1]) }

    $problems = @(Test-AfterExplorer -Watches @($w1, $w2))
    $worst = [Math]::Max($w1.WorstMs, $w2.WorstMs)
    if ($problems.Count -eq 0) {
        Add-Result $Name $true ('Explorer volvio en {0} ms, peor racha visible {1} ms, barra oculta y area de trabajo igual' -f $totalBack, $worst) $worst
    } else {
        Add-Result $Name $false ($problems -join '; ') $worst
    }
}

function Invoke-FullScreenScenario {
    $name = 'pantalla-completa'
    $mainRow = Get-MainOrStart
    if (-not $mainRow) { Add-Result $name $false 'ZeroBar no esta corriendo y no logre iniciarlo'; return }
    $mainPid = [int]$mainRow.ProcessId

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $size = [ZbNative]::PrimarySize()
    $form = New-Object System.Windows.Forms.Form
    $script:FsForm = $form
    $form.Text = 'ZeroBar stress'
    $form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::None
    $form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
    $form.ShowInTaskbar = $false
    $form.TopMost = $true
    $form.BackColor = [System.Drawing.Color]::Black
    $form.Bounds = New-Object System.Drawing.Rectangle(0, 0, $size[0], $size[1])
    Say ('    Ventana negra a pantalla completa ({0}x{1}) durante 3 s...' -f $size[0], $size[1])
    $form.Show()
    [System.Windows.Forms.Application]::DoEvents()
    $w1 = Watch-Tray -Seconds 3 -Label 'durante la pantalla completa' -MainPid $mainPid -Tick { [System.Windows.Forms.Application]::DoEvents() }
    $form.Close()
    $form.Dispose()
    $script:FsForm = $null
    [System.Windows.Forms.Application]::DoEvents()
    $w2 = Watch-Tray -Seconds 5 -Label 'despues de la pantalla completa' -MainPid $mainPid

    $problems = @(Test-AfterExplorer -Watches @($w1, $w2))
    $worst = [Math]::Max($w1.WorstMs, $w2.WorstMs)
    if ($problems.Count -eq 0) {
        Add-Result $name $true ('peor racha visible {0} ms, barra oculta y area de trabajo igual' -f $worst) $worst
    } else {
        Add-Result $name $false ($problems -join '; ') $worst
    }
}

# Relanza ZeroBar tras una salida/caida y devuelve (texto, ok).
function Restart-AfterExit {
    [void](Wait-WatchdogsGone 5000)
    $ms = Start-ZeroBar 15000
    if ($ms -ge 0) { return [pscustomobject]@{ Ok = $true; Text = ('relanzado, barra oculta en {0} ms' -f $ms) } }
    [pscustomobject]@{ Ok = $false; Text = 'relanzado pero la barra nativa NO volvio a ocultarse en 15 s' }
}

function Invoke-CleanExitScenario {
    $name = 'salida-limpia'
    $mainRow = Get-MainOrStart
    if (-not $mainRow) { Add-Result $name $false 'ZeroBar no esta corriendo y no logre iniciarlo'; return }
    $proc = [Diagnostics.Process]::GetProcessById([int]$mainRow.ProcessId)
    Say '    Ejecutando --quit...'
    Invoke-ExeArg '--quit'
    if (-not $proc.WaitForExit(10000)) {
        Add-Result $name $false 'el proceso principal no salio en 10 s tras --quit'
        return
    }
    $t = Wait-Tray -State 'visible' -TimeoutMs 3000
    $detail = ''
    $ok = $true
    if ($t -lt 0) {
        $ok = $false
        $detail = 'INVARIANTE ROTO: la barra nativa NO esta visible 3 s despues de salir (estado: ' + (Format-Vis ([ZbNative]::TrayVisibility())) + ')'
    } else {
        $detail = ('salio y la barra nativa volvio en {0} ms' -f $t)
    }
    $re = Restart-AfterExit
    if (-not $re.Ok) { $ok = $false }
    Add-Result $name $ok ($detail + '; ' + $re.Text)
}

function Invoke-CrashScenario {
    $name = 'crash'
    $mainRow = Get-MainOrStart
    if (-not $mainRow) { Add-Result $name $false 'ZeroBar no esta corriendo y no logre iniciarlo'; return }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while (@(Get-ZbWatchdogs).Count -eq 0) {
        if ($sw.ElapsedMilliseconds -ge 5000) {
            Add-Result $name $false 'no hay proceso watchdog (--watchdog): no se mata el principal porque nadie restauraria la barra'
            return
        }
        Start-Sleep -Milliseconds 250
    }
    $mainPid = [int]$mainRow.ProcessId
    Say ('    Matando el proceso principal (PID {0}); el watchdog sigue vivo...' -f $mainPid)
    Stop-Process -Id $mainPid -Force
    $t = Wait-Tray -State 'visible' -TimeoutMs 3000
    $detail = ''
    $ok = $true
    if ($t -lt 0) {
        $ok = $false
        $detail = 'INVARIANTE ROTO: tras matar ZeroBar, la barra nativa NO esta visible en 3 s (estado: ' + (Format-Vis ([ZbNative]::TrayVisibility())) + ')'
    } else {
        $detail = ('el watchdog devolvio la barra nativa en {0} ms' -f $t)
    }
    $re = Restart-AfterExit
    if (-not $re.Ok) { $ok = $false }
    Add-Result $name $ok ($detail + '; ' + $re.Text)
}

# ---------------------------------------------------------------------------------------------------------------
# Red de seguridad y resumen
# ---------------------------------------------------------------------------------------------------------------
function Invoke-SafetyNet {
    if (-not $script:MayHaveChanged) { return }
    if (Get-ZbMain) { return }
    Say ''
    Say 'Red de seguridad: ZeroBar no esta corriendo; restauro la barra nativa.' 'Yellow'
    if ($script:Exe -and (Test-Path -LiteralPath $script:Exe)) {
        try { Invoke-ExeArg '--restore-taskbar' } catch { Say ('    --restore-taskbar fallo: ' + $_.Exception.Message) 'Red' }
    }
    Start-Sleep -Seconds 2
    $v = [ZbNative]::TrayVisibility()
    $exclude = @()
    if ($v -eq 0) {
        Say '    La barra nativa sigue oculta; reinicio Explorer.' 'Yellow'
        $exclude = Get-ExplorerPids
        Stop-Explorer
    }
    if ($v -ne 1) {
        $back = Wait-ExplorerBack -Exclude $exclude
        if (-not $back.Ok) { Say '    ATENCION: Explorer no volvio; iniciá explorer.exe a mano (Ctrl+Shift+Esc > Ejecutar nueva tarea).' 'Red' }
    }
    Say ('    Barra nativa: ' + (Format-Vis ([ZbNative]::TrayVisibility()))) 'Yellow'
    if ($script:WasRunning -and $script:Exe) {
        Say '    ZeroBar corria al empezar; lo relanzo.'
        $ms = Start-ZeroBar 15000
        if ($ms -lt 0) { Say '    ATENCION: ZeroBar no logro ocultar la barra nativa tras relanzarlo.' 'Red' }
    }
}

function Write-Summary {
    Say ''
    Say '=== Resumen ===' 'Cyan'
    Say ('{0,-22} {1,-6} {2,10}  {3}' -f 'Escenario', 'Estado', 'Peor racha', 'Detalle')
    foreach ($r in $script:Results) {
        $st = if ($r.Pass) { 'PASS' } else { 'FAIL' }
        $racha = if ($r.WorstMs -gt 0 -or $r.Scenario -like 'reinicio*' -or $r.Scenario -eq 'pantalla-completa') { ('{0} ms' -f $r.WorstMs) } else { '-' }
        $line = '{0,-22} {1,-6} {2,10}  {3}' -f $r.Scenario, $st, $racha, $r.Detail
        if ($r.Pass) { Say $line 'Green' } else { Say $line 'Red' }
    }
    $fails = @($script:Results | Where-Object { -not $_.Pass }).Count
    $dur = (Get-Date) - $script:Start
    Say ''
    if ($script:Aborted) { Say 'La prueba se ABORTO antes de terminar.' 'Red' }
    elseif (-not $script:Completed) { Say 'La prueba fue INTERRUMPIDA (Ctrl+C) antes de terminar.' 'Red' }
    Say ('Escenarios: {0}  PASS: {1}  FAIL: {2}  Duracion: {3:N0} s' -f $script:Results.Count, ($script:Results.Count - $fails), $fails, $dur.TotalSeconds)

    $report = Join-Path $PSScriptRoot 'log-report.ps1'
    if (Test-Path -LiteralPath $report) {
        Say ''
        Say '=== Log de ZeroBar durante la prueba ===' 'Cyan'
        try {
            $out = & $report -Since $script:Start *>&1 | Out-String -Width 220
            foreach ($l in ($out -split "`r?`n")) { Say $l }
        } catch { Say ('log-report.ps1 fallo: ' + $_.Exception.Message) 'Yellow' }
    }

    try {
        $repoRoot = Split-Path -Parent $PSScriptRoot
        $dir = Join-Path $repoRoot 'artifacts'
        if (-not (Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
        $file = Join-Path $dir ('stress-{0}.txt' -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
        Say ''
        Say ('Resumen guardado en: ' + $file)
        [IO.File]::WriteAllLines($file, $script:Log.ToArray(), (New-Object Text.UTF8Encoding($true)))
    } catch { Write-Host ('No pude guardar el resumen: ' + $_.Exception.Message) -ForegroundColor Yellow }
}

# ---------------------------------------------------------------------------------------------------------------
# Principal
# ---------------------------------------------------------------------------------------------------------------
try { Add-Type -TypeDefinition $ZbSource -Language CSharp } catch {
    if (-not ('ZbNative' -as [type])) { Write-Host ('No pude compilar la interoperabilidad Win32: ' + $_.Exception.Message) -ForegroundColor Red; exit 2 }
}
[ZbNative]::InitDpi()

# Resolver el ejecutable antes de pedir confirmacion.
if (-not $ExePath) {
    $m0 = Get-ZbMain
    if ($m0 -and $m0.ExecutablePath) { $ExePath = [string]$m0.ExecutablePath }
    else {
        $repoRoot0 = Split-Path -Parent $PSScriptRoot
        $cands = @((Join-Path $repoRoot0 'artifacts\publish\ZeroBar.App.exe'), (Join-Path $env:LOCALAPPDATA 'Programs\ZeroBar\ZeroBar.exe'))
        foreach ($c in $cands) { if (Test-Path -LiteralPath $c) { $ExePath = $c; break } }
    }
}
if (-not $ExePath -or -not (Test-Path -LiteralPath $ExePath)) {
    Write-Host 'No encuentro el ejecutable de ZeroBar. Pasalo con -ExePath <ruta>.' -ForegroundColor Red
    exit 2
}
$script:Exe = (Resolve-Path -LiteralPath $ExePath).Path

Say 'ZeroBar - prueba de estres en vivo' 'Cyan'
Say ('Ejecutable: ' + $script:Exe)
Say ('Escenarios: ' + (($AllScenarios | Where-Object { $Scenarios -contains $_ }) -join ', ') + ('  (reinicio x{0})' -f $Restarts))
Say ''
Say 'Esto va a:'
Say '  - REINICIAR EXPLORER varias veces: se cierran las ventanas abiertas del Explorador de archivos.'
Say '  - Mover el cursor al borde inferior de la pantalla durante unos segundos (despues lo devuelve).'
Say '  - Mostrar una ventana negra a pantalla completa durante 3 s.'
Say '  - Cerrar y MATAR ZeroBar a proposito (la barra nativa debe volver sola) y relanzarlo.'
Say 'No toques el mouse ni el teclado mientras corre. Dura unos 3 a 5 minutos.'
Say ''
if (-not $Yes) {
    $ans = Read-Host 'Continuar? (S/N)'
    if ($ans -notmatch '^\s*(s|si|sí|y|yes)\s*$') { Write-Host 'Cancelado.'; exit 2 }
}

$script:Cur = [ZbNative]::CursorPos()

try {
    $script:MayHaveChanged = $true

    # --- Precondiciones ---
    Say ''
    Say '=== Precondiciones ===' 'Cyan'
    $main = Get-ZbMain
    $script:WasRunning = [bool]$main
    if (-not $main) {
        Say 'ZeroBar no esta corriendo; lo inicio y espero a que oculte la barra nativa (hasta 15 s)...'
        if ((Start-ZeroBar 15000) -lt 0) { throw 'ZeroBar no logro ocultar la barra nativa en 15 s tras iniciarlo.' }
    } else {
        $r = Wait-Tray -State 'hidden' -TimeoutMs 5000
        if ($r -lt 0) { throw ('ZeroBar corre pero la barra nativa esta ' + (Format-Vis ([ZbNative]::TrayVisibility())) + ': arreglalo antes de probar.') }
    }
    $main = Get-ZbMain
    if (-not $main) { throw 'No encuentro el proceso principal de ZeroBar.' }
    $script:BaseWa = Get-WorkArea
    $size0 = [ZbNative]::PrimarySize()
    Say ('ZeroBar principal: PID {0}, watchdogs: {1}' -f $main.ProcessId, @(Get-ZbWatchdogs).Count)
    Say ('Barra nativa: {0} (rect {1}, explorer PID {2})' -f (Format-Vis ([ZbNative]::TrayVisibility())), [ZbNative]::TrayRect(), [ZbNative]::TrayPid())
    Say ('Area de trabajo base: {0}   Monitor principal: {1}x{2}' -f $script:BaseWa, $size0[0], $size0[1])
    if ($script:Cur) { Say ('Cursor: {0},{1}' -f $script:Cur[0], $script:Cur[1]) }
    Say ('Inicio: {0}' -f $script:Start.ToString('yyyy-MM-dd HH:mm:ss'))

    # --- Escenarios ---
    foreach ($sc in $AllScenarios) {
        if ($Scenarios -notcontains $sc) { continue }
        switch ($sc) {
            'reinicio' {
                for ($i = 1; $i -le $Restarts; $i++) {
                    $nm = 'reinicio {0}/{1}' -f $i, $Restarts
                    Invoke-Guarded $nm { Invoke-ExplorerScenario -Name $nm -Kills 1 }
                }
            }
            'reinicio-doble' { Invoke-Guarded 'reinicio-doble' { Invoke-ExplorerScenario -Name 'reinicio-doble' -Kills 2 } }
            'pantalla-completa' { Invoke-Guarded 'pantalla-completa' { Invoke-FullScreenScenario } }
            'salida-limpia' { Invoke-Guarded 'salida-limpia' { Invoke-CleanExitScenario } }
            'crash' { Invoke-Guarded 'crash' { Invoke-CrashScenario } }
        }
    }
    $script:Completed = $true
}
catch {
    $script:Aborted = $true
    Say ('ABORTADO: ' + $_.Exception.Message) 'Red'
}
finally {
    try { if ($script:Cur) { [void][ZbNative]::SetCursorPos($script:Cur[0], $script:Cur[1]) } } catch { }
    try { if ($script:FsForm) { $script:FsForm.Close(); $script:FsForm.Dispose(); $script:FsForm = $null } } catch { }
    try { Invoke-SafetyNet } catch { try { Say ('La red de seguridad fallo: ' + $_.Exception.Message) 'Red' } catch { } }
    try { Write-Summary } catch { try { Write-Host ('No pude generar el resumen: ' + $_.Exception.Message) -ForegroundColor Red } catch { } }
}

if ($script:Aborted -or $script:Results.Count -eq 0) { exit 2 }
if (@($script:Results | Where-Object { -not $_.Pass }).Count -gt 0) { exit 1 }
exit 0
