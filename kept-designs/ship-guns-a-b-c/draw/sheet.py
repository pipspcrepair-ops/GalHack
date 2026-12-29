import sys
from PIL import Image
O='../mini/out/'
def sheet(kind,views,out,bg=(214,214,212),names=('today','a','b','c'),scale=.5):
    rows=[]
    for v in views:
        ims=[]
        for n in names:
            im=Image.open(f'{O}{kind}-{n}-{v}.png').convert('RGBA'); im=im.resize((int(im.width*scale),int(im.height*scale)),Image.LANCZOS)
            b=Image.new('RGB',im.size,bg); b.paste(im,(0,0),im); ims.append(b)
        w=sum(i.width+6 for i in ims); r=Image.new('RGB',(w,ims[0].height+6),(255,255,255)); x=0
        for i in ims: r.paste(i,(x,0)); x+=i.width+6
        rows.append(r)
    o=Image.new('RGB',(max(r.width for r in rows),sum(r.height for r in rows)),(255,255,255)); y=0
    for r in rows: o.paste(r,(0,y)); y+=r.height
    o.save(out,quality=88); print(o.size)
def fix(views,out,scale=.6,today=False):
    rows=[]
    for v in views:
        ims=[]
        for n in (['gun-today'] if today else [])+['fix-a','fix-b','fix-c']:
            im=Image.open(f'{O}{n}-{v}.png').convert('RGBA'); im=im.resize((int(im.width*scale),int(im.height*scale)),Image.LANCZOS); b=Image.new('RGB',im.size,(214,214,212)); b.paste(im,(0,0),im); ims.append(b)
        r=Image.new('RGB',(sum(i.width+6 for i in ims),ims[0].height+6),(255,255,255)); x=0
        for i in ims: r.paste(i,(x,0)); x+=i.width+6
        rows.append(r)
    o=Image.new('RGB',(max(r.width for r in rows),sum(r.height for r in rows)),(255,255,255)); y=0
    for r in rows: o.paste(r,(0,y)); y+=r.height
    o.save(out,quality=88); print(o.size)
if __name__=='__main__': sheet(sys.argv[1],sys.argv[2].split(','),sys.argv[3],names=tuple(sys.argv[4].split(',')) if len(sys.argv)>4 else ('today','a','b','c'),scale=float(sys.argv[5]) if len(sys.argv)>5 else .5)
