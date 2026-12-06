"""Render the riveted pressure tank at 3x resolution for clean game edges."""
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Textures/Things/Building/LastAutumn/SteamAccumulator/SteamAccumulator.png"
S = 3
im = Image.new("RGBA", (192*S, 192*S))
d = ImageDraw.Draw(im)
INK = "#202226"
def box(coords, c, outline=INK, width=3):
    d.rounded_rectangle(tuple(x*S for x in coords), radius=5*S, fill=c, outline=outline, width=width*S)
def ellipse(coords, c, outline=INK, width=3):
    d.ellipse(tuple(x*S for x in coords), fill=c, outline=outline, width=width*S)
def line(points, c, width):
    d.line([(x*S,y*S) for x,y in points], fill=c, width=width*S, joint="curve")
def poly(points, c):
    d.polygon([(x*S,y*S) for x,y in points], fill=c)

ellipse((17,137,177,176), (20,25,28,104), None)
for x in (50, 116):
    box((x,130,x+21,166), "#4c5153")
    box((x-8,156,x+29,169), "#67615a")
    line([(x-3,160),(x+24,160)], "#968475", 2)
for pts in ([(21,147),(21,92),(39,92)], [(150,107),(171,107),(171,145)]):
    line(pts, INK, 17)
    line(pts, "#645b51", 11)
    line([(x-1,y-3) for x,y in pts], "#968472", 2)
box((15,136,27,155), "#8b674e", width=2)
box((164,133,178,153), "#8b674e", width=2)
box((38,46,151,149), "#555653", width=4)
poly([(43,73),(147,73),(147,109),(128,130),(51,130),(43,122)], "#78786b")
poly([(43,119),(65,130),(126,130),(146,116),(146,144),(43,144)], "#484949")
ellipse((38,29,151,71), "#8b8475", width=4)
ellipse((48,36,141,59), "#a09681", "#666256", 2)
line([(41,68),(57,76),(130,76),(148,68)], "#aaa18b", 2)
line([(43,133),(60,142),(130,142),(146,135)], "#232528", 3)
for x in (56, 119):
    box((x,62,x+16,142), "#856951", width=2)
    line([(x+4,69),(x+4,135)], "#b39874", 2)
    for y in (76,121,134):
        ellipse((x+8,y,x+13,y+5), "#d0b38d", "#463a31", 1)
box((86,79,108,118), "#473e37", width=2)
ellipse((84,78,110,103), "#d1c7a7", width=2)
line([(97,91),(102,86)], "#793e2f", 2)
ellipse((95,89,99,93), "#44352e", None)
box((87,109,107,115), "#676448", None, 1)
box((92,22,106,41), "#806046", width=2)
ellipse((82,17,116,28), "#a4513a", width=2)
line([(89,22),(109,22)], "#cf7652", 2)
OUT.parent.mkdir(parents=True, exist_ok=True)
im.resize((192,192), Image.Resampling.LANCZOS).save(OUT)
