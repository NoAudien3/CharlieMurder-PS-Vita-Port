#!/bin/bash
# restore the unpatched CharlieMurder.exe on the Vita
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
timeout 20 python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1
for t in $HOME/vau-config/pc/transfers/*.json; do grep -q 'managed/CharlieMurder.exe' "$t" 2>/dev/null && mv "$t" $HOME/vau-config/pc/transfers-stuck/; done
for i in 1 2 3 4; do r=$(timeout 25 python3 client/vita_agent.py fs upload $HOME/cmlogs/CharlieMurder-orig.exe ux0:app/CMRD00001/managed/CharlieMurder.exe --overwrite --yes --skip-hash 2>&1 | tail -1); echo "$r" | grep -q '"complete":true' && { echo EXE-ORIG; exit 0; }; done; echo EXE-FAIL
