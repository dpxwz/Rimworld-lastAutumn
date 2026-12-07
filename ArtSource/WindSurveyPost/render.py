"""Offline source for the plateau wind post sprite."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 4
im = Image.new("RGBA", (128*S, 128*S))
shadow = Image.new("RGBA", im.size)
ImageDraw.Draw(shadow).ellipse((30*S, 99*S, 109*S, 119*S), fill=(30, 24, 22, 77))
im.alpha_composite(shadow)
d = ImageDraw.Draw(im)
ink = "#302b2b"


def points(line):
    return [(round(x*S), round(y*S)) for x, y in line]


def line(points_, color=ink, width=2):
    d.line(points(points_), color, width=width*S, joint="curve")


def poly(points_, fill):
    d.polygon(points(points_), fill)
    line(points_+[points_[0]])


def oval(x, y, rx, ry, fill, edge=ink):
    d.ellipse([round(z*S) for z in (x-rx, y-ry, x+rx, y+ry)], fill, edge, width=S)


# Steel foot and anchors.
poly([(38,91),(72,86),(91,98),(88,109),(56,118),(37,107)], "#696861")
poly([(38,91),(71,84),(90,97),(56,108)], "#8d8c7d")
line([(40,91),(55,105),(87,97)], "#b4aa90", 1)
for x,y in [(46,94),(56,101),(80,96),(70,91)]:
    oval(x,y,2.5,1.8,"#515550")
# Larch post and brace.
poly([(53,32),(65,30),(67,99),(59,104),(51,99)], "#73533c")
poly([(53,33),(60,34),(60,101),(52,99)], "#a37952")
line([(55,44),(56,61),(55,66),(55,95)], "#bf9165", 1)
poly([(65,59),(69,60),(84,93),(78,95),(67,75)], "#545854")
poly([(44,88),(73,84),(75,91),(45,96)], "#646862")
for x,y in [(51,92),(69,88)]: oval(x,y,1.6,1.6,"#b8b9a4")
# Dial drum with a needle and frame.
poly([(48,51),(68,47),(76,56),(71,69),(52,73),(45,65)], "#756448")
oval(59,60,11,10,"#d1b480")
oval(59,60,7.5,7,"#ded4b4","#837653")
line([(57,63),(64,55)], "#725246", 2)
for x,y in [(59,53),(52,59),(59,66),(65,60)]: oval(x,y,0.7,0.7,"#68644e",None)
# The dark arrow and folded red ribbon remain distinct at game scale.
poly([(59,13),(63,12),(63,51),(58,52)], "#747c76")
poly([(27,25),(45,12),(44,18),(90,16),(104,28),(91,29),(85,25),(45,28),(46,34)], "#555f5c")
line([(31,24),(43,16),(43,21),(88,19),(95,26)], "#aab5a4",1)
poly([(81,29),(90,29),(96,35),(107,36),(117,41),(111,43),(119,48),(105,49),(93,43),(87,36)], "#a35448")
line([(90,33),(100,39),(108,39),(115,43)], "#d38366",1)
poly([(77,32),(84,31),(87,37),(95,47),(103,48),(99,53),(91,50),(85,44)], "#cfbe94")
line([(81,36),(87,45),(97,49)], "#efe0af",1)
oval(60,22,4,3.5,"#bfaa80")
out = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/WindSurveyPost/WindSurveyPost.png"
out.parent.mkdir(parents=True, exist_ok=True)
im.resize((128,128), Image.Resampling.LANCZOS).save(out)
