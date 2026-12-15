"""Export a generated RimWorld building sprite (on pure #FFFFFF) to a game-ready transparent PNG.

Features:
  - Exterior white flood-fill + optional enclosed white-gap removal (for rigging cables / trusses / open frames)
    with 2-pixel dark-ink fringe unmixing so zero white halos remain on dark RimWorld terrain or snow.
  - Exact RimWorld tile-grid placement (drawSize + drawOffset alignment).
  - Generates:
      1. Game-ready RGBA PNG at the specified output path.
      2. Dark checkerboard alpha/halo inspection preview.
      3. Simulated 1:1 RimWorld tile-grid & vanilla-building scale comparison preview.
"""

from __future__ import annotations

import argparse
import os
import sys
from collections import deque
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "ArtSource" / "VanillaItemWorkflow"))
from build_references import DEFAULT_RIMWORLD_DIR, load_dds_from_zip  # noqa: E402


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


def key_white_background(
    rgb: np.ndarray,
    key_interior_white: bool = True,
    lum_thresh: float = 240.0,
    sat_thresh: float = 16.0,
    interior_lum_thresh: float = 238.0,
    interior_sat_thresh: float = 14.0,
) -> Image.Image:
    h, w, _ = rgb.shape
    r = rgb[:, :, 0].astype(np.float32)
    g = rgb[:, :, 1].astype(np.float32)
    b = rgb[:, :, 2].astype(np.float32)
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)

    # 1. Border flood-fill for exterior pure-white background
    bg_cand = (lum >= lum_thresh) & (sat <= sat_thresh)
    is_bg = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()

    for x in range(w):
        if bg_cand[0, x] and not is_bg[0, x]:
            is_bg[0, x] = True
            q.append((0, x))
        if bg_cand[h - 1, x] and not is_bg[h - 1, x]:
            is_bg[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if bg_cand[y, 0] and not is_bg[y, 0]:
            is_bg[y, 0] = True
            q.append((y, 0))
        if bg_cand[y, w - 1] and not is_bg[y, w - 1]:
            is_bg[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not is_bg[ny, nx] and bg_cand[ny, nx]:
                is_bg[ny, nx] = True
                q.append((ny, nx))

    # 2. Enclosed pure-white gaps (e.g., white background trapped between rigging ropes & trusses)
    if key_interior_white:
        interior_white = (~is_bg) & (lum >= interior_lum_thresh) & (sat <= interior_sat_thresh)
        is_bg |= interior_white

    alpha = np.where(is_bg, 0.0, 255.0).astype(np.float32)
    out_rgb = rgb.astype(np.float32).copy()

    def dilate(mask: np.ndarray) -> np.ndarray:
        m = mask.copy()
        m[1:, :] |= mask[:-1, :]
        m[:-1, :] |= mask[1:, :]
        m[:, 1:] |= mask[:, :-1]
        m[:, :-1] |= mask[:, 1:]
        return m

    # Unmix 2-pixel anti-aliased fringe against dark ink outlines (both exterior and rope gaps!)
    ring1 = dilate(is_bg) & (~is_bg)
    ring2 = dilate(is_bg | ring1) & (~(is_bg | ring1))
    fringe = ring1 | ring2

    ink = 24.0
    fringe_bright = fringe & (lum > 72.0) & (sat < 32.0)
    est_a = np.clip((255.0 - lum) / (255.0 - ink), 0.0, 1.0)
    alpha[fringe_bright] = est_a[fringe_bright] * 255.0
    safe_a = np.maximum(est_a, 0.05)
    for c in range(3):
        ch = out_rgb[:, :, c]
        unmixed = np.clip((ch - 255.0 * (1.0 - est_a)) / safe_a, 0.0, 255.0)
        ch[fringe_bright] = np.where(est_a[fringe_bright] < 0.08, ink, unmixed[fringe_bright])
        out_rgb[:, :, c] = ch

    rgba = np.dstack([
        np.clip(out_rgb[:, :, 0], 0, 255).astype(np.uint8),
        np.clip(out_rgb[:, :, 1], 0, 255).astype(np.uint8),
        np.clip(out_rgb[:, :, 2], 0, 255).astype(np.uint8),
        np.clip(alpha, 0, 255).astype(np.uint8),
    ])

    ys, xs = np.where(rgba[:, :, 3] > 8)
    if len(ys) == 0:
        raise ValueError("No opaque pixels found after white-background keying.")
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    return Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")


def place_on_building_canvas(
    sprite: Image.Image,
    draw_w: float,
    draw_h: float,
    ppu: int,
    bottom_pad_tiles: float = 0.06,
    top_pad_tiles: float = 0.08,
    side_pad_tiles: float = 0.08,
) -> Image.Image:
    cw = int(round(draw_w * ppu))
    ch = int(round(draw_h * ppu))
    sw, sh = sprite.size

    max_w = cw - int(round(side_pad_tiles * 2 * ppu))
    max_h = ch - int(round((bottom_pad_tiles + top_pad_tiles) * ppu))
    scale = min(max_w / sw, max_h / sh)
    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    resized = sprite.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    px = (cw - nw) // 2
    py = ch - int(round(bottom_pad_tiles * ppu)) - nh
    canvas.alpha_composite(resized, (px, py))
    return canvas


def make_checker(w: int, h: int, cell: int = 16) -> Image.Image:
    ys, xs = np.indices((h, w))
    grid = ((xs // cell) + (ys // cell)) % 2
    vals = np.where(grid == 0, 52, 82).astype(np.uint8)
    rgb = np.dstack([vals, vals, vals])
    return Image.fromarray(rgb, mode="RGB").convert("RGBA")


def render_ingame_preview(
    tex: Image.Image,
    draw_w: float,
    draw_h: float,
    draw_offset_z: float,
    footprint_w: int,
    footprint_h: int,
    out_path: Path,
) -> None:
    """Render a 1:1 true RimWorld tile-grid preview next to official vanilla 2x2 buildings."""
    W, H = 1520, 820
    canvas = Image.new("RGBA", (W, H), "#232829")
    d = ImageDraw.Draw(canvas)

    f_title = load_font(26, bold=True)
    f_sub = load_font(16)
    f_lbl = load_font(16, bold=True)

    d.text((32, 24), "RimWorld 1:1 地图格对齐与原版画风对照预览", font=f_title, fill="#f0eee6")
    d.text(
        (32, 58),
        f"size=({footprint_w},{footprint_h})  ·  drawSize=({draw_w:g},{draw_h:g})  ·  drawOffset=(0,0,{draw_offset_z:g})  ·  纹理 {tex.width}×{tex.height}px",
        font=f_sub,
        fill="#aeb8b4",
    )

    def draw_map_panel(
        panel_x: int,
        panel_y: int,
        tiles_w: int,
        tiles_h: int,
        cell: int,
        ground_col: str,
        grid_col: str,
        title: str,
        include_vanilla: bool,
    ) -> None:
        pw = tiles_w * cell
        ph = tiles_h * cell
        d.text((panel_x, panel_y - 30), title, font=f_lbl, fill="#dce2dc")
        d.rectangle((panel_x, panel_y, panel_x + pw, panel_y + ph), fill=ground_col, outline="#4a5250", width=2)
        for ix in range(1, tiles_w):
            x = panel_x + ix * cell
            d.line((x, panel_y, x, panel_y + ph), fill=grid_col, width=1)
        for iy in range(1, tiles_h):
            y = panel_y + iy * cell
            d.line((panel_x, y, panel_x + pw, y), fill=grid_col, width=1)

        # Place Balloon 2x2 footprint centered near bottom of grid
        if include_vanilla:
            # 6x6 tile scene: Balloon at cols [2..4), rows [4..6); Vanilla WoodFiredGen at cols [0..2), rows [4..6); SteamHub at cols [4..6), rows [4..6)
            b_cx = panel_x + 3.0 * cell
            b_cz = panel_y + 5.0 * cell  # center of rows 4..6 (tiles z in [-1,+1])
        else:
            # 5x6 tile close-up: Balloon 2x2 at cols [1.5..3.5), rows [4..6)
            b_cx = panel_x + (tiles_w / 2.0) * cell
            b_cz = panel_y + (tiles_h - 1.0) * cell

        # Highlight 2x2 footprint box
        fp_x0 = b_cx - (footprint_w / 2.0) * cell
        fp_x1 = b_cx + (footprint_w / 2.0) * cell
        fp_y0 = b_cz - (footprint_h / 2.0) * cell
        fp_y1 = b_cz + (footprint_h / 2.0) * cell
        d.rectangle((fp_x0, fp_y0, fp_x1, fp_y1), outline="#f0c05a", width=3)

        # Draw vanilla neighbors first (behind/beside) if requested
        if include_vanilla:
            # Vanilla 2x2 WoodFiredGenerator to the left of Balloon (cols 0..2, rows 4..6)
            try:
                wfg = load_dds_from_zip(
                    DEFAULT_RIMWORLD_DIR / "Assets.zip",
                    "Resources/Textures/Things/Building/Power/WoodFiredGenerator.psd.dds.split",
                )
                wfg_r = wfg.resize((2 * cell, 2 * cell), Image.Resampling.LANCZOS)
                canvas.alpha_composite(wfg_r, (int(panel_x), int(panel_y + 4 * cell)))
            except Exception:
                pass
            # Vanilla 2x2 ToxifierGenerator at top-left (cols 0..2, rows 2..4)
            try:
                tox = load_dds_from_zip(
                    DEFAULT_RIMWORLD_DIR / "Data/Biotech/Assets.zip",
                    "Textures/Things/Building/Power/ToxifierGenerator.png.dds.split",
                )
                tox_r = tox.resize((2 * cell, 2 * cell), Image.Resampling.LANCZOS)
                canvas.alpha_composite(tox_r, (int(panel_x), int(panel_y + 2 * cell)))
            except Exception:
                pass
            # LastAutumn SteamHub (2x2, drawSize=(2.25, 3.25), drawOffset=(0,0,0.9375)) to the right (cols 4..6, rows 4..6)
            hub_path = REPO_ROOT / "Textures/Things/Building/LastAutumn/SteamHub/SteamHub.png"
            if hub_path.exists():
                hub = Image.open(hub_path).convert("RGBA")
                hw = int(round(2.25 * cell))
                hh = int(round(3.25 * cell))
                hub_r = hub.resize((hw, hh), Image.Resampling.LANCZOS)
                h_cx = panel_x + 5.0 * cell
                h_cz = panel_y + 5.0 * cell
                hx = int(round(h_cx - hw / 2.0))
                hy = int(round(h_cz - (0.9375 + 3.25 / 2.0) * cell))
                canvas.alpha_composite(hub_r, (hx, hy))

        # Draw Balloon using exact RimWorld drawSize + drawOffset formula
        bw = int(round(draw_w * cell))
        bh = int(round(draw_h * cell))
        b_img = tex.resize((bw, bh), Image.Resampling.LANCZOS)
        bx = int(round(b_cx - bw / 2.0))
        by = int(round(b_cz - (draw_offset_z + draw_h / 2.0) * cell))
        canvas.alpha_composite(b_img, (bx, by))

        # Re-stroke yellow 2x2 footprint dashed outline lightly on top so alignment is crystal clear
        d.rectangle((fp_x0, fp_y0, fp_x1, fp_y1), outline="#f0c05a", width=2)

    # Left panel: 5x6 soil tile close-up (cell=106)
    draw_map_panel(
        panel_x=36,
        panel_y=130,
        tiles_w=5,
        tiles_h=6,
        cell=106,
        ground_col="#7c7563",
        grid_col="#6d6656",
        title="土壤地面 · 黄框 = 2×2 实际占地格",
        include_vanilla=False,
    )

    # Right panel: 7x6 snowy/winter Last Autumn map comparison with vanilla 2x2 buildings + SteamHub
    draw_map_panel(
        panel_x=610,
        panel_y=130,
        tiles_w=7,
        tiles_h=6,
        cell=106,
        ground_col="#c8d2d8",
        grid_col="#b4c0c7",
        title="雪地地图 1:1 实景对照（左：原版 2×2 发电机 · 中：热气球 · 右：蒸汽枢纽）",
        include_vanilla=True,
    )

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path, format="PNG")


def main() -> None:
    parser = argparse.ArgumentParser(description="Export generated RimWorld building image to RGBA PNG.")
    parser.add_argument("--input", type=Path, required=True, help="Generated building image on pure #FFFFFF.")
    parser.add_argument("--out", type=Path, required=True, help="Destination PNG path.")
    parser.add_argument("--draw-w", type=float, default=3.25, help="RimWorld drawSize.x in tiles (default: 3.25).")
    parser.add_argument("--draw-h", type=float, default=4.5, help="RimWorld drawSize.y in tiles (default: 4.5).")
    parser.add_argument("--draw-offset-z", type=float, default=1.25, help="RimWorld drawOffset.z in tiles (default: 1.25).")
    parser.add_argument("--footprint-w", type=int, default=2, help="Building footprint width in tiles (default: 2).")
    parser.add_argument("--footprint-h", type=int, default=2, help="Building footprint height in tiles (default: 2).")
    parser.add_argument("--ppu", type=int, default=192, help="Pixels per tile in exported PNG (default: 192 -> 624x864).")
    parser.add_argument("--icon-out", type=Path, default=None, help="Optional path for a square 256x256 MenuIcon/WorldObject icon PNG.")
    parser.add_argument("--icon-size", type=int, default=256, help="Square icon canvas size (default: 256).")
    parser.add_argument("--no-interior-key", action="store_true", help="Disable keying enclosed interior pure-white gaps.")
    parser.add_argument("--preview-dir", type=Path, default=None, help="Optional directory for checkerboard and in-game previews.")
    args = parser.parse_args()

    img = Image.open(args.input).convert("RGB")
    rgb = np.array(img)
    sprite = key_white_background(rgb, key_interior_white=not args.no_interior_key)
    out_tex = place_on_building_canvas(sprite, args.draw_w, args.draw_h, args.ppu)

    args.out.parent.mkdir(parents=True, exist_ok=True)
    out_tex.save(args.out, format="PNG")
    print(f"Wrote {args.out} (raw sprite {sprite.size} -> {out_tex.size})")

    if args.icon_out is not None:
        icon_canvas = place_on_building_canvas(
            sprite,
            draw_w=1.0,
            draw_h=1.0,
            ppu=args.icon_size,
            bottom_pad_tiles=0.05,
            top_pad_tiles=0.05,
            side_pad_tiles=0.05,
        )
        args.icon_out.parent.mkdir(parents=True, exist_ok=True)
        icon_canvas.save(args.icon_out, format="PNG")
        print(f"Wrote {args.icon_out} ({icon_canvas.size})")

    if args.preview_dir is not None:
        args.preview_dir.mkdir(parents=True, exist_ok=True)
        stem = args.out.stem

        # Dark checkerboard preview
        chk = make_checker(out_tex.width + 64, out_tex.height + 64)
        chk.alpha_composite(out_tex, (32, 32))
        chk_path = args.preview_dir / f"{stem}_checker_preview.png"
        chk.convert("RGB").save(chk_path, format="PNG")
        print(f"Wrote {chk_path}")

        # In-game 1:1 grid & vanilla comparison preview
        ingame_path = args.preview_dir / f"{stem}_ingame_preview.png"
        render_ingame_preview(
            out_tex,
            args.draw_w,
            args.draw_h,
            args.draw_offset_z,
            args.footprint_w,
            args.footprint_h,
            ingame_path,
        )
        print(f"Wrote {ingame_path}")


if __name__ == "__main__":
    main()
