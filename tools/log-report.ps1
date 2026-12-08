<#
.SYNOPSIS
Resume el log de ZeroBar: sesiones, problemas (WARN/ERROR agrupados), rafagas y bloqueos de UI.

.DESCRIPTION
Solo lectura. Pensado para pegar la salida en el chat y detectar bugs que quedan como WARN en el log.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File tools\log-report.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tools\log-report.ps1 -Sessions 2 -Detailed
powershell -NoProfile -ExecutionPolicy Bypass -File tools\log-report.ps1 -Since '2026-12-08 17:20'

.PARAMETER Path
Ruta del log (por defecto %LOCALAPPDATA%\ZeroBar\zerobar.log).
.PARAMETER IncludeOld
Lee tambien <Path>.old antes que el log actual.
.PARAMETER Since
Solo entradas desde esa fecha/hora. Tiene prioridad sobre -Sessions.
.PARAMETER Sessions
Ultimas N sesiones principales (por defecto 3).
.PARAMETER All
Todo el log.
.PARAMETER Detailed
Por grupo de problema agrega el primer mensaje completo y la primera linea de su excepcion.
#>
[CmdletBinding()]
param(
    [string]$Path = (Join-Path $env:LOCALAPPDATA 'ZeroBar\zerobar.log'),
    [switch]$IncludeOld,
    [datetime]$Since,
    [int]$Sessions = 3,
    [switch]$All,
    [switch]$Detailed
)

$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture

