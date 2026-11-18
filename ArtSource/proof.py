"""Validate the transparent game sprites and lay out their contact sheet."""
from pathlib import Path
import os
import hashlib
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
TEX = ROOT / "Textures/Things/Building/LastAutumn"
STAGES = [
    ("Site", "基址"), ("Frame", "井架施工"), ("Boiler", "锅炉就位"),
    ("Core", "炉芯与外架"), ("Complete", "建设完成"),
]
MODELS = [
    ("CastRadiator1x1", "铸铁暖气", (1, 1)),
    ("CastRadiator1x2", "长排铸铁暖气", (1, 2)),
    ("ManifoldRadiator2x2", "双排工业暖气", (2, 2)),
    ("WallRadiator1x1", "壁挂暖气", (1, 1)),
    ("WallRadiator1x2", "长排壁挂暖气", (1, 2)),
]
DIRECTIONS = [("north", "北"), ("east", "东"), ("south", "南"), ("west", "西")]

def read_sprite(file, size, tiled=None):
    with Image.open(file) as original:
        original.load()
        assert original.mode == "RGBA" and original.size == size, file
        image = original.copy()
    alpha = image.getchannel("A")
    assert alpha.getextrema() == (0, 255), file
    x0, y0, x1, y1 = alpha.getbbox()
    w, h = size
    if tiled == "Horizontal":
        assert x0 == 0 and x1 == w and 0 < y0 < y1 < h, file
        assert image.crop((0, 0, 1, h)).tobytes() == image.crop((w-1, 0, w, h)).tobytes(), file
    elif tiled == "Vertical":
        assert y0 == 0 and y1 == h and 0 < x0 < x1 < w, file
        assert image.crop((0, 0, w, 1)).tobytes() == image.crop((0, h-1, w, h)).tobytes(), file
    else:
        assert 0 < x0 < x1 < w and 0 < y0 < y1 < h, (file, alpha.getbbox())
    return image

def assets():
    towers = [read_sprite(TEX / "EnergyTower" / f"EnergyTower_{name}.png", (1024, 1536)) for name, _ in STAGES]
    # Every stage meets the same plaza at exactly the same left, right and south extents.
    assert len({(x.getbbox()[0], x.getbbox()[2], x.getbbox()[3]) for x in towers}) == 1
    heaters = {}
    for model, _, (w, h) in MODELS:
        for direction, _ in DIRECTIONS:
            size = (w * 128, h * 128) if direction in ("north", "south") else (h * 128, w * 128)
            file = TEX / "Radiators" / model / f"{model}_{direction}.png"
            heaters[model, direction] = read_sprite(file, size)
    pipes = {d: read_sprite(TEX / "Pipes" / f"HeatingPipe_{d}.png", (128, 128), d) for d in ("Horizontal", "Vertical")}
    sprites = towers + list(heaters.values()) + list(pipes.values())
    with Image.open(TEX / "Pipes/HeatingPipe_Underground.png") as hidden:
        assert hidden.mode == "RGBA" and hidden.size == (128, 128) and hidden.getchannel("A").getbbox() is None
    assert len(list(TEX.rglob("*.png"))) == len(sprites) + 1 == 28
    assert len({hashlib.sha256(x.tobytes()).digest() for x in sprites}) == 27
    return towers, heaters, pipes

def font(size, bold=False, latin=False):
    fonts = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
    face = "bahnschrift.ttf" if latin else ("msyhbd.ttc" if bold else "msyh.ttc")
    return ImageFont.truetype(str(fonts / face), size)

