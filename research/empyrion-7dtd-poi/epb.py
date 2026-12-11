import zipfile,io,struct,re,sys,collections
def names(ecf):
    t=open(ecf,encoding='utf8',errors='ignore').read()
    return {int(a):b for a,b in re.findall(r'\{\s*\+?Block\s+Id:\s*(\d+),\s*Name:\s*(\S+)',t)}
def load(path):
    d=open(path,'rb').read()
    ver=struct.unpack('<I',d[4:8])[0]; typ=d[8]; w,h,dp=struct.unpack('<3I',d[9:21])
    x=None;i=-1
    while x is None:
        i=d.find(b'',i+1)
        if i<0: raise ValueError('nozip')
        for off in (2,0):
            try: x=zipfile.ZipFile(io.BytesIO(d[i-off:])).read('0'); break
            except Exception: pass
    L=struct.unpack('<I',x[:4])[0]; bits=x[4:4+L]
    n=sum(bin(b).count('1') for b in bits)
    v=struct.unpack('<%dI'%n,x[4+L:4+L+4*n])
    cells=[];k=0
    for idx in range(w*h*dp):
        if bits[idx>>3]>>(idx&7)&1:
            cells.append((idx%w,(idx//w)%h,idx//(w*h),v[k]&0x7FF));k+=1
    return ver,typ,(w,h,dp),cells
def cat(n):
    s=n.lower()
    if 'cockpit' in s or 'seat' in s or 'pilot' in s: return 'seat'
    if 'door' in s or 'hatch' in s: return 'door'
    if 'container' in s or 'cargo' in s or 'locker' in s: return 'cont'
    return ''
