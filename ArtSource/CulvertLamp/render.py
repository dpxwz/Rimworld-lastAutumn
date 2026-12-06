"""Draw the culvert signal lamp and downsample transparent 4× linework."""
from pathlib import Path
from PIL import Image, ImageDraw

S = 4
im = Image.new("RGBA", (192*S, 192*S))
d = ImageDraw.Draw(im)
ink = "#302a26"

def polygon(coords, fill, edge=ink, width=3):
    points = [(x*S,y*S) for x,y in coords]
    d.polygon(points, fill=fill)
    if edge:
        d.line(points+[points[0]],fill=edge,width=width*S,joint="curve")

def line(coords, color, width=2):
    d.line([(x*S,y*S) for x,y in coords], fill=color,width=width*S,joint="curve")

polygon([(46,164),(130,153),(155,169),(118,178),(48,175)], "#211a1570", None)
polygon([(56,155),(78,142),(120,142),(137,153),(139,163),(117,174),(59,167)], "#564a3c")
polygon([(56,155),(78,142),(120,142),(137,153),(117,162),(59,162)], "#817568")
polygon([(90,98),(106,98),(111,151),(104,159),(90,156)], "#625b50")
line([(96,105),(96,151)], "#a59981")
polygon([(76,103),(115,101),(121,119),(111,128),(85,128),(75,120)], "#55463c")
polygon([(79,107),(114,107),(117,119),(85,120)], "#817260")
polygon([(71,56),(91,46),(118,49),(130,59),(126,100),(117,109),(78,106),(69,96)], "#62584d")
polygon([(78,62),(91,54),(108,56),(116,63),(113,95),(104,101),(81,97)], "#e8b257")
polygon([(83,67),(94,60),(105,64),(108,89),(102,96),(84,93)], "#ffe2a4", None)
polygon([(115,62),(124,57),(122,97),(115,103)], "#a06e44")
line([(95,57),(95,99)], "#644f39",3)
line([(78,77),(114,80)], "#67513c",3)
line([(85,70),(91,65)], "#fff0c2")
polygon([(59,60),(65,49),(79,39),(113,36),(132,46),(139,55),(127,64),(72,67)], "#564e46")
polygon([(61,58),(78,42),(113,38),(132,47),(122,53),(72,60)], "#847b6d")
line([(70,60),(119,56),(132,51)], "#a69a83")
polygon([(87,39),(85,27),(92,19),(107,19),(115,27),(111,38),(106,38),(107,27),
         (93,27),(93,38)], "#766751", width=2)
line([(80,119),(87,123),(107,122)], "#9c886d")
path = Path(__file__).resolve().parents[2] / "Textures/Things/Building/LastAutumn/CulvertLamp/CulvertLamp.png"
path.parent.mkdir(parents=True, exist_ok=True)
im.resize((192,192),Image.Resampling.LANCZOS).save(path)
