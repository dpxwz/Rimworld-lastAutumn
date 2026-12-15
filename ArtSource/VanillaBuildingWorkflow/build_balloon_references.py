"""Build reference sheets and 2x2 silhouette guide for the Hot Air Balloon building texture.

Outputs (under ArtSource/VanillaBuildingWorkflow/References/):
  1. Vanilla_StyleStrip_Industrial.png  - 4 official vanilla RimWorld industrial buildings on #FFFFFF (no text)
  2. Vanilla_StyleStrip_Structures.png  - 4 official vanilla RimWorld vessels/tanks/structures on #FFFFFF (no text)
  3. HotAirBalloon_Silhouette_Guide.png - Clean 2.5D silhouette blockout aligned to RimWorld's 2x2 footprint (no text)

Also writes an annotated verification sheet to .scratch/hot-air-balloon/silhouette_annotated.png
showing the exact 2x2 tile grid, drawSize=(3.5, 4.5), and drawOffset=(0, 0, 1.25) coordinates.
"""

from __future__ import annotations

import math
import os
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "ArtSource" / "VanillaItemWorkflow"))
from build_references import DEFAULT_RIMWORLD_DIR, load_dds_from_zip  # noqa: E402

OUT_DIR = REPO_ROOT / "ArtSource" / "VanillaBuildingWorkflow" / "References"
SCRATCH_DIR = REPO_ROOT / ".scratch" / "hot-air-balloon"

# Exact RimWorld mapping:
#   Footprint: size = (2, 2)  -> x in [-1.0, +1.0], z in [-1.0, +1.0]
#   Draw quad: drawSize = (3.5, 4.75), drawOffset = (0, 0, 1.375)
#              -> x in [-1.75, +1.75], z in [-1.0, +3.75]
#   Canvas:    896 x 1216 px at 256 px/tile (exact 7:9.5 portrait, cleanly downscales to 448x608 @ 128 px/tile)
PPU = 256
DRAW_W_TILES = 3.5
DRAW_H_TILES = 4.75
DRAW_OFFSET_Z = 1.375
CANVAS_W = int(round(DRAW_W_TILES * PPU))  # 896
CANVAS_H = int(round(DRAW_H_TILES * PPU))  # 1216

INDUSTRIAL_STRIP = [
    ("Assets.zip", "Resources/Textures/Things/Building/Power/WoodFiredGenerator.psd.dds.split"),
    ("Assets.zip", "Resources/Textures/Things/Building/Production/Refinery_south.psd.dds.split"),
    ("Data/Biotech/Assets.zip", "Textures/Things/Building/Power/ToxifierGenerator.png.dds.split"),
    ("Data/Anomaly/Assets.zip", "Textures/Things/Building/AtmosphericHeater/AtmosphericHeater_A.png.dds.split"),
]

STRUCTURES_STRIP = [
    ("Assets.zip", "Resources/Textures/Things/Building/Power/ChemfuelPoweredGenerator.psd.dds.split"),
    ("Data/Odyssey/Assets.zip", "Textures/Things/Building/LargeChemfuelTank/LargeChemfuelTank_south.png.dds.split"),
    ("Data/Odyssey/Assets.zip", "Textures/Things/Building/FuelOptimizer/FuelOptimizer_south.png.dds.split"),
    ("Assets.zip", "Resources/Textures/Things/Special/DropPod.psd.dds.split"),
]


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    fonts_dir = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"
    candidates = ("msyhbd.ttc", "segoeuib.ttf", "arialbd.ttf") if bold else ("msyh.ttc", "segoeui.ttf", "arial.ttf")
    for name in candidates:
        p = fonts_dir / name
        if p.exists():
            try:
                return ImageFont.truetype(str(p), size)
            except OSError:
                pass
    return ImageFont.load_default()


