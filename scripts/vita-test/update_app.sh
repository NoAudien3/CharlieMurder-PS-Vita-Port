#!/bin/bash
# Update files of the installed port in place (user-approved): update_app.sh <relpath>... (from vita-port/update/)
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
U="$HOME/mnt/Charlie Murder/vita-port/${CM_UPD:-update}"
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1; sleep 1
for f in "$@"; do
  # a new build: drop any earlier transfer record for this destination (retries below still resume)
  for t in $HOME/vau-config/pc/transfers/*.json; do [ -f "$t" ] && grep -q "\"ux0:app/CMRD00001/$f\"" "$t" && mv "$t" $HOME/vau-config/pc/transfers-stuck/; done
  for i in 1 2 3 4 5; do
    for t in $HOME/vau-config/pc/transfers/*.json; do [ -f "$t" ] && grep -q "\"ux0:app/CMRD00001/$f\"" "$t" && grep -q '"phase":"done"' "$t" && rm -f "$t"; done
    r=$(timeout 60 python3 client/vita_agent.py fs upload "$U/$f" "ux0:app/CMRD00001/$f" --overwrite --yes --skip-hash 2>&1 | tail -1)
    if echo "$r" | grep -q '"complete":true'; then echo "updated $f"; break; fi
    echo "retry $f: $(echo "$r" | grep -oE 'code -?[0-9]+|Confirmed bytes: [0-9/]+' | head -2 | tr '\n' ' ')"; sleep 2
  done
done
