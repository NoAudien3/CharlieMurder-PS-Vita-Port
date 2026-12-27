#!/bin/bash
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use; T=$1
timeout 25 python3 client/vita_agent.py fs download --live ux0:data/cmport/log.txt $HOME/cmlogs/$T.txt >/dev/null 2>&1
L=$HOME/cmlogs/$T.txt; head -1 $L | cut -c30-70
n=$(grep -n "Writing\.\.\." $L | head -1 | cut -d: -f1)
if [ -z "$n" ]; then echo "NOWRITE (last: $(tail -1 $L | cut -c1-80))"; exit; fi
after=$(tail -n +$n $L | grep -c "FRAMESTATS")
[ $after -ge 10 ] && echo "GOOD after=$after" || echo "BAD after=$after"
