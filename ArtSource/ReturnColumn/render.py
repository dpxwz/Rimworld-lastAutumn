"""Draw the railway siding props. Run from the repository root with Pillow."""
from pathlib import Path
from PIL import Image, ImageDraw

root = Path(__file__).resolve().parents[2] / "Textures"
props = root / "Things/Building/LastAutumn/ReturnColumn"
terrain = root / "Terrain/Surfaces/LastAutumn"
for folder in [props, terrain]:
    folder.mkdir(parents=True, exist_ok=True)
im = Image.new("RGBA", (192, 192))
d = ImageDraw.Draw(im)
d.ellipse((25, 143, 169, 162), fill=(20, 24, 24, 80))
def poly(points, color, outline="#22292a", width=4):
    d.polygon(points, fill=color)
    d.line(points+[points[0]],fill=outline,width=width,joint="curve")
poly([(31,143),(155,143),(168,152),(42,159)],"#444443")
poly([(46,59),(145,59),(145,145),(46,145)],"#535b53")
poly([(145,59),(162,48),(162,132),(145,145)],"#343e3d")
poly([(46,59),(59,46),(162,48),(145,59)],"#899187")
poly([(38,55),(46,37),(153,37),(168,50),(146,65),(39,64)],"#616d65")
poly([(47,48),(54,40),(149,42),(158,48),(133,49),(127,55),(102,49),(87,54),(70,49)],"#b7cdcd","#91a4a5",2)
d.rounded_rectangle((55,70,137,132),radius=5,fill="#465047",outline="#2c342f",width=3)
d.rectangle((61,77,125,104),fill="#272c2a",outline="#869187",width=3)
for x, col in [(74,"#c9894f"),(93,"#7baa83"),(112,"#b8544b")]:
    d.ellipse((x-5,85,x+5,96),fill=col,outline="#1f2423",width=2)
d.line([(66,117),(78,117),(78,134)],fill="#b0b0a2",width=5)
d.line([(114,117),(126,117)],fill="#ac9170",width=5)
for y in range(78,132,10):
    d.line((150,y,158,y-5),fill="#62706a",width=2)
d.line([(140,38),(140,23),(148,18)],fill="#272f30",width=4)
im.resize((128,128),Image.Resampling.LANCZOS).save(props/"SignalCabinet.png")

for rail in [True, False]:
    im = Image.new("RGB",(128,128),"#545957" if rail else "#53514d")
    d = ImageDraw.Draw(im)
    if rail:
        for y,color,width in [(49,"#232928",5),(54,"#545e5d",5),(59,"#a4afaa",8),(66,"#626c6c",6),(71,"#292d2b",4)]:
            d.line((0,y,127,y),fill=color,width=width)
        for x in (10,74):
            for y in (43,78): d.ellipse((x,y,x+9,y+4),fill="#aba69a",outline="#343735")
    else:
        for x in (15,77):
            d.rectangle((x,0,x+22,127),fill="#514437")
            d.line((x+3,0,x+3,127),fill="#302f2e",width=3)
            d.line((x+15,0,x+15,127),fill="#696053",width=2)
    im.save(terrain/("ReturnRail.png" if rail else "ReturnSleeper.png"))
