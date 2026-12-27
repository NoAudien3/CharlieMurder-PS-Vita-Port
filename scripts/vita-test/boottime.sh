#!/bin/bash
# boottime.sh TAG : cold launch, wait 60 s, report when the game's first frame appeared (from log.txt)
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
timeout 30 python3 client/vita_agent.py app close CMRD00001 >/dev/null 2>&1; sleep 10
TAG=$1; shift; F=/tmp/env-bt-$RANDOM.txt; (cat ~/cmlogs/env.user.txt; for x in "$@"; do echo "$x"; done) > $F
timeout 30 python3 client/vita_agent.py fs upload $F ux0:data/cmport/env.txt --overwrite --yes >/dev/null 2>&1
set -- "$TAG"
timeout 30 python3 client/vita_agent.py app launch CMRD00001 >/dev/null 2>&1
sleep 60
timeout 25 python3 client/vita_agent.py fs download --live ux0:data/cmport/log.txt /tmp/bt-$1.txt >/dev/null 2>&1
python3 - /tmp/bt-$1.txt $1 <<'P'
import re,sys
L=open(sys.argv[1],errors='replace').read().splitlines()
b=[l for l in L if 'BEGIN' in l][0].split()[4] if any('BEGIN' in l for l in L) else '?'
ff=None
for l in L:
  m=re.match(r'\s*([\d.]+) PERF frames=(\d+) .*last-present=(\d+) ms',l)
  if m and int(m.group(2))>0: ff=l; break
prev=[l for l in L if 'PERF frames=0' in l]
t0=float(prev[-1].split()[0]) if prev else 0
m=re.match(r'\s*([\d.]+) PERF frames=(\d+)',ff)
ffr=float(m.group(1))-int(m.group(2))/60.0
pd=[l for l in L if 'phase startup done' in l]
print(sys.argv[2],'build',b,'| first frame ~%.1f s (sample %s s, %s frames)'%(ffr,m.group(1),m.group(2)))
P
