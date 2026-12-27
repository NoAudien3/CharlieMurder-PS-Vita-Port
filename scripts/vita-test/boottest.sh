#!/bin/bash
# boottest.sh: upload update/eboot.bin, launch, wait, report GOOD if the game reached "Loading: sprites"
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
U="$HOME/mnt/Charlie Murder/vita-port/update"
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1
for t in $HOME/vau-config/pc/transfers/*.json; do grep -q '"ux0:app/CMRD00001/eboot.bin"' "$t" 2>/dev/null && mv "$t" $HOME/vau-config/pc/transfers-stuck/; done
ok=0; for i in 1 2 3 4 5 6 7 8; do r=$(timeout 20 python3 client/vita_agent.py fs upload "$U/eboot.bin" ux0:app/CMRD00001/eboot.bin --overwrite --yes --skip-hash 2>&1 | tail -1); echo "$r" | grep -q '"complete":true' && { ok=1; break; }; done
[ $ok = 1 ] || { echo UPLOADFAIL; exit 1; }
python3 client/vita_agent.py app launch CMRD00001 >/dev/null 2>&1
sleep ${1:-45}
for i in 1 2 3; do r=$(timeout 25 python3 client/vita_agent.py fs download --live ux0:data/cmport/log.txt $HOME/cmlogs/bt.txt 2>&1 | tail -1); echo "$r" | grep -q '"status":"ok"' && break; done
head -1 $HOME/cmlogs/bt.txt | cut -c30-60
if grep -q "Loading: sprites" $HOME/cmlogs/bt.txt; then echo GOOD; else echo BAD; tail -2 $HOME/cmlogs/bt.txt | cut -c1-120; fi
