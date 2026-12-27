#!/usr/bin/env python3
# flash.py burst.raw [out.png]: find single-frame outliers in a 1/8-scale vblank burst
import sys, struct
W,H,N=120,68,240
d=open(sys.argv[1],'rb').read(); rec=(2+W*H)*4
fr=[]; addrs=[]
for k in range(len(d)//rec):
    r=d[k*rec:(k+1)*rec]; idx,addr=struct.unpack_from('<II',r,0); addrs.append(addr)
    px=struct.unpack_from('<%dI'%(W*H),r,8)
    fr.append([((p&255)+((p>>8)&255)+((p>>16)&255))//3 for p in px])
def diff(a,b): return sum(abs(x-y) for x,y in zip(a,b))/len(a)
flips=sum(1 for i in range(1,len(addrs)) if addrs[i]!=addrs[i-1])
print(f"frames={len(fr)} buffer flips={flips} (~{flips/len(fr)*60:.1f} fps) distinct buffers={len(set(addrs))}")
mean=[sum(f)/len(f) for f in fr]
out=[]
for i in range(1,len(fr)-1):
    a,b=diff(fr[i],fr[i-1]),diff(fr[i],fr[i+1]); c=diff(fr[i-1],fr[i+1])
    if min(a,b)>12 and c<min(a,b)*0.4: out.append((i,round(a,1),round(b,1),round(c,1),round(mean[i],1)))
print("flash candidates (frame, d_prev, d_next, d_prev_next, mean):", out[:20], "count", len(out))
print("mean luminance min/max", round(min(mean),1), round(max(mean),1))
if len(sys.argv)>2 and out:
    from PIL import Image
    i=out[0][0]; im=Image.new('RGB',(W*3,H))
    for j,f in enumerate((i-1,i,i+1)):
        r=d[f*rec+8:(f+1)*rec]; px=struct.unpack('<%dI'%(W*H),r)
        im.paste(Image.frombytes('RGBA',(W,H),struct.pack('<%dI'%(W*H),*px)).convert('RGB'),(j*W,0))
    im.resize((W*9,H*3)).save(sys.argv[2])
