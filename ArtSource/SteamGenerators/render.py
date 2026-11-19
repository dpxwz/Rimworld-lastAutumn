"""Rasterize the two original drawings and their optional ideology castings."""

from pathlib import Path
from string import Template
from io import BytesIO
import subprocess

from PIL import Image, ImageDraw, ImageFont


HERE = Path(__file__).resolve().parent
TEXTURES = HERE.parents[1] / "Textures/Things/Building/LastAutumn/SteamGenerators"
# Jacket shadow, jacket highlight, fittings, fitting highlight
PALETTES = {
    "Industrial": ("#515957", "#929b8c", "#84765f", "#ccac7a"),
    "Rustic": ("#604b3c", "#ae8860", "#776453", "#b99b75"),
    "Techist": ("#47545a", "#96a6ab", "#65767d", "#b8c1bc"),
    "Corporate": ("#585e61", "#aaaeb0", "#777d7f", "#d1d0bc"),
    "Serketist": ("#554c54", "#a095a1", "#705e65", "#c0a8a4"),
}


def metal(name, shadow, light):
    return f'''<linearGradient id="{name}" x1="0" y1="0" x2="1" y2=".16">
        <stop offset="0" stop-color="{shadow}"/><stop offset=".24" stop-color="{light}"/>
        <stop offset=".52" stop-color="{light}"/><stop offset="1" stop-color="{shadow}"/>
    </linearGradient>'''


def covers(style, compact):
    # Draw at the scale of the steam chest on the two-cell machine. The compact
    # casting wraps around the governor and extends above and below its rim.
    if compact and style == "Rustic":
        return '''<path d="M32 57l10-12v48l-9 6z M99 46l9 10v44l-9-7z"
                   fill="url(#body)" stroke-width="2.8"/>
          <path d="M35 85q34 22 70 0v7q-36 20-70 0z" fill="#717268" stroke-width="2.5"/>'''
    if style == "Industrial":
        art = '''<path d="M45 60V31q0-8 8-8h16" fill="none" stroke-width="10"/>
          <path d="M45 60V31q0-8 8-8h16" fill="none" stroke="url(#copper)" stroke-width="6"/>
          <circle cx="69" cy="25" r="9" fill="url(#trim)" stroke-width="2.4"/>
          <circle cx="69" cy="25" r="6.1" fill="#ded6ba" stroke-width="1"/>
          <path d="m69 26 3-4" stroke="#65463b" stroke-width="1.8"/>'''
    elif style == "Rustic":
        art = '''<path d="M32 48l7-9v36l-7 5z M44 36l9-3v36l-9 4z M58 33h10v36H58z M73 35l9 4v36l-9-4z"
                  fill="url(#body)" stroke="#5b4839" stroke-width="1.6"/>
          <path d="M30 49q30-21 61-1v5q-30-18-61 1z M30 70q30-20 61-1v5q-30-18-61 1z" fill="#686962" stroke-width="2"/>
          <path d="M39 25v-8l7-3v9 M79 25v-8l-7-3v9" fill="#a38965" stroke-width="2.5"/>'''
    elif style == "Techist":
        art = '''<path d="M31 45l9-15 14-6h22l13 12v35l-9 8-12-10V41l-15-1-3 28-13 8-6-4z"
                  fill="url(#body)" stroke-width="2.5"/>
          <path d="M37 45l7-11 11-4h19l7 7" fill="none" stroke="#c0ccc6" stroke-width="2"/>
          <path d="M53 45h10v17H53z" fill="#354747" stroke-width="1.5"/>
          <path d="M55 49h6m-6 5h6" fill="none" stroke="#9ebdbc" stroke-width="2"/>'''
    elif style == "Corporate":
        art = '''<path d="M28 39l8-12h49l8 12v28l-6 7H34l-6-7z" fill="#535859" stroke-width="2.6"/>
          <path d="M31 38l7-8h44l8 8v16H31z" fill="#b7b8af" stroke-width="1.8"/>
          <rect x="35" y="54" width="50" height="10" rx="2" fill="#e2d8a6" stroke-width="1.8"/>
          <path d="M40 65h39" stroke="#8b8c80" stroke-width="2"/>'''
    else:
        # The paired blades grow from the casting like the ribs of a Serketist lamp.
        art = '''<path d="M58 76Q45 52 31 45Q22 40 23 30Q44 36 54 44Q48 28 37 16Q56 18 63 39
                   Q70 22 85 16Q81 30 72 44Q88 34 99 33Q96 42 87 47Q73 55 66 76z"
                   fill="url(#body)" stroke-width="2.5"/>
          <path d="M62 70Q60 48 64 36" fill="none" stroke="#c6c7bd" stroke-width="3.5"/>'''
    if not compact:
        return art
    if style == "Industrial":
        return f'<g transform="translate(30 -5)">{art}</g>'
    return f'<g transform="translate(-7 -5) scale(1.26 1.34)">{art}</g>'


