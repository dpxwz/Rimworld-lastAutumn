"""Render the clinic dispatch desk's in-game sprite."""
from pathlib import Path
from PIL import Image, ImageDraw

path = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/ClinicShift"
path.mkdir(parents=True, exist_ok=True)
im = Image.new("RGBA", (260, 182))
d = ImageDraw.Draw(im)
d.ellipse((13, 139, 248, 164), fill=(22, 24, 23, 76))
def panel(points, color, edge="#2d2d28", width=4):
    d.polygon(points, fill=color)
    d.line(points+[points[0]], fill=edge, width=width, joint="curve")
panel([(30,104),(48,109),(48,154),(33,154)],"#5c4737")
panel([(183,106),(201,105),(203,149),(190,153)],"#514136")
panel([(214,94),(229,91),(230,144),(217,149)],"#4b3d32")
panel([(19,89),(192,89),(213,70),(238,76),(220,102),(194,118),(24,118)],"#635348")
panel([(20,89),(49,63),(220,61),(237,76),(195,101),(23,102)],"#927960")
d.line([(31,94),(186,91),(223,75)],fill="#c39970",width=3)
panel([(129,52),(179,52),(184,81),(131,84)],"#7b8071")
panel([(179,52),(195,44),(199,71),(184,81)],"#4c5651")
panel([(129,52),(149,45),(195,44),(179,52)],"#a1a599")
d.rectangle((137,60,168,74),fill="#333b35",outline="#2a302c",width=2)
for x in range(139,167,6):
    d.line((x,61,x,73), fill="#74877b", width=2)
d.ellipse((171,62,177,67),fill="#cba368")
panel([(53,84),(64,72),(117,67),(125,87),(67,98)],"#ece3c4","#6e6552",3)
d.line((80,92,70,73),fill="#9b8771",width=2)
for y in range(76,90,4):
    d.line((87,y,112,y-2),fill="#a59983",width=2)
panel([(103,64),(117,59),(119,63),(105,72)],"#9b594b",width=2)
d.ellipse((199,79,218,89),fill="#302d2a")
d.line([(209,83),(211,57),(202,53)],fill="#35342e",width=4)
d.rounded_rectangle((191,48,204,57),radius=3,fill="#7b8d85",outline="#303934",width=2)
d.line([(119,107),(159,106),(168,102)],fill="#88705b",width=2)
im.resize((208,146),Image.Resampling.LANCZOS).save(path/"DispatchDesk.png")
