"""Render Ratkin Rebel apparel SVGs to transparent 256x256 RimWorld PNGs and build a Ratkin pawn preview sheet."""
from __future__ import annotations

import os
import shutil
import subprocess
import tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
REPO_ROOT = ROOT.parent.parent
TEXTURES_DIR = REPO_ROOT / "Textures" / "Things" / "Pawn" / "Humanlike" / "Apparel" / "LastAutumn" / "RatkinRebel"

RK_TEX_ROOT = Path(r"C:\SteamLibrary\steamapps\workshop\content\294100\1578693166\Contents\Textures")
RKU_ARMOR_ROOT = Path(r"C:\SteamLibrary\steamapps\workshop\content\294100\3613814532\Textures\Things\Item\Armors")

OUTFITS = [
    ("RebelWinterCoat", "起义军寒地大衣 (RebelWinterCoat)"),
    ("RebelSapperTunic", "起义军爆破工装 (RebelSapperTunic)"),
    ("RebelCommissarCoat", "起义军指挥官大衣 (RebelCommissarCoat)"),
]

VIEWS = [
    ("_Thin_south", "south"),
    ("_Thin_north", "north"),
    ("_Thin_east", "east"),
    ("", "icon"),
]


def find_browser() -> str:
    for path in (
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    ):
        if os.path.exists(path):
            return path
    for cmd in ("chrome", "msedge", "google-chrome", "chromium"):
        found = shutil.which(cmd)
        if found:
            return found
    raise RuntimeError("No Chromium/Edge browser found for SVG rasterization.")


def capture_html(browser: str, html_path: Path, out_png: Path, width: int, height: int) -> None:
    cmd = [
        browser,
        "--headless=new",
        "--disable-gpu",
        "--hide-scrollbars",
        "--force-device-scale-factor=1",
        "--run-all-compositor-stages-before-draw",
        f"--window-size={width},{height}",
        f"--screenshot={out_png}",
        html_path.as_uri(),
    ]
    res = subprocess.run(cmd, capture_output=True, text=True)
    if res.returncode != 0 or not out_png.exists():
        raise RuntimeError(f"Browser screenshot failed for {html_path}: {res.stderr}\n{res.stdout}")


