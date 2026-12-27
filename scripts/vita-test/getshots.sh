#!/bin/bash
# getshots.sh PREFIX N... : download shot-N.raw from the Vita, save as vita-port/diag/PREFIX-N.png, print brightness
export VITA_AGENT_CONFIG_DIR=$HOME/vau-config; cd $HOME/vita-agent-use
D="$HOME/mnt/Charlie Murder/vita-port/diag"; p=$1; shift
for n in "$@"; do rm -f /tmp/g$n.raw; timeout 60 python3 client/vita_agent.py fs download ux0:data/cmport/shot-$n.raw /tmp/g$n.raw >/dev/null 2>&1
python3 - /tmp/g$n.raw "$D/$p-$n.png" <<'P'
import zlib,struct,sys
d=open(sys.argv[1],'rb').read(); h=d.index(b'\n'); _,w,hh,stride,_=d[:h].split(); w,hh,stride=int(w),int(hh),int(stride); px=d[h+1:]
s=[px[i] for i in range(0,len(px),4*997)]; print(sys.argv[2].split('/')[-1], 'mean', sum(s)//max(1,len(s)))
raw=b''.join(b'\x00'+bytes(b for i in range(0,w*4,4) for b in px[(y*stride)*4+i:(y*stride)*4+i+3]) for y in range(hh))
def ch(t,x): return struct.pack('>I',len(x))+t+x+struct.pack('>I',zlib.crc32(t+x)&0xffffffff)
open(sys.argv[2],'wb').write(b'\x89PNG\r\n\x1a\n'+ch(b'IHDR',struct.pack('>IIBBBBB',w,hh,8,2,0,0,0))+ch(b'IDAT',zlib.compress(raw,6))+ch(b'IEND',b''))
P
done
