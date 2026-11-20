"""Build Review.png for SteamHub: close-up, 2x2 tile grid check, and 1:1 scale comparison with EnergyTower."""
from pathlib import Path
import os
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
TEX = ROOT / "Textures/Things/Building/LastAutumn"

def load_font(size, bold=False):
    fonts = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts"
    face = "msyhbd.ttc" if bold else "msyh.ttc"
    return ImageFont.truetype(str(fonts / face), size)

def main():
    hub = Image.open(HERE / "SteamHub.png").convert("RGBA")
    tower = Image.open(TEX / "EnergyTower/EnergyTower_Complete.png").convert("RGBA")
    rad = Image.open(TEX / "Radiators/ManifoldRadiator2x2/ManifoldRadiator2x2_south.png").convert("RGBA")

    # Sprite render parameters (keep in sync with render.cjs)
    ppu = 256
    cx, cy = hub.width / 2, 656
    k = 0.815

    W, H = 1640, 960
    canvas = Image.new("RGB", (W, H), "#2d3537")
    draw = ImageDraw.Draw(canvas)

    # Panel 1: Large close-up (left)
    draw.text((40, 36), "蒸汽枢纽 · 重绘设计", font=load_font(34, True), fill="#f0eee4")
    draw.text((40, 82), "2 × 2 格 · 缩小无底座能量塔 + 差异化烟囱罩/管路", font=load_font(18), fill="#c79e6c")
    bbox = hub.getchannel("A").getbbox()
    print(f"SteamHub size={hub.size}, alpha bbox={bbox}")
    crop = hub.crop((0, max(0, bbox[1] - 24), hub.width, hub.height))
    scale1 = min(460 / crop.width, 780 / crop.height)
    close = crop.resize((round(crop.width * scale1), round(crop.height * scale1)), Image.Resampling.LANCZOS)
    canvas.paste(close, (275 - close.width // 2, 520 - close.height // 2), close.getchannel("A"))

    draw.line((550, 40, 550, H - 40), fill="#4a5557", width=2)

    # Panel 2: 2x2 tile grid footprint check (middle)
    draw.text((585, 36), "2 × 2 地格对齐检查", font=load_font(26, True), fill="#f0eee4")
    gx, gy = 780, 690
    cell = 112  # pixels per tile on grid view
    # Draw 4x4 ground grid in screen projection (x: cell, y: cell*k)
    grid_x0, grid_x1 = gx - 2 * cell, gx + 2 * cell
    grid_y0, grid_y1 = round(gy - 3 * cell * k), round(gy + 1.5 * cell * k)
    draw.rectangle((grid_x0, 110, grid_x1, grid_y1), fill="#777463")
    # Highlight the 2x2 footprint cells
    fp_x0, fp_x1 = gx - cell, gx + cell
    fp_y0, fp_y1 = round(gy - cell * k), round(gy + cell * k)
    draw.rectangle((fp_x0, fp_y0, fp_x1, fp_y1), fill="#888573")
    for ix in range(-2, 3):
        x = gx + ix * cell
        draw.line((x, 110, x, grid_y1), fill="#656254", width=2 if ix in (-1, 1) else 1)
    for iy in range(-5, 3):
        y = round(gy + iy * cell * k)
        if 110 <= y <= grid_y1:
            draw.line((grid_x0, y, grid_x1, y), fill="#656254", width=2 if iy in (-1, 1) else 1)
    draw.rectangle((fp_x0, fp_y0, fp_x1, fp_y1), outline="#e6b873", width=2)

    s_grid = cell / ppu
    hub_g = hub.resize((round(hub.width * s_grid), round(hub.height * s_grid)), Image.Resampling.LANCZOS)
    canvas.paste(hub_g, (round(gx - cx * s_grid), round(gy - cy * s_grid)), hub_g.getchannel("A"))
    draw.text((gx, grid_y1 + 26), "黄框 = 2 × 2 实际占地格", font=load_font(18), fill="#d7d4c8", anchor="mm")

    draw.line((1020, 40, 1020, H - 40), fill="#4a5557", width=2)

    # Panel 3: True 1:1 map-scale comparison (right)
    draw.text((1055, 36), "同一地图比例对照", font=load_font(26, True), fill="#f0eee4")
    # Energy tower: 1024x1536 @ 128 ppu, origin at cy=1152.
    # Steam hub: 576x960 @ 256 ppu, origin at cy=768.
    # Manifold radiator 2x2: 256x256 @ 128 ppu, origin at cy=128+18=146.
    map_ppu = 56  # display pixels per map tile
    ground_y = 780

    t_scale = map_ppu / 128.0
    t_im = tower.resize((round(tower.width * t_scale), round(tower.height * t_scale)), Image.Resampling.LANCZOS)
    tx = 1230
    canvas.paste(t_im, (tx - t_im.width // 2, round(ground_y - 1152 * t_scale)), t_im.getchannel("A"))

    h_scale = map_ppu / ppu
    h_im = hub.resize((round(hub.width * h_scale), round(hub.height * h_scale)), Image.Resampling.LANCZOS)
    hx = 1515
    canvas.paste(h_im, (hx - h_im.width // 2, round(ground_y - cy * h_scale)), h_im.getchannel("A"))

    r_scale = map_ppu / 128.0
    r_im = rad.resize((round(rad.width * r_scale), round(rad.height * r_scale)), Image.Resampling.LANCZOS)
    rx = 1515
    ry = 515
    canvas.paste(r_im, (rx - r_im.width // 2, round(ry - 146 * r_scale)), r_im.getchannel("A"))

    draw.line((1050, ground_y + 115, 1605, ground_y + 115), fill="#6a7577", width=1)
    draw.text((tx, ground_y + 138), "能量塔 (7×7)", font=load_font(19), fill="#d7d4c8", anchor="mm")
    draw.text((hx, ground_y + 138), "蒸汽枢纽 (2×2)", font=load_font(19), fill="#d7d4c8", anchor="mm")
    draw.text((rx, ry + 78), "双排暖气 (2×2)", font=load_font(16), fill="#aab4b5", anchor="mm")

    out = HERE / "Review.png"
    canvas.save(out, optimize=True)
    print(f"Saved {out}")

if __name__ == "__main__":
    main()