def sprite(style, compact):
    dark, light, trim, glint = PALETTES[style]
    materials = "".join([
        metal("body", dark, light), metal("trim", trim, glint),
        metal("rim", "#63645a", glint), metal("steel", "#565b56", "#a2a599"),
        metal("darkMetal", "#414442", "#747871"), metal("copper", "#865e48", "#c39871"),
    ])
    count = 4 if compact else 6
    spokes = "".join(
        f'<path transform="rotate({15 + i * 360 / count:g})" d="M-4-5l-1-18 6-1 4 18z"/>'
        for i in range(count)
    )
    drawing = "Compact" if compact else "Engine"
    svg = Template((HERE / f"{drawing}.svg").read_text(encoding="utf-8"))
    source = svg.substitute(materials=materials, cover=covers(style, compact), spokes=spokes)
    # sharp uses librsvg, including the metal gradients and gradient strokes.
    renderer = """const sharp = require('sharp');
      sharp(require('fs').readFileSync(0), {density: 288}).png().toBuffer()
        .then(bytes => process.stdout.write(bytes));"""
    png = subprocess.run(["node", "-e", renderer], input=source.encode(), stdout=subprocess.PIPE, check=True)
    raster = Image.open(BytesIO(png.stdout)).convert("RGBA")
    size = 128 if compact else 256
    return raster.resize((size, size), Image.Resampling.LANCZOS)


def review(images):
    board = Image.new("RGB", (1024, 480), "#202725")
    pen = ImageDraw.Draw(board)
    def font(size, bold=False):
        return ImageFont.truetype("msyhbd.ttc" if bold else "msyh.ttc", size)
    pen.text((27, 16), "蒸汽发电机", font=font(30, True), fill="#ebe5d2")
    pen.text((995, 36), "2×2 卧式机组   /   1×1 立式机组", font=font(15), anchor="rm", fill="#bac0ad")
    names = ["工业", "乡野", "科技", "企业", "虫形"]
    for i, ((style, pair), label) in enumerate(zip(images.items(), names)):
        left = 24 + i * 197
        pen.rectangle((left, 73, left+186, 392), fill="#737567")
        for cy, cell_size, count, pic in [(175, 80, 2, pair[0]), (326, 80, 1, pair[1])]:
            cx = left+93
            for step in range(count + 1):
                offset = (step - count / 2) * cell_size
                half = count * cell_size / 2
                pen.line((cx+offset,cy-half,cx+offset,cy+half),fill="#818374")
                pen.line((cx-half,cy+offset,cx+half,cy+offset),fill="#818374")
            length = cell_size * count
            scaled = pic.resize((length, length), Image.Resampling.LANCZOS)
            board.paste(scaled, (cx-length//2, cy-length//2), scaled)
        pen.text((left+2, 401), label, font=font(21, True), fill="#ece7d9")
        pen.text((left+3, 437), style, font=font(13), fill="#afb4a5")
    board.save(HERE / "Preview.png")


if __name__ == "__main__":
    TEXTURES.mkdir(parents=True, exist_ok=True)
    images = {}
    for style in PALETTES:
        pair = [sprite(style, compact) for compact in (False, True)]
        for name, pic in zip(("Engine", "Compact"), pair):
            pic.save(TEXTURES / f"{name}_{style}.png", optimize=True)
        images[style] = pair
    review(images)
