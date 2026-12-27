#!/bin/bash
# abfull.sh PHASE TAG ENV... ; PHASE=run (route into the level) or PHASE=fetch (60 s later: stats)
PH=$1; TAG=$2; shift 2
if [ "$PH" = run ]; then timeout 172 ~/cmtools/levelrun.sh "$@" 2>&1 | tail -1; exit; fi
~/cmtools/abfetch.sh $TAG
L=/tmp/ab-$TAG.txt
grep FRAMESTATS $L | tail -6 | grep -o "update [0-9.]* ms\|draw [0-9.]* ms\|present [0-9.]* ms\|wall [0-9.]* ms" | paste - - - - | sort | uniq -c | sort -rn | head -3
grep "CMTHREAD" $L | grep -v effect | tail -2 | cut -c1-240
