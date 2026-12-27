#!/bin/bash
# csburst.sh TAG : (game already at the main menu via charsel.sh) Play Game, wait, burst at character select, stats
TAG=$1; export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
timeout 30 python3 client/vita_agent.py input submit /tmp/x1.json >/dev/null 2>&1; sleep 17
R=/tmp/br-$RANDOM.txt; echo go > $R; timeout 30 python3 client/vita_agent.py fs upload $R ux0:data/cmport/burst.req --overwrite --yes >/dev/null 2>&1; sleep 12
timeout 60 python3 client/vita_agent.py fs download ux0:data/cmport/burst-0.raw /tmp/cs-$TAG.raw >/dev/null 2>&1
python3 ~/cmtools/flash.py /tmp/cs-$TAG.raw | sed -n 1,2p | cut -c1-150; python3 ~/cmtools/flicker.py /tmp/cs-$TAG.raw | cut -c1-130
