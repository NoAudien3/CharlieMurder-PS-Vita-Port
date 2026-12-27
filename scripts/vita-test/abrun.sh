#!/bin/bash
# abrun.sh TAG ENV... : levelrun, then 55 s of play-idle, then fetch log and summarise
TAG=$1; shift
timeout 110 ~/cmtools/levelrun.sh "$@" >/dev/null 2>&1
sleep 50
cd ~/vita-agent-use; export VITA_AGENT_CONFIG_DIR=$HOME/vau-config
L=/tmp/ab-$TAG.txt; timeout 25 python3 client/vita_agent.py fs download --live ux0:data/cmport/log.txt $L >/dev/null 2>&1
T=$(tail -1 $L | awk '{print int($1)}')
echo "$TAG $(grep -o 'build [0-9-]*' $L | head -1) t=$T"
python3 ~/cmtools/fpsstat.py $L $((T-45)) $T
grep PERF $L | tail -20 | grep -o "game-cpu [0-9.]*\|[0-9]* draws" | paste - - | awk '{c+=$2; d+=$3; n++} END {printf "avg game-cpu %.1f ms, %.0f draws/frame over %d samples\n", c/n, d/n, n}'
