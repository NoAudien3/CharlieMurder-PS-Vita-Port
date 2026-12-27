#!/usr/bin/env python3
# pltcheck.py DUMP ELF : verify every resolved CharlieMurder PLT jump slot points at the method its PLT symbol names
import gzip,struct,sys,subprocess,re,bisect
raw=open(sys.argv[1],'rb').read(); d=gzip.decompress(raw) if raw[:2]==b'\x1f\x8b' else raw
elf=sys.argv[2]
phnum=struct.unpack_from('<H',d,44)[0]; phoff=struct.unpack_from('<I',d,28)[0]
segs=[];notes={}
for i in range(phnum):
    t,off,va,pa,fs,ms,fl,al=struct.unpack_from('<8I',d,phoff+32*i)
    if t==1: segs.append((va,fs,off))
    if t==4:
        p=off
        while p<off+fs:
            nsz,dsz,ty=struct.unpack_from('<3I',d,p); name=d[p+12:p+12+nsz].rstrip(b'\0').decode()
            dp=p+12+((nsz+3)&~3); notes[name]=(dp,dsz); p=dp+((dsz+3)&~3)
def w(a):
    for va,fs,off in segs:
        if va<=a<va+fs-3: return struct.unpack_from('<I',d,off+a-va)[0]
mp,ms=notes['MODULE_INFO']; mb=d[mp:mp+ms]; k=mb.find(b'cm.elf')
vals=struct.unpack_from('<40I',mb,k+0x30)
text=data=None
for j in range(len(vals)-1):
    if text is None and vals[j]==5 and 0x81000000<=vals[j+1]<0x82000000: text=vals[j+1]; tsz=vals[j+2]
    elif text and data is None and vals[j]==6 and vals[j+1]>text: data=vals[j+1]
# elf segment vaddrs
ph=subprocess.run(['arm-vita-eabi-readelf','-lW',elf],capture_output=True,text=True).stdout
loads=[l.split() for l in ph.split('\n') if l.strip().startswith('LOAD')]
etext=int(loads[0][2],16); edata=int(loads[1][2],16)
toff=text-etext; doff=data-edata
print('text %x (+%x) data %x (+%x)'%(text,toff,data,doff))
e=open(elf,'rb').read()
sh=subprocess.run(['arm-vita-eabi-readelf','-SW',elf],capture_output=True,text=True).stdout
secs=[]
for l in sh.split('\n'):
    if '] ' in l:
        f=l.split(']')[1].split()
        if len(f)>5 and f[1]=='PROGBITS': secs.append((int(f[2],16),int(f[3],16),int(f[4],16)))
def ew(a):
    for va,off,sz in secs:
        if va and va<=a<va+sz-3: return struct.unpack_from('<I',e,off+a-va)[0]
nm=subprocess.run(['arm-vita-eabi-nm','-n',elf],capture_output=True,text=True).stdout
fun=[];plt=[]
for l in nm.split('\n'):
    p=l.split()
    if len(p)!=3: continue
    a=int(p[0],16)
    if p[1] in 'tTW': 
        if '_plt' in p[2] and p[2].startswith('p_'): plt.append((a,p[2]))
        elif not p[2].startswith(('.L','$')): fun.append((a,p[2]))
fa=[x[0] for x in fun]
def sym(a):
    i=bisect.bisect_right(fa,a)-1
    return fun[i][1] if i>=0 else '?', a-fa[i] if i>=0 else 0
print("plt",len(plt), hex(ew(plt[0][0]) or 0) if plt else None)
seen=set(); bad=0; ok=0; unres=0
for a,n in plt:
    if a in seen: continue
    seen.add(a)
    if ew(a)!=0xe59fc000: continue
    off=ew(a+8); slot=a+off+12
    v=w(slot+doff)
    if v is None: continue
    if text<=v<text+tsz:
        s,o=sym(v-toff)
        m=re.match(r'p_\d+_plt_(.*?)(_llvm)?$',n); want=m.group(1) if m else n
        base=re.sub(r'^CharlieMurder_','',want)
        sname=re.sub(r'^(CharlieMurder_|FNA_|mscorlib_|System_[A-Za-z_]*?_)','',s)
        if o==0 and (base.endswith(s) or s.endswith(base) or base in s or s in base): ok+=1
        elif 'trampoline' in s or 'plt' in s.lower(): unres+=1
        else:
            bad+=1
            if bad<40: print('MISMATCH',n,'slot %x ->'%slot,s,'+%x'%o)
    else: unres+=1
print('ok',ok,'unresolved/other',unres,'mismatch',bad)
