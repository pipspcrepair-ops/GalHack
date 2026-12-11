# README: run `python inspector.py` (or view.cmd), open http://127.0.0.1:8770/ . Reference only, read-only on the Empyrion install.
import sys,os,csv,json,re,http.server,urllib.parse
HERE=os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0,HERE)
import epb
import sd7,shapes
SB=shapes.parse()
R7=sd7.scan(); N7={r['name']:r for r in R7}
P=os.environ.get('EMPYRION_DIR','Z:/Steam/steamapps/common/Empyrion - Galactic Survival')+'/Content/'
PRE=P+'Prefabs/'
CSV=os.path.join(HERE,'data','09-empyrion-stats.csv')
NM={k:v.strip(',') for k,v in epb.names(P+'Configuration/BlocksConfig.ecf').items()}
def cat(n):
    if re.search(r'Cockpit|Seat|OperatorPilot',n): return 'seat'
    if re.search(r'Door|Hatch',n): return 'door'
    if re.search(r'Container|Cargo|Locker',n) and not re.search(r'Controller|Extension',n): return 'cont'
    if re.search(r'Thruster|Engine',n): return 'thrust'
    if re.search(r'Generator|Fuel|Solar|Capacitor|Battery|Reactor',n): return 'power'
    if re.search(r'Turret|Weapon|Gun|Cannon|Rocket|Laser|Torpedo',n): return 'weapon'
    if re.search(r'Light|Lamp|Neon',n): return 'light'
    if re.search(r'Window|Glass|Wall|Floor|Ceiling|Hull|Block|Panel|Plate|Concrete|Steel|Wood|Armor|Ramp|Stair|Slope|Corner|Beam|Pillar',n): return 'struct'
    return 'other'
rows=[]
for r in csv.DictReader(open(CSV)):
    rows.append({'name':r['name'],'class':r['class'],'dims':[int(r['x']),int(r['y']),int(r['z'])],'blocks':int(r['blocks']),
      'seats':int(r['seats']),'doors':int(r['doors']),'containers':int(r['containers']),'generators':int(r['generators']),
      'thrusters':int(r['thrusters']),'turrets':int(r['turrets']),'folder':'Prefabs'})
NAMES={r['name'] for r in rows}
def bp(name):
    if name not in NAMES: return None
    ver,typ,(w,h,d),cells=epb.load(PRE+name+'.epb')
    layers={};raw=shapes.raw(PRE+name+'.epb');sl=[];si={}
    for x,y,z,b in cells:
        u=raw.get((x,y,z),b);s=shapes.shape(SB,b,u>>25&31) or '?'
        if s not in si: si[s]=len(sl);sl.append(s)
        layers.setdefault(y,[]).append([x,z,b,si[s],u>>11&31])
    ids=sorted({c[3] for c in cells})
    return {'name':name,'shapes':sl,'dims':[w,h,d],'blocks':len(cells),'layers':layers,
      'legend':{i:{'name':NM.get(i,'id%d'%i),'cat':cat(NM.get(i,''))} for i in ids}}
PAGE=open(os.path.join(HERE,'page.html'),encoding='utf8').read()
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self,*a): pass
    def send(self,body,ct):
        b=body.encode(); self.send_response(200); self.send_header('Content-Type',ct); self.send_header('Content-Length',str(len(b))); self.end_headers(); self.wfile.write(b)
    def do_GET(self):
        u=urllib.parse.urlparse(self.path); q=urllib.parse.parse_qs(u.query)
        if u.path=='/': return self.send(open(os.path.join(HERE,'page.html'),encoding='utf8').read(),'text/html; charset=utf8')
        if u.path=='/list': return self.send(json.dumps(rows),'application/json')
        if u.path=='/bp':
            try: r=bp(q.get('name',[''])[0])
            except Exception: r=None
            if r is None: self.send_response(404); self.end_headers(); return
            return self.send(json.dumps(r,separators=(',',':')),'application/json')
        if u.path=='/list7': return self.send(json.dumps(R7),'application/json')
        if u.path=='/bp7':
            try: r=sd7.bp(q.get('name',[''])[0],R7)
            except Exception: r=None
            if r is None: self.send_response(404); self.end_headers(); return
            return self.send(json.dumps(r,separators=(',',':')),'application/json')
        if u.path=='/img7':
            r=N7.get(q.get('name',[''])[0])
            if r is None or not r['jpg']: self.send_response(404); self.end_headers(); return
            b=open(sd7.ROOT+r['folder']+'/'+r['name']+'.jpg','rb').read(); self.send_response(200); self.send_header('Content-Type','image/jpeg'); self.send_header('Content-Length',str(len(b))); self.end_headers(); self.wfile.write(b); return
        self.send_response(404); self.end_headers()
if __name__=='__main__':
    http.server.ThreadingHTTPServer(('127.0.0.1',int(os.environ.get('PORT','8770'))),H).serve_forever()
