"""Draw the survey team's gaiter breeches and quarry crew's salvage jacket."""
from PIL import Image
from render import Canvas, DEST

DEST = DEST.with_name("WinterOutfitting")


def breeches(c, face):
    cloth, shine, wax, tape = "#5c7474", "#7b9390", "#665e48", "#b8ac84"
    if face == "east":
        c.poly([(100,150),(143,146),(149,158),(146,175),(150,218),
                (137,225),(124,221),(122,206),(114,221),(101,218),(101,186),(97,167)], cloth)
        c.poly([(126,159),(143,155),(141,176),(146,212),(135,215),(129,182)], shine, None)
        c.poly([(132,185),(147,182),(148,198),(132,200)], wax, width=2)
        c.line([(128,210),(148,207)], tape, 3)
        c.line([(102,211),(115,210)], tape, 3)
        c.line([(106,154),(143,151)], wax, 5)
        c.rivet(138,192)
        return
    c.poly([(104,149),(151,149),(156,162),(151,182),(155,218),(146,226),
            (132,223),(126,183),(122,223),(107,225),(100,219),(104,182),(99,161)], cloth)
    for x in (105,135):
        c.poly([(x+1,172),(x+14,172),(x+16,212),(x+1,214)], shine, None)
        c.poly([(x,185),(x+14,182),(x+16,195),(x+12,199),(x,198)], wax, width=2)
        c.line([(x,209),(x+17,207)], tape, 3)
        if face == "south":
            c.rivet(x+8,190,2)
    c.line([(101,154),(128,156),(153,153)], wax, 5)
    if face == "south":
        c.line([(126,157),(129,170),(126,177)], "#334849")
        c.rivet(127,154,3)
    else:
        c.poly([(108,157),(123,157),(122,169),(108,169)], wax, width=2)
        c.poly([(135,156),(148,155),(148,167),(135,168)], wax, width=2)
        c.line([(108,160),(121,160)], tape, 2)


def quarry(c, face):
    ochre, tan, leather, piping = "#aa794d", "#c69661", "#614b40", "#ded0a5"
    if face == "east":
        c.poly([(90,117),(96,101),(117,90),(126,85),(144,93),(157,112),(157,145),
                (149,152),(155,175),(143,184),(102,183),(94,172),(99,146),(88,140)], ochre)
        c.poly([(93,110),(106,98),(126,94),(141,98),(152,113),(148,123),
                (130,119),(110,120),(100,126)], leather, width=2)
        c.poly([(109,117),(125,122),(133,134),(126,154),(116,163),(102,157),(103,138)], tan, width=2)
        c.poly([(103,145),(124,148),(124,158),(115,164),(101,159)], leather, width=2)
        c.line([(117,101),(134,104),(148,115)], piping, 2)
        c.line([(104,173),(146,173)], leather, 3)
        c.rivet(140,133)
        return
    c.poly([(80,114),(99,100),(112,89),(127,92),(143,89),(157,98),(177,115),(177,143),
            (163,155),(154,150),(157,171),(150,182),(106,183),(100,173),(102,149),
            (93,155),(79,145)], ochre)
    c.poly([(85,112),(104,100),(114,94),(127,98),(142,94),(153,101),(171,114),
            (162,125),(147,120),(128,123),(109,119),(94,124)], leather, width=2)
    c.poly([(104,127),(151,126),(148,169),(107,173)], tan, None)
    c.line([(88,116),(106,106),(124,109),(145,106),(166,117)], piping, 2)
    for x in (81,157):
        c.poly([(x,136),(x+15,134),(x+17,146),(x+10,152),(x,145)], leather, width=2)
        c.line([(x+2,144),(x+13,142)], piping)
    if face == "south":
        c.line([(127,116),(130,143),(130,177)], leather, 3)
        c.poly([(108,135),(122,134),(121,147),(107,149)], leather, width=2)
        c.line([(108,136),(121,135)], piping)
        for y in (128,146,164):
            c.rivet(127,y,2)
    else:
        c.poly([(114,129),(139,129),(142,151),(113,153)], leather,width=2)
        c.line([(118,136),(135,136)], piping, 2)
        c.line([(116,143),(136,143)], piping, 2)
    c.line([(105,175),(150,174)], leather, 3)


if __name__ == "__main__":
    for name, paint in (("SurveypathBreeches", breeches), ("QuarryShell", quarry)):
        out = DEST / name
        out.mkdir(parents=True, exist_ok=True)
        for face in ("north", "east", "south"):
            c = Canvas()
            paint(c, face)
            c.image.resize((256, 256), Image.Resampling.LANCZOS).save(out / f"{name}_Thin_{face}.png")
            if face == "south":
                crop = c.image.crop(c.image.getbbox())
                crop.thumbnail((209, 211), Image.Resampling.LANCZOS)
                icon = Image.new("RGBA", (256, 256))
                icon.alpha_composite(crop, ((256 - crop.width) // 2, (256 - crop.height) // 2))
                icon.save(out / f"{name}.png")
