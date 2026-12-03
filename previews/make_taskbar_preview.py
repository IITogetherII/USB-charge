from PIL import Image, ImageDraw, ImageFont, ImageFilter
from pathlib import Path
import math

OUT = Path(__file__).resolve().parent / 'taskbar-battery-preview.png'
W,H,S = 1320,560,2
w,h=W*S,H*S

# A Windows 11-inspired abstract blue desktop backdrop, drawn locally for this UI mockup.
base=Image.new('RGB',(w,h))
p=base.load()
for y in range(h):
    t=y/max(1,h-1)
    c0=(9,41,142); c1=(24,147,218)
    for x in range(w):
        glow=max(0,1-math.sqrt(((x/w-.60)/.78)**2+((y/h-.38)/.9)**2))
        p[x,y]=tuple(int(c0[k]*(1-t)+c1[k]*t+glow*(34 if k==0 else 48 if k==1 else 37)) for k in range(3))
base=base.convert('RGBA')
fold=Image.new('RGBA',(w,h)); d=ImageDraw.Draw(fold)
d.polygon([(0,36*S),(410*S,0),(655*S,0),(405*S,100*S),(0,169*S)],fill=(4,19,101,230))
d.polygon([(0,57*S),(417*S,0),(501*S,0),(230*S,128*S),(0,174*S)],fill=(0,72,211,220))
d.polygon([(0,160*S),(370*S,114*S),(588*S,153*S),(739*S,281*S),(566*S,374*S),(286*S,330*S),(0,241*S)],fill=(0,30,137,230))
d.polygon([(0,178*S),(372*S,127*S),(543*S,158*S),(655*S,244*S),(480*S,315*S),(245*S,284*S),(0,225*S)],fill=(7,116,215,210))
d.polygon([(755*S,0),(1010*S,0),(707*S,218*S),(438*S,294*S),(570*S,191*S)],fill=(12,53,153,210))
d.polygon([(804*S,0),(1320*S,0),(1320*S,52*S),(685*S,288*S),(540*S,292*S)],fill=(4,28,123,212))
d.polygon([(1320*S,66*S),(1320*S,144*S),(885*S,366*S),(572*S,426*S),(700*S,333*S)],fill=(0,91,179,190))
base=Image.alpha_composite(base,fold.filter(ImageFilter.GaussianBlur(2*S)))

# Desktop context above a translucent taskbar.
UI=Image.new('RGBA',(w,h),(0,0,0,0)); u=ImageDraw.Draw(UI)
y0=438*S
u.rectangle((0,y0,w,h),fill=(247,249,252,229))
u.line((0,y0,w,y0),fill=(255,255,255,185),width=2*S)
u.rectangle((0,y0,w,y0+2*S),fill=(223,228,236,185))

FONT=r'C:\Windows\Fonts\segoeui.ttf'
FONT_B=r'C:\Windows\Fonts\seguisb.ttf'
if not Path(FONT).exists(): FONT=r'C:\Windows\Fonts\arial.ttf';FONT_B=FONT

def f(sz,bold=False): return ImageFont.truetype(FONT_B if bold else FONT,sz*S)
def centered(draw,xy,txt,ft,fill):
    box=draw.textbbox((0,0),txt,font=ft)
    draw.text((xy[0]-(box[2]-box[0])/2,xy[1]),txt,font=ft,fill=fill)

# Centered app icons, softened so the persistent battery readouts are the focus.
for ix, col in enumerate([(48,102,186,220),(62,114,174,220),(225,111,67,235),(82,132,193,220)]):
    cx=(470+ix*54)*S; cy=478*S
    u.rounded_rectangle((cx-15*S,cy-15*S,cx+15*S,cy+15*S),radius=7*S,fill=col)
    if ix==0:
        u.rectangle((cx-7*S,cy-7*S,cx+7*S,cy+6*S),fill=(250,252,255,225))
        u.rectangle((cx-3*S,cy-3*S,cx+3*S,cy+2*S),fill=(70,130,202,255))
    elif ix==1:
        for dx,dy,r in [(-6,-5,3),(5,-5,3),(-6,6,3),(5,6,3)]:u.ellipse((cx+dx*S-r*S,cy+dy*S-r*S,cx+dx*S+r*S,cy+dy*S+r*S),fill=(250,250,255,240))
    elif ix==2:
        u.polygon([(cx,cy-9*S),(cx+8*S,cy-4*S),(cx+6*S,cy+7*S),(cx,cy+11*S),(cx-7*S,cy+5*S),(cx-8*S,cy-5*S)],fill=(255,235,218,245))
    else:
        u.rounded_rectangle((cx-9*S,cy-8*S,cx+9*S,cy+8*S),radius=3*S,outline=(255,255,255,220),width=2*S)
        u.line((cx-5*S,cy,cx+5*S,cy),fill=(255,255,255,220),width=2*S)