def build_white_strip(items: list[tuple[str, str]], out_path: Path, cell: int = 256, pad: int = 24) -> Path:
    n = len(items)
    w = n * cell
    h = cell
    canvas = Image.new("RGBA", (w, h), (255, 255, 255, 255))
    inner = cell - pad * 2
    for i, (arc, inner_path) in enumerate(items):
        im = load_dds_from_zip(DEFAULT_RIMWORLD_DIR / arc, inner_path)
        bbox = im.getbbox()
        if bbox:
            im = im.crop(bbox)
        sw, sh = im.size
        scale = min(inner / sw, inner / sh)
        nw = max(1, int(round(sw * scale)))
        nh = max(1, int(round(sh * scale)))
        resized = im.resize((nw, nh), Image.Resampling.LANCZOS)
        px = i * cell + (cell - nw) // 2
        py = (cell - nh) // 2
        canvas.alpha_composite(resized, (px, py))
    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path, format="PNG")
    return out_path


def tile_to_px(tx: float, tz: float) -> tuple[float, float]:
    """Convert RimWorld local tile coords (x, z) to canvas pixels (px, py).

    Footprint center is (0, 0). +x is East (right), +z is North (up / smaller py).
    """
    z_top = DRAW_OFFSET_Z + DRAW_H_TILES / 2.0  # +3.5
    px = (tx + DRAW_W_TILES / 2.0) * PPU
    py = (z_top - tz) * PPU
    return (px, py)


def draw_dashed_rect(
    draw: ImageDraw.ImageDraw,
    box: tuple[float, float, float, float],
    color: tuple[int, int, int, int],
    width: int = 3,
    dash: int = 16,
    gap: int = 12,
) -> None:
    x0, y0, x1, y1 = box
    edges = [
        ((x0, y0), (x1, y0)),
        ((x1, y0), (x1, y1)),
        ((x1, y1), (x0, y1)),
        ((x0, y1), (x0, y0)),
    ]
    for (ax, ay), (bx, by) in edges:
        dist = math.hypot(bx - ax, by - ay)
        ux, uy = (bx - ax) / dist, (by - ay) / dist
        d = 0.0
        while d < dist:
            d2 = min(dist, d + dash)
            draw.line((ax + ux * d, ay + uy * d, ax + ux * d2, ay + uy * d2), fill=color, width=width)
            d += dash + gap


def draw_dashed_line(
    draw: ImageDraw.ImageDraw,
    p0: tuple[float, float],
    p1: tuple[float, float],
    color: tuple[int, int, int, int],
    width: int = 2,
    dash: int = 12,
    gap: int = 12,
) -> None:
    ax, ay = p0
    bx, by = p1
    dist = math.hypot(bx - ax, by - ay)
    ux, uy = (bx - ax) / dist, (by - ay) / dist
    d = 0.0
    while d < dist:
        d2 = min(dist, d + dash)
        draw.line((ax + ux * d, ay + uy * d, ax + ux * d2, ay + uy * d2), fill=color, width=width)
        d += dash + gap


def chamfered_rect(x0: float, y0: float, x1: float, y1: float, c: float) -> list[tuple[float, float]]:
    return [
        (x0 + c, y0),
        (x1 - c, y0),
        (x1, y0 + c),
        (x1, y1 - c),
        (x1 - c, y1),
        (x0 + c, y1),
        (x0, y1 - c),
        (x0, y0 + c),
    ]


