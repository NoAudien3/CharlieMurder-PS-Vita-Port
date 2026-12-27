#!/usr/bin/env python3
# pull_tree.py VITA_DIR LOCAL_DIR [deadline_s] : recursive download (skips files already pulled with the same size)
import json, os, subprocess, sys, time
src, dst = sys.argv[1], sys.argv[2]; dl = time.time() + float(sys.argv[3] if len(sys.argv) > 3 else 160)
env = dict(os.environ, VITA_AGENT_CONFIG_DIR=os.path.expanduser('~/vau-config'))
cli = ['python3', os.path.expanduser('~/vita-agent-use/client/vita_agent.py')]
def run(a, t=40):
    r = subprocess.run(cli + a, capture_output=True, text=True, env=env, timeout=t); s = r.stdout
    return json.loads(s[s.index('{'):]) if '{' in s else {}
todo = [''] ; nf = nb = skipped = 0
while todo:
    if time.time() > dl: print('DEADLINE', nf, 'files', nb, 'bytes'); sys.exit(2)
    rel = todo.pop()
    j = run(['fs', 'list', src + ('/' + rel if rel else '')])
    for e in j.get('result', {}).get('entries', []):
        r2 = (rel + '/' if rel else '') + e['name']
        if e['kind'] == 'directory': todo.append(r2); continue
        lp = os.path.join(dst, r2); os.makedirs(os.path.dirname(lp), exist_ok=True)
        if os.path.exists(lp) and os.path.getsize(lp) == int(e['bytes']): skipped += 1; continue
        if time.time() > dl: print('DEADLINE', nf, 'files', nb, 'bytes'); sys.exit(2)
        run(['fs', 'download', src + '/' + r2, lp], 60)
        if os.path.exists(lp) and os.path.getsize(lp) == int(e['bytes']): nf += 1; nb += int(e['bytes'])
        else: print('FAILED', r2)
print('DONE', nf, 'new files', nb, 'bytes', skipped, 'already there')
