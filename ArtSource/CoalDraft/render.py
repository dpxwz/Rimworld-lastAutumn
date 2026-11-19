"""Export the two review candidates beside their editable drawings."""

from pathlib import Path

import fitz
from PIL import Image, ImageDraw, ImageFont


ROOT = Path(__file__).resolve().parent
FONT_DIR = Path("C:/Windows/Fonts")
CANDIDATES = [("Coal", "煤块", "可搬运资源"), ("CoalSeam", "煤层露头", "地图矿物")]


def rasterize(name):
    with fitz.open(ROOT / f"{name}.svg") as source:
        pix = source[0].get_pixmap(matrix=fitz.Matrix(4, 4), alpha=True)
        # MuPDF provides premultiplied channels.
        return Image.frombytes("RGBa", (pix.width, pix.height), pix.samples).convert("RGBA")


def font(size, bold=False):
    return ImageFont.truetype(str(FONT_DIR / ("msyhbd.ttc" if bold else "msyh.ttc")), size)


def place(board, sprite, center, size):
    scaled = sprite.resize((size, size), Image.Resampling.LANCZOS)
    board.paste(scaled, (center[0] - size // 2, center[1] - size // 2), scaled)


def render():
    board = Image.new("RGB", (820, 470), "#efede6")
    pen = ImageDraw.Draw(board)
    for index, (name, title, role) in enumerate(CANDIDATES):
        left = 24 + 398 * index
        sprite = rasterize(name)
        sprite.resize((128, 128), Image.Resampling.LANCZOS).save(ROOT / f"{name}.png")
        pen.text((left, 14), title, font=font(25, bold=True), fill="#252620")
        pen.text((left + 372, 40), role, font=font(16), fill="#575950", anchor="rs")
        pen.rectangle((left, 62, left + 372, 327), fill="#a49b87")
        place(board, sprite, (left + 186, 195), 308)
        for offset, terrain in [(0, "#817461"), (187, "#656e55")]:
            pen.rectangle((left + offset, 335, left + offset + 185, 419), fill=terrain)
            place(board, sprite, (left + offset + 93, 377), 64)
    pen.text((410, 446), "下排为 64 px 预览", font=font(15), fill="#575950", anchor="mm")
    board.save(ROOT / "Review.png")


if __name__ == "__main__":
    render()
