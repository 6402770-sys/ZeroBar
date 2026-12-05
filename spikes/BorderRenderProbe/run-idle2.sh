#!/bin/sh
# Segunda pasada: reposo en tramos de 10 s (para ver si el costo en reposo es un pico único o constante).
cd "$(dirname "$0")"
EXE=bin/Release/net10.0-windows10.0.22621.0/BorderRenderProbe.exe
for t in a a2 b1-accent b2-solid c2-host c2-solid c2-mica; do
  PROBE_TAG=-r2 timeout 200 $EXE $t --measure --idle 60 --anim 4
  echo "$(date +%T) r2 $t $?" >> results/run.log
done
PROBE_RGN_ROUND=1 PROBE_TAG=-rgnround timeout 200 $EXE a2 --measure --idle 10 --anim 4
PROBE_RGN_ROUND=1 PROBE_TAG=-rgnround timeout 200 $EXE c2-host --measure --idle 10 --anim 4
echo "r2 done" >> results/run.log
