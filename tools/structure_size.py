# How small can the wide frigate's blocks go? A reckoning from its own file, not game code.
import re,lzma,zlib,struct,collections,sys
f="G:/GalHack-wt/frigate/prototypes/slice/data/blueprints/frigate-wide.gbp"
t=open(f,encoding='utf8').read(); cells={}
def rg(s):
    a,_,b=s.partition('..'); return range(int(a),int(b or a)+1)
other=[]
for l in t.splitlines():
    if l.startswith('block '):
        p=l.split(' ',4); tail=p[4]
        for y in rg(p[2]):
            for z in rg(p[3]):
                for x in rg(p[1]): cells[(x,y,z)]=tail
    else: other.append(l)
kinds=collections.Counter(cells.values()); idx={k:i+1 for i,(k,_) in enumerate(kinds.most_common())}
xs,ys,zs=[ [c[i] for c in cells] for i in range(3)]
w,h,d=[max(v)-min(v)+1 for v in (xs,ys,zs)]
g=bytearray(2*w*h*d)
for (x,y,z),k in cells.items():
    o=2*((y-min(ys))*d*w+(z-min(zs))*w+(x-min(xs))); struct.pack_into('<H',g,o,idx[k])
pal='\n'.join(list(idx)+other).encode()
lo,hi=bytes(g[0::2]),bytes(g[1::2])
n=len(cells); raw=len(t.encode())
z=len(zlib.compress(t.encode(),9)); b=len(zlib.compress(lo+hi,9))+len(zlib.compress(pal,9)); q=len(lzma.compress(lo+hi+pal,preset=9))
print(f"blocks {n}, kinds {len(idx)}, box {w}x{h}x{d}")
for name,v in (("text",raw),("text packed",z),("grid+palette, zlib",b),("grid+palette, lzma",q)): print(f"{name:22} {v/1000:7.1f} KB  {v/n:5.2f} bytes/block")
