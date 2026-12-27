#!/bin/bash
# levelrun.sh EXTRA_ENV_LINE... : set env (user env + unsync off + extras), launch, route into the save's level, wait
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
F=/tmp/env-lr-$RANDOM.txt; (cat ~/cmlogs/env.user.txt; for x in "$@"; do echo "$x"; done) > $F
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1; sleep 10
timeout 30 python3 client/vita_agent.py fs upload $F ux0:data/cmport/env.txt --overwrite --yes 2>&1 | grep -o '"complete":true'
timeout 30 python3 client/vita_agent.py app launch CMRD00001 2>&1 | grep -o '"confirmed":[a-z]*'
sleep 40; timeout 40 python3 client/vita_agent.py input submit ~/cmtools/seq.json >/dev/null 2>&1
sleep 25; timeout 40 python3 client/vita_agent.py input submit ~/cmtools/seq.json >/dev/null 2>&1
echo routed
