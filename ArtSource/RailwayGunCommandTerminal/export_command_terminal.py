"""Export 4-view Kingdom Railway Gun Command Terminal sprites to game-ready RimWorld PNGs.

Reuses the border flood-fill + 2-pixel dark-ink fringe unmixing method from
RatkinApparelWorkflow & VanillaBuildingWorkflow, preserving bright interior details
(cream gauges, parchment polar plotting chart) while eliminating white halos.

Outputs (128 px/tile, matching KingdomRailwayGun.png and GearedCoalDrill):
  - RailwayGunCommandTerminal_south.png    (384x256 RGBA, 3x2)
  - RailwayGunCommandTerminal_north.png    (384x256 RGBA, 3x2)
  - RailwayGunCommandTerminal_east.png     (256x384 RGBA, 2x3)
  - RailwayGunCommandTerminal_west.png     (256x384 RGBA, 2x3, mirrored from east)
  - RailwayGunCommandTerminal_MenuIcon.png (256x256 RGBA)
  - Checkerboard & 1:1 in-game comparison previews (against KingdomRailwayGun & vanilla CommsConsole).
"""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageOps

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "ArtSource" / "VanillaItemWorkflow"))
from build_references import DEFAULT_RIMWORLD_DIR, load_dds_from_zip  # noqa: E402


