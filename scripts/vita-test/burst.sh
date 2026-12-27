#!/bin/bash
# burst.sh TAG : request a burst while playing, then download it
TAG=$1; cd ~/vita-agent-use; export VITA_AGENT_CONFIG_DIR=$HOME/vau-config
R=/tmp/burst-req-$RANDOM.txt; echo go > $R
timeout 30 python3 client/vita_agent.py fs upload $R ux0:data/cmport/burst.req --overwrite --yes >/dev/null 2>&1
timeout 40 python3 client/vita_agent.py input submit ~/cmtools/play.json >/dev/null 2>&1
sleep 6
echo done-$TAG
