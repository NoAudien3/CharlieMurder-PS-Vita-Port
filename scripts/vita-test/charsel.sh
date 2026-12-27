#!/bin/bash
# charsel.sh ENV... : launch with the user env + extras and go to the character select screen (join screen)
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
F=/tmp/env-cs-$RANDOM.txt; (cat ~/cmlogs/env.user.txt; for x in "$@"; do echo "$x"; done) > $F
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1; sleep 10
timeout 30 python3 client/vita_agent.py fs upload $F ux0:data/cmport/env.txt --overwrite --yes 2>&1 | grep -o '"complete":true'
timeout 30 python3 client/vita_agent.py app launch CMRD00001 2>&1 | grep -o '"confirmed":[a-z]*'
sleep 42
echo '{"events":[{"at_us":0,"buttons":["CROSS"]},{"at_us":150000,"buttons":[]},{"at_us":3000000,"buttons":["CROSS"]},{"at_us":3150000,"buttons":[]},{"at_us":6000000,"buttons":["CROSS"]},{"at_us":6150000,"buttons":[]}]}' > /tmp/cs3.json
timeout 30 python3 client/vita_agent.py input submit /tmp/cs3.json >/dev/null 2>&1
sleep 6; echo at-select
