"""Render the coal field kitchen sprite on transparent canvas (Pillow)."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 4
art = Image.new("RGBA", (256*S, 156*S))
d = ImageDraw.Draw(art)
ink = "#2d2826"

def poly(points, color, edge=ink, width=2):
    p = [(x*S, y*S) for x,y in points]
    d.polygon(p, fill=color)
    if edge:
        d.line(p+[p[0]], fill=edge, width=width*S, joint="curve")

def line(points, color, width=2):
    d.line([(x*S,y*S) for x,y in points], fill=color, width=width*S, joint="curve")

def oval(box, color, width=2):
    d.ellipse(tuple(x*S for x in box), fill=color, outline=ink, width=width*S)

poly([(21,111),(228,103),(243,121),(221,137),(30,137),(12,127)],"#1a141657",None)
for x in (32, 209):
    poly([(x,105),(x+9,105),(x+9,130),(x-1,132),(x-3,127)],"#413935")
poly([(20,68),(37,53),(222,53),(236,64),(236,110),(223,124),(26,124),(20,116)],"#514c46")
poly([(222,69),(236,64),(236,110),(223,124)],"#3b3938")
poly([(23,67),(45,49),(221,49),(237,64),(221,78),(23,78),(17,74)],"#847a68")
line([(25,75),(219,75),(230,66)],"#aaa08a")
poly([(35,85),(98,85),(98,115),(34,115)],"#383737")
poly([(41,90),(91,90),(91,108),(41,108)],"#242327")
poly([(47,102),(53,97),(60,102),(68,95),(77,102),(84,99),(84,106),(46,106)],"#773425",None)
line([(51,104),(61,104),(68,101),(78,104)],"#c76c3e")
line([(87,94),(96,94)],"#bcaa88",3)
poly([(111,84),(214,84),(214,114),(111,114)],"#635e55")
line([(119,94),(207,94)],"#958b75")
line([(159,86),(159,113)],"#353131")
for x in (119,145,173,203):
    oval((x,102,x+4,106),"#d0aa70",1)
poly([(35,52),(50,43),(89,43),(108,50),(107,65),(91,72),(46,72),(34,65)],"#373838")
oval((43,45,101,66),"#6c6a5f")
oval((49,48,95,63),"#44433f")
oval((62,51,82,60),"#5c5951",1)
poly([(116,58),(133,51),(207,51),(219,60),(208,69),(117,69)],"#a28b65")
poly([(158,53),(165,46),(204,46),(213,52),(211,61),(161,61)],"#6f695a")
poly([(166,18),(178,17),(183,24),(183,54),(167,54)],"#3f4a4a")
poly([(172,17),(197,18),(207,25),(203,40),(192,45),(181,44),(182,29),(172,28)],"#748383")
line([(179,22),(196,23),(201,27)],"#a6ae9f")
poly([(191,44),(201,44),(201,52),(191,52)],"#90835d")
line([(202,29),(217,24),(224,15)],"#4e443a",4)
oval((219,9,231,19),"#90513e")
poly([(51,42),(51,21),(58,15),(73,15),(79,20),(79,40)],"#555a55")
oval((48,13,82,24),"#797c6c")
line([(54,24),(54,40)],"#949787")
out = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/FieldKitchen/FieldKitchen.png"
out.parent.mkdir(parents=True, exist_ok=True)
art.resize((256, 156), Image.Resampling.LANCZOS).save(out)
