from PIL import Image, ImageDraw, ImageFont
O='../mini/out/'; W=1400; M=24; BG=(214,214,212); INK=(24,26,30); DIM=(84,88,94)
F=lambda n,b=False: ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if b else 'segoeui.ttf'),n)
page=Image.new('RGB',(W,9000),(250,250,248)); d=ImageDraw.Draw(page); y=26
def text(s,size=34,bold=False,col=INK,x=M,w=W-2*M,gap=1.28):
    global y
    f=F(size,bold); line=''
    for word in s.split()+[None]:
        t=(line+' '+word).strip() if word else None
        if word is None or d.textlength(t,font=f)>w:
            d.text((x,y),line,font=f,fill=col); y+=int(size*gap); line=word or ''
        else: line=t
def pic(kind,n,v,w,crop=None):
    im=Image.open(f'{O}{kind}-{n}-{v}.png').convert('RGBA')
    if crop: im=im.crop(crop)
    im=im.resize((w,round(im.height*w/im.width)),Image.LANCZOS) if im.width!=w else im
    b=Image.new('RGB',im.size,BG); b.paste(im,(0,0),im); return b
NAMES=[('today','Today'),('a','A'),('b','B'),('c','C')]
def tag(x,y0,s,size=40):
    f=F(size,True); w=d.textlength(s,font=f); d.rectangle((x,y0,x+w+24,y0+size*1.4),fill=INK); d.text((x+12,y0+2),s,font=f,fill=(255,255,255))
def big(kind,v,crop=None):
    global y
    w=(W-2*M-12)//2
    for j,(n,s) in enumerate(NAMES):
        im=pic(kind,n,v,w,crop); x=M+(j%2)*(w+12); page.paste(im,(x,y)); tag(x,y,s)
        if j%2: y+=im.height+12
def row(kind,v,label,crop=None,native=False):
    global y
    text(label,30,True); y+=4
    w=(W-2*M-3*8)//4
    for j,(n,s) in enumerate(NAMES):
        if native:
            i0=Image.open(f'{O}{kind}-{n}-{v}.png'); c=(i0.width-w)//2; im=pic(kind,n,v,w,(c,40,c+w,260))
        else: im=pic(kind,n,v,w,crop)
        x=M+j*(w+8); page.paste(im,(x,y)); tag(x,y,s,24)
    y+=im.height+14
def pairs(kind,v,label,crop=None):
    global y
    row(kind,v,label,crop); y-=6
    w=(W-2*M-3*8)//4
    for j,(n,s) in enumerate(NAMES):
        im=pic(kind,n,v+'-black',w,crop); page.paste(im,(M+j*(w+8),y))
    y+=im.height+18
def opt(a,s): 
    text(a,36,True); text(s,32); globals().__setitem__('y',y+10)
text('Ship guns and turrets: new big shapes',52,True)
text('Pick A, B or C. The pick covers every ship gun and turret. In play they work as they do today: same size, aim, range and damage. Only the shape changes.',32,col=DIM); y+=8
text('My pick is B: each gun\'s own works make its outline, so the guns will be easiest to tell apart.',34,True); y+=18
text('The minigun turret',44,True); y+=8
big('tur','34')
opt('A  The ball','The gun goes through a steel ball that tips in a round cup. Rounds are in one end of the ball, the drive in the other.')
opt('B  The fork and the drum','A bare gun tips between two legs. Its rounds are in the big drum behind, and a chute feeds them over.')
opt('C  The shell','A low sloped shell covers the works. The barrels rise in a slot down its middle.')
y+=6
pairs('tur','front','From the front, and its outline in black')
pairs('tur','side','From the side'); pairs('tur','top','From above')
row('tur','up','Barrels raised'); row('tur','15m','At 15 m',native=True)
def side():
    global y
    text('From the side',30,True); y+=4
    big('gun','side',(0,20,680,190))
    w=(W-2*M-24)//4
    for j,(n,s) in enumerate(NAMES):
        im=pic('gun',n,'side-black',w); page.paste(im,(M+j*(w+8),y)); tag(M+j*(w+8),y,s,20)
    y+=im.height+18
y+=20; d.rectangle((M,y,W-M,y+3),fill=INK); y+=20
text('The fixed minigun',44,True); y+=8
big('gun','34',(0,60,690,460))
opt('A  The pod','A smooth round body, fat over the rounds and thin at the muzzle end. A fixed hoop steadies the barrels.')
opt('B  The drum on rails','The drum sits behind, the chute feeds the slim gun, and all of it sits on two rails. The rails are for looks: nothing slides.')
opt('C  The prow','A three-sided shell slopes down to the barrels. Its chin runs on under them to a point.')
y+=6
pairs('gun','front','From the front, and its outline in black'); side(); pairs('gun','top','From above')
row('gun','15m','At 15 m',native=True)
y+=20; d.rectangle((M,y,W-M,y+3),fill=INK); y+=20
text('How the rest would follow (not drawn yet)',44,True); y+=8
opt('A','Rocket turret: a fatter ball with four open tubes through it. Cannon: a longer round body with one barrel.')
opt('B','Rocket turret: four bare tubes in the fork, spare rockets racked behind. Cannon: a bare breech sliding back on the same rails.')
opt('C','Rocket turret: the same shell with four open tubes in its slope. Cannon: a longer prow with one barrel.')
text('These are drafts from a drawing tool, in grey. Light and metal will look different in the game.',28,col=DIM)
y+=20; page=page.crop((0,0,W,y)); page.save('../page.jpg',quality=90); print(page.size)
page.resize((390,round(y*390/W)),Image.LANCZOS).save('phone.png')
h=y//3+1
for i in range(3): page.crop((0,i*h,W,min(y,(i+1)*h))).resize((1000,round((min(y,(i+1)*h)-i*h)*1000/W)),Image.LANCZOS).save(f'part{i}.jpg',quality=85)