# Device charge indicators, styled as part of the taskbar rather than a popup.
# The values are illustrative and not readings taken during this preview.
items=[('mouse','15%','ML6',False),('keyboard','40%','X87',True)]
start=827*S
itemw=102*S
ink=(48,55,66,245); muted=(101,112,127,235)
for index,(kind,pct,label,charging) in enumerate(items):
    x=start+index*itemw
    cx=x+17*S; cy=476*S
    if kind=='mouse':
        u.rounded_rectangle((cx-6*S,cy-11*S,cx+6*S,cy+11*S),radius=6*S,outline=ink,width=2*S)
        u.line((cx,cy-8*S,cx,cy-2*S),fill=ink,width=2*S)
        u.line((cx,cy-12*S,cx,cy-7*S),fill=ink,width=2*S)
    else:
        u.rounded_rectangle((cx-11*S,cy-8*S,cx+11*S,cy+8*S),radius=3*S,outline=ink,width=2*S)
        # Matching key rows mirror around the keyboard's center line; the
        # spacebar is centered to make the icon read as a balanced keyboard.
        for row_y in (-4, 0):
            for key_x in (-6, -2, 2, 6):
                px=cx+key_x*S; py=cy+row_y*S
                u.rounded_rectangle((px-1*S,py-1*S,px+1*S,py+1*S),radius=0.7*S,fill=ink)
        u.rounded_rectangle((cx-3.5*S,cy+2.5*S,cx+3.5*S,cy+4.5*S),radius=0.7*S,fill=ink)
    pct_xy=(x+34*S,cy-14*S); pct_font=f(16,True)
    pct_color=(204,57,64,250) if int(pct.rstrip('%'))<20 else ink
    u.text(pct_xy,pct,font=pct_font,fill=pct_color)
    if charging:
        bbox=u.textbbox(pct_xy,pct,font=pct_font)
        bolt_h=(bbox[3]-bbox[1])*.90; bolt_w=bolt_h*.62
        bx=bbox[2]+2*S; by=(bbox[1]+bbox[3]-bolt_h)/2
        bolt=[(bx+bolt_w*.63,by),(bx+bolt_w*.08,by+bolt_h*.57),
              (bx+bolt_w*.43,by+bolt_h*.57),(bx+bolt_w*.30,by+bolt_h),
              (bx+bolt_w*.95,by+bolt_h*.37),(bx+bolt_w*.59,by+bolt_h*.37)]
        u.line(bolt+[bolt[0]],fill=(55,158,213,255),width=2*S,joint='curve')
    centered(u,(x+34*S,cy+6*S),label,f(8),muted)

# Notification-area overflow, input mode, Wi-Fi, sound, and a small clock.
# Chevron
cx=1036*S; cy=478*S
u.line([(cx-5*S,cy+2*S),(cx,cy-3*S),(cx+5*S,cy+2*S)],fill=(77,87,100,230),width=2*S)
# Chinese input indicator
u.text((1062*S,461*S),'中',font=f(17),fill=(56,64,76,240))
# Wi-Fi arcs
cx=1121*S; cy=476*S
for r in (7,12):
    box=(cx-r*S,cy-r*S,cx+r*S,cy+r*S)
    u.arc(box,225,315,fill=(68,78,92,238),width=2*S)
u.ellipse((cx-2*S,cy+5*S,cx+2*S,cy+9*S),fill=(68,78,92,238))
# Speaker
x=1157*S; y=cy
u.polygon([(x-9*S,y-4*S),(x-4*S,y-4*S),(x+2*S,y-9*S),(x+2*S,y+9*S),(x-4*S,y+4*S),(x-9*S,y+4*S)],fill=(72,82,96,238))
u.arc((x-2*S,y-8*S,x+12*S,y+8*S),290,70,fill=(72,82,96,238),width=2*S)
# clock
u.text((1191*S,459*S),'19:42',font=f(12),fill=(68,77,90,235))
u.text((1194*S,481*S),'12/03',font=f(9),fill=(91,100,113,225))

base=Image.alpha_composite(base,UI).convert('RGB')
base=base.resize((W,H),Image.Resampling.LANCZOS)
base.save(OUT)
print(OUT)

