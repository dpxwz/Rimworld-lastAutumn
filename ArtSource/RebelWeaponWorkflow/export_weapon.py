"""Export generated RimWorld rebel weapon images to transparent game-ready PNGs.

Also builds per-weapon dark-checkerboard previews and an optional combined
showcase contact sheet (2x + 1x native RimWorld size) for easy visual review.
"""

from __future__ import annotations

import argparse
from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw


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

    # Also key enclosed pure-white holes (e.g. inside trigger guards, handguards, cable loops)
    # Only key enclosed near-pure-white pockets that are NOT large bright snow-camo panels:
    # We keep flood-fill conservative by default so snow-white painted stocks/shrouds stay opaque!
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


def place_centered(sprite: Image.Image, canvas_size: int, fill_ratio: float = 0.90) -> Image.Image:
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


def key_enclosed_pure_white_holes(
    rgba_img: Image.Image,
    min_lum: float = 248.0,
    max_sat: float = 8.0,
    max_area_ratio: float = 0.035,
) -> Image.Image:
    """Optionally punch out tiny enclosed pure-#FFFFFF holes (like inside trigger guards)
    while leaving off-white snow-camo panels (#E8ECEF / #DCE0E3) intact."""
    arr = np.array(rgba_img)
    h, w, _ = arr.shape
    r = arr[:, :, 0].astype(np.float32)
    g = arr[:, :, 1].astype(np.float32)
    b = arr[:, :, 2].astype(np.float32)
    a = arr[:, :, 3]
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)

    cand = (a > 200) & (lum >= min_lum) & (sat <= max_sat)
    visited = np.zeros((h, w), dtype=bool)
    max_pixels = int(h * w * max_area_ratio)

    punched = np.zeros((h, w), dtype=bool)
    for y in range(h):
        for x in range(w):
            if not cand[y, x] or visited[y, x]:
                continue
            comp: list[tuple[int, int]] = []
            q: deque[tuple[int, int]] = deque([(y, x)])
            visited[y, x] = True
            touches_border = False
            while q:
                cy, cx = q.popleft()
                comp.append((cy, cx))
                if cy == 0 or cy == h - 1 or cx == 0 or cx == w - 1:
                    touches_border = True
                for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                    if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and cand[ny, nx]:
                        visited[ny, nx] = True
                        q.append((ny, nx))
            if not touches_border and 4 <= len(comp) <= max_pixels:
                for cy, cx in comp:
                    punched[cy, cx] = True

    if not punched.any():
        return rgba_img

    out_rgb = arr[:, :, :3].astype(np.float32)
    alpha = arr[:, :, 3].astype(np.float32)
    alpha[punched] = 0.0

    def dilate(mask: np.ndarray) -> np.ndarray:
        m = mask.copy()
        m[1:, :] |= mask[:-1, :]
        m[:-1, :] |= mask[1:, :]
        m[:, 1:] |= mask[:, :-1]
        m[:, :-1] |= mask[:, 1:]
        return m

    ring1 = dilate(punched) & (~punched)
    ring2 = dilate(punched | ring1) & (~(punched | ring1))
    fringe = (ring1 | ring2) & (alpha > 0)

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

    result = np.dstack([
        np.clip(out_rgb[:, :, 0], 0, 255).astype(np.uint8),
        np.clip(out_rgb[:, :, 1], 0, 255).astype(np.uint8),
        np.clip(out_rgb[:, :, 2], 0, 255).astype(np.uint8),
        np.clip(alpha, 0, 255).astype(np.uint8),
    ])
    return Image.fromarray(result, mode="RGBA")


def export_one(
    input_path: Path,
    name: str,
    out_dir: Path,
    size: int = 128,
    fill_ratio: float = 0.90,
    preview_dir: Path | None = None,
    punch_holes: bool = True,
) -> tuple[Path, Image.Image]:
    img = Image.open(input_path).convert("RGB")
    rgb = np.array(img)
    sprite = key_white_background(rgb)
    if punch_holes:
        sprite = key_enclosed_pure_white_holes(sprite)
    out_tex = place_centered(sprite, size, fill_ratio)

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / f"{name}.png"
    out_tex.save(out_path, format="PNG")
    print(f"Wrote {out_path} (raw sprite {sprite.size} -> {size}x{size})")

    if preview_dir is not None:
        preview_dir.mkdir(parents=True, exist_ok=True)
        preview_w = size * 2 + size + 48
        preview_h = size * 2 + 32
        bg = make_checker(preview_w, preview_h)
        bg.alpha_composite(out_tex.resize((size * 2, size * 2), Image.Resampling.NEAREST), (16, 16))
        bg.alpha_composite(out_tex, (size * 2 + 32, 16 + size // 2))
        preview_path = preview_dir / f"{name}_checker_preview.png"
        bg.save(preview_path, format="PNG")
        print(f"Wrote {preview_path}")

    return out_path, out_tex


def build_contact_sheet(
    items: list[tuple[str, Image.Image]],
    out_path: Path,
    cell_scale: int = 2,
    cols: int = 3,
) -> Path:
    if not items:
        raise ValueError("No items to build contact sheet.")
    base_size = items[0][1].size[0]
    disp = base_size * cell_scale
    pad = 24
    label_h = 28
    rows = (len(items) + cols - 1) // cols
    w = cols * (disp + pad) + pad
    h = rows * (disp + label_h + pad) + pad

    sheet = make_checker(w, h, cell=16)
    draw = ImageDraw.Draw(sheet)

    for idx, (label, tex) in enumerate(items):
        r = idx // cols
        c = idx % cols
        x = pad + c * (disp + pad)
        y = pad + r * (disp + label_h + pad)
        draw.rectangle([x - 2, y - 2, x + disp + 2, y + disp + label_h], outline=(210, 210, 210, 255), width=1)
        draw.rectangle([x, y + disp, x + disp, y + disp + label_h], fill=(28, 30, 34, 255))
        scaled = tex.resize((disp, disp), Image.Resampling.NEAREST)
        sheet.alpha_composite(scaled, (x, y))
        draw.text((x + 8, y + disp + 7), label, fill=(240, 240, 240, 255))

    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, format="PNG")
    print(f"Wrote contact sheet: {out_path}")
    return out_path


def main() -> None:
    parser = argparse.ArgumentParser(description="Export generated rebel weapon images to RimWorld PNGs.")
    parser.add_argument("--input", type=Path, required=True)
    parser.add_argument("--name", required=True)
    parser.add_argument("--out-dir", type=Path, required=True)
    parser.add_argument("--size", type=int, default=128)
    parser.add_argument("--fill-ratio", type=float, default=0.90)
    parser.add_argument("--preview-dir", type=Path, default=None)
    parser.add_argument("--no-punch-holes", action="store_true")
    args = parser.parse_args()

    export_one(
        args.input,
        args.name,
        args.out_dir,
        size=args.size,
        fill_ratio=args.fill_ratio,
        preview_dir=args.preview_dir,
        punch_holes=not args.no_punch_holes,
    )


if __name__ == "__main__":
    main()
