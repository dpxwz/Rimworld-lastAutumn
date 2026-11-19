"""Compare the draft rotations against the installed-art source at equal scale."""
import hashlib
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
BASE = HERE.parents[1] / 'Textures/Things/Building/LastAutumn/Radiators'
ROWS = [
    ('CastRadiator1x1', '落地铸铁', (1, 1), 'south', 145),
    ('CastRadiator1x2', '长排铸铁', (1, 2), 'east', 229),
    ('ManifoldRadiator2x2', '双排集管', (2, 2), 'south', 252),
    ('WallRadiator1x1', '短款挂壁', (1, 1), 'south', 145),
    ('WallRadiator1x2', '长排挂壁', (1, 2), 'east', 229),
]
DIRS = {'north': '北', 'east': '东', 'south': '南', 'west': '西'}

def font(size, bold=False):
    return ImageFont.truetype('msyhbd.ttc' if bold else 'msyh.ttc', size)

def label(x, y, title, size, fill, bold=False, anchor='lm'):
    draw.text((x, y), title, font=font(size, bold), fill=fill, anchor=anchor)

def read(folder, model, direction, size):
    with Image.open(folder / model / f'{model}_{direction}.png') as im:
        assert im.mode == 'RGBA' and im.size == size
        alpha = im.getchannel('A')
        bounds = alpha.getbbox()
        assert alpha.getextrema() == (0, 255)
        x, y, right, bottom = bounds
        assert 0 < x < right < im.width and 0 < y < bottom < im.height, (model, direction, bounds)
        return im.crop(bounds)

def place(im, x, y):
    sheet.paste(im, (x-im.width//2, y-im.height//2), im)

top, margin, col, label_end = 174, 36, 260, 210
width = label_end + 5*col + margin
sheet = Image.new('RGB', (width, top + sum(r[-1] for r in ROWS) + 24), '#eeece3')
draw = ImageDraw.Draw(sheet)
ink, quiet, cream = '#263732', '#54625c', '#f2efe2'
draw.rectangle((0,0,width,98), fill=ink)
draw.rectangle((margin,25,margin+5,73), fill='#cc9d67')
label(margin+23, 49, '进阶供暖设施', 40, cream, True)
label(width-margin, 50, '四向美术审稿   /   第一稿', 23, '#c4d1c3', anchor='rm')
label(margin, 137, '设备规格', 21, quiet)
for j, title in enumerate(['原版参照', *DIRS.values()]):
    label(label_end + col*j + col//2, 137, title, 23, quiet if j == 0 else ink, True, 'mm')

hashes = set()
for i,(model,title,(w,h),ref,row_height) in enumerate(ROWS):
    cy = top + row_height//2
    draw.rectangle((margin-12, top, width-margin+12, top+row_height-1),
                   fill='#e1e5da' if i % 2 == 0 else '#e8eadf')
    draw.rectangle((label_end,top,label_end+col-1,top+row_height-1),fill='#d8d8cc')
    label(margin+8,cy-17,title,24,ink,True)
    label(margin+8,cy+23,f'{w} × {h}',21,quiet)
    for j,direction in enumerate([ref, *DIRS]):
        size = (w*128,h*128) if direction in ('south','north') else (h*128,w*128)
        im = read(HERE/'Sprites' if j else BASE, ('Advanced' if j else '')+model, direction, size)
        place(im,label_end+j*col+col//2,cy)
        if j:
            hashes.add(hashlib.sha256(im.tobytes()).digest())
        else:
            label(label_end+12,top+17,DIRS[ref],15,quiet)
    top += row_height

assert len(hashes) == len(list((HERE/'Sprites').rglob('*.png'))) == 20
sheet.save(HERE/'Review.png')
