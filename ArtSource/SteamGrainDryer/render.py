"""Render the original cabinet and dried grain sack sprites."""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2] / "Textures/Things"
S = 4
INK = "#28282a"

def canvas(w,h):
    return Image.new("RGBA",(w*S,h*S))

def coords(a):
    return [tuple(int(v*S) for v in p) for p in a]

def fill(a,color):
    ImageDraw.Draw(img).polygon(coords(a),fill=color)

def stroke(a,color=INK,w=2):
    ImageDraw.Draw(img).line(coords(a),fill=color,width=w*S,joint="curve")

def shape(a,color,w=2):
    fill(a,color)
    stroke(a+[a[0]],INK,w)

def box(x0,y0,x1,y1,color,edge=INK,radius=2):
    ImageDraw.Draw(img).rounded_rectangle(
        tuple(int(v*S) for v in (x0,y0,x1,y1)), radius=radius*S,
        fill=color,outline=edge,width=S)

def oval(x0,y0,x1,y1,color,edge=None):
    ImageDraw.Draw(img).ellipse(tuple(int(v*S) for v in (x0,y0,x1,y1)),fill=color,outline=edge,width=S)

def save(path,w,h):
    out=ROOT/path
    out.parent.mkdir(parents=True,exist_ok=True)
    img.resize((w,h),Image.Resampling.LANCZOS).save(out)

img=canvas(192,128)
oval(13,97,180,119,(23,17,10,100))
for x in (28,66,129,158):
    shape([(x,89),(x+10,89),(x+10,108),(x+3,111),(x,106)],"#5d4c40")
shape([(16,43),(153,35),(172,24),(172,88),(155,105),(16,112)],"#536063",3)
shape([(153,41),(172,24),(172,88),(155,105)],"#384447",3)
shape([(16,43),(37,22),(173,24),(153,45)],"#8b918a",3)
stroke([(20,43),(153,43),(171,27)],"#b1b0a1")
shape([(27,34),(47,20),(86,20),(72,35)],"#655244")
shape([(33,32),(49,22),(80,22),(69,32)],"#2e2929")
for x,y in [(42,30),(47,28),(54,27),(60,25),(67,30),(73,25)]:
    oval(x,y,x+4,y+2,"#d3a35c")
stroke([(128,38),(143,26),(143,13),(151,8),(163,9),(165,16),(165,33)],"#312727",8)
stroke([(128,37),(142,25),(142,13),(151,8),(162,9),(164,16),(164,32)],"#8b5a3e",5)
stroke([(143,20),(145,12),(153,10),(161,11)],"#c58a59",2)
for x in (29,92):
    box(x,50,x+51,93,"#34383a")
    box(x+3,53,x+48,90,"#646c6b",radius=3)
    box(x+6,57,x+44,78,"#35312b",radius=2)
    for y in (63,69,75):
        stroke([(x+9,y),(x+41,y-1)],"#ac8252",2)
        for i in (0,1,2,3,4,5):
            oval(x+10+5*i,y-3,x+13+5*i,y-1,"#d4a65c")
    stroke([(x+16,84),(x+36,84)],"#282828",4)
    stroke([(x+17,83),(x+35,83)],"#bbb6a1",2)
    for y in (56,87):
        oval(x+2,y,x+5,y+3,"#cab591",INK)
shape([(28,97),(142,95),(153,98),(141,104),(28,108)],"#7f705d")
stroke([(31,99),(141,97)],"#aaa08a",1)
oval(157,50,171,65,"#b0ad94",INK)
stroke([(164,57),(166,53)],"#573b32")
save("Building/LastAutumn/SteamGrainDryer/SteamGrainDryer.png",192,128)

img=canvas(96,96)
oval(11,71,85,87,(32,25,21,100))
shape([(19,67),(24,45),(36,34),(35,24),(44,20),(59,25),(68,35),(76,44),(84,68),
       (80,80),(67,85),(33,84),(20,77)],"#ac8a64",3)
shape([(24,58),(37,45),(53,46),(68,57),(78,72),(72,80),(35,81),(23,76)],"#c39d70")
stroke([(37,38),(45,42),(61,42),(72,36)],"#6d4934",4)
stroke([(40,35),(49,38),(62,38),(74,34)],"#d2b999",2)
shape([(39,22),(54,17),(65,24),(67,33),(53,36),(40,31)],"#6d5134")
for i,(x,y) in enumerate([(43,26),(49,23),(51,28),(54,22),(57,27),(59,24),(47,29),(61,30),(53,31)]):
    oval(x,y,x+4,y+3,("#e0b76a","#ad793e","#d3a44e")[i%3])
stroke([(29,65),(36,55),(39,53)],"#dfba88",2)
stroke([(61,51),(68,61),(71,71)],"#7e5e45",2)
stroke([(29,77),(39,78),(64,78),(73,75)],"#8b6e54",1)
save("Item/LastAutumn/SteamGrainDryer/DriedCorn.png",96,96)