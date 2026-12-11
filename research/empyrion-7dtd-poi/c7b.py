import sys,collections,struct,random,numpy as np,os
HERE=os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0,HERE)
import sd7
rows=sd7.scan(); random.seed(5)
cand=[r for r in rows if r['tts'] and r['dims'][1]<=60 and r['dims'][0]*r['dims'][1]*r['dims'][2]<2500000]
random.shuffle(cand)
tot=0;up1=0;up2=0;same=0;nst=0;ex=None
for r in cand[:150]:
    d=sd7.ROOT+r['folder']+'/'+r['name']
    try:
        ids=sd7.nim(d+'.blocks.nim'); b=open(d+'.tts','rb').read()
        ver,X,Y,Z=struct.unpack_from('<IHHH',b,4)
        v=np.frombuffer(b,dtype='<u4',count=X*Y*Z,offset=14)&32767
    except Exception: continue
    a=v.reshape(Z,Y,X).transpose(2,1,0)
    sid={i for i,nme in ids.items() if ':stairs' in nme.lower() and 'ramp' not in nme.lower() and 'Rail' not in nme}
    if not sid: continue
    m=np.isin(a,list(sid)); nst+=int(m.sum())
    for dx,dz in((1,0),(-1,0),(0,1),(0,-1)):
        def sh(arr,dx,dz,dy):
            return np.roll(np.roll(np.roll(arr,-dx,0),-dz,2),-dy,1)
        up=m&sh(m,dx,dz,1); up1+=int(up.sum()); same+=int((m&sh(m,dx,dz,0)).sum()); up2+=int((m&sh(m,2*dx,2*dz,1)).sum())
print('stair blocks',nst,'same-level neighbour pairs',same,'rise-1-per-1-run pairs',up1,'rise-1-per-2-run pairs',up2)
