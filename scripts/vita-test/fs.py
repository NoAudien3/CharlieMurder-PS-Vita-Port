import re,sys
t0=float(sys.argv[2]); rows=[]
for l in open(sys.argv[1]):
  if 'FRAMESTATS' not in l: continue
  t=float(l.split()[0])
  if t<t0: continue
  m=re.search(r'update ([\d.]+) ms/frame.*draw ([\d.]+) ms.*wall ([\d.]+) ms, sprites (\d+)',l)
  rows.append([float(x) for x in m.groups()])
n=len(rows); 
if n: print(n,'samples: update %.1f draw %.1f wall %.1f (%.1f fps) sprites %.0f'%tuple([sum(r[i] for r in rows)/n for i in range(3)]+[1000/(sum(r[2] for r in rows)/n)]+[sum(r[3] for r in rows)/n]))