def render_svg_to_png(browser: str, svg_path: Path, out_png: Path, size: int = 256, ss: int = 4) -> None:
    rw = rh = size * ss
    svg_text = svg_path.read_text(encoding="utf-8")

    with tempfile.TemporaryDirectory() as tmp:
        tmp_dir = Path(tmp)
        captures: dict[str, Image.Image] = {}
        for name, bg in (("black", "#000000"), ("white", "#ffffff")):
            html = f"""<!doctype html>
<html>
<head>
<meta charset="utf-8">
<style>
  html, body {{
    margin: 0; padding: 0; width: {rw}px; height: {rh}px;
    overflow: hidden; background: {bg};
  }}
  svg {{
    display: block; width: {rw}px; height: {rh}px;
  }}
</style>
</head>
<body>{svg_text}</body>
</html>"""
            html_path = tmp_dir / f"{name}.html"
            png_path = tmp_dir / f"{name}.png"
            html_path.write_text(html, encoding="utf-8")
            capture_html(browser, html_path, png_path, rw, rh)
            captures[name] = Image.open(png_path).convert("RGB").crop((0, 0, rw, rh))

        b_px = captures["black"].tobytes()
        w_px = captures["white"].tobytes()
        rgba = bytearray(rw * rh * 4)

        for i in range(0, len(b_px), 3):
            br, bg_c, bb = b_px[i], b_px[i + 1], b_px[i + 2]
            wr, wg, wb = w_px[i], w_px[i + 1], w_px[i + 2]
            a_f = 1.0 - ((wr - br) + (wg - bg_c) + (wb - bb)) / (3.0 * 255.0)
            if a_f <= 0.002:
                continue
            if a_f > 1.0:
                a_f = 1.0
            j = (i // 3) * 4
            rgba[j] = min(255, max(0, int(round(br / a_f))))
            rgba[j + 1] = min(255, max(0, int(round(bg_c / a_f))))
            rgba[j + 2] = min(255, max(0, int(round(bb / a_f))))
            rgba[j + 3] = min(255, max(0, int(round(a_f * 255.0))))

        hi = Image.frombytes("RGBA", (rw, rh), bytes(rgba))
        out_png.parent.mkdir(parents=True, exist_ok=True)
        hi.resize((size, size), Image.Resampling.LANCZOS).save(out_png, compress_level=8)
        print(f"Rendered {svg_path.name} -> {out_png.relative_to(REPO_ROOT)}")


def load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for p in (
        r"C:\Windows\Fonts\msyhbd.ttc",
        r"C:\Windows\Fonts\msyh.ttc",
        r"C:\Windows\Fonts\simhei.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
    ):
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    return ImageFont.load_default()


def tint_image(im: Image.Image, rgb: tuple[int, int, int]) -> Image.Image:
    r, g, b, a = im.convert("RGBA").split()
    tr, tg, tb = rgb
    r = r.point(lambda v: int(v * tr / 255))
    g = g.point(lambda v: int(v * tg / 255))
    b = b.point(lambda v: int(v * tb / 255))
    return Image.merge("RGBA", (r, g, b, a))


def compose_ratkin_pawn(apparel_path: Path, view: str, hair_tint=(128, 92, 62)) -> Image.Image:
    """Composite Ratkin Naked_Thin + Apparel + Head + Hair + Ears roughly matching in-game RimWorld proportions."""
    canvas = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    if not RK_TEX_ROOT.exists():
        if apparel_path.exists():
            im = Image.open(apparel_path).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
            canvas.alpha_composite(im)
        return canvas

    body = Image.open(RK_TEX_ROOT / "Things" / "Ratkin" / "Body" / "Thin" / f"Naked_Thin_{view}.png").convert("RGBA")
    head = Image.open(RK_TEX_ROOT / "Things" / "Ratkin" / "Head" / f"RK_Texture_Head1_{view}.png").convert("RGBA")
    hair_path = RK_TEX_ROOT / "Hair" / f"ponyA_{view}.png"
    hair = tint_image(Image.open(hair_path), hair_tint) if hair_path.exists() else None
    ear_l_path = RK_TEX_ROOT / "Things" / "Ratkin" / "BodyAddon" / f"RK_Texture_EarLeft_{view}.png"
    ear_r_path = RK_TEX_ROOT / "Things" / "Ratkin" / "BodyAddon" / f"RK_Texture_EarRight_{view}.png"
    tail_path = RK_TEX_ROOT / "Things" / "Ratkin" / "BodyAddon" / f"RK_Texture_Tail_{view}.png"

    # Approximate RimWorld Ratkin head-to-body offset (~56px upward on 256px sprite; slight east shift)
    head_dx = 12 if view == "east" else 0
    head_dy = -52

    if view == "east" and tail_path.exists():
        tail = Image.open(tail_path).convert("RGBA")
        canvas.alpha_composite(tail, (-12, 8))

    # Body first, then apparel
    canvas.alpha_composite(body, (0, 0))
    if apparel_path.exists():
        app = Image.open(apparel_path).convert("RGBA")
        if app.size != (256, 256):
            app = app.resize((256, 256), Image.Resampling.LANCZOS)
        canvas.alpha_composite(app, (0, 0))

    if view == "north" and tail_path.exists():
        tail = Image.open(tail_path).convert("RGBA")
        canvas.alpha_composite(tail, (0, 12))

    # Head + hair + ears
    canvas.alpha_composite(head, (head_dx, head_dy))
    if hair is not None:
        canvas.alpha_composite(hair, (head_dx, head_dy))
    if ear_l_path.exists():
        ear_l = Image.open(ear_l_path).convert("RGBA")
        canvas.alpha_composite(ear_l, (head_dx + (4 if view != "east" else -6), head_dy - 14))
    if ear_r_path.exists():
        ear_r = Image.open(ear_r_path).convert("RGBA")
        canvas.alpha_composite(ear_r, (head_dx + (-4 if view != "east" else 4), head_dy - 14))
    return canvas


def build_review_sheet() -> None:
    cell = 256
    # Columns: Raw South | Raw North | Raw East | Raw Icon | Worn South | Worn North | Worn East
    cols = 7
    header_h = 44
    row_label_h = 30
    rows_spec: list[tuple[str, dict[str, Path], tuple[int, int, int]]] = []

    tints = [(115, 82, 58), (195, 165, 118), (68, 56, 54)]
    for (outfit, label), tint in zip(OUTFITS, tints):
        d = TEXTURES_DIR / outfit
        rows_spec.append((
            label,
            {
                "south": d / f"{outfit}_Thin_south.png",
                "north": d / f"{outfit}_Thin_north.png",
                "east": d / f"{outfit}_Thin_east.png",
                "icon": d / f"{outfit}.png",
            },
            tint,
        ))

    # Add NewRatkinPlus & RKU reference rows if present
    if RK_TEX_ROOT.exists():
        rows_spec.append((
            "[参考] NewRatkinPlus - RK_BattleSuit",
            {
                "south": RK_TEX_ROOT / "Apparel" / "RK_BattleSuit_Thin_south.png",
                "north": RK_TEX_ROOT / "Apparel" / "RK_BattleSuit_Thin_north.png",
                "east": RK_TEX_ROOT / "Apparel" / "RK_BattleSuit_Thin_east.png",
                "icon": RK_TEX_ROOT / "Apparel" / "RK_BattleSuit.png",
            },
            (130, 96, 70),
        ))
    if RKU_ARMOR_ROOT.exists():
        rows_spec.append((
            "[参考] Mod 3613814532 - GuerrillaCaptain",
            {
                "south": RKU_ARMOR_ROOT / "Captain" / "Uniform" / "GuerrillaCaptain_Clothing_Thin_south.png",
                "north": RKU_ARMOR_ROOT / "Captain" / "Uniform" / "GuerrillaCaptain_Clothing_Thin_north.png",
                "east": RKU_ARMOR_ROOT / "Captain" / "Uniform" / "GuerrillaCaptain_Clothing_Thin_east.png",
                "icon": RKU_ARMOR_ROOT / "Captain" / "Uniform" / "GuerrillaCaptain_Clothing.png",
            },
            (105, 76, 56),
        ))

    row_h = cell + row_label_h
    w = cols * cell
    h = header_h + len(rows_spec) * row_h
    sheet = Image.new("RGBA", (w, h), (34, 38, 44, 255))
    draw = ImageDraw.Draw(sheet)
    f_hdr = load_font(18)
    f_row = load_font(17)

    col_titles = [
        "正面贴图 South",
        "背面贴图 North",
        "侧面贴图 East",
        "物品图标 Icon",
        "鼠族实穿 正面",
        "鼠族实穿 背面",
        "鼠族实穿 侧面",
    ]
    for c, title in enumerate(col_titles):
        draw.rectangle([c * cell, 0, (c + 1) * cell - 1, header_h - 1], fill=(26, 30, 36, 255), outline=(65, 72, 82, 255))
        draw.text((c * cell + 16, 11), title, fill=(235, 238, 242, 255), font=f_hdr)

    for r, (label, paths, tint) in enumerate(rows_spec):
        y_top = header_h + r * row_h
        is_ref = label.startswith("[参考]")
        bar_col = (52, 56, 66, 255) if is_ref else (96, 38, 42, 255)
        draw.rectangle([0, y_top, w - 1, y_top + row_label_h - 1], fill=bar_col)
        draw.text((14, y_top + 5), label, fill=(250, 246, 242, 255), font=f_row)

        y0 = y_top + row_label_h
        for c in range(cols):
            x0 = c * cell
            bg_a, bg_b = ((208, 213, 220, 255), (195, 200, 208, 255)) if c < 4 else ((154, 166, 152, 255), (146, 158, 144, 255))
            for gy in range(0, cell, 32):
                for gx in range(0, cell, 32):
                    col = bg_a if ((gx // 32) + (gy // 32)) % 2 == 0 else bg_b
                    draw.rectangle([x0 + gx, y0 + gy, x0 + gx + 31, y0 + gy + 31], fill=col)

            if c < 4:
                key = ("south", "north", "east", "icon")[c]
                p = paths[key]
                if p.exists():
                    im = Image.open(p).convert("RGBA")
                    if im.size != (cell, cell):
                        im = im.resize((cell, cell), Image.Resampling.LANCZOS)
                    sheet.alpha_composite(im, (x0, y0))
            else:
                view = ("south", "north", "east")[c - 4]
                pawn = compose_ratkin_pawn(paths[view], view, hair_tint=tint)
                sheet.alpha_composite(pawn, (x0, y0))

            draw.rectangle([x0, y0, x0 + cell - 1, y0 + cell - 1], outline=(72, 78, 88, 255))

    out_review = ROOT / "Review.png"
    sheet.save(out_review, compress_level=8)
    print(f"Saved review sheet -> {out_review.relative_to(REPO_ROOT)} ({sheet.size})")


def main() -> None:
    browser = find_browser()
    jobs = []
    for outfit, _ in OUTFITS:
        for suffix, _ in VIEWS:
            svg = ROOT / outfit / f"{outfit}{suffix}.svg"
            out = TEXTURES_DIR / outfit / f"{outfit}{suffix}.png"
            jobs.append((svg, out))

    with ThreadPoolExecutor(max_workers=4) as ex:
        futs = [ex.submit(render_svg_to_png, browser, svg, out) for svg, out in jobs]
        for f in futs:
            f.result()

    build_review_sheet()


if __name__ == "__main__":
    main()
