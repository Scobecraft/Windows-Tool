import sys
from PIL import Image, ImageDraw, ImageFilter, ImageChops
SS = 4; N = 1024; W = N*SS
def s(v): return int(v*SS)

def grad(size, c1, c2, diag=True):
    w,h=size
    g = Image.new("RGB",(256,1))
    for i in range(256):
        t=i/255; g.putpixel((i,0),tuple(int(c1[k]+(c2[k]-c1[k])*t) for k in range(3)))
    g = g.resize((w*2,h*2)) if not diag else g.resize((int((w*w+h*h)**.5)+4, int((w*w+h*h)**.5)+4))
    if diag:
        g = g.rotate(-45, resample=Image.BICUBIC)
        cx,cy=g.size[0]//2,g.size[1]//2
        g = g.crop((cx-w//2,cy-h//2,cx-w//2+w,cy-h//2+h))
    else: g=g.crop((0,0,w,h))
    return g

def rr_mask(box, r):
    m = Image.new("L",(W,W),0); ImageDraw.Draw(m).rounded_rectangle([s(v) for v in box], radius=s(r), fill=255); return m

img = Image.new("RGBA",(W,W),(0,0,0,0))
# Kachel
tile = rr_mask((40,40,984,984),220)
bg = grad((W,W),(0x2E,0x8C,0xF5),(0x0A,0x26,0x66))
img.paste(bg,(0,0),tile)
# leichter Glanz oben
gl = Image.new("L",(W,W),0); ImageDraw.Draw(gl).ellipse([s(-200),s(-260),s(700),s(560)],fill=70)
gl = ImageChops.multiply(gl.filter(ImageFilter.GaussianBlur(s(160))),tile)
img = Image.alpha_composite(img, Image.merge("RGBA",(Image.new("L",(W,W),255),)*3+(gl,)))

# Nische: eckiges "C" (oben, links, unten) mit runden Enden
XC = 612
T = 118           # Wandstärke
L,Tp,R,B = 222,232,812,792
outer = rr_mask((L,Tp,R,B),176)
inner = rr_mask((L+T,Tp+T,R-T,B-T),66)
c = ImageChops.subtract(outer, inner)
cut = Image.new("L",(W,W),0); ImageDraw.Draw(cut).rectangle([s(XC),0,W,W],fill=255)
c = ImageChops.subtract(c, cut)
d = ImageDraw.Draw(c)
for cy in (Tp+T/2, B-T/2):
    d.ellipse([s(XC-T/2),s(cy-T/2),s(XC+T/2),s(cy+T/2)],fill=255)
# Schatten der Nische
sh = c.filter(ImageFilter.GaussianBlur(s(18))).point(lambda v:int(v*0.35))
shimg = Image.new("RGBA",(W,W),(4,20,60,0)); shimg.putalpha(ImageChops.offset(sh,0,s(14)))
img = Image.alpha_composite(img, shimg)
white = Image.new("RGBA",(W,W),(255,255,255,0)); white.putalpha(c)
img = Image.alpha_composite(img, white)

# Kern: leuchtendes Quadrat in der Nische
cx,cy,k = 530,512,176
glow = Image.new("L",(W,W),0); ImageDraw.Draw(glow).rounded_rectangle([s(cx-k/2-30),s(cy-k/2-30),s(cx+k/2+30),s(cy+k/2+30)],radius=s(80),fill=170)
glow = glow.filter(ImageFilter.GaussianBlur(s(40)))
gimg = Image.new("RGBA",(W,W),(120,230,255,0)); gimg.putalpha(glow)
img = Image.alpha_composite(img, gimg)
core = rr_mask((cx-k/2,cy-k/2,cx+k/2,cy+k/2),58)
cg = grad((W,W),(0xB8,0xF4,0xFF),(0x2C,0xC0,0xFF))
cimg = cg.convert("RGBA"); cimg.putalpha(core)
img = Image.alpha_composite(img, cimg)

out = img.resize((N,N), Image.LANCZOS)
out.save(sys.argv[1] if len(sys.argv)>1 else "corenook.png")
