import sys,re,csv,os,collections,statistics
HERE=os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0,HERE)
import epb
P=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/'
t=open(P+'Configuration/BlocksConfig.ecf',encoding='utf8',errors='ignore').read()
blocks={}
for m in re.finditer(r'\{\s*\+?Block\s+Id:\s*(\d+),\s*Name:\s*(\S+)(.*?)(?=\n\{\s*\+?Block|\Z)',t,re.S):
    i,n,body=int(m[1]),m[2].strip(','),m[3]
    s=re.search(r'\n\s*SizeInBlocks:\s*"([\d, ]+)"',body); pl=re.search(r'\n\s*AllowPlacingAt:\s*"([^"]*)"',body)
    blocks[i]=(n,s[1].replace(' ','') if s else '',pl[1] if pl else '')
def cat(n):
    s=n.lower()
    if s.startswith(('cockpit','passengerseat','operatorpilot')) or 'seat' in s: return 'seat'
    if s.startswith(('door','trapdoor')) or 'hatch' in s: return 'door'
    if re.match(r'(container|scificontainer|cargocontainer|aliencontainer)',s) and 'controller' not in s and 'extension' not in s: return 'cont'
    if 'generator' in s or s.startswith('rtg') or 'fusionreactor' in s: return 'gen'
    if 'thruster' in s: return 'thr'
    if 'turret' in s: return 'tur'
    return ''
def cls(typ,f):
    if f.startswith(('BAJ','POI')) or 'Shelter' in f: return 'POI'
    return {2:'Base',4:'SV',8:'CV',16:'HV'}.get(typ,'other%d'%typ)
D=P+'Prefabs/'; rows=[];fail=0
for f in sorted(os.listdir(D)):
    if not f.endswith('.epb'): continue
    try: ver,typ,(w,h,d),cells=epb.load(D+f)
    except Exception: fail+=1; continue
    c=collections.Counter(cat(blocks.get(b,('',))[0]) for *_,b in cells)
    rows.append([f[:-4],cls(typ,f),w,h,d,len(cells),c['seat'],c['door'],c['cont'],c['gen'],c['thr'],c['tur']])
with open(os.path.join(HERE,'data','09-empyrion-stats.csv'),'w',newline='') as o:
    w_=csv.writer(o); w_.writerow('name class x y z blocks seats doors containers generators thrusters turrets'.split()); w_.writerows(rows)
print('ok',len(rows),'fail',fail)
for k in ['SV','CV','HV','Base','POI']:
    r=[x for x in rows if x[1]==k]
    if not r: continue
    print(k,len(r),[ (statistics.median(x[i] for x in r),min(x[i] for x in r),max(x[i] for x in r)) for i in (2,3,4,5,7)])
want='cockpit seat door hatch container generator thruster constructor bed cryo console light ladder landing rcs fuel'.split()
print('FOOT')
for i,(n,sz,pl) in sorted(blocks.items()):
    if sz and any(w in n.lower() for w in want): print(i,n,sz,pl)
