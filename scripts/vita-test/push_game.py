"""Upload the owner's Charlie Murder files to ux0:data/cmport/game/ through vita-agent-use. Resumable: skips files
whose size on the Vita already matches. Progress -> ~/cmtools/push.log"""
import json, os, subprocess, sys, time
SRC = os.path.expanduser("~/mnt/Charlie Murder")
DST = "ux0:data/cmport/game"
CLI = [sys.executable, os.path.expanduser("~/vita-agent-use/client/vita_agent.py")]
SKIP_DIRS = {"vita-port", "x86", "x64"}
log = open(os.path.expanduser("~/cmtools/push.log"), "a", buffering=1)
import io, contextlib
sys.path.insert(0, os.path.expanduser("~/vita-agent-use/client"))
import vita_agent
def run(*a, timeout=900):
    buf = io.StringIO()
    try:
        with contextlib.redirect_stdout(buf):
            vita_agent.main(list(a))
    except SystemExit:
        pass
    except Exception as e:
        return {"status": "exception", "raw": repr(e)[:300]}
    out = (buf.getvalue().strip().splitlines() or [""])[-1]
    try: return json.loads(out)
    except Exception: return {"status": "unparsed", "raw": out[:300]}
def vita_sizes(d):
    r = run("fs", "list", d)
    res = r.get("result", {}) if isinstance(r, dict) else {}
    return {e["name"]: int(e.get("size") or e.get("bytes") or -1) for e in res.get("entries", []) if isinstance(e, dict) and "name" in e}
files = []
for root, dirs, fs in os.walk(SRC):
    dirs[:] = sorted(d for d in dirs if not (root == SRC and d in SKIP_DIRS))
    for f in sorted(fs):
        files.append(os.path.relpath(os.path.join(root, f), SRC))
total = sum(os.path.getsize(os.path.join(SRC, f)) for f in files)
log.write("START %d files, %.1f MiB\n" % (len(files), total / 1048576))
run("fs", "mkdir", DST)
made = {DST}; cache = {}
done_bytes = 0; t0 = time.time()
for i, rel in enumerate(files):
    src = os.path.join(SRC, rel); size = os.path.getsize(src)
    vrel = rel.replace(os.sep, "/"); vdir = DST + ("/" + os.path.dirname(vrel) if os.path.dirname(vrel) else "")
    parts = vdir[len(DST):].strip("/").split("/") if vdir != DST else []
    cur = DST
    for p in parts:
        cur += "/" + p
        if cur not in made: run("fs", "mkdir", cur); made.add(cur)
    if vdir not in cache: cache[vdir] = vita_sizes(vdir)
    if cache[vdir].get(os.path.basename(vrel)) == size:
        done_bytes += size; continue
    for attempt in range(3):
        r = run("fs", "upload", src, DST + "/" + vrel, "--skip-hash")
        if isinstance(r, dict) and (r.get("complete") or (r.get("result") or {}).get("complete")): break
        log.write("RETRY %s: %s\n" % (vrel, json.dumps(r)[:300])); time.sleep(2)
    else:
        log.write("FAIL %s\n" % vrel); continue
    done_bytes += size
    el = time.time() - t0
    log.write("%d/%d %.1f/%.1f MiB %.1f MiB/s %s\n" % (i + 1, len(files), done_bytes / 1048576, total / 1048576, done_bytes / 1048576 / max(el, 1), vrel))
log.write("DONE in %.0f s\n" % (time.time() - t0))