def eval_balloon_outline(cx: float) -> list[tuple[float, float]]:
    """Return a smooth, classic bulbous 2.5D hot-air balloon envelope polygon.

    Crown top:  y = 32   (z = +3.625 tiles)
    Max width:  y = 310  (x in [60, 836] -> 776 px = 3.03 tiles wide!)
    Throat/hem: y = 716  (x in [334, 562] -> 228 px = 0.89 tiles wide)
    Envelope height: ~708 px (2.77 tiles) -> classic plump hot-air-balloon silhouette!
    """
    pts = [
        (32.0, 0.0),
        (46.0, 136.0),
        (92.0, 256.0),
        (174.0, 344.0),
        (280.0, 386.0),
        (396.0, 376.0),
        (506.0, 314.0),
        (604.0, 218.0),
        (680.0, 134.0),
        (714.0, 114.0),
    ]

    def catmull(p0, p1, p2, p3, t):
        t2 = t * t
        t3 = t2 * t
        return 0.5 * (
            (2 * p1)
            + (-p0 + p2) * t
            + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
            + (-p0 + 3 * p1 - 3 * p2 + p3) * t3
        )

    right_side: list[tuple[float, float]] = []
    for i in range(len(pts) - 1):
        p0 = pts[max(0, i - 1)]
        p1 = pts[i]
        p2 = pts[i + 1]
        p3 = pts[min(len(pts) - 1, i + 2)]
        steps = 8
        for s in range(steps):
            t = s / steps
            y = catmull(p0[0], p1[0], p2[0], p3[0], t)
            hw = max(0.0, catmull(p0[1], p1[1], p2[1], p3[1], t))
            right_side.append((cx + hw, y))
    right_side.append((cx + pts[-1][1], pts[-1][0]))

    # Curved bottom rim of throat (2.5D top-down downward-curving arc)
    throat_bottom = []
    hw_bot = pts[-1][1]
    y_bot = pts[-1][0]
    for s in range(1, 16):
        ang = s / 16.0 * math.pi  # 0 (right) -> pi (left)
        x = cx + hw_bot * math.cos(ang)
        y = y_bot + 26.0 * math.sin(ang)
        throat_bottom.append((x, y))

    left_side = [(cx - (x - cx), y) for (x, y) in reversed(right_side[1:])]
    return right_side + throat_bottom + left_side


