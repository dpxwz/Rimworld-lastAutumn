"""Draw the public band relay at 4x, then downsample to RimWorld's 256 px texture."""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Textures/Things/Building/LastAutumn/AssemblyRelay/AssemblyRelay.png"
S = 4
img = Image.new("RGBA", (256*S, 256*S))
d = ImageDraw.Draw(img)
ink = "#302924"

def shape(points, color, edge=ink, weight=3):
    xy = [(int(x*S), int(y*S)) for x,y in points]
    d.polygon(xy, fill=color)
    if edge:
        d.line(xy+[xy[0]], fill=edge, width=weight*S, joint="curve")

def line(points, color, weight):
    d.line([(int(x*S), int(y*S)) for x,y in points],fill=color,width=weight*S,joint="curve")

def dot(x,y,r,col):
    d.ellipse(((x-r)*S,(y-r)*S,(x+r)*S,(y+r)*S),fill=col)

shape([(35,193),(78,167),(217,171),(229,212),(201,232),(62,232),(35,219)],"#00000046",None)
shape([(40,182),(65,163),(194,163),(214,178),(214,210),(198,224),(58,224),(40,211)],"#534638")
shape([(40,182),(65,163),(194,163),(214,178),(195,197),(63,197)],"#a18e70")
shape([(62,197),(195,197),(195,219),(62,219)],"#71624c",None)
for x in (57,85,167,199): dot(x,199,3,"#302924")
# Riveted equipment locker and lit valves.
shape([(67,117),(135,110),(156,123),(156,192),(141,208),(66,199)],"#544235")
shape([(67,117),(135,110),(156,123),(140,138),(66,132)],"#8d795c")
shape([(66,132),(140,138),(140,208),(66,199)],"#777057")
shape([(74,146),(131,151),(131,172),(74,167)],"#34382f")
shape([(79,150),(126,154),(126,164),(79,160)],"#888c5d",None)
line([(83,154),(96,155),(101,159),(111,155),(120,158)],"#d4d69d",1)
for x,c in [(80,"#e4aa55"),(94,"#839462"),(109,"#6b553c")]: dot(x,181,3,c)
for x in (81,88,95,102,109,116,123): line([(x,189),(x,196)],"#3e352b",2)
# Aerial mast in a separate mounting shoe.
shape([(155,170),(176,160),(195,170),(195,194),(178,203),(155,195)],"#6c604d")
shape([(155,170),(176,160),(195,170),(179,181)],"#a08a65")
line([(177,178),(176,59)],ink,10)
line([(176,178),(175,59)],"#98836b",5)
line([(175,123),(149,155)],ink,6)
line([(175,123),(189,155)],ink,6)
line([(175,123),(149,155)],"#9e8061",2)
line([(175,123),(189,155)],"#9e8061",2)
line([(176,69),(142,58),(120,74)],ink,7)
line([(176,69),(142,58),(120,74)],"#b0926b",3)
line([(176,69),(210,55),(224,66)],ink,7)
line([(176,69),(210,55),(224,66)],"#b0926b",3)
line([(176,88),(150,80),(136,89)],ink,6)
line([(176,88),(150,80),(136,89)],"#a68660",2)
line([(176,88),(201,78),(214,83)],ink,6)
line([(176,88),(201,78),(214,83)],"#a68660",2)
line([(175,59),(175,38)],ink,6)
dot(175,38,4,"#af583c")
line([(142,155),(152,150),(173,155)],ink,5)
line([(142,155),(152,150),(173,155)],"#866948",2)
DEST.parent.mkdir(parents=True,exist_ok=True)
img.resize((256,256),Image.Resampling.LANCZOS).save(DEST)
