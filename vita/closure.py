"""CM-VITA: print the transitive assembly-reference closure of a root assembly
(file names, CoreLib first) from one directory. Missing references are reported on stderr."""
import os
import sys

import dnfile


def refs(path):
    pe = dnfile.dnPE(path)
    md = pe.net.mdtables
    out = []
    if md.AssemblyRef:
        for r in md.AssemblyRef.rows:
            n = r.Name
            out.append(str(n.value) if hasattr(n, "value") else str(n))
    pe.close()
    return out


def main():
    d, root = sys.argv[1], sys.argv[2]
    files = {}
    for f in os.listdir(d):
        base, ext = os.path.splitext(f)
        if ext.lower() in (".dll", ".exe"):
            files[base] = f
    seen, order, todo = set(), [], [os.path.splitext(root)[0]]
    while todo:
        a = todo.pop()
        if a in seen:
            continue
        seen.add(a)
        if a not in files:
            print("closure: missing reference " + a, file=sys.stderr)
            continue
        order.append(files[a])
        todo.extend(refs(os.path.join(d, files[a])))
    if "System.Private.CoreLib" in files and "System.Private.CoreLib" not in seen:
        order.append(files["System.Private.CoreLib"])
    order.sort(key=lambda f: (f != "System.Private.CoreLib.dll", f.lower()))
    print("\n".join(order))


main()
