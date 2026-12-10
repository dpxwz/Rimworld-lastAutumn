"""Export a generated RimWorld item image to a game-ready transparent PNG.

Outputs:
  - <out-dir>/<name>.png (default 128x128 RGBA, centered with clean margin)
  - Optional <preview-dir>/<name>_checker_preview.png (dark checkerboard halo inspection)
"""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image


def key_white_background(crop_rgb: np.ndarray) -> Image.Image:
    h, w, _ = crop_rgb.shape
    r = crop_rgb[:, :, 0].astype(np.float32)
    g = crop_rgb[:, :, 1].astype(np.float32)
    b = crop_rgb[:, :, 2].astype(np.float32)
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)

    bg_cand = (lum >= 240.0) & (sat <= 18.0)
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
    if len(ys) == 0:
        raise ValueError("No opaque pixels found after white-background keying.")
    y0, y1 = ys.min(), ys.max() + 1
    x0, x1 = xs.min(), xs.max() + 1
    return Image.fromarray(rgba[y0:y1, x0:x1], mode="RGBA")


def place_centered(sprite: Image.Image, canvas_size: int, fill_ratio: float = 0.86) -> Image.Image:
    sw, sh = sprite.size
    target = int(round(canvas_size * fill_ratio))
    scale = min(target / sw, target / sh)
    nw = max(1, int(round(sw * scale)))
    nh = max(1, int(round(sh * scale)))
    resized = sprite.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))
    px = (canvas_size - nw) // 2
    py = (canvas_size - nh) // 2
    canvas.alpha_composite(resized, (px, py))
    return canvas


def make_checker(w: int, h: int, cell: int = 12) -> Image.Image:
    ys, xs = np.indices((h, w))
    grid = ((xs // cell) + (ys // cell)) % 2
    vals = np.where(grid == 0, 56, 86).astype(np.uint8)
    rgb = np.dstack([vals, vals, vals])
    return Image.fromarray(rgb, mode="RGB").convert("RGBA")


def main() -> None:
    parser = argparse.ArgumentParser(description="Export generated item image to RimWorld RGBA PNG.")
    parser.add_argument("--input", type=Path, required=True, help="Generated item image on pure white background.")
    parser.add_argument("--name", required=True, help="Output base filename (e.g. EnergyTowerDecoder).")
    parser.add_argument("--out-dir", type=Path, required=True, help="Destination texture directory.")
    parser.add_argument("--size", type=int, default=128, help="Output square canvas size (default: 128).")
    parser.add_argument("--fill-ratio", type=float, default=0.86, help="Max fraction of canvas width/height occupied (default: 0.86).")
    parser.add_argument("--preview-dir", type=Path, default=None, help="Optional directory to write checkerboard preview.")
    args = parser.parse_args()

    img = Image.open(args.input).convert("RGB")
    rgb = np.array(img)
    sprite = key_white_background(rgb)
    out_tex = place_centered(sprite, args.size, args.fill_ratio)

    args.out_dir.mkdir(parents=True, exist_ok=True)
    out_path = args.out_dir / f"{args.name}.png"
    out_tex.save(out_path, format="PNG")
    print(f"Wrote {out_path} (raw sprite {sprite.size} -> {args.size}x{args.size})")

    if args.preview_dir is not None:
        args.preview_dir.mkdir(parents=True, exist_ok=True)
        # Show 2x nearest-neighbor view + 1x native view side by side on dark checker
        preview_w = args.size * 2 + args.size + 48
        preview_h = args.size * 2 + 32
        bg = make_checker(preview_w, preview_h)
        bg.alpha_composite(out_tex.resize((args.size * 2, args.size * 2), Image.Resampling.NEAREST), (16, 16))
        bg.alpha_composite(out_tex, (args.size * 2 + 32, 16 + args.size // 2))
        preview_path = args.preview_dir / f"{args.name}_checker_preview.png"
        bg.save(preview_path, format="PNG")
        print(f"Wrote {preview_path}")


if __name__ == "__main__":
    main()