def key_exterior_white(
    rgb: np.ndarray,
    lum_thresh: float = 240.0,
    sat_thresh: float = 16.0,
) -> Image.Image:
    """Exterior border flood-fill white keying + 2px dark-ink fringe unmixing."""
    h, w, _ = rgb.shape
    r = rgb[:, :, 0].astype(np.float32)
    g = rgb[:, :, 1].astype(np.float32)
    b = rgb[:, :, 2].astype(np.float32)
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)

    bg_cand = (lum >= lum_thresh) & (sat <= sat_thresh)
    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()

    for x in range(w):
        if bg_cand[0, x] and not visited[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if bg_cand[h - 1, x] and not visited[h - 1, x]:
            visited[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if bg_cand[y, 0] and not visited[y, 0]:
            visited[y, 0] = True
            q.append((y, 0))
        if bg_cand[y, w - 1] and not visited[y, w - 1]:
            visited[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and bg_cand[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    alpha = np.where(visited, 0.0, 255.0).astype(np.float32)
    out_rgb = rgb.astype(np.float32).copy()

    def dilate(mask: np.ndarray) -> np.ndarray:
        m = mask.copy()
        m[1:, :] |= mask[:-1, :]
        m[:-1, :] |= mask[1:, :]
        m[:, 1:] |= mask[:, :-1]
        m[:, :-1] |= mask[:, 1:]
        return m

    ring1 = dilate(visited) & (~visited)
    ring2 = dilate(visited | ring1) & (~(visited | ring1))
    fringe = ring1 | ring2

    ink = 22.0
    fringe_bright = fringe & (lum > 72.0) & (sat < 34.0)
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
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    return Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")


def place_centered(
    sprite: Image.Image,
    cw: int,
    ch: int,
    pad_x: int,
    pad_top: int,
    pad_bottom: int,
    vertical_center: bool = False,
) -> Image.Image:
    sw, sh = sprite.size
    max_w = cw - pad_x * 2
    max_h = ch - pad_top - pad_bottom
    scale = min(max_w / sw, max_h / sh)
    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    resized = sprite.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    px = (cw - nw) // 2
    py = pad_top + (max_h - nh) // 2 if vertical_center else ch - pad_bottom - nh
    canvas.alpha_composite(resized, (px, py))
    return canvas


def make_checker(w: int, h: int, cell: int = 16) -> Image.Image:
    ys, xs = np.indices((h, w))
    grid = ((xs // cell) + (ys // cell)) % 2
    vals = np.where(grid == 0, 50, 82).astype(np.uint8)
    return Image.fromarray(np.dstack([vals, vals, vals]), mode="RGB").convert("RGBA")


def render_checker_preview(
    views: dict[str, Image.Image],
    icon: Image.Image,
    out_path: Path,
) -> None:
    # Row 1: south (384x256), north (384x256), icon (256x256)
    # Row 2: east (256x384), west (256x384)
    w = 384 * 2 + 256 + 48 * 4
    h = 256 + 384 + 48 * 3
    chk = make_checker(w, h)
    chk.alpha_composite(views["south"], (48, 48))
    chk.alpha_composite(views["north"], (48 * 2 + 384, 48))
    chk.alpha_composite(icon, (48 * 3 + 384 * 2, 48))
    chk.alpha_composite(views["east"], (48, 48 * 2 + 256))
    chk.alpha_composite(views["west"], (48 * 2 + 256, 48 * 2 + 256))
    out_path.parent.mkdir(parents=True, exist_ok=True)
    chk.convert("RGB").save(out_path, format="PNG")


def render_ingame_preview(views: dict[str, Image.Image], out_path: Path) -> None:
    """1:1 tile-grid preview alongside KingdomRailwayGun (17x5) and vanilla CommsConsole (3x2)."""
    cell = 76
    tiles_w, tiles_h = 19, 10
    pad = 24
    cw = tiles_w * cell + pad * 2
    ch = tiles_h * cell + pad * 2
    canvas = Image.new("RGBA", (cw, ch), "#222628")
    d = ImageDraw.Draw(canvas)

    # Draw snowy ground + steel command-car floor patch
    gx0, gy0 = pad, pad
    gx1, gy1 = pad + tiles_w * cell, pad + tiles_h * cell
    d.rectangle((gx0, gy0, gx1, gy1), fill="#bcc7ce")
    # Command car interior metal floor (rows 0..4, cols 1..18)
    d.rectangle((gx0 + 1 * cell, gy0 + 0 * cell, gx0 + 18 * cell, gy0 + 4 * cell), fill="#676b6d")

    for ix in range(tiles_w + 1):
        x = gx0 + ix * cell
        d.line((x, gy0, x, gy1), fill="#95a1a8", width=1)
    for iy in range(tiles_h + 1):
        y = gy0 + iy * cell
        d.line((gx0, y, gx1, y), fill="#95a1a8", width=1)

    def draw_tile_sprite(img: Image.Image, col: int, row: int, tw: int, th: int, highlight: str | None = None) -> None:
        r = img.resize((tw * cell, th * cell), Image.Resampling.LANCZOS)
        x = gx0 + col * cell
        y = gy0 + row * cell
        canvas.alpha_composite(r, (x, y))
        if highlight:
            d.rectangle((x, y, x + tw * cell, y + th * cell), outline=highlight, width=2)

    # Row 1..3: south, north, east, west + vanilla CommsConsole_south side by side
    draw_tile_sprite(views["south"], 2, 1, 3, 2, "#f0c05a")
    draw_tile_sprite(views["north"], 6, 1, 3, 2, "#f0c05a")
    draw_tile_sprite(views["east"], 10, 1, 2, 3, "#f0c05a")
    draw_tile_sprite(views["west"], 13, 1, 2, 3, "#f0c05a")

    try:
        vanilla_comms = load_dds_from_zip(
            DEFAULT_RIMWORLD_DIR / "Assets.zip",
            "Resources/Textures/Things/Building/Misc/CommsConsole_south.psd.dds.split",
        )
        draw_tile_sprite(vanilla_comms, 15, 1, 3, 2, "#6ec6ff")
    except Exception:
        pass

    # Bottom half: KingdomRailwayGun (17x5) at col 1, row 5 for direct palette & line-weight comparison
    gun_path = REPO_ROOT / "Textures/Things/Building/LastAutumn/KingdomRailwayGun.png"
    if gun_path.exists():
        gun = Image.open(gun_path).convert("RGBA")
        draw_tile_sprite(gun, 1, 5, 17, 5, "#d86b7a")

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path, format="PNG")


def main() -> None:
    parser = argparse.ArgumentParser(description="Export 4-view Kingdom Railway Gun Command Terminal PNGs.")
    parser.add_argument(
        "--raw-dir",
        type=Path,
        default=REPO_ROOT / "ArtSource/RailwayGunCommandTerminal/raw",
    )
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=REPO_ROOT / "Textures/Things/Building/LastAutumn/RailwayGunCommandTerminal",
    )
    parser.add_argument(
        "--preview-dir",
        type=Path,
        default=REPO_ROOT / ".scratch/railway-gun-command-terminal",
    )
    parser.add_argument("--ppu", type=int, default=128)
    args = parser.parse_args()

    south_raw = np.array(Image.open(args.raw_dir / "RailwayGunCommandTerminal_south_raw.jpg").convert("RGB"))
    north_raw = np.array(Image.open(args.raw_dir / "RailwayGunCommandTerminal_north_raw.jpg").convert("RGB"))
    east_raw = np.array(Image.open(args.raw_dir / "RailwayGunCommandTerminal_east_raw.jpg").convert("RGB"))

    south_sp = key_exterior_white(south_raw)
    north_sp = key_exterior_white(north_raw)
    east_sp = key_exterior_white(east_raw)
    west_sp = ImageOps.mirror(east_sp)

    ppu = args.ppu
    # Align desk body proportions consistently across all 4 rotations inside 3x2 / 2x3 footprints
    views = {
        "south": place_centered(south_sp, 3 * ppu, 2 * ppu, pad_x=10, pad_top=2, pad_bottom=8),
        "north": place_centered(north_sp, 3 * ppu, 2 * ppu, pad_x=18, pad_top=22, pad_bottom=14),
        "east": place_centered(east_sp, 2 * ppu, 3 * ppu, pad_x=12, pad_top=14, pad_bottom=14, vertical_center=True),
        "west": place_centered(west_sp, 2 * ppu, 3 * ppu, pad_x=12, pad_top=14, pad_bottom=14, vertical_center=True),
    }

    args.out_dir.mkdir(parents=True, exist_ok=True)
    for name, img in views.items():
        p = args.out_dir / f"RailwayGunCommandTerminal_{name}.png"
        img.save(p, format="PNG")
        print(f"Wrote {p} ({img.size})")

    icon = place_centered(south_sp, 256, 256, pad_x=14, pad_top=14, pad_bottom=14, vertical_center=True)
    icon_path = args.out_dir / "RailwayGunCommandTerminal_MenuIcon.png"
    icon.save(icon_path, format="PNG")
    print(f"Wrote {icon_path} ({icon.size})")

    render_checker_preview(views, icon, args.preview_dir / "RailwayGunCommandTerminal_checker_preview.png")
    render_ingame_preview(views, args.preview_dir / "RailwayGunCommandTerminal_ingame_preview.png")
    print("Wrote verification previews to", args.preview_dir)


if __name__ == "__main__":
    main()