function Read-LogText([string]$p) {
    $fs = New-Object IO.FileStream($p, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
    try {
        $sr = New-Object IO.StreamReader($fs, (New-Object Text.UTF8Encoding($false)), $true)
        try { return $sr.ReadToEnd() } finally { $sr.Dispose() }
    } finally { $fs.Dispose() }
}

function Cut([string]$s, [int]$n) {
    if ($s.Length -le $n) { return $s }
    return $s.Substring(0, $n - 3) + '...'
}

function Norm([string]$s) {
    $s = [regex]::Replace($s, '[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}', '#')
    $s = [regex]::Replace($s, '0x[0-9A-Fa-f]+', '#')
    $s = [regex]::Replace($s, '\d+', '#')
    return $s
}

function Fmt-Dur([timespan]$t) {
    if ($t.TotalSeconds -lt 0) { return '?' }
    if ($t.TotalHours -ge 1) { return ('{0}h{1:00}m' -f [int][math]::Floor($t.TotalHours), $t.Minutes) }
    if ($t.TotalMinutes -ge 1) { return ('{0}m{1:00}s' -f [int][math]::Floor($t.TotalMinutes), $t.Seconds) }
    return ('{0}s' -f [int][math]::Round($t.TotalSeconds))
}

function Fmt-T([datetime]$d) { return $d.ToString('MM-dd HH:mm:ss', $inv) }

if (-not (Test-Path -LiteralPath $Path)) {
    Write-Output "No existe el log: $Path"
    exit 1
}

$text = ''
if ($IncludeOld -and (Test-Path -LiteralPath ($Path + '.old'))) { $text = (Read-LogText ($Path + '.old')) + "`n" }
$text += Read-LogText $Path
$lines = $text -split "\r?\n"

# --- Parseo en una sola pasada ---
$rx = [regex]'^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}) \[(\d+)\] (INFO|WARN|ERROR) (.*)$'
$entries = New-Object 'System.Collections.Generic.List[object]'
$watchMap = @{}
$cur = $null
foreach ($ln in $lines) {
    $m = $rx.Match($ln)
    if ($m.Success) {
        $msg = $m.Groups[4].Value
        $exc = ''
        $i = $msg.IndexOf(' | ')
        if ($i -ge 0) { $exc = $msg.Substring($i + 3); $msg = $msg.Substring(0, $i) }
        $excType = ''
        if ($exc) {
            $tm = [regex]::Match($exc, '^[A-Za-z_][\w\.`]*')
            if ($tm.Success) { $excType = $tm.Value }
        }
        $cur = [pscustomobject]@{
            Time = [datetime]::ParseExact($m.Groups[1].Value, 'yyyy-MM-dd HH:mm:ss.fff', $inv)
            Pid = [int]$m.Groups[2].Value
            Level = $m.Groups[3].Value
            Msg = $msg
            Exc = $exc
            ExcType = $excType
            Target = 0
        }
        if ($msg -like 'watchdog: vigilando el pid *') {
            $wm = [regex]::Match($msg, 'pid (\d+)')
            if ($wm.Success) { $watchMap[$cur.Pid] = [int]$wm.Groups[1].Value }
        } elseif ($msg -like 'watchdog: ZeroBar terminó sin restaurar*') {
            if ($watchMap.ContainsKey($cur.Pid)) { $cur.Target = $watchMap[$cur.Pid] }
        }
        $entries.Add($cur)
    }
    # Lineas de continuacion (stack trace): pertenecen a la entrada anterior; no se necesitan.
}

if ($entries.Count -eq 0) { Write-Output "Log vacio o sin entradas reconocibles: $Path"; exit 0 }

# --- Sesiones principales (sobre todo lo leido) ---
$sess = New-Object 'System.Collections.Generic.List[object]'
foreach ($e in $entries) {
    if ($e.Msg -like 'ZeroBar arrancando*') {
        $sess.Add([pscustomobject]@{ Pid = $e.Pid; Start = $e.Time; Render = $null; Clean = $null; CleanT = $null; Crash = $null; Last = $e.Time })
    }
}
foreach ($e in $entries) {
    if ($e.Msg -like 'primer render (*' -or $e.Msg -like 'restaurando la barra nativa (*' -or $e.Msg -like 'watchdog: ZeroBar terminó sin restaurar*') {
        $s = $null
        for ($k = $sess.Count - 1; $k -ge 0; $k--) {
            $c = $sess[$k]
            if ($c.Start -gt $e.Time) { continue }
            if ($e.Target -ne 0) { if ($c.Pid -eq $e.Target) { $s = $c; break } }
            elseif ($e.Msg -like 'watchdog:*') { $s = $c; break }
            elseif ($c.Pid -eq $e.Pid) { $s = $c; break }
        }
        if ($null -eq $s) { continue }
        if ($e.Msg -like 'primer render (*') {
            $rm = [regex]::Match($e.Msg, '\((\d+) ms')
            if ($rm.Success -and $null -eq $s.Render) { $s.Render = [int]$rm.Groups[1].Value }
        } elseif ($e.Msg -like 'restaurando*') {
            $cm = [regex]::Match($e.Msg, '^restaurando la barra nativa \((.*)\)\s*$')
            if ($null -eq $s.Clean) { $s.Clean = $(if ($cm.Success) { $cm.Groups[1].Value } else { '?' }); $s.CleanT = $e.Time }
        } else {
            if ($null -eq $s.Crash) { $s.Crash = $e.Time }
        }
    }
}
# ultimo registro por pid de cada sesion
$lastByPid = @{}
foreach ($e in $entries) { $lastByPid[$e.Pid] = $e.Time }
$lastEntryTime = $entries[$entries.Count - 1].Time

# --- Rango ---
$rangeStart = $null
$rangeDesc = 'todo el log'
if ($PSBoundParameters.ContainsKey('Since')) {
    $rangeStart = $Since; $rangeDesc = 'desde ' + (Fmt-T $Since)
} elseif (-not $All) {
    if ($Sessions -lt 1) { $Sessions = 1 }
    if ($sess.Count -gt $Sessions) {
        $rangeStart = $sess[$sess.Count - $Sessions].Start
        $rangeDesc = "ultimas $Sessions sesiones"
    } else { $rangeDesc = "ultimas $Sessions sesiones (todas las que hay)" }
}
if ($null -ne $rangeStart) {
    $sel = New-Object 'System.Collections.Generic.List[object]'
    foreach ($e in $entries) { if ($e.Time -ge $rangeStart) { $sel.Add($e) } }
} else { $sel = $entries }

$out = New-Object 'System.Collections.Generic.List[string]'
if ($sel.Count -eq 0) {
    Write-Output "Sin entradas en el rango ($rangeDesc). Log: $Path"
    exit 0
}
$nWarn = 0; $nErr = 0
foreach ($e in $sel) { if ($e.Level -eq 'WARN') { $nWarn++ } elseif ($e.Level -eq 'ERROR') { $nErr++ } }
$out.Add("== ZeroBar log-report ==")
$out.Add(("Archivo: {0}" -f $Path))
$out.Add(("Rango: {0} -> {1} ({2}); entradas: {3}; WARN: {4}; ERROR: {5}" -f (Fmt-T $sel[0].Time), (Fmt-T $sel[$sel.Count - 1].Time), $rangeDesc, $sel.Count, $nWarn, $nErr))

# --- Sesiones ---
$shown = New-Object 'System.Collections.Generic.List[object]'
for ($k = 0; $k -lt $sess.Count; $k++) {
    $s = $sess[$k]
    $endT = $(if ($k + 1 -lt $sess.Count) { $sess[$k + 1].Start } else { $lastEntryTime })
    if ($null -ne $rangeStart -and $endT -le $rangeStart) { continue }
    $shown.Add($s)
}
$out.Add('')
$out.Add(("Sesiones ({0}):" -f $shown.Count))
$cap = $(if ($Detailed) { 1000 } else { 12 })
$skip = [math]::Max(0, $shown.Count - $cap)
$over = 0; $crashes = 0; $noClose = 0
for ($k = 0; $k -lt $shown.Count; $k++) {
    $s = $shown[$k]
    $isLast = [object]::ReferenceEquals($s, $sess[$sess.Count - 1])
    if ($null -ne $s.Clean) { $end = "cierre limpio ($(Cut $s.Clean 60))"; $dur = Fmt-Dur ($s.CleanT - $s.Start) }
    elseif ($null -ne $s.Crash) { $end = 'CAIDA (el watchdog restauro la barra)'; $dur = Fmt-Dur ($s.Crash - $s.Start); $crashes++ }
    elseif ($isLast) { $end = 'en curso'; $dur = Fmt-Dur ($lastEntryTime - $s.Start) }
    else { $end = 'sin cierre registrado'; $dur = Fmt-Dur ($lastByPid[$s.Pid] - $s.Start); $noClose++ }
    $r = '-'
    if ($null -ne $s.Render) { $r = "$($s.Render) ms"; if ($s.Render -gt 500) { $r += ' (SOBRE PRESUPUESTO)'; $over++ } }
    if ($k -ge $skip) {
        $out.Add(("  {0}  pid {1,-6} dur {2,-7} render {3}; {4}" -f (Fmt-T $s.Start), $s.Pid, $dur, $r, $end))
    }
}
if ($skip -gt 0) { $out.Add(("  (+{0} sesiones anteriores omitidas; con -Detailed se listan todas)" -f $skip)) }
$out.Add(("  Resumen: {0} caidas, {1} sin cierre, {2} con primer render > 500 ms" -f $crashes, $noClose, $over))

# --- Agrupacion de WARN/ERROR, rafagas y bloqueos de UI (una pasada) ---
$groups = @{}
$times = @{}
$stallN = 0; $stallMax = 0; $stallSrc = @{}
foreach ($e in $sel) {
    $n = Norm $e.Msg
    $isStall = $e.Msg -like 'hilo de UI ocupado*'
    if (-not $times.ContainsKey($n)) { $times[$n] = New-Object 'System.Collections.Generic.List[object]' }
    $times[$n].Add($e.Time)
    if ($isStall) {
        $stallN++
        $sm = [regex]::Match($e.Msg, '^hilo de UI ocupado (\d+) ms sin atender mensajes: ([^;]*)')
        if ($sm.Success) {
            $ms = [int]$sm.Groups[1].Value
            if ($ms -gt $stallMax) { $stallMax = $ms }
            $src = Norm $sm.Groups[2].Value.Trim()
            if ($stallSrc.ContainsKey($src)) { $stallSrc[$src]++ } else { $stallSrc[$src] = 1 }
        }
    } elseif ($e.Level -ne 'INFO') {
        $key = $e.Level + '|' + $n + '|' + $e.ExcType
        if ($groups.ContainsKey($key)) {
            $g = $groups[$key]; $g.Count++; $g.Last = $e.Time
        } else {
            $groups[$key] = [pscustomobject]@{ Level = $e.Level; Count = 1; First = $e.Time; Last = $e.Time; Text = $n; ExcType = $e.ExcType; Msg = $e.Msg; Exc = $e.Exc }
        }
    }
}

$out.Add('')
$gl = @($groups.Values | Sort-Object @{ Expression = { if ($_.Level -eq 'ERROR') { 0 } else { 1 } } }, @{ Expression = { $_.Count }; Descending = $true })
$out.Add(("Problemas WARN/ERROR sin contar bloqueos de UI ({0} grupos):" -f $gl.Count))
if ($gl.Count -eq 0) { $out.Add('  ninguno') }
$gcap = $(if ($Detailed) { 1000 } else { 12 })
$gi = 0
foreach ($g in $gl) {
    if ($gi -ge $gcap) { $out.Add(("  (+{0} grupos mas; usar -Detailed)" -f ($gl.Count - $gcap))); break }
    $gi++
    $et = $(if ($g.ExcType) { "  [$($g.ExcType)]" } else { '' })
    $out.Add(("  {0,-5} x{1,-3} {2} -> {3}  {4}{5}" -f $g.Level, $g.Count, (Fmt-T $g.First), (Fmt-T $g.Last), (Cut $g.Text 110), $et))
    if ($Detailed) {
        $out.Add("        msg: " + (Cut $g.Msg 300))
        if ($g.Exc) { $out.Add("        exc: " + (Cut $g.Exc 220)) }
    }
}

# --- Rafagas: >= 8 apariciones en 5 s ---
$bursts = @()
foreach ($kv in $times.GetEnumerator()) {
    $t = $kv.Value
    if ($t.Count -lt 8) { continue }
    $best = 0; $bestStart = 0; $j = 0
    for ($i = 0; $i -lt $t.Count; $i++) {
        while (($t[$i] - $t[$j]).TotalSeconds -gt 5) { $j++ }
        $c = $i - $j + 1
        if ($c -gt $best) { $best = $c; $bestStart = $j }
    }
    if ($best -ge 8) {
        $bursts += [pscustomobject]@{ Text = $kv.Key; Count = $best; Start = $t[$bestStart]; End = $t[$bestStart + $best - 1] }
    }
}
$bursts = @($bursts | Sort-Object Count -Descending)
$out.Add('')
$out.Add(("Rafagas (>= 8 iguales en 5 s): {0}" -f $bursts.Count))
$bi = 0
foreach ($b in $bursts) {
    if ($bi -ge 8 -and -not $Detailed) { $out.Add(("  (+{0} mas)" -f ($bursts.Count - 8))); break }
    $bi++
    $secs = ([math]::Round(($b.End - $b.Start).TotalSeconds, 1)).ToString($inv)
    $out.Add(("  x{0} en {1} s ({2} -> {3})  {4}" -f $b.Count, $secs, $b.Start.ToString('MM-dd HH:mm:ss.fff', $inv), $b.End.ToString('HH:mm:ss.fff', $inv), (Cut $b.Text 110)))
}

# --- Bloqueos de UI ---
$out.Add('')
if ($stallN -eq 0) { $out.Add('Bloqueos de UI: 0') }
else {
    $out.Add(("Bloqueos de UI: {0}; maximo {1} ms. Principales origenes:" -f $stallN, $stallMax))
    foreach ($kv in ($stallSrc.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 3)) {
        $out.Add(("  x{0,-3} {1}" -f $kv.Value, (Cut $kv.Key 110)))
    }
}

if ($nWarn -eq 0 -and $nErr -eq 0 -and $bursts.Count -eq 0) { $out.Add(''); $out.Add('Sin problemas.') }

$out | ForEach-Object { Write-Output $_ }