def make_sheet(towers, heaters, pipes):
    tower_extra = round((towers[0].height - 1024) * .332)
    W, H = 1840, 1738 + tower_extra
    section_offset = 0
    canvas = Image.new("RGB", (W, H), "#eaebe4")
    draw = ImageDraw.Draw(canvas)
    ink, quiet, rule = "#263531", "#58655f", "#c0c8be"
    def label(x, y, text, size, *, bold=False, color=ink, anchor="lm", latin=False):
        draw.text((x, y + section_offset), text, fill=color, font=font(size, bold, latin), anchor=anchor)
    def paste(im, x, y, scale):
        w, h = (round(n * scale) for n in im.size)
        tex = im.resize((w, h), Image.Resampling.LANCZOS)
        canvas.paste(tex, (round(x-w/2), round(y+section_offset-h/2)), tex.getchannel("A"))
    def line(x1, y1, x2, y2, col=rule, width=1):
        draw.line((x1, y1+section_offset, x2, y2+section_offset), fill=col, width=width)
    def grid(left, top, right, bottom, step, ox, oy, color):
        for x in range(ox - ((ox-left)//step)*step, right+1, step):
            if x >= left: line(x, top, x, bottom, color)
        for y in range(oy - ((oy-top)//step)*step, bottom+1, step):
            if y >= top: line(left, y, right, y, color)
    draw.rectangle((0, 0, W, 124), fill="#263633")
    draw.rectangle((55, 36, 61, 91), fill="#ca8a50")
    label(84, 65, "极寒供暖设施", 49, bold=True, color="#f5f1e5")
    label(W-56, 48, "LAST AUTUMN   /   RIMWORLD", 25, latin=True, anchor="rm", color="#edece1")
    label(W-56, 84, "建筑贴图   ·   128 像素 / 格", 19, anchor="rm", color="#b6c3b9")

    label(56, 168, "能量塔", 32, bold=True)
    label(1784, 168, "7 × 7 格基座", 20, anchor="rm", color=quiet)
    draw.rectangle((48, 203, 1792, 549 + tower_extra), fill="#d9dfd5")
    grid(48, 203, 1792, 549 + tower_extra, 43, 220, 416 + tower_extra, "#d0d7cd")
    for i, ((_, caption), sprite) in enumerate(zip(STAGES, towers)):
        cx = 48 + (i + .5) * (1744/5)
        paste(sprite, cx, 376 + tower_extra/2, .332)
        label(cx, 582 + tower_extra, caption, 24, bold=i==4, anchor="mm")
    section_offset = tower_extra
    line(48, 622, 1792, 622)

    label(56, 662, "暖气", 32, bold=True)
    start, cell = 132, 332
    for col, (_, title, size) in enumerate(MODELS):
        cx = start + (col+.5)*cell
        label(cx, 720, title, 23, bold=True, anchor="mm")
        label(cx, 753, f"{size[0]} × {size[1]}", 21, anchor="mm", latin=True, color=quiet)
    row_y, row_h = 782, 174
    for row, (direction, cn) in enumerate(DIRECTIONS):
        cy = row_y + row*row_h + row_h/2
        if row%2==0:
            draw.rectangle((48, cy+section_offset-row_h/2, 1792, cy+section_offset+row_h/2-1), fill="#dfe4da")
        label(83, cy-9, cn, 23, anchor="mm")
        label(83, cy+20, direction[0].upper(), 16, latin=True, anchor="mm", color=quiet)
        for col, (model, _, _) in enumerate(MODELS):
            cx = start + (col+.5)*cell
            paste(heaters[model, direction], cx, cy, .66)
    line(48, 1489, 1792, 1489)
    label(56, 1537, "供暖管道", 32, bold=True)
    label(56, 1583, "单格直段平铺", 20, color=quiet)
    line(370, 1518, 370, 1705)
    label(425, 1610, "东西向", 23, bold=True)
    label(425, 1647, "4 格", 18, color=quiet)
    label(1180, 1610, "南北向", 23, bold=True)
    label(1180, 1647, "3 格", 18, color=quiet)
    # Build strips at native resolution before scaling so the sheet cannot introduce gaps.
    for d, nx, ny, x, y, scale in [("Horizontal", 4, 1, 860, 1613, .78), ("Vertical", 1, 3, 1495, 1613, .49)]:
        im = pipes[d]
        strip = Image.new("RGBA", (nx*128, ny*128))
        for j in range(ny):
            for i in range(nx):
                strip.paste(im, (128*i, 128*j))
        paste(strip, x, y, scale)
        for j in range(1, max(nx,ny)):
            if nx>1:
                xx=round(x - nx*64*scale + j*128*scale)
                line(xx, y+26, xx, y+34, "#9aa89e", 2)
            else:
                yy=round(y - ny*64*scale + j*128*scale)
                line(x+18, yy, x+26, yy, "#9aa89e", 2)
    canvas.save(ROOT / "建筑素材总览.png", optimize=True)

def make_tower_detail(tower):
    sheet = Image.new("RGB", (1240, 850), "#e8ebe3")
    draw = ImageDraw.Draw(sheet)
    draw.line((518, 34, 518, 814), fill="#c2c9bf", width=2)
    draw.text((32, 35), "能量塔 · 建设完成", font=font(23, True), fill="#2c3b37", anchor="lm")
    full = tower.resize((510, 765), Image.Resampling.LANCZOS)
    sheet.paste(full, (0, 69), full.getchannel("A"))
    draw.text((545, 158), "基座管路", font=font(27, True), fill="#2c3b37", anchor="lm")
    closeup = tower.crop((74, 908, 950, 1512)).resize((665, 459), Image.Resampling.LANCZOS)
    draw.rectangle((545, 191, 1209, 649), fill="#c8cfc4")
    sheet.paste(closeup, (545, 191), closeup.getchannel("A"))
    for x, color, caption in [(549, "#596d69", "钢制供水主管"), (800, "#956147", "铜制回水管")]:
        draw.rounded_rectangle((x, 684, x+32, 693), radius=4, fill=color)
        draw.text((x+44, 688), caption, font=font(21), fill="#384740", anchor="lm")
    sheet.save(ROOT / "能量塔基座细节.png", optimize=True)

if __name__ == "__main__":
    towers, heaters, pipes = assets()
    make_sheet(towers, heaters, pipes)
    make_tower_detail(towers[-1])
    print("Validated 27 visible RGBA sprites, five shared base alignments, both tiled seams and one fully transparent pipe.")
