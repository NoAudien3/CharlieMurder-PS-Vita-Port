#!/bin/bash
# dep.sh MD5 [ENV_EXTRA...]: check update/eboot.bin md5, write env (base + extras), upload, force-upload eboot, launch
want=$1; shift
have=$(md5sum "$HOME/mnt/Charlie Murder/vita-port/update/eboot.bin" | cut -c1-32)
[ "$have" != "$want" ] && { echo "EBOOT-MD5-MISMATCH $have"; exit 1; }
cd $HOME/cmtools; cp env-noprof.txt env.txt; for e in "$@"; do echo "$e" >> env.txt; done
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1
timeout 25 python3 client/vita_agent.py fs upload $HOME/cmtools/env.txt ux0:data/cmport/env.txt --overwrite --yes --skip-hash 2>&1 | grep -o '"complete":[a-z]*'
FORCE=1 timeout 140 $HOME/cmtools/t1.sh
