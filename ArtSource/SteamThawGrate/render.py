"""Draw the original walk-over steam thaw grate sprite."""
from pathlib import Path
from PIL import Image, ImageDraw

out = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/SteamThawGrate/SteamThawGrate.png"
scale = 4
im = Image.new("RGBA", (128 * scale, 128 * scale))
draw = ImageDraw.Draw(im)
ink = "#25292b"


def points(seq):
    return [(int(x * scale), int(y * scale)) for x, y in seq]


def trace(seq, color, width=2):
    draw.line(points(seq), fill=color, width=width * scale, joint="curve")


def shape(seq, fill, edge=ink, width=2):
    draw.polygon(points(seq), fill=fill)
    if edge:
        trace(seq + [seq[0]], edge, width)


def oval(x, y, r, fill, edge=ink):
    draw.ellipse((int((x-r)*scale), int((y-r)*scale), int((x+r)*scale), int((y+r)*scale)),
                 fill=fill, outline=edge, width=scale)


draw.ellipse((12*scale, 77*scale, 117*scale, 106*scale), fill=(23,27,30,96))
shape([(14,44),(91,28),(112,53),(111,91),(34,107),(14,83)], "#4c5053", width=3)
shape([(34,88),(110,71),(110,91),(34,107)], "#575c5d")
shape([(15,52),(34,72),(34,107),(15,83)], "#3d4243")
trace([(37,96),(107,81)], "#858986", 2)
shape([(13,45),(91,27),(113,54),(36,74)], "#989b96", width=3)
shape([(23,47),(88,32),(106,54),(39,69)], "#323638")
trace([(34,51),(41,63),(81,54),(82,44),(94,43)], "#765540", 5)
trace([(34,50),(41,61),(80,52),(81,43),(93,41)], "#b78555", 2)
for x, y in [(27,45),(35,43),(43,41),(51,39),(59,37),(67,36),(75,34),(83,32)]:
    shape([(x,y),(x+4,y-1),(x+22,y+22),(x+18,y+23)], "#777f7d", "#373d3e", 1)
    trace([(x+1,y+1),(x+19,y+22)], "#aeb0a1", 1)
for x,y in [(19,45),(90,31),(40,70),(107,55)]:
    oval(x,y,2,"#c1aa77")
trace([(31,100),(24,100),(17,91),(17,82)], "#3a3029", 8)
trace([(30,99),(24,99),(18,91),(18,82)], "#896246", 4)
oval(101,87,5,"#ac8460")
trace([(98,88),(103,85)], "#e0c195", 1)
out.parent.mkdir(parents=True, exist_ok=True)
im.resize((128,128), Image.Resampling.LANCZOS).save(out)
