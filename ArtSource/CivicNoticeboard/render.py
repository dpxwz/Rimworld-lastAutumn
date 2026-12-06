"""Draw the independent settlement's noticeboard."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 4
im = Image.new("RGBA", (128*S, 128*S))
a = ImageDraw.Draw(im)
ink = "#282729"

def pts(x):
    return [(int(p*S), int(q*S)) for p,q in x]

def path(p, color=ink, width=2):
    a.line(pts(p), fill=color, width=width*S, joint="curve")

def poly(p, color):
    a.polygon(pts(p), fill=color)
    path(p+[p[0]])

def oval(x,y,r,color,edge=None):
    a.ellipse(tuple(int(v*S) for v in (x-r,y-r,x+r,y+r)),fill=color,outline=edge,width=S)

shadow = Image.new("RGBA",im.size)
ImageDraw.Draw(shadow).ellipse((16*S,96*S,119*S,117*S), fill=(22,19,17,93))
im.alpha_composite(shadow)

for x,y in [(27,91),(94,84)]:
    poly([(x,y-21),(x+10,y-21),(x+11,y+12),(x+3,y+18),(x,y+15)],"#765640")
    path([(x+4,y-8),(x+5,y+14)],"#a77954",1)
    poly([(x-2,y+9),(x+10,y+8),(x+11,y+15),(x+3,y+21),(x-2,y+17)],"#565451")
poly([(15,20),(97,12),(110,21),(108,79),(98,89),(15,97)],"#68503b")
poly([(14,22),(98,17),(99,88),(15,96)],"#9b7251")
poly([(18,28),(94,23),(96,81),(19,89)],"#625140")
poly([(20,31),(93,26),(95,78),(21,85)],"#7d6349")
for i in range(4):
    path([(23,39+i*10),(48,35+i*10),(71,35+i*10),(91,30+i*10)],"#664f3b",1)

poly([(26,37),(54,33),(57,65),(30,69)],"#d8cfb6")
poly([(54,42),(85,36),(90,68),(58,75)],"#dac6a4")
poly([(24,63),(45,62),(48,79),(26,82)],"#c0a980")
poly([(57,65),(82,63),(84,78),(60,81)],"#b8bcae")
for p in [[(31,43),(46,42)],[(32,48),(50,46)],[(33,53),(44,52)],[(34,57),(49,55)],
          [(60,47),(79,43)],[(61,53),(82,49)],[(63,57),(78,54)],[(64,61),(83,57)],
          [(30,69),(40,68)],[(30,74),(42,72)],[(62,71),(79,70)],[(65,76),(78,75)]]:
    path(p,"#80745f",1)
for x,y in [(42,39),(69,43),(33,65),(68,66)]:
    oval(x,y,1.4,"#825142",ink)
for p in [[(16,23),(25,23),(25,27),(21,28),(21,34),(17,34)],
          [(90,19),(97,17),(99,28),(94,29),(93,24),(89,24)],
          [(17,82),(22,81),(22,87),(28,87),(28,92),(18,93)],
          [(90,80),(96,79),(96,74),(100,73),(101,84),(91,87)]]:
    poly(p,"#a78355")
poly([(11,94),(99,83),(110,89),(106,96),(21,107),(12,102)],"#775741")
path([(14,95),(103,87)],"#bc9167",2)
path([(37,97),(52,96)],"#3b2c28",3)
path([(38,96),(51,95)],"#715946",1)
oval(47,95,1,"#b9aba0")
out = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/CivicNoticeboard/CivicNoticeboard.png"
out.parent.mkdir(parents=True,exist_ok=True)
im.resize((128,128), Image.Resampling.LANCZOS).save(out)