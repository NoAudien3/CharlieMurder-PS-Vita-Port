import re,sys
# fpsstat.py LOG T0 T1 : PERF fps over a time window, pool overruns, tags
f,t0,t1=sys.argv[1],float(sys.argv[2]),float(sys.argv[3])
fps=[];tags={};over=0
for l in open(f,errors='replace'):
    m=re.match(r'\s*([0-9.]+) (.*)',l)
    if not m: continue
    t=float(m.group(1)); rest=m.group(2)
    if not(t0<=t<=t1): continue
    if 'Circular pool overrun' in rest: over+=1
    p=re.search(r'PERF frames=\d+ fps=([0-9.]+).*\[([A-Za-z-]+)\]',rest)
    if p: fps.append(float(p.group(1))); tags[p.group(2)]=tags.get(p.group(2),0)+1
fps=[x for x in fps if x>0]
if fps: print(f"n={len(fps)} mean={sum(fps)/len(fps):.1f} min={min(fps):.1f} at60={sum(1 for x in fps if x>=59)/len(fps)*100:.0f}% overruns={over} tags={tags}")
