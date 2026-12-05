# Spike T2b: costo en DWM (CPU de dwm.exe y GPU 3D de dwm + probe) con la isla central animando cada 2 s.
# Línea base sin probe, después cada técnica. Contadores en español (Windows es-ES).
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$exe = Join-Path $dir 'bin\Release\net10.0-windows10.0.22621.0\BorderRenderProbe.exe'
$out = Join-Path $dir 'results\dwm-cost.csv'
"tech,mode,dwmCpuPct,dwmGpu3dPct,probeGpu3dPct" | Set-Content $out -Encoding utf8
$dwmPid = (Get-Process dwm).Id

function Measure-Dwm([string]$tech, [string]$mode, [int]$probePid) {
    $paths = '\Proceso(dwm)\% de tiempo de procesador', '\GPU Engine(*engtype_3D)\Utilization Percentage'
    $samples = Get-Counter $paths -SampleInterval 1 -MaxSamples 20
    $cpu = @(); $gpu = @(); $pg = @()
    foreach ($set in $samples) {
        $cs = $set.CounterSamples
        $cpu += ($cs | Where-Object { $_.Path -like '*proceso(dwm)*' }).CookedValue
        $gpu += ($cs | Where-Object { $_.Path -like "*pid_$($dwmPid)_*" } | Measure-Object CookedValue -Sum).Sum
        if ($probePid) { $pg += ($cs | Where-Object { $_.Path -like "*pid_$($probePid)_*" } | Measure-Object CookedValue -Sum).Sum } else { $pg += 0 }
    }
    $a = ($cpu | Measure-Object -Average).Average; $b = ($gpu | Measure-Object -Average).Average; $c = ($pg | Measure-Object -Average).Average
    "$tech,$mode,$([math]::Round($a,2)),$([math]::Round($b,2)),$([math]::Round($c,2))" | Add-Content $out -Encoding utf8
}

Measure-Dwm 'baseline' 'none' 0
$runs = @(@('a', ''), @('a2', ''), @('b1-solid', ''), @('b1-accent', ''), @('b1-sys', '1'), @('b2-accent', ''), @('c2-host', ''), @('c2-solid', ''), @('c2-mica', ''))
foreach ($r in $runs) {
    foreach ($mode in 'idle', 'anim') {
        $env:PROBE_FORCEACTIVE = $r[1]; $env:PROBE_TAG = '-dwm'
        $env:PROBE_ANIMATE = if ($mode -eq 'anim') { '1' } else { '' }
        $p = Start-Process $exe -ArgumentList $r[0], '--hold', '27' -PassThru
        Start-Sleep -Seconds 4
        Measure-Dwm $r[0] $mode $p.Id
        $p.WaitForExit(15000) | Out-Null
        if (-not $p.HasExited) { $p.Kill() }
    }
}
Remove-Item Env:PROBE_ANIMATE, Env:PROBE_FORCEACTIVE, Env:PROBE_TAG -ErrorAction SilentlyContinue
"done" | Add-Content $out -Encoding utf8
