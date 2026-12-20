# Minimal dumper for il2cpp metadata v39: type -> fields / methods (names only, best-effort field types).
import struct,sys
d=open(sys.argv[1],'rb').read()
sec=[struct.unpack_from('<iii',d,8+i*12) for i in range(30)]
STR=sec[2][0]
cache={}
def s(i):
    if i not in cache:
        e=d.index(b'\0',STR+i);cache[i]=d[STR+i:e].decode('utf8','replace')
    return cache[i]
M,_,MN=sec[5]; F,_,FN=sec[11]; TD,TDS,TDN=sec[19]
types=[]
for k in range(TDN):
    o=TD+k*82
    n,ns,byval,decl,parent=struct.unpack_from('<IIiii',d,o)
    fs,ms=struct.unpack_from('<ii',d,o+26)
    mc,pc,fc=struct.unpack_from('<HHH',d,o+58)
    types.append((s(ns),s(n),byval,decl,parent,fs,fc,ms,mc))
byval={t[2]:k for k,t in enumerate(types)}
def full(k):
    ns,n,_,decl,*_=types[k]
    if decl!=-1 and decl in byval: return full(byval[decl])+'/'+n
    return (ns+'.' if ns else '')+n
def tname(ti): return full(byval[ti]) if ti in byval else f'?{ti}'
out=open(sys.argv[2],'w',encoding='utf8')
for k,(ns,n,bv,decl,parent,fs,fc,ms,mc) in enumerate(types):
    out.write(f'class {full(k)} : {tname(parent)}\n')
    for j in range(fs,fs+fc):
        fn,ft=struct.unpack_from('<Ii',d,F+j*12); out.write(f'  field {tname(ft)} {s(fn)}\n')
    for j in range(ms,ms+mc):
        mn,=struct.unpack_from('<I',d,M+j*32); pcnt,=struct.unpack_from('<H',d,M+j*32+30); out.write(f'  method {s(mn)}({pcnt})\n')
