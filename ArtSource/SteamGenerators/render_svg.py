"""Render Steam Generator SVGs to transparent RimWorld PNG textures and a comparison preview board.

Uses headless Chrome/Edge with exact dual-background (black/white) alpha recovery
at 4x supersampling, followed by LANCZOS downsampling for crisp RimWorld sprites.
"""
from __future__ import annotations

import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
TEXTURES_DIR = ROOT.parent.parent / "Textures" / "Things" / "Building" / "LastAutumn" / "SteamGenerators"


def find_browser() -> str:
    candidates = [
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
    ]
    for path in candidates:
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
        raise RuntimeError(f"Browser screenshot failed: {res.stderr}\n{res.stdout}")


def render_svg_to_png(svg_path: Path, out_png: Path, target_w: int, target_h: int, ss: int = 4) -> None:
    browser = find_browser()
    rw, rh = target_w * ss, target_h * ss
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
            # Exact alpha from difference matting: W - B = 255 * (1 - alpha)
            a_f = 1.0 - ((wr - br) + (wg - bg_c) + (wb - bb)) / (3.0 * 255.0)
            if a_f <= 0.002:
                continue
            if a_f > 1.0:
                a_f = 1.0
            r = min(255, max(0, int(round(br / a_f))))
            g = min(255, max(0, int(round(bg_c / a_f))))
            b = min(255, max(0, int(round(bb / a_f))))
            a = min(255, max(0, int(round(a_f * 255.0))))
            j = (i // 3) * 4
            rgba[j] = r
            rgba[j + 1] = g
            rgba[j + 2] = b
            rgba[j + 3] = a

        hi = Image.frombytes("RGBA", (rw, rh), bytes(rgba))
        out_png.parent.mkdir(parents=True, exist_ok=True)
        hi.resize((target_w, target_h), Image.Resampling.LANCZOS).save(out_png, compress_level=8)
        print(f"Rendered {svg_path.name} -> {out_png} ({target_w}x{target_h})")


def load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for p in (
        r"C:\Windows\Fonts\msyhbd.ttc",
        r"C:\Windows\Fonts\msyh.ttc",
        r"C:\Windows\Fonts\simhei.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
    ):
        if os.path.exists(p):
            try:
                return ImageFont.truetype(p, size)
            except OSError:
                pass
    return ImageFont.load_default()


def build_preview(img2x2_path: Path, img1x1_path: Path, out_path: Path) -> None:
    # Build a RimWorld-style inspection board showing:
    # 1. Both sprites on a shared 128px RimWorld soil/floor tile grid (1:1 scale)
    # 2. A 2x zoomed detail view of the 1x1 sprite and dark/light background check
    im2 = Image.open(img2x2_path).convert("RGBA")
    im1 = Image.open(img1x1_path).convert("RGBA")

    w, h = 1120, 620
    canvas = Image.new("RGBA", (w, h), (31, 30, 26, 255))
    draw = ImageDraw.Draw(canvas)

    f_title = load_font(30)
    f_sub = load_font(18)
    f_small = load_font(15)

    draw.text((36, 22), "蒸汽发电机 SVG 美术素材预览 (2×2 & 1×1)", fill=(228, 212, 166, 255), font=f_title)
    draw.text((860, 32), "128 px/格 · 暗黄蒸汽朋克", fill=(166, 152, 118, 255), font=f_small)

    # Panel 1: 2x2 on 3x3 RimWorld tile grid (128px per tile -> 384x384)
    p1x, p1y, tile = 36, 84, 128
    g_w = tile * 3
    draw.rectangle([p1x, p1y, p1x + g_w, p1y + g_w], fill=(122, 114, 94, 255))
    for i in range(4):
        draw.line([(p1x + i * tile, p1y), (p1x + i * tile, p1y + g_w)], fill=(144, 135, 112, 255), width=1)
        draw.line([(p1x, p1y + i * tile), (p1x + g_w, p1y + i * tile)], fill=(144, 135, 112, 255), width=1)
    # Place 2x2 centered across 2x2 tiles (offset half a tile)
    canvas.alpha_composite(im2, (p1x + tile // 2, p1y + tile // 2))
    draw.rectangle([p1x, p1y, p1x + g_w, p1y + g_w], outline=(78, 72, 58, 255), width=2)
    draw.text((p1x + 92, p1y + g_w + 18), "大型蒸汽发电机 (2×2)", fill=(228, 212, 166, 255), font=f_sub)
    draw.text((p1x + 136, p1y + g_w + 46), "256 × 256 px", fill=(166, 152, 118, 255), font=f_small)

    # Panel 2: 1x1 on 3x3 RimWorld tile grid (exact same tile scale!)
    p2x, p2y = p1x + g_w + 28, 84
    draw.rectangle([p2x, p2y, p2x + g_w, p2y + g_w], fill=(122, 114, 94, 255))
    for i in range(4):
        draw.line([(p2x + i * tile, p2y), (p2x + i * tile, p2y + g_w)], fill=(144, 135, 112, 255), width=1)
        draw.line([(p2x, p2y + i * tile), (p2x + g_w, p2y + i * tile)], fill=(144, 135, 112, 255), width=1)
    canvas.alpha_composite(im1, (p2x + tile, p2y + tile))
    draw.rectangle([p2x, p2y, p2x + g_w, p2y + g_w], outline=(78, 72, 58, 255), width=2)
    draw.text((p2x + 92, p2y + g_w + 18), "小型蒸汽发电机 (1×1)", fill=(228, 212, 166, 255), font=f_sub)
    draw.text((p2x + 136, p2y + g_w + 46), "128 × 128 px (同格距)", fill=(166, 152, 118, 255), font=f_small)

    # Panel 3: 1x1 zoomed 2x + snow terrain check
    p3x, p3y = p2x + g_w + 28, 84
    p3w = 248
    # Top half: 2x zoomed 1x1 on dark slate floor
    draw.rectangle([p3x, p3y, p3x + p3w, p3y + 248], fill=(64, 62, 56, 255))
    im1_2x = im1.resize((216, 216), Image.Resampling.LANCZOS)
    canvas.alpha_composite(im1_2x, (p3x + 16, p3y + 16))
    draw.rectangle([p3x, p3y, p3x + p3w, p3y + 248], outline=(78, 72, 58, 255), width=2)
    draw.text((p3x + 50, p3y + 254), "1×1 细节放大", fill=(208, 194, 152, 255), font=f_small)

    # Bottom half: both on snow terrain (Last Autumn frost theme!)
    snow_y = p3y + 284
    draw.rectangle([p3x, snow_y, p3x + p3w, snow_y + 180], fill=(208, 212, 214, 255))
    canvas.alpha_composite(im2.resize((128, 128), Image.Resampling.LANCZOS), (p3x + 12, snow_y + 26))
    canvas.alpha_composite(im1.resize((72, 72), Image.Resampling.LANCZOS), (p3x + 158, snow_y + 58))
    draw.rectangle([p3x, snow_y, p3x + p3w, snow_y + 180], outline=(78, 72, 58, 255), width=2)
    draw.text((p3x + 56, snow_y + 188), "雪地实景对照", fill=(208, 194, 152, 255), font=f_small)

    canvas.save(out_path, compress_level=8)
    print(f"Saved preview board -> {out_path}")


def main() -> None:
    svg2 = ROOT / "SteamGenerator2x2.svg"
    svg1 = ROOT / "SteamGenerator1x1.svg"
    out2 = TEXTURES_DIR / "SteamGenerator2x2.png"
    out1 = TEXTURES_DIR / "SteamGenerator1x1.png"

    render_svg_to_png(svg2, out2, 256, 256, ss=4)
    render_svg_to_png(svg1, out1, 128, 128, ss=4)
    build_preview(out2, out1, ROOT / "SteamGenerator_SVG_Preview.png")


if __name__ == "__main__":
    main()
