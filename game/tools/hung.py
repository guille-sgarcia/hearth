#!/usr/bin/env python3
"""What the threads of a hung game were doing: game/tools/hung.py DUMP [N], for a dump of hung.ps1 (any system, nothing to install).
A line a thread: number, name, the system call it waits in, where it stands, and the N return addresses next on its stack, as module+offset.
A worker of the engine that has nothing to do waits in the same place as its idle fellows."""
import struct,sys
d=open(sys.argv[1],'rb').read(); N=int(sys.argv[2]) if len(sys.argv)>2 else 14
sig,ver,n,rva=struct.unpack_from('<4sIII',d); assert sig==b'MDMP'
S={}
for i in range(n):
    t,sz,off=struct.unpack_from('<III',d,rva+12*i); S.setdefault(t,(sz,off))
def s16(o): l=struct.unpack_from('<I',d,o)[0]; return d[o+4:o+4+l].decode('utf-16le')
mods=[]
o=S[4][1]; 
for i in range(struct.unpack_from('<I',d,o)[0]):
    b,sz,_,_,nm=struct.unpack_from('<QIIII',d,o+4+108*i); mods.append((b,sz,s16(nm).split('\\')[-1]))
R=[]
o=S[5][1]
for i in range(struct.unpack_from('<I',d,o)[0]): R.append(struct.unpack_from('<QII',d,o+4+16*i))
R.sort()
def q(a):
    import bisect
    i=bisect.bisect(R,(a,1<<40,0))-1
    if i>=0 and R[i][0]<=a and a+8<=R[i][0]+R[i][1] and R[i][2]: return struct.unpack_from('<Q',d,R[i][2]+a-R[i][0])[0]
names={}
if 24 in S:
    o=S[24][1]
    for i in range(struct.unpack_from('<I',d,o)[0]):
        t,r=struct.unpack_from('<IQ',d,o+4+12*i); names[t]=s16(r)
def at(a):
    for b,sz,nm in mods:
        if b<=a<b+sz: return f'{nm}+{a-b:x}'
print(len(mods),'modules, main:',mods[0])
o=S[3][1]
for i in range(struct.unpack_from('<I',d,o)[0]):
    t,susp,pc,pr,teb,st,ssz,srva,csz,crva=struct.unpack_from('<IIIIQQIIII',d,o+4+48*i)
    rsp,=struct.unpack_from('<Q',d,crva+0x98); rip,=struct.unpack_from('<Q',d,crva+0xf8)
    rax,=struct.unpack_from('<Q',d,crva+0x78)
    out=[]
    for k in range(max(0,rsp-st),ssz-7,8):
        v=q(st+k); a=at(v) if v else None
        if a: out.append(a)
    print(f'{t} {names.get(t,"")!r} syscall {rax:#x} {at(rip) or hex(rip)} | '+' '.join(out[:N]))
