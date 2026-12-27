#!/bin/bash
# shot.sh NAME : ask the running game for a frame capture, download it, convert to PNG in vita-port/diag/NAME.png
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
D="$HOME/mnt/Charlie Murder/vita-port/diag"; mkdir -p "$D"
before=$(timeout 20 python3 client/vita_agent.py fs list ux0:data/cmport 2>/dev/null | grep -o '"name":"shot-[0-9]*.raw","kind":"file","bytes":"[0-9]*","mode":[0-9]*,"attributes":0,"modified":"[^"]*"' | sort -t'"' -k16 | tail -1)
R=/tmp/shotreq-$$-$RANDOM; date +%s%N > $R; timeout 30 python3 client/vita_agent.py fs upload --overwrite --yes $R ux0:data/cmport/shot.req >/dev/null 2>&1; rm -f $R
sleep 3
latest=$(timeout 20 python3 client/vita_agent.py fs list ux0:data/cmport 2>/dev/null | python3 -c "
import sys,json
e=[x for x in json.load(sys.stdin)['result']['entries'] if x['name'].startswith('shot-')]
e.sort(key=lambda x:x['modified']); print(e[-1]['name'] if e else '')")
timeout 60 python3 client/vita_agent.py fs download ux0:data/cmport/$latest /tmp/shot.raw >/dev/null 2>&1
python3 - "$D/$1.png" <<'P'
import zlib,struct,sys
d=open('/tmp/shot.raw','rb').read(); h=d.index(b'\n'); _,w,hh,stride,_=d[:h].split(); w,hh,stride=int(w),int(hh),int(stride); px=d[h+1:]
raw=b''.join(b'\x00'+bytes(b for i in range(0,w*4,4) for b in px[(y*stride)*4+i:(y*stride)*4+i+3]) for y in range(hh))
def ch(t,x): return struct.pack('>I',len(x))+t+x+struct.pack('>I',zlib.crc32(t+x)&0xffffffff)
open(sys.argv[1],'wb').write(b'\x89PNG\r\n\x1a\n'+ch(b'IHDR',struct.pack('>IIBBBBB',w,hh,8,2,0,0,0))+ch(b'IDAT',zlib.compress(raw,6))+ch(b'IEND',b''))
print('saved', sys.argv[1], 'from', '$latest' if False else '')
P
echo "from $latest"
