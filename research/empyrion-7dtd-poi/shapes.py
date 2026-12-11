# Empyrion block shape/rotation reader. Reference only; read-only on the install; nothing copied.
# u32 layout (empirical, see 09-empyrion-ship-plans.md): bits 0-10 block id, 11-15 rotation code (0..23), 25-29 variant
# (index into the block's ChildShapes list; 0 when the block has none).
import os,re
CF=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/Configuration/BlocksConfig.ecf'
def parse():
    t=open(CF,encoding='utf8',errors='ignore').read()
    B={};byname={}
    for m in re.finditer(r'^\{\s*\+?Block\s+(.*?)(?=^\})',t,re.M|re.S):
        s=m.group(1);mi=re.match(r'Id:\s*(\d+),\s*Name:\s*([^\s,]+)(?:,\s*Ref:\s*([^\s,]+))?',s)
        if not mi: continue
        i=int(mi.group(1));nm=mi.group(2);ref=mi.group(3)
        cs=re.search(r'^\s*ChildShapes:\s*"([^"]*)"',s,re.M); mo=re.search(r'^\s*Model:\s*([^\s#,]+)',s,re.M)
        d={'name':nm,'ref':ref,'cs':[x.strip() for x in cs.group(1).split(',')] if cs else None,'model':mo.group(1) if mo else None}
        B[i]=d;byname[nm]=d
    for d in B.values():
        r=d['ref']
        while r and r in byname and (d['cs'] is None or d['model'] is None):
            p=byname[r]
            if d['cs'] is None: d['cs']=p['cs']
            if d['model'] is None: d['model']=p['model']
            r=p['ref']
    return B
def shape(B,bid,var):
    d=B.get(bid)
    if not d: return None
    if d['cs']:
        return d['cs'][var] if var<len(d['cs']) else None
    return d['model'] or 'Cube'
import struct,zipfile,io
def raw(path):
    """{(x,y,z): u32} with the full block word (epb.load keeps only the id)."""
    d=open(path,'rb').read();w,h,dp=struct.unpack('<3I',d[9:21]);x=None;i=-1
    while x is None:
        i=d.find(b'PK',i+1)
        if i<0: raise ValueError('nozip')
        for off in (2,0):
            try: x=zipfile.ZipFile(io.BytesIO(d[i-off:])).read('0');break
            except Exception: pass
    L=struct.unpack('<I',x[:4])[0];bits=x[4:4+L];n=sum(bin(b).count('1') for b in bits)
    v=struct.unpack('<%dI'%n,x[4+L:4+L+4*n]);cells={};k=0
    for idx in range(w*h*dp):
        if bits[idx>>3]>>(idx&7)&1: cells[(idx%w,(idx//w)%h,idx//(w*h))]=v[k];k+=1
    return cells
