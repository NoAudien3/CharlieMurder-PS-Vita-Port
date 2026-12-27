#!/bin/bash
# upload update/FNA.dll to the app's managed folder (game closed first)
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1
for i in 1 2 3; do r=$(timeout 40 python3 client/vita_agent.py fs upload "$HOME/mnt/Charlie Murder/vita-port/update/FNA.dll" ux0:app/CMRD00001/managed/FNA.dll --overwrite --yes --skip-hash 2>&1 | grep -o '"complete":[a-z]*'); [ "$r" = '"complete":true' ] && { echo FNA-OK; exit 0; }; done; echo FNA-FAIL
