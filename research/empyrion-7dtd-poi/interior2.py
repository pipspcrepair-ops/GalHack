# Interior metrics + deck-slice renders for the 1 m grid figures (reference only, reads .epb)
import sys,csv,collections,json,re,random,os
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,'..','..','.tools-local','empyrion')
os.makedirs(OUT,exist_ok=True)
import numpy as np
from scipy import ndimage
sys.path.insert(0,HERE)
import epb
from PIL import Image,ImageDraw
P=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/'
nm={k:v.strip(',') for k,v in epb.names(P+'Configuration/BlocksConfig.ecf').items()}
EDGE={'SV':0.5,'HV':0.5,'CV':2.0,'Base':2.0}
MINL={'SV':3,'HV':3,'CV':1,'Base':1}   # blocks of headroom a 1.8 m person needs
def cat(n):
    s=n.lower()
    if s.startswith(('cockpit','passengerseat')): return 'seat'
    if s.startswith(('door','trapdoor','shutter','hangar')): return 'door'
    if re.match(r'(container|scificontainer|cargocontainer|aliencontainer)',s) and 'controller' not in s and 'extension' not in s: return 'cont'
    return ''
def grid(cells,dims):
    w,h,d=dims; a=np.zeros((w,h,d),bool); idg=np.zeros((w,h,d),np.int32)
    for x,y,z,b in cells: a[x,y,z]=True; idg[x,y,z]=b
    return a,idg
def runs(a,cl):
    """air runs bounded by solid below and above along y. returns list (x,z,y0,L)"""
    w,h,d=a.shape; out=[]
    for x in range(w):
        for z in range(d):
            col=a[x,:,z]; y=0
            while y<h:
                if col[y]:
                    y2=y+1
                    while y2<h and not col[y2]: y2+=1
                    L=y2-y-1
                    if y2<h and 1<=L<=12: out.append((x,z,y+1,L))
                    y=y2
                else: y+=1
    return out
def analyse(f,cl):
    _,_,dm,cells=epb.load(P+'Prefabs/'+f+'.epb'); a,idg=grid(cells,dm)
    R=runs(a,cl); minL=MINL[cl]
    heights=collections.Counter(L for x,z,y0,L in R if L>=minL)
    # walkable mask per floor layer
    w,h,d=dm; layers=collections.defaultdict(lambda: np.zeros((w,d),bool)); hl=collections.defaultdict(lambda: np.zeros((w,d),np.int16))
    for x,z,y0,L in R:
        if L>=minL: layers[y0][x,z]=True; hl[y0][x,z]=L
    comps=[]; heights=collections.Counter()
    for y0,m in layers.items():
        lab,n=ndimage.label(m)
        sq=np.zeros(m.shape,np.int16)
        for x in range(m.shape[0]):
            for z in range(m.shape[1]):
                if m[x,z]: sq[x,z]=1+(min(sq[x-1,z],sq[x,z-1],sq[x-1,z-1]) if x>0 and z>0 else 0)
        for i in range(1,n+1):
            mi=lab==i; area=int(mi.sum())
            if area<8: continue
            s=int(sq[mi].max()); Ls=hl[y0][mi]; mode=int(np.bincount(Ls).argmax())
            comps.append((area,s,y0,mode)); heights[mode]+=area
    return dm,len(cells),heights,comps,layers,a,idg
if __name__=='__main__':
    rows=list(csv.DictReader(open(os.path.join(HERE,'data','09-empyrion-stats.csv'))))
    random.seed(7)
    sel={}
    for cl,k in (('SV',58),('HV',20),('CV',70),('Base',70)):
        r=[x for x in rows if x['class']==cl and 150<int(x['blocks'])<40000 and (int(x['doors'])>0 or int(x['seats'])>0)]
        random.shuffle(r); sel[cl]=[x['name'] for x in r[:k]]
    res={}
    for cl,names in sel.items():
        H=collections.Counter(); S=[];A=[];per=[]
        for f in names:
            try: dm,n,h,comps,layers,a,idg=analyse(f,cl)
            except Exception as e: print('ERR',f,e); continue
            H+=h
            for area,s,y0,mo in comps: S.append(s);A.append(area)
            per.append((f,dm,n,sum(h.values()),h.most_common(1)[0][0] if h else None))
        res[cl]=dict(files=names,heights=dict(H),size=S,area=A,per=per)
        tot=sum(H.values()) or 1
        print(cl,'n',len(names),'heights',[(k,round(100*v/tot,1)) for k,v in sorted(H.items())][:10])
        if S:
            S_=np.array(S);A_=np.array(A)
            print('   comp max-inscribed square (blocks): p10/50/90',np.percentile(S_,[10,50,90]),' area p10/50/90',np.percentile(A_,[10,50,90]),'ncomp',len(S))
            cor=S_<= (3 if cl in('SV','HV') else 2)
            print('   corridor-like (<=%d) share'%(3 if cl in('SV','HV') else 2),cor.mean().round(2),' room median s',np.median(S_[~cor]) if (~cor).any() else None,' corridor median s',np.median(S_[cor]) if cor.any() else None)
    json.dump({k:{kk:vv for kk,vv in v.items() if kk!='size' and kk!='area'} for k,v in res.items()},open(os.path.join(OUT,'interior.json'),'w'))
