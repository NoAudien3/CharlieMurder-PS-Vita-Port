#!/usr/bin/env python3
# dmp.py DUMP ELF : print threads with regs (symbolized), fault info, and stack return addresses for the faulting thread
import gzip,struct,sys,subprocess,re
raw=open(sys.argv[1],'rb').read()
d=gzip.decompress(raw) if raw[:2]==b'\x1f\x8b' else raw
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
# module base: find "cm.elf" in MODULE_INFO, text base follows
mp,ms=notes['MODULE_INFO']; mb=d[mp:mp+ms]; k=mb.find(b'cm.elf')
vals=struct.unpack_from('<24I',mb,k+0x30)
text=None
for j in range(len(vals)-1):
    if vals[j]==5 and 0x81000000<=vals[j+1]<0x82000000: text=vals[j+1]; tsz=vals[j+2]; break
off=text-0x81000000
print('text base %08x size %x (offset %x)'%(text,tsz,off))
def sym(a):
    if not(text<=a<text+tsz): return ''
    r=subprocess.run(['arm-vita-eabi-addr2line','-fe',elf,hex((a&~1)-off)],capture_output=True,text=True).stdout.split('\n')[0]
    return r
tp,ts=notes['THREAD_REG_INFO']; n=struct.unpack_from('<I',d,tp+4)[0]; p=tp+8
names=['r0','r1','r2','r3','r4','r5','r6','r7','r8','r9','r10','fp','r12','sp','lr','pc']
for i in range(n):
    sz,tid=struct.unpack_from('<2I',d,p)
    regs=struct.unpack_from('<16I',d,p+8)
    pc=regs[15]
    if text<=pc<text+tsz or '-a' in sys.argv:
        print('== thread %08x'%tid)
        for j in range(16):
            s=sym(regs[j]) if j in(14,15) else ''
            print('  %-3s %08x %s'%(names[j],regs[j],s))
        sp=regs[13]
        print('  stack return-like words:')
        for a in range(sp,sp+0x1000,4):
            v=w(a)
            if v and text<=v<text+tsz:
                print('   %08x: %08x %s'%(a,v,sym(v)))
    p+=sz
