#!/usr/bin/env python3
# flicker.py burst.raw... : per-pixel one-frame excursions (pixel jumps >60 away and comes back within 20 of before)
import sys, struct
W,H=120,68
for fn in sys.argv[1:]:
    d=open(fn,'rb').read(); rec=(2+W*H)*4; n=len(d)//rec
    fr=[]; ad=[]
    for k in range(n):
        ad.append(struct.unpack_from('<I',d,k*rec+4)[0])
        px=struct.unpack_from('<%dI'%(W*H),d,k*rec+8)
        fr.append([((p&255)+((p>>8)&255)+((p>>16)&255))//3 for p in px])
    # compare distinct presented frames only (skip repeats of the same buffer contents)
    uniq=[fr[0]]
    for k in range(1,n):
        if fr[k]!=uniq[-1]: uniq.append(fr[k])
    hits=[]
    for i in range(1,len(uniq)-1):
        a,b,c=uniq[i-1],uniq[i],uniq[i+1]
        cnt=sum(1 for x,y,z in zip(a,b,c) if abs(y-x)>60 and abs(y-z)>60 and abs(x-z)<20)
        if cnt>=20: hits.append((i,cnt))
    print(fn, "distinct frames", len(uniq), "frames with >=20 flickering pixels:", len(hits), hits[:12])
