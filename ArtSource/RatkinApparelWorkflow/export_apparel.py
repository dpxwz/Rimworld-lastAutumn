"""Slice a generated 3-view Ratkin apparel sheet into game-ready RimWorld textures.

Outputs:
  - <name>_Thin_south.png (256x256 RGBA)
  - <name>_Thin_east.png  (256x256 RGBA)
  - <name>_Thin_north.png (256x256 RGBA)
  - <name>.png            (72x72 RGBA item icon)
  - Optional dark-checkerboard and Naked_Thin fit-check previews.
"""

import argparse
from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image

DEFAULT_NAKED_THIN_DIR = Path(
    r"C:\SteamLibrary\steamapps\workshop\content\294100\1578693166"
    r"\1.6\Released\Contents\Textures\Things\Ratkin\Body\Thin"
)

DEFAULT_SPECS = {
    "south": {"cx": 128.0, "y_bottom": 226, "h": 140, "max_w": 120},
    "east":  {"cx": 112.0, "y_bottom": 225, "h": 139, "max_w": 116},
    "north": {"cx": 128.0, "y_bottom": 225, "h": 139, "max_w": 120},
}


def find_three_segments(rgb: np.ndarray) -> list[tuple[int, int]]:
    non_white = rgb.min(axis=2) < 235
    col_counts = non_white.sum(axis=0)
    active = col_counts > 5
    segs = []
    in_seg = False
    start = 0
    for x, val in enumerate(active):
        if val and not in_seg:
            in_seg = True
            start = x
        elif not val and in_seg:
            in_seg = False
            if x - start > 30:
                segs.append((start, x))
    if in_seg and len(active) - start > 30:
        segs.append((start, len(active)))
    if len(segs) != 3:
        raise ValueError(f"Expected 3 horizontal views, found {len(segs)}: {segs}")
    return segs


def key_white_background(crop_rgb: np.ndarray) -> Image.Image:
    h, w, _ = crop_rgb.shape
    r = crop_rgb[:, :, 0].astype(np.float32)
    g = crop_rgb[:, :, 1].astype(np.float32)
    b = crop_rgb[:, :, 2].astype(np.float32)
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)

    bg_cand = (lum >= 242.0) & (sat <= 16.0)
    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()

    for x in range(w):
        if bg_cand[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if bg_cand[h - 1, x]:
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
    out_rgb = crop_rgb.astype(np.float32).copy()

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

    ink = 18.0
    fringe_bright = fringe & (lum > 75.0) & (sat < 35.0)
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
    y0, y1 = ys.min(), ys.max() + 1
    x0, x1 = xs.min(), xs.max() + 1
    return Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")


def place_on_canvas(
    sprite: Image.Image,
    canvas_size: int,
    cx: float,
    y_bottom: int,
    target_h: int,
    max_w: int,
) -> Image.Image:
    sw, sh = sprite.size
    scale = min(target_h / sh, max_w / sw)
    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    resized = sprite.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))
    px = int(round(cx - nw / 2.0))
    py = int(round(y_bottom - nh))
    canvas.alpha_composite(resized, (px, py))
    return canvas


def make_checker(w: int, h: int, cell: int = 12) -> Image.Image:
    ys, xs = np.indices((h, w))
    grid = ((xs // cell) + (ys // cell)) % 2
    vals = np.where(grid == 0, 62, 92).astype(np.uint8)
    rgb = np.dstack([vals, vals, vals])
    return Image.fromarray(rgb, mode="RGB").convert("RGBA")


def main() -> None:
    parser = argparse.ArgumentParser(description="Export 3-view Ratkin apparel sheet to RimWorld PNGs.")
    parser.add_argument("--input", type=Path, required=True, help="Generated 3-view horizontal sheet image.")
    parser.add_argument("--name", required=True, help="Apparel base filename (e.g. GuerrillaUniform).")
    parser.add_argument("--out-dir", type=Path, required=True, help="Destination texture directory.")
    parser.add_argument(
        "--preview-dir",
        type=Path,
        default=None,
        help="Optional directory to write checkerboard and Naked_Thin fit-check previews.",
    )
    parser.add_argument(
        "--naked-thin-dir",
        type=Path,
        default=DEFAULT_NAKED_THIN_DIR,
        help="Path to NewRatkinPlus Body/Thin folder for fit-check preview.",
    )
    parser.add_argument("--icon-size", type=int, default=72, help="Ground/UI icon square size (default: 72).")
    args = parser.parse_args()

    img = Image.open(args.input).convert("RGB")
    rgb = np.array(img)
    segs = find_three_segments(rgb)

    args.out_dir.mkdir(parents=True, exist_ok=True)
    views = ("south", "east", "north")
    placed_views: dict[str, Image.Image] = {}
    south_sprite: Image.Image | None = None

    for view, (x0, x1) in zip(views, segs):
        pad = 16
        cx0 = max(0, x0 - pad)
        cx1 = min(rgb.shape[1], x1 + pad)
        sprite = key_white_background(rgb[:, cx0:cx1, :])
        if view == "south":
            south_sprite = sprite
        sp = DEFAULT_SPECS[view]
        out_tex = place_on_canvas(sprite, 256, sp["cx"], sp["y_bottom"], sp["h"], sp["max_w"])
        out_path = args.out_dir / f"{args.name}_Thin_{view}.png"
        out_tex.save(out_path, format="PNG")
        placed_views[view] = out_tex
        print(f"Wrote {out_path} (raw sprite {sprite.size})")

    assert south_sprite is not None
    icon_margin = max(6, round(args.icon_size * 0.11))
    icon_target = args.icon_size - icon_margin * 2
    icon = place_on_canvas(
        south_sprite,
        args.icon_size,
        (args.icon_size - 1) / 2.0,
        args.icon_size - icon_margin,
        icon_target,
        icon_target,
    )
    icon_path = args.out_dir / f"{args.name}.png"
    icon.save(icon_path, format="PNG")
    print(f"Wrote {icon_path}")

    if args.preview_dir is not None:
        args.preview_dir.mkdir(parents=True, exist_ok=True)
        strip = make_checker(256 * 3 + 144, 256)
        for i, view in enumerate(views):
            strip.alpha_composite(placed_views[view], (i * 256, 0))
        strip.alpha_composite(icon.resize((144, 144), Image.Resampling.NEAREST), (256 * 3, 56))
        checker_path = args.preview_dir / f"{args.name}_checker_preview.png"
        strip.save(checker_path, format="PNG")
        print(f"Wrote {checker_path}")

        if args.naked_thin_dir.exists():
            fit = Image.new("RGBA", (256 * 3, 256), (185, 200, 210, 255))
            for i, view in enumerate(views):
                body_path = args.naked_thin_dir / f"Naked_Thin_{view}.png"
                cell = Image.new("RGBA", (256, 256), (185, 200, 210, 255))
                if body_path.exists():
                    cell.alpha_composite(Image.open(body_path).convert("RGBA"))
                cell.alpha_composite(placed_views[view])
                fit.alpha_composite(cell, (i * 256, 0))
            fit_path = args.preview_dir / f"{args.name}_fit_check.png"
            fit.save(fit_path, format="PNG")
            print(f"Wrote {fit_path}")


if __name__ == "__main__":
    main()
