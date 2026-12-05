#!/bin/sh
# Corre todas las técnicas con --measure, una a la vez (no en paralelo: falsearía la CPU).
cd "$(dirname "$0")"
EXE=bin/Release/net10.0-windows10.0.22621.0/BorderRenderProbe.exe
for spec in a: a2: b1-solid: b1-accent: b1-sys:-fa b1-mica:-fa b2-solid: b2-accent: b2-sys:-fa c2-host: c2-solid: c2-mica:; do
  t=${spec%%:*}; tag=${spec#*:}
  if [ "$tag" = "-fa" ]; then FA=1; else FA=0; fi
  echo "$(date +%T) start $t$tag" >> results/run.log
  PROBE_FORCEACTIVE=$FA PROBE_TAG=$tag timeout 200 $EXE $t --measure --idle 60 --anim 30
  echo "$(date +%T) end $t$tag exit $?" >> results/run.log
done
echo done >> results/run.log
