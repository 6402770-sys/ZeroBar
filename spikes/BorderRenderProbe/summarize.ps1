# Spike T2b: tabla resumen de results/*.json (markdown).
$dir = Join-Path $PSScriptRoot 'results'
"| técnica | AA claro r4/r12/r24 | reposo ciclos/s (% núcleo) | anim ciclos/s (% núcleo) | cpuMs reposo/anim | private MB | WS MB | cuadros >25 ms | cuadros/anim | hueco | esquina(1,1) |"
"|---|---|---|---|---|---|---|---|---|---|---|"
Get-ChildItem $dir -Filter *.json | ForEach-Object {
    $j = Get-Content $_.FullName -Raw | ConvertFrom-Json
    $n = $_.BaseName
    $aa = "$($j.aa.light_r4.intermediate)/$($j.aa.light_r12.intermediate)/$($j.aa.light_r24.intermediate)"
    $i = '{0:N1} M ({1:N3} %)' -f ($j.idle.cyclesPerSec / 1e6), $j.idle.'pctOneCore@4.69GHz'
    $a = '{0:N1} M ({1:N2} %)' -f ($j.anim.cyclesPerSec / 1e6), $j.anim.'pctOneCore@4.69GHz'
    $c = '{0:N0}/{1:N0}' -f $j.idle.cpuMs, $j.anim.cpuMs
    "| $n | $aa | $i | $a | $c | $('{0:N0}' -f $j.privateMB) | $('{0:N0}' -f $j.workingSetMB) | $($j.frames.'over25ms(60Hz perdido)') | $('{0:N1}' -f $j.frames.framesPorAnimacion) | $($j.hit.huecoEntreIslas) | $($j.hit.'esquinaFuera(1,1)') |"
}
