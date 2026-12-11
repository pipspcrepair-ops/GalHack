import sys,collections,re,os
HERE=os.path.dirname(os.path.abspath(__file__))
OUT=os.path.join(HERE,'..','..','.tools-local','empyrion')
os.makedirs(OUT,exist_ok=True)
sys.path.insert(0,HERE)
import epb
from PIL import Image,ImageDraw
P=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/'
nm={k:v.strip(',') for k,v in epb.names(P+'Configuration/BlocksConfig.ecf').items()}
def cat(n):
    if n.startswith(('Cockpit','PassengerSeat','OperatorPilot')): return 'seat'
    if n.startswith(('Door','TrapDoor')): return 'door'
    if re.match(r'(Container|ScifiContainer|CargoContainer|AlienContainer)',n) and 'Controller' not in n and 'Extension' not in n: return 'cont'
    return ''
files='SV_Moray SV_Talon SV_Player CV_Attenborough CV_BlueBird CV_ArcExplorer HV_Player HV_HKTRacer1 BA_ARCHabitat BA_ARCFarm BAJ_EmergencyShelter BAJ_AncientShelter01'.split()
col={'seat':(255,60,60),'door':(60,220,60),'cont':(240,200,40)}
render=set('SV_Moray CV_Attenborough HV_Player BA_ARCHabitat'.split())
for f in files:
    try: ver,typ,(w,h,d),cells=epb.load(P+'Prefabs/'+f+'.epb')
    except Exception as e: print(f,'ERR',e); continue
    c=collections.Counter(cat(nm.get(b,'')) for *_,b in cells)
    print(f'| {f} | v{ver} t{typ} | {w}x{h}x{d} | {len(cells)} | {c["seat"]} | {c["door"]} | {c["cont"]} |')
    if f in render:
        g=collections.defaultdict(dict)
        for x,y,z,b in cells: g[y][(x,z)]=b
        seatys=sorted({y for x,y,z,b in cells if cat(nm.get(b,''))=='seat'})
        ys=[seatys[0] if seatys else h//2, max(g,key=lambda y:len(g[y]))]
        for y in dict.fromkeys(ys):
            S=max(8,min(16,1200//max(w,d)))
            im=Image.new('RGB',(w*S,d*S),(20,20,24));dr=ImageDraw.Draw(im)
            for (x,z),b in g[y].items():
                cc=cat(nm.get(b,'')); k=col.get(cc,(90+b%7*20,100+b%5*22,110+b%3*30))
                dr.rectangle([x*S,z*S,x*S+S-2,z*S+S-2],fill=k)
            im.save(os.path.join(OUT,f'{f}_y{y}.png'))
for n in 'CockpitSV CockpitSV01 CockpitBlocksCV CockpitSV_ShortRange PassengerSeatSV DoorInterior01SV DoorBlocksSV DoorBlocks DoorInterior01 ContainerPersonal'.split():
    i=[k for k,v in nm.items() if v==n]; print(n,i)

ver,typ,_,cells=epb.load(P+'Prefabs/CV_Attenborough.epb')
print(collections.Counter(nm.get(b,b) for *_,b in cells).most_common(14))
