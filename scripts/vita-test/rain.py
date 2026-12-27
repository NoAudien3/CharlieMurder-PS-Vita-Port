import re,sys
L=open(sys.argv[1]).read().split('\n')
t0=None
for l in L:
    m=re.match(r'\s*([\d.]+) C> Got cue: rain$',l)
    if m: t0=float(m.group(1))
rows=[];perf=[];f3=[]
for l in L:
    m=re.match(r'\s*([\d.]+) C> FRAMESTATS (\d+) frames: update ([\d.]+) ms/frame.*draw ([\d.]+) ms, present ([\d.]+) ms, wall ([\d.]+) ms, sprites (\d+)',l)
    if m and t0+5<=float(m.group(1))<=t0+65: rows.append([float(x) for x in m.groups()])
    m=re.match(r'\s*([\d.]+) PERF.*fps=([\d.]+).*game-cpu ([\d.]+) ms fna3d ([\d.]+) ms.*\[([A-Za-z-]+)\]',l)
    if m and t0+5<=float(m.group(1))<=t0+65: perf.append((float(m.group(2)),float(m.group(3)),float(m.group(4)),m.group(5)))
n=len(rows); print('rain',t0,'windows',n)
for i,k in [(2,'update'),(3,'draw'),(4,'present'),(5,'wall'),(6,'sprites')]: print(k, round(sum(r[i] for r in rows)/n,2))
print('fps(1000/wall)', round(1000/(sum(r[5] for r in rows)/n),1), '| PERF fps min/avg', min(p[0] for p in perf), round(sum(p[0] for p in perf)/len(perf),1), '| fna3d', round(sum(p[2] for p in perf)/len(perf),2), '| tags', {t:sum(1 for p in perf if p[3]==t) for t in set(p[3] for p in perf)})
