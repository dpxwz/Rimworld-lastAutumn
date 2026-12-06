"""Original painted-wood and riveted steel cabinet, rendered to a transparent sprite."""
from pathlib import Path

from PIL import Image, ImageDraw

S = 4
im = Image.new("RGBA", (224 * S, 174 * S))
d = ImageDraw.Draw(im)

def polygon(points, fill, outline="#272526", w=2):
    points = [(x*S, y*S) for x,y in points]
    d.polygon(points, fill=fill)
    if outline:
        d.line(points + [points[0]], fill=outline, width=w*S, joint="curve")

def line(points, fill, w=2):
    d.line([(x*S, y*S) for x,y in points], fill=fill, width=w*S, joint="curve")

def round_rect(x, y, xx, yy, fill, border="#282526", w=2, radius=3):
    d.rounded_rectangle((x*S, y*S, xx*S, yy*S), radius*S, fill, border, w*S)

polygon([(18,128),(199,124),(213,138),(185,151),(25,150),(9,142)],"#28232166",None)
for x in (25, 169):
    round_rect(x,120,x+13,143,"#594839",w=3)
polygon([(16,62),(35,43),(199,43),(207,54),(207,128),(189,138),(18,138)],"#4f4136",w=3)
polygon([(186,67),(207,54),(207,128),(189,138)],"#393435")
polygon([(15,61),(36,42),(198,41),(209,54),(190,70),(16,70)],"#8c7962",w=3)
line([(21,60),(187,60),(202,50)],"#b7a384",2)
line([(33,47),(187,47)],"#9c876b",2)
round_rect(22,73,183,132,"#504a43",radius=1)
for x in (30, 82, 134):
    round_rect(x,77,x+44,126,"#697465",radius=2)
    line([(x+3,81),(x+41,81)],"#8a9781",2)
    line([(x+4,122),(x+40,122)],"#50564c",2)
    round_rect(x+7,88,x+37,100,"#70614d",w=1,radius=1)
    round_rect(x+10,90,x+34,97,"#c3ae80",None,w=1,radius=1)
    for j in range(3):
        line([(x+14+6*j,92),(x+17+6*j,92)],"#544637",1)
    round_rect(x+15,106,x+30,114,"#2d3330",w=1)
    line([(x+17,109),(x+28,109)],"#bcc5ae",1)
    for dx,dy in [(3,4),(39,4),(3,44),(39,44)]:
        d.ellipse(((x+dx)*S,(77+dy)*S,(x+dx+2)*S,(79+dy)*S),fill="#b8ae92")
line([(21,131),(185,131)],"#9a835d",2)
polygon([(49,53),(59,46),(80,46),(88,51),(79,58),(49,58)],"#b78954",w=1)
polygon([(67,56),(74,48),(95,48),(105,54),(96,60),(70,60)],"#a3926e",w=1)
line([(76,54),(95,54)],"#d1bd94",1)
round_rect(184,85,197,95,"#604b37",w=1,radius=1)
out = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/RationCabinet/RationCabinet.png"
out.parent.mkdir(parents=True, exist_ok=True)
im.resize((224,174), Image.Resampling.LANCZOS).save(out)
