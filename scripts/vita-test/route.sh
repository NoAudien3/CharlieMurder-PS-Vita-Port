#!/bin/bash
# route.sh TAG [tailwait]: boot new eboot, drive CROSS presses into gameplay, collect log -> cmlogs/TAG.txt
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
TAG=$1; W=${2:-130}
$HOME/cmtools/boottest.sh 115 > $HOME/cmlogs/$TAG.boot 2>&1
python3 client/vita_agent.py input submit $HOME/cmtools/seq.json >/dev/null 2>&1
sleep 30
python3 client/vita_agent.py input submit $HOME/cmtools/seq.json >/dev/null 2>&1
sleep $W
for i in 1 2 3; do r=$(timeout 25 python3 client/vita_agent.py fs download --live ux0:data/cmport/log.txt $HOME/cmlogs/$TAG.txt 2>&1 | tail -1); echo "$r" | grep -q '"status":"ok"' && break; done
python3 client/vita_agent.py app list 2>&1 | grep -c CMRD00001 > $HOME/cmlogs/$TAG.alive
echo DONE > $HOME/cmlogs/$TAG.done
