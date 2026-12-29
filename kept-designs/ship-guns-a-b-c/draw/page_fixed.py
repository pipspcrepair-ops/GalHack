from PIL import Image, ImageDraw, ImageFont
O='../mini/out/'; W=1400; M=24; BG=(214,214,212); INK=(24,26,30); DIM=(84,88,94)
F=lambda n,b=False: ImageFont.truetype('C:/Windows/Fonts/'+('segoeuib.ttf' if b else 'segoeui.ttf'),n)
page=Image.new('RGB',(W,9500),(250,250,248)); d=ImageDraw.Draw(page); y=26
def text(s,size=34,bold=False,col=INK,gap=1.28):
    global y
    f=F(size,bold); line=''
    for word in s.split()+[None]:
        t=(line+' '+word).strip() if word else None
        if word is None or d.textlength(t,font=f)>W-2*M: d.text((M,y),line,font=f,fill=col); y+=int(size*gap); line=word or ''
        else: line=t
def pic(n,v,w,crop=None):
    im=Image.open(f'{O}{n}-{v}.png').convert('RGBA')
    if crop: im=im.crop(crop)
    im=im.resize((w,round(im.height*w/im.width)),Image.LANCZOS) if im.width!=w else im
    b=Image.new('RGB',im.size,BG); b.paste(im,(0,0),im); return b
def tag(x,y0,s,size=24):
    f=F(size,True); w=d.textlength(s,font=f); d.rectangle((x,y0,x+w+20,y0+size*1.4),fill=INK); d.text((x+10,y0+1),s,font=f,fill=(255,255,255))
GUNS=[('fix-a','A'),('fix-b','B'),('fix-c','C')]; ALL=[('gun-today','Today')]+GUNS
def row(v,label,names,crop=None):
    global y
    if label: text(label,32,True); y+=4
    w=(W-2*M-8*(len(names)-1))//len(names)
    for j,(n,s) in enumerate(names):
        im=pic(n,v,w,crop); x=M+j*(w+8); up=34 if v=='side-black' else 0; page.paste(im,(x,y+up)); tag(x,y,s)
    y+=im.height+16+up
def rule():
    global y
    y+=12; d.rectangle((M,y,W-M,y+3),fill=INK); y+=18
text('The fixed minigun, mounted any way round',52,True)
text('In play: put it on any of its four sides, or on its back. It fires the same.',36,True)
text('A foot stands wherever there is hull to hold the gun. Take the hull away and the foot goes too. The gun looks the same from all four sides.',32); y+=6
text('My pick is B: its rounds show from every side, so it looks least like a box and you can see how it works.',34,True); y+=14
for (n,s),head,words in zip(GUNS,['A  The pod','B  The bare gun and its drum','C  The prow'],[
    'A smooth round body with a window of rounds on each corner. One light band runs right round it.',
    'Twelve rounds stand in an open drum behind a slim gun, with four motors round it. A light band runs round each end of the drum.',
    'Four sloped faces meet in ridges. The ridges run on past the body as four points beside the barrels.']):
    im=pic(n,'big',W-2*M); page.paste(im,(M,y)); tag(M,y,s,40); y+=im.height+6
    text(head,36,True); text(words,32); y+=14
rule(); text('How each is held',44,True); y+=6
row('floor','On a floor',GUNS); row('wall','On a wall',GUNS); row('ceiling','On a ceiling, seen from below',GUNS); row('back','By its back',GUNS); row('slot','In a slot, with hull below and on both sides',GUNS)
row('slope','Held only by the side of a slope, seen from the slope\'s side: a foot still stands',GUNS); row('reach','Hull only under the barrels: the front foot reaches out to it',GUNS)
rule(); text('The sealed version of each',44,True); y+=2
text('In play: it plugs the hole it stands on. The one on feet lets air past. You pick which when you place it.',32); y+=6
row('seal-seal','Sealed: a full plate along one side, here over a hole two blocks long',GUNS); row('back-sback','Sealed, back: a full plate at its back',GUNS,(290,90,690,380))
rule(); text('Outlines on a floor, beside today\'s',44,True); y+=6
row('front-black','From the front',ALL); row('side-black','From the side',ALL); row('15m','At 15 m',ALL,(20,60,345,290))
rule(); text('How the others would follow (not drawn yet)',44,True); y+=6
text('A: the cannon is a longer pod with one barrel. The rocket launcher is a short fat pod with open tubes in its nose.',32); y+=4
text('B: the cannon has shells in its drum and one long barrel. The rocket launcher has spare rockets in the drum behind its open tubes.',32); y+=4
text('C: the cannon is a longer prow with one barrel between the points. The rocket launcher is a short one with open tubes between them.',32); y+=8
text('Grey drafts from a drawing tool. Light and metal will look different in the game.',28,col=DIM)
y+=20; page=page.crop((0,0,W,y)); page.save('../page-fixed.jpg',quality=88); print(page.size)
h=y//3+1
for i in range(3): c=page.crop((0,i*h,W,min(y,(i+1)*h))); c.resize((900,round(c.height*900/W)),Image.LANCZOS).save(f'fpart{i}.jpg',quality=85)
page.resize((390,round(y*390/W)),Image.LANCZOS).save('fphone.png')
