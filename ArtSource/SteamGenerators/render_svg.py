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
    large = Image.open(img2x2_path).convert("RGBA")
    small = Image.open(img1x1_path).convert("RGBA")
    canvas = Image.new("RGBA", (666, 408), "#25292a")
    draw = ImageDraw.Draw(canvas)
    draw.text((24, 16), "蒸汽发电机    2×2  /  1×1", font=load_font(24), fill="#e2e6e5")

    def panel(x, y, tile, ground, line):
        draw.rectangle((x, y, x + 3 * tile, y + 2 * tile), fill=ground)
        for i in range(4):
            draw.line((x + tile*i, y, x + tile*i, y + tile*2), fill=line)
        for i in range(3):
            draw.line((x, y + tile*i, x + tile*3, y + tile*i), fill=line)
        for sprite, cells, offset in ((large, 2, 0), (small, 1, 2)):
            size = cells * tile
            canvas.alpha_composite(sprite.resize((size, size), Image.Resampling.LANCZOS),
                                   (x + offset * tile, y + (2 - cells) * tile))

    panel(24, 72, 128, "#817969", "#a59c8b")
    panel(448, 72, 64, "#777367", "#989687")
    panel(448, 224, 64, "#cdd2d5", "#b1b9bc")
    for x, label in ((24, "贴图原尺寸 · 128 px/格"), (448, "原版发电机比例 · 64 px/格")):
        draw.text((x, 363), label, font=load_font(17), fill="#c1c9c9")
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
