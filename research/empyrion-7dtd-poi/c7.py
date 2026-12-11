import sys,collections,struct,random,numpy as np,os
HERE=os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0,HERE)
import sd7
rows=sd7.scan()
random.seed(3)
cand=[r for r in rows if r['tts'] and r['folder']=='POIs' and 12<=r['dims'][0]<=60 and 12<=r['dims'][2]<=60 and r['dims'][1]<=40 and any(k in (r['name']+r['tags']).lower() for k in('house','apartment','office','store','shop','school','church','clinic'))]
random.shuffle(cand)
H=collections.Counter(); n=0
stair_pairs=0; stair_blocks=0; door_cells=collections.Counter()
for r in cand[:80]:
    d=sd7.ROOT+r['folder']+'/'+r['name']
    try:
        ids=sd7.nim(d+'.blocks.nim'); b=open(d+'.tts','rb').read()
        ver,X,Y,Z=struct.unpack_from('<IHHH',b,4)
        v=np.frombuffer(b,dtype='<u4',count=X*Y*Z,offset=14)&32767
    except Exception as e: continue
    a=v.reshape(Z,Y,X).transpose(2,1,0)   # [x,y,z]
    struct_ids=np.array([ (':' in ids.get(i,'')) and not ids.get(i,'').startswith('terr') for i in range(max(ids)+2)])
    isstruct=np.zeros(a.shape,bool); m=a<len(struct_ids); isstruct[m]=struct_ids[a[m]]
    air=(a==0)
    for x in range(X):
        for z in range(Z):
            col=isstruct[x,:,z]; ac=air[x,:,z]; y=0
            while y<Y:
                if col[y]:
                    y2=y+1
                    while y2<Y and ac[y2]: y2+=1
                    L=y2-y-1
                    if y2<Y and col[y2] and 2<=L<=8: H[L]+=1
                    y=max(y2,y+1)
                else: y+=1
    # stairs: names with 'stairs'
    sid={i for i,nme in ids.items() if 'stairs' in nme.lower() and 'ramp' not in nme.lower()}
    n+=1
tot=sum(H.values())
print('prefabs',n,'columns',tot,[(k,round(100*v/tot,1)) for k,v in sorted(H.items())])
