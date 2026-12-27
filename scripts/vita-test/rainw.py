import re,sys
L=open(sys.argv[1]).read().split('\n'); t0=None
for l in L:
    m=re.match(r'\s*([\d.]+) C> Got cue: rain$',l)
    if m: t0=float(m.group(1))
w=[]
for l in L:
    m=re.match(r'\s*([\d.]+) C> FRAMESTATS (\d+) frames: update ([\d.]+).*draw ([\d.]+) ms, present ([\d.]+) ms, wall ([\d.]+) ms, sprites (\d+)',l)
    if m and t0+5<=float(m.group(1))<=t0+65: w.append((round(float(m.group(1))-t0),float(m.group(3)),float(m.group(4)),float(m.group(5)),float(m.group(6)),int(m.group(7))))
print(sys.argv[1].split('/')[-1], ' '.join(f"{a}:{e}/{f}" for a,b,c,d,e,f in w))
s=[x for x in w if 540<=x[5]<=600]
if s: print('  steady (540-600 sprites, n=%d): update %.2f draw %.2f present %.2f wall %.2f'%(len(s),*[sum(x[i] for x in s)/len(s) for i in (1,2,3,4)]))
