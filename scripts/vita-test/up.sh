#!/bin/bash
# up.sh: close game, upload update/eboot.bin with resume (keeps transfer state), print DONE
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1
for i in $(seq 1 7); do r=$(timeout 22 python3 client/vita_agent.py fs upload "$HOME/mnt/Charlie Murder/vita-port/update/eboot.bin" ux0:app/CMRD00001/eboot.bin --overwrite --yes --skip-hash 2>&1 | tail -1); echo "$r" | grep -q '"complete":true' && { echo DONE; exit 0; }; echo "$r" | grep -qi "stale\|does not match" && for t in $HOME/vau-config/pc/transfers/*.json; do grep -q '"ux0:app/CMRD00001/eboot.bin"' "$t" 2>/dev/null && mv "$t" $HOME/vau-config/pc/transfers-stuck/; done; done; echo NOTDONE
