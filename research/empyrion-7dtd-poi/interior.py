import sys,csv,collections,statistics,re,os
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,'..','..','.tools-local','empyrion')
os.makedirs(OUT,exist_ok=True)
sys.path.insert(0,HERE)
import epb
from PIL import Image,ImageDraw
P=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/'
nm={k:v.strip(',') for k,v in epb.names(P+'Configuration/BlocksConfig.ecf').items()}
def cat(n):
    s=n.lower()
    if s.startswith(('cockpit','passengerseat')): return 'seat'
    if s.startswith(('door','trapdoor','shutter')): return 'door'
    if s.startswith(('container','scificontainer','cargocontainer')) and 'controller' not in s: return 'cont'
    return ''
rows=list(csv.DictReader(open(os.path.join(HERE,'data','09-empyrion-stats.csv'))))
def gaps(cells,dims):
    w,h,d=dims; occ={(x,y,z) for x,y,z,b in cells}
    out=[[],[],[]]
    for ax in range(3):
        n=dims[ax]; others=[a for a in range(3) if a!=ax]
        lines=collections.defaultdict(list)
        for c in occ: lines[tuple(c[a] for a in others)].append(c[ax])
        for k,v in lines.items():
            v.sort()
            for a,b in zip(v,v[1:]):
                g=b-a-1
                if 1<=g<=12: out[ax].append(g)
    return out
# interior sample: 5 SVs with seats, doors>=1 preferred, mid-size
sv=[r for r in rows if r['class']=='SV' and int(r['seats'])>0 and 800<int(r['blocks'])<6000][:5]
if len(sv)<5: sv=[r for r in rows if r['class']=='SV' and int(r['seats'])>0 and int(r['blocks'])>400][:5]
allg=[[],[],[]]
for r in sv:
    _,_,dm,cells=epb.load(P+'Prefabs/'+r['name']+'.epb'); g=gaps(cells,dm)
    mode=lambda l: collections.Counter(l).most_common(3)
    print(r['name'],r['x'],r['y'],r['z'],'x',mode(g[0]),'y',mode(g[1]),'z',mode(g[2]))
    for i in range(3): allg[i]+=g[i]
print('ALL modes x',collections.Counter(allg[0]).most_common(4),'y',collections.Counter(allg[1]).most_common(4),'z',collections.Counter(allg[2]).most_common(4))
# render
def pick(cl,k):
    r=sorted([x for x in rows if x['class']==cl and int(x['doors'])>0 and 2000<int(x['blocks'])<40000],key=lambda x:-int(x['doors']))
    return [x['name'] for x in r[:k]]
names=pick('HV',0)+[x['name'] for x in rows if x['class']=='HV' and int(x['seats'])>0][:2]+pick('CV',4)+pick('Base',4)
col={'seat':(255,60,60),'door':(60,220,60),'cont':(240,200,40)}
done=[]
for f in names[:10]:
    _,_,(w,h,d),cells=epb.load(P+'Prefabs/'+f+'.epb')
    g=collections.defaultdict(dict)
    for x,y,z,b in cells: g[y][(x,z)]=b
    y=max(g,key=lambda y:len(g[y])) if f.startswith(('CV','BA')) else sorted(g)[len(g)//2]
    S=max(4,min(16,1000//max(w,d)))
    im=Image.new('RGB',(w*S,d*S),(20,20,24));dr=ImageDraw.Draw(im)
    for (x,z),b in g[y].items():
        cc=cat(nm.get(b,'')); k=col.get(cc,(90+b%7*20,100+b%5*22,110+b%3*30))
        dr.rectangle([x*S,z*S,x*S+S-1,z*S+S-1],fill=k)
    im.save(os.path.join(OUT,f'{f}_y{y}.png')); done.append(f'{f}_y{y}')
print(done)
