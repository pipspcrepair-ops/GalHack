import sys,collections,numpy as np,json,os
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,'..','..','.tools-local','empyrion')
os.makedirs(OUT,exist_ok=True)
sys.path.insert(0,HERE)
import interior2 as I
from PIL import Image,ImageDraw
col={'seat':(255,60,60),'door':(60,220,60),'cont':(240,200,40)}
R=json.load(open(os.path.join(OUT,'interior.json')))
done=[]
for cl in ('SV','HV','CV','Base'):
    per=sorted(R[cl]['per'],key=lambda p:-p[3])   # by walkable cells
    chosen=[];
    # spread: take top by walkable area but skip near-duplicate dims
    seen=set()
    for p in per:
        key=(tuple(p[1]),p[2]//50)
        if key in seen: continue
        seen.add(key); chosen.append(p)
        if len(chosen)==10: break
    for f,dm,n,wk,mo in chosen:
        dm,n,h,comps,layers,a,idg=I.analyse(f,cl)
        if not comps: continue
        # floor layer with most walkable cells
        y0=max(layers,key=lambda y:int(layers[y].sum()))
        w,hh,d=dm; S=max(6,min(16,900//max(w,d)))
        im=Image.new('RGB',(w*S,d*S+16),(20,20,24)); dr=ImageDraw.Draw(im)
        m=layers[y0]
        for x in range(w):
            for z in range(d):
                if a[x,y0,z]:
                    b=int(idg[x,y0,z]); c=I.cat(I.nm.get(b,'')); k=col.get(c,(90+b%7*20,100+b%5*22,110+b%3*30))
                    dr.rectangle([x*S,z*S,x*S+S-2,z*S+S-2],fill=k)
                elif m[x,z]:
                    dr.rectangle([x*S,z*S,x*S+S-2,z*S+S-2],fill=(42,52,60))
        edge=I.EDGE[cl]; bar=int(round(10/edge))
        dr.rectangle([2,d*S+4,2+bar*S,d*S+8],fill=(230,230,230)); dr.text((6+bar*S,d*S+2),'10 m',fill=(230,230,230))
        nm_=f'{f}_deck_y{y0}.png'; im.save(os.path.join(OUT,nm_)); done.append((cl,nm_,list(dm),n,mo,round(edge,1)))
json.dump(done,open(os.path.join(OUT,'renders.json'),'w'))
print(len(done)); [print(x) for x in done]
