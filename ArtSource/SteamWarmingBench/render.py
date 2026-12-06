"""Draw an original two-tile iron steam bench sprite."""
from pathlib import Path

from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[2]
out = root / "Textures/Things/Building/LastAutumn/SteamWarmingBench/SteamWarmingBench.png"
s = 3
im = Image.new("RGBA", (224*s,112*s))
d = ImageDraw.Draw(im)
ink = "#252627"

def rr(coords, color, width=3, outline=ink, radius=4):
    d.rounded_rectangle(tuple(x*s for x in coords), radius*s, fill=color, outline=outline, width=width*s)

def oval(coords, color, outline=ink, width=2):
    d.ellipse(tuple(x*s for x in coords), fill=color, outline=outline, width=width*s)

def stroke(points, color, width=2):
    d.line([(x*s,y*s) for x,y in points], fill=color, width=width*s, joint="curve")

oval((13,73,214,103), (18,20,22,91), None)
for x in (34,163):
    rr((x,56,x+23,93), "#5d6263")
    rr((x-8,86,x+34,98), "#535b5c", 2)
    stroke([(x-1,89),(x+26,89)], "#929181")
rr((24,43,199,85), "#45494b",4)
for x in range(36,192,12):
    rr((x,48,x+7,78), "#927052", 2, radius=3)
    stroke([(x+2,51),(x+2,72)], "#bc8e62", 1)
for points in ([(20,78),(13,78),(13,49),(28,49)],[(195,72),(208,72),(208,57)]):
    stroke(points, ink, 9)
    stroke(points, "#805c45", 5)
rr((24,20,201,54), "#7f634d", 4, radius=6)
rr((30,23,194,46), "#ad8b61", 2, "#675341")
for y in (29,36,43):
    stroke([(34,y),(188,y)], "#6c533e", 2)
    stroke([(37,y-1),(184,y-1)], "#caab7d", 1)
for x in (41,183):
    for y in (27,43):
        oval((x-2,y-2,x+2,y+2),"#cbb48b","#51483b",1)
rr((119,51,143,72), "#595049",2)
oval((123,53,139,69), "#ddd3b5")
stroke([(131,61),(135,56)], "#894a3f", 2)
rr((198,49,214,63),"#88463e",2)
out.parent.mkdir(parents=True,exist_ok=True)
im.resize((224,112),Image.Resampling.LANCZOS).save(out)