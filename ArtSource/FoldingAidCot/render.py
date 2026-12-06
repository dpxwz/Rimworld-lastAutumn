"""Original render sources for the compact plateau aid cot, four directional views."""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / "Textures/Things/Building/LastAutumn/FoldingAidCot"
S = 4
INK = "#292723"
STEEL = "#555953"
RAIL = "#85877a"
CANVAS = "#807964"
PAD = "#486461"
PAD_HIGH = "#779389"
LINEN = "#c6bba0"


class Canvas:
    def __init__(self):
        self.im = Image.new("RGBA", (256*S, 256*S))
        self.d = ImageDraw.Draw(self.im)

    def line(self, pts, fill, width=3):
        self.d.line([(x*S,y*S) for x,y in pts], fill=fill, width=width*S, joint="curve")

    def poly(self, pts, fill, width=3):
        self.d.polygon([(x*S,y*S) for x,y in pts], fill=fill)
        if width:
            self.line(pts+[pts[0]], INK, width)

    def hinge(self, x, y):
        self.d.ellipse(((x-4)*S,(y-4)*S,(x+4)*S,(y+4)*S),fill="#ab945f",outline=INK,width=S)

    def strap(self, x, y):
        self.poly([(x-2,y-8),(x+5,y-8),(x+5,y+6),(x-2,y+8)], "#996a48", 1)


def upright(c, head_north):
    # Head and foot use different welded crossbars, so the rotating cot is readable.
    top = 29
    bottom = 219
    c.poly([(70,58),(177,60),(194,211),(174,238),(76,234),(55,213)], "#201e1b3c", 0)
    for x,y in ((70,72),(172,72),(72,219),(181,219)):
        c.poly([(x-4,y-14),(x+5,y-15),(x+9,y+6),(x-7,y+7)],STEEL,2)
    c.poly([(75,top+8),(171,top),(178,bottom-14),(171,bottom),(78,bottom),(68,bottom-12)],CANVAS)
    c.poly([(67,top+7),(77,top+5),(81,bottom),(70,bottom+1)],STEEL)
    c.poly([(168,top+2),(178,top),(184,bottom),(174,bottom+1)],STEEL)
    c.line([(73,top+10),(76,bottom-3)],RAIL)
    c.line([(174,top+5),(178,bottom-4)],RAIL)
    c.poly([(69,top),(174,top),(178,top+11),(70,top+14)],STEEL)
    c.poly([(71,bottom-9),(180,bottom-9),(183,bottom+1),(71,bottom+3)],STEEL)
    p = 53 if head_north else 181
    c.poly([(90,p-10),(149,p-12),(162,p-4),(160,p+12),(94,p+14),(86,p+7)],LINEN)
    c.line([(95,p-7),(151,p-8)],"#eee0be")
    a,b = (79,188) if head_north else (51,155)
    c.poly([(82,a+2),(96,a-2),(163,a),(170,b-7),(162,b),(82,b-2)],PAD)
    c.poly([(87,a+6),(161,a+4),(165,a+15),(88,a+17)],PAD_HIGH,0)
    for y in range(a+25,b-4,18):
        c.line([(88,y),(126,y-3),(164,y)],"#68847d",2)
    hem = b-10 if head_north else a+4
    c.line([(85,hem),(163,hem-1)],"#b59660",4)
    for x in (74,177):
        for y in (93,166):
            c.hinge(x,y)
    c.strap(75,127)
    c.strap(174,127)


def side(c, head_east):
    c.poly([(20,127),(228,116),(241,172),(231,191),(19,194),(10,178)],"#201e1b3c",0)
    for x in (54,193):
        c.line([(x-17,117),(x+15,181)],INK,9)
        c.line([(x+19,119),(x-20,184)],INK,10)
        c.line([(x+18,121),(x-18,180)],RAIL,4)
        c.line([(x-15,117),(x+14,178)],STEEL,4)
        c.hinge(x,149)
    c.poly([(26,100),(201,86),(233,106),(216,137),(27,151),(16,139)],CANVAS)
    c.poly([(16,137),(26,143),(220,127),(232,107),(233,122),(219,143),(23,158),(14,151)],STEEL)
    c.line([(24,151),(218,137),(229,123)],RAIL,3)
    c.line([(32,102),(202,91),(226,106)],RAIL,3)
    p = 181 if head_east else 36
    c.poly([(p,106),(p+28,103),(p+36,110),(p+23,128),(p-6,131),(p-11,121)],LINEN)
    c.line([(p+2,109),(p+25,107)],"#eee0be",2)
    a,b = (36,156) if head_east else (73,204)
    c.poly([(a,107),(b,98),(b+10,114),(b-1,131),(a-7,142),(a-13,131)],PAD)
    c.line([(a+1,111),(b-1,103)],PAD_HIGH,4)
    for x in range(a+18,b-4,20):
        c.line([(x,109),(x+6,122),(x-1,135-(x-a)//14)],"#67827c",2)
    x = a+3 if head_east else b-8
    c.line([(x,110),(x+5,121),(x-1,135-(x-a)//14)],"#b59660",4)
    c.strap(49,145)
    c.strap(189,134)


def draw():
    DEST.mkdir(parents=True,exist_ok=True)
    for facing in ("north","south","east","west"):
        c = Canvas()
        if facing in ("north","south"):
            upright(c,facing=="north")
        else:
            side(c,facing=="east")
        c.im.resize((256,256),Image.Resampling.LANCZOS).save(DEST / f"FoldingAidCot_{facing}.png")


if __name__ == "__main__":
    draw()
