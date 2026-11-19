"""Build the Chinese selection boards from the transparent draft textures."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
FONTS = Path("C:/Windows/Fonts")
TILE = 94
INK = "#282d2d"
MUTED = "#655f52"
PAPER = "#f4f0e5"
DIRECTIONS = [("北", "north"), ("东", "east"), ("南", "south"), ("西", "west")]
CONCEPTS = {
    "A": ("木构绳索井架", "#84502e", ["手摇绞盘", "双支架绳钻", "锅炉卷扬井架"]),
    "B": ("铸铁摇梁冲击钻", "#984d3e", ["手压杠杆", "飞轮摇梁", "蒸汽配重摇梁"]),
    "C": ("螺旋回转钻", "#47675c", ["手轮螺旋钻", "双柄进给钻台", "封闭式回转机头"]),
    "B2": ("铸铁摇梁冲击钻 · 修订稿", "#984d3e", ["弹簧手压钻", "齿轮摇梁钻", "蒸汽摇梁钻"]),
}


def font(size, bold=False):
    return ImageFont.truetype(str(FONTS / ("msyhbd.ttc" if bold else "msyh.ttc")), size)


def board(code, title, accent, names):
    w, h = 1488, 1030
    page = Image.new("RGB", (w, h), PAPER)
    pen = ImageDraw.Draw(page)
    pen.rectangle((0, 0, w, 106), fill="#272d2d")
    pen.rounded_rectangle((28, 22, 88, 82), radius=7, fill=accent)
    pen.text((58, 50), code, font=font(38, True), fill="white", anchor="mm")
    pen.text((110, 49), title, font=font(40, True), fill="#f9f5ea", anchor="lm")
    pen.text((w-32, 51), "最后的秋天   /   煤钻井四向草案", font=font(20), fill="#dfdacf", anchor="rm")
    centers = [378, 689, 1000, 1311]
    for (label, key), cx in zip(DIRECTIONS, centers):
        pen.text((cx, 138), label+"   "+key.upper(), font=font(18, True), fill=MUTED, anchor="mm")
    edges = [166, 360, 690, 1020]
    labels = ["开局 · 人工", "中期 · 人工高效", "后期 · 自动化"]
    for idx, (top, bottom) in enumerate(zip(edges, edges[1:])):
        mid = (top+bottom)//2
        pen.line((27, top, w-27, top), fill="#bdb6a7", width=2)
        pen.rectangle((28, mid-39, 32, mid+39), fill=accent)
        pen.text((46, mid-31), labels[idx], font=font(17), fill=accent, anchor="lm")
        pen.text((45, mid), names[idx], font=font(24, True), fill=INK, anchor="lm")
        pen.text((46, mid+33), "1 × 1 格" if idx==0 else "3 × 2 格", font=font(18), fill=MUTED, anchor="lm")
        for (_, direction), cx in zip(DIRECTIONS, centers):
            cols, rows = (1,1) if idx==0 else ((2,3) if direction in ("east","west") else (3,2))
            x, y = cx-cols*TILE//2, mid-rows*TILE//2
            for col in range(cols):
                for row in range(rows):
                    cell = (x+col*TILE, y+row*TILE, x+(col+1)*TILE, y+(row+1)*TILE)
                    pen.rectangle(cell,fill=("#e9e5d9" if (col+row)%2 else "#eeeadf"),outline="#d4cdbd")
            im = Image.open(ROOT/"Sprites"/code/f"T{idx+1}_{direction}.png")
            assert im.mode=="RGBA" and im.size==(cols*128,rows*128)
            a,b,c,d = im.getchannel("A").getbbox()
            assert 0<a<c<im.width and 0<b<d<im.height, (code, idx, direction)
            sprite = im.resize((cols*TILE,rows*TILE),Image.Resampling.LANCZOS)
            page.paste(sprite,(x,y),sprite)
    page.save(ROOT/f"{code}.png",optimize=True)


def beam_comparison():
    page = Image.new("RGB", (1160, 690), PAPER)
    pen = ImageDraw.Draw(page)
    pen.rectangle((0, 0, 1160, 79), fill="#272d2d")
    pen.text((30, 36), "铸铁摇梁冲击钻", font=font(32, True), fill=PAPER, anchor="lm")
    pen.text((1130, 39), "南向对照   /   每格 128 像素", font=font(18), fill="#dfdacf", anchor="rm")
    columns = [(254,"开局人工","1 × 1"),(526,"中期人工高效","3 × 2"),(946,"后期自动化","3 × 2")]
    for cx, title, size in columns:
        pen.text((cx,112), f"{title}   {size}", font=font(19,True), fill=INK, anchor="mm")
    for code, cy in [("B",270),("B2",548)]:
        pen.text((32,cy-16), "原稿" if code=="B" else "修订稿", font=font(22,True), fill=INK, anchor="lm")
        pen.text((32,cy+15), code, font=font(18), fill="#984d3e", anchor="lm")
        for i,(cx,_,_) in enumerate(columns,1):
            im=Image.open(ROOT/"Sprites"/code/f"T{i}_south.png")
            x,y=cx-im.width//2,cy-im.height//2
            for dx in range(0,im.width,128):
                for dy in range(0,im.height,128):
                    pen.rectangle((x+dx,y+dy,x+dx+128,y+dy+128), fill="#e9e5d9", outline="#d4cdbd")
            page.paste(im,(x,y),im)
    pen.line((28,409,1133,409),fill="#bdb6a7",width=2)
    page.save(ROOT/"B-B2.png",optimize=True)


if __name__ == "__main__":
    for code, spec in CONCEPTS.items():
        board(code,*spec)
    beam_comparison()
