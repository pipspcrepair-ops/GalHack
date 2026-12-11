# 7 Days to Die prefab reader. Reference only; read-only on the install; nothing copied into the repo.
import os,re,struct,csv,xml.etree.ElementTree as ET
ROOT=os.environ.get('SDTD_DIR','Z:/Steam/steamapps/common/7 Days To Die')+'/Data/Prefabs/'
FOLDERS=['POIs','Parts','RWGTiles','Test']
def props(path):
    out={}
    try: t=ET.parse(path).getroot()
    except Exception: return out
    for p in t.findall('property'):
        if p.get('name') is not None and p.get('value') is not None: out[p.get('name')]=p.get('value')
    return out
def scan():
    rows=[]
    for f in FOLDERS:
        d=ROOT+f
        if not os.path.isdir(d): continue
        for fn in sorted(os.listdir(d)):
            if not fn.endswith('.xml'): continue
            n=fn[:-4]; pr=props(d+'/'+fn)
            try: s=[int(v) for v in pr.get('PrefabSize','').split(',')]
            except Exception: s=[0,0,0]
            if len(s)!=3: s=[0,0,0]
            rows.append({'name':n,'folder':f,'dims':s,'tags':pr.get('Tags','').replace(',',' '),'zoning':pr.get('Zoning',''),
              'difficulty':pr.get('DifficultyTier',''),'theme':pr.get('EditorGroups',''),'townships':pr.get('AllowedTownships',''),
              'yoff':pr.get('YOffset',''),'distyoff':pr.get('DistantPOIYOffset',''),'jpg':os.path.isfile(d+'/'+n+'.jpg'),'tts':os.path.isfile(d+'/'+n+'.tts')})
    return rows
def nim(path):
    b=open(path,'rb').read(); n=struct.unpack_from('<I',b,4)[0]; p=8; ids={}
    for _ in range(n):
        k=struct.unpack_from('<I',b,p)[0]; l=b[p+4]; ids[k]=b[p+5:p+5+l].decode('latin1'); p+=5+l
    return ids
def cat(n):
    s=n.lower()
    if re.search(r'door|hatch|gate',s): return 'door'
    if re.search(r'window|glass|shutter|blinds',s): return 'door'
    if re.search(r'loot|crate|cabinet|locker|safe|chest|fridge|cooler|dresser|trunk|shelf|desk|bin|cupboard|vault|gunsafe|mailbox|duffel|ammo',s): return 'cont'
    if re.search(r'light|lamp|candle|torch|neon|bulb|lantern',s): return 'light'
    if re.search(r'furniture|couch|sofa|chair|bed|table|stool|toilet|sink|bath|tub|oven|stove|counter|piano|tv|bookcase|appliance|washer|workbench|barrel|plant|mattress|rug|painting|poster|pillow|cardboard',s): return 'furn'
    if re.search(r'floor|ceiling|roof|tile|carpet|asphalt|slab',s): return 'floor'
    if re.search(r'wall|brick|concrete|cobble|stone|steel|metal|wood|shapes|cube|ramp|stair|pillar|beam|fence|plate|rebar|scrap|terr|dirt|sand|gravel|snow|rock|tree|grass|plaster|siding|log|drywall|clay|ground|resource|corrug|frame|trim|pipe|rail|support',s): return 'wall'
    return 'other'
_nim={}
def bp(name,rows):
    r=next((x for x in rows if x['name']==name),None)
    if r is None or not r['tts']: return None
    d=ROOT+r['folder']+'/'+name
    ids=_nim.get(d) or nim(d+'.blocks.nim'); _nim[d]=ids
    b=open(d+'.tts','rb').read()
    if b[:3]!=b'tts': return None
    ver,X,Y,Z=struct.unpack_from('<IHHH',b,4)
    if X*Y*Z*4+14>len(b) or X*Y*Z>3000000: return None
    v=struct.unpack_from('<%dI'%(X*Y*Z),b,14)
    layers={}; used=set(); i=0; sl=[]; si={}
    for z in range(Z):      # file order, checked on 32 prefabs by where terrain blocks sit: x fastest, then y (up), z slowest
        for y in range(Y):
            for x in range(X):
                k=v[i]&32767; i+=1
                if k==0 or ids.get(k,'')=='air': continue
                nm=ids.get(k,''); sh=nm.split(':',1)[1] if ':' in nm else 'cube'   # shape = part after 'material:'; plain blocks (terrain, devices) draw as cubes
                if sh=='cube': sh='Cube'
                if sh not in si: si[sh]=len(sl); sl.append(sh)
                layers.setdefault(y,[]).append([x,z,k,si[sh],(v[i-1]>>16)&31]); used.add(k)   # rotation = bits 16-20 (0..23 used; 24..27 rare)
    return {'name':name,'dims':[X,Y,Z],'version':ver,'blocks':sum(len(a) for a in layers.values()),'layers':layers,'shapes':sl,
      'legend':{k:{'name':ids.get(k,'id%d'%k),'cat':cat(ids.get(k,''))} for k in used},'props':props(d+'.xml')}
def write_csv(rows,path):
    with open(path,'w',newline='') as f:
        w=csv.writer(f); w.writerow(['name','folder','x','y','z','tags','zoning','difficulty','theme','townships'])
        for r in rows: w.writerow([r['name'],r['folder']]+r['dims']+[r['tags'],r['zoning'],r['difficulty'],r['theme'],r['townships']])