def draw_silhouette(include_annotations: bool = False) -> Image.Image:
    """Draw the 2.5D Hot Air Balloon silhouette aligned to the exact RimWorld 2x2 footprint."""
    S = 2
    img = Image.new("RGBA", (CANVAS_W * S, CANVAS_H * S), (255, 255, 255, 255))
    d = ImageDraw.Draw(img)

    def sc(v: float) -> float:
        return v * S

    def sp(p: tuple[float, float]) -> tuple[float, float]:
        return (p[0] * S, p[1] * S)

    def spts(ps: list[tuple[float, float]]) -> list[tuple[float, float]]:
        return [(x * S, y * S) for (x, y) in ps]

    # Exact 2x2 footprint box in canvas pixels:
    # x in [-1, +1] -> [192, 704]; z in [-1, +1] -> [704, 1216]
    fp_x0, fp_y0 = tile_to_px(-1.0, 1.0)   # (192, 704)
    fp_x1, fp_y1 = tile_to_px(1.0, -1.0)   # (704, 1216)
    cx = CANVAS_W / 2.0                    # 448.0

    # 1. Tile grid ONLY on annotated review sheet (clean guide stays pure #FFFFFF background)
    if include_annotations:
        for tx in (-1.5, -1.0, -0.5, 0.0, 0.5, 1.0, 1.5):
            gx, _ = tile_to_px(tx, 0.0)
            col = (180, 196, 204, 255) if tx in (-1.0, 0.0, 1.0) else (225, 232, 236, 255)
            d.line((sc(gx), 0, sc(gx), sc(CANVAS_H)), fill=col, width=2 if tx in (-1.0, 1.0) else 1)
        for tz in (-1.0, 0.0, 1.0, 2.0, 3.0):
            _, gy = tile_to_px(0.0, tz)
            col = (180, 196, 204, 255) if tz in (-1.0, 0.0, 1.0) else (220, 228, 232, 255)
            d.line((0, sc(gy), sc(CANVAS_W), sc(gy)), fill=col, width=2 if tz in (-1.0, 1.0) else 1)
        d.rectangle((sc(fp_x0), sc(fp_y0), sc(fp_x1), sc(fp_y1)), fill=(234, 242, 246, 255))
        draw_dashed_rect(d, (sc(fp_x0), sc(fp_y0), sc(fp_x1), sc(fp_y1)), (70, 145, 195, 255), width=5, dash=24, gap=16)
        draw_dashed_line(d, sp((cx, fp_y0)), sp((cx, fp_y1)), (120, 175, 210, 255), width=3, dash=18, gap=14)
        mid_y = (fp_y0 + fp_y1) / 2.0
        draw_dashed_line(d, sp((fp_x0, mid_y)), sp((fp_x1, mid_y)), (120, 175, 210, 255), width=3, dash=18, gap=14)

    ink = (34, 34, 34, 255)
    soft_ink = (96, 96, 96, 255)

    # 2. BASE / GONDOLA & MOORING PLATFORM — fills almost the entire 2x2 footprint!
    #    Footprint is x=[192..704], y=[704..1216] (512x512).
    #    Base spans x=[206..690] (484px = 1.89 tiles) and y=[748..1198] (450px = 1.76 tiles).
    base_x0, base_x1 = 212.0, 684.0
    base_top_y = 752.0
    base_bot_y = 1196.0
    wall_top_y = 1054.0  # South-facing exterior basket wall visible below this line in 2.5D

    # Ground-level heavy timber/steel mooring platform & corner skids hugging the 2x2 footprint
    pad_poly = chamfered_rect(206.0, 750.0, 690.0, 1198.0, 44.0)
    d.polygon(spts(pad_poly), fill=(116, 118, 114, 255), outline=ink, width=int(sc(6)))

    # Main gondola outer wall (south-facing lower face in 2.5D)
    outer_poly = chamfered_rect(base_x0 + 14, base_top_y + 12, base_x1 - 14, base_bot_y - 12, 36.0)
    d.polygon(spts(outer_poly), fill=(140, 136, 128, 255), outline=ink, width=int(sc(6)))

    # Gondola upper rim (2.5D top-down view)
    rim_poly = chamfered_rect(base_x0 + 18, base_top_y + 8, base_x1 - 18, wall_top_y + 34, 32.0)
    d.polygon(spts(rim_poly), fill=(168, 164, 156, 255), outline=ink, width=int(sc(5)))

    # Recessed gondola interior deck (cargo bay + central coal-burner firebox)
    inner_poly = chamfered_rect(base_x0 + 48, base_top_y + 34, base_x1 - 48, wall_top_y + 4, 22.0)
    d.polygon(spts(inner_poly), fill=(104, 102, 98, 255), outline=ink, width=int(sc(4)))

    # 4 corner mooring bollards / sandbag tie-downs at the 4 corners of the 2x2 platform
    corner_posts = [
        (base_x0 + 24, base_top_y + 24),
        (base_x1 - 24, base_top_y + 24),
        (base_x0 + 24, wall_top_y + 14),
        (base_x1 - 24, wall_top_y + 14),
    ]
    for px, py in corner_posts:
        r = 22.0
        d.ellipse((sc(px - r), sc(py - r), sc(px + r), sc(py + r)), fill=(122, 120, 116, 255), outline=ink, width=int(sc(5)))

    # Central circular cast-iron coal burner firebox inside the gondola
    fb_cy = 918.0
    d.ellipse((sc(cx - 84), sc(fb_cy - 68), sc(cx + 84), sc(fb_cy + 68)), fill=(90, 88, 86, 255), outline=ink, width=int(sc(5)))
    d.ellipse((sc(cx - 50), sc(fb_cy - 40), sc(cx + 50), sc(fb_cy + 40)), fill=(202, 180, 148, 255), outline=soft_ink, width=int(sc(3)))

    # 3. RIGGING CABLES & BURNER FRAME connecting the 2x2 gondola up to the balloon throat & waist
    throat_l = (cx - 114.0, 714.0)
    throat_r = (cx + 114.0, 714.0)
    waist_l = (cx - 246.0, 578.0)
    waist_r = (cx + 246.0, 578.0)

    cables = [
        # Outer diagonal tension cables from gondola rear/side bollards up to balloon lower waist
        ((base_x0 + 24, base_top_y + 24), waist_l, 7),
        ((base_x1 - 24, base_top_y + 24), waist_r, 7),
        # Inner steel suspension struts angling inward from gondola rear corners to throat ring
        ((base_x0 + 48, base_top_y + 34), throat_l, 6),
        ((base_x1 - 48, base_top_y + 34), throat_r, 6),
        # Front-corner guy ropes angling cleanly up to burner ring
        ((base_x0 + 24, wall_top_y + 14), (cx - 76.0, 754.0), 6),
        ((base_x1 - 24, wall_top_y + 14), (cx + 76.0, 754.0), 6),
        # Central vertical burner stove support posts
        ((cx - 58, fb_cy - 46), (cx - 64, 730.0), 6),
        ((cx + 58, fb_cy - 46), (cx + 64, 730.0), 6),
    ]
    for p0, p1, w in cables:
        d.line((sp(p0), sp(p1)), fill=ink, width=int(sc(w)))

    # Suspended burner nozzle / iron heat collar below the envelope throat
    d.rounded_rectangle(
        (sc(cx - 74), sc(732.0), sc(cx + 74), sc(776.0)),
        radius=sc(12),
        fill=(112, 110, 108, 255),
        outline=ink,
        width=int(sc(5)),
    )

    # 4. UPPER INFLATED BALLOON ENVELOPE — overhangs boldly beyond 2x2 footprint!
    balloon_poly = eval_balloon_outline(cx)
    b_layer = Image.new("RGBA", (CANVAS_W * S, CANVAS_H * S), (0, 0, 0, 0))
    bd = ImageDraw.Draw(b_layer)
    bd.polygon(spts(balloon_poly), fill=(192, 188, 180, 255))

    # 2.5D top-down gore meridian lines radiating smoothly from the crown cap in ALL directions!
    crown_cx, crown_cy = cx, 196.0
    # Upper/back radial seams radiating from crown cap toward top/side rim of dome
    for ang_deg in (-148, -116, -90, -64, -32):
        rad = math.radians(ang_deg)
        p0 = (crown_cx + 68 * math.cos(rad), crown_cy + 42 * math.sin(rad))
        p1 = (crown_cx + 380 * math.cos(rad), crown_cy + 210 * math.sin(rad))
        bd.line((sp(p0), sp(p1)), fill=soft_ink, width=int(sc(4)))

    # Front/side gore meridians curving down from crown cap to throat collar
    for frac in (-0.82, -0.48, -0.18, 0.18, 0.48, 0.82):
        gore_pts = []
        for step in range(29):
            t = step / 28.0
            y = crown_cy + (726.0 - crown_cy) * (t ** 1.06)
            if y < 310:
                hw = 386.0 * math.sin(min(1.0, (y - 32.0) / 278.0) * math.pi / 2.0)
            else:
                hw = 114.0 + (386.0 - 114.0) * math.cos(min(1.0, (y - 310.0) / 416.0) * math.pi / 2.0) ** 0.85
            pinch = math.sin(t * math.pi) ** 0.42
            x = cx + frac * hw * (0.20 + 0.80 * pinch)
            gore_pts.append(sp((x, y)))
        bd.line(gore_pts, fill=soft_ink, width=int(sc(4)))

    # Horizontal equatorial reinforcement bands / harness belts curving in 2.5D perspective
    for band_y, sag, hw in ((435.0, 56.0, 390.0), (542.0, 46.0, 320.0)):
        band_pts = []
        for s in range(33):
            u = -1.0 + 2.0 * (s / 32.0)
            x = cx + u * hw
            y = band_y + sag * (1.0 - u * u)
            band_pts.append(sp((x, y)))
        bd.line(band_pts, fill=soft_ink, width=int(sc(5)))

    # Clip balloon interior strictly inside balloon_poly
    mask = Image.new("L", (CANVAS_W * S, CANVAS_H * S), 0)
    ImageDraw.Draw(mask).polygon(spts(balloon_poly), fill=255)
    b_layer.putalpha(mask)
    img.alpha_composite(b_layer)

    # 2.5D top-down crown pressure-vent cap (foreshortened ellipse near top-center of dome)
    d.ellipse(
        (sc(crown_cx - 72), sc(crown_cy - 44), sc(crown_cx + 72), sc(crown_cy + 44)),
        fill=(152, 148, 142, 255),
        outline=ink,
        width=int(sc(5)),
    )
    d.ellipse(
        (sc(crown_cx - 32), sc(crown_cy - 20), sc(crown_cx + 32), sc(crown_cy + 20)),
        fill=(116, 114, 110, 255),
        outline=ink,
        width=int(sc(4)),
    )

    # Reinforced throat/mouth collar band at base of envelope
    collar_pts = []
    for s in range(25):
        u = -1.0 + 2.0 * (s / 24.0)
        collar_pts.append(sp((cx + u * 118.0, 696.0 + 22.0 * (1.0 - u * u))))
    for s in range(24, -1, -1):
        u = -1.0 + 2.0 * (s / 24.0)
        collar_pts.append(sp((cx + u * 112.0, 722.0 + 24.0 * (1.0 - u * u))))
    d.polygon(collar_pts, fill=(120, 116, 110, 255), outline=ink, width=int(sc(5)))

    # Re-stroke outer balloon outline cleanly on top
    d.polygon(spts(balloon_poly), fill=None, outline=ink, width=int(sc(8)))

    if include_annotations:
        f_title = load_font(26 * S, bold=True)
        f_lbl = load_font(20 * S, bold=True)
        d.text(sp((20, 12)), "HotAirBalloon 2x2 轮廓标定", font=f_title, fill=(30, 52, 68, 255))
        d.text(sp((20, 44)), "drawSize=(3.5, 4.75)  drawOffset=(0, 0, 1.375)", font=f_lbl, fill=(65, 95, 115, 255))
        d.text(sp((fp_x0 + 12, fp_y0 + 10)), "2x2 占地格 (512x512px)", font=f_lbl, fill=(35, 105, 155, 255))
        d.text(sp((cx, 360)), "上层气球包络 (~3.03 格宽 x 2.77 格高)", font=f_lbl, fill=(50, 50, 50, 255), anchor="mm")
        d.text(sp((cx, 1146)), "底座吊篮 (~1.89x1.76 格，占满 2x2)", font=f_lbl, fill=(245, 245, 240, 255), anchor="mm")

    out = img.resize((CANVAS_W, CANVAS_H), Image.Resampling.LANCZOS)
    return out.convert("RGB")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    SCRATCH_DIR.mkdir(parents=True, exist_ok=True)

    p1 = build_white_strip(INDUSTRIAL_STRIP, OUT_DIR / "Vanilla_StyleStrip_Industrial.png")
    p2 = build_white_strip(STRUCTURES_STRIP, OUT_DIR / "Vanilla_StyleStrip_Structures.png")
    print(f"SAVED: {p1}")
    print(f"SAVED: {p2}")

    guide = draw_silhouette(include_annotations=False)
    p3 = OUT_DIR / "HotAirBalloon_Silhouette_Guide.png"
    guide.save(p3, format="PNG")
    print(f"SAVED: {p3} ({guide.size})")

    annotated = draw_silhouette(include_annotations=True)
    p_ann = SCRATCH_DIR / "silhouette_annotated.png"
    annotated.save(p_ann, format="PNG")
    print(f"SAVED: {p_ann}")


if __name__ == "__main__":
    main()
