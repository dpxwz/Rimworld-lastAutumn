"""Build 3 horizontal 3-view reference strips from NewRatkinPlus Thin apparel.

Packing each outfit's (south, east, north) sprites into a single strip lets us
supply 3 outfits x 3 views = 9 reference views within image-generator's
maxItems=3 limit while locking the 3-column layout and Thin bell silhouette.
"""

import argparse
from pathlib import Path
from PIL import Image

DEFAULT_RATKIN_APPAREL = Path(
    r"C:\SteamLibrary\steamapps\workshop\content\294100\1578693166"
    r"\1.6\Released\Contents\Textures\Apparel"
)
DEFAULT_OUT_DIR = Path("ArtSource/RatkinApparelWorkflow/References")
DEFAULT_OUTFITS = (
    "RK_WinterRobe",
    "RK_ExplorerWear",
    "RK_OrderUniform",
    "RK_BattleSuit",
    "RK_Plate",
    "RK_FlatColorCoat",
    "RK_WorkerWear",
    "RK_WhiteCoat",
    "RK_Cardigan",
    "RK_RoyalRobe",
)
VIEWS = ("south", "east", "north")


def build_strip(apparel_dir: Path, outfit: str, out_dir: Path, crop_top_ratio: float) -> Path:
    imgs = []
    for view in VIEWS:
        path = apparel_dir / f"{outfit}_Thin_{view}.png"
        if not path.exists():
            raise FileNotFoundError(f"Missing reference texture: {path}")
        imgs.append(Image.open(path).convert("RGBA"))

    w, h = imgs[0].size
    crop_top = int(round(h * crop_top_ratio))
    crop_h = h - crop_top

    canvas = Image.new("RGBA", (w * 3, crop_h), (255, 255, 255, 255))
    for i, img in enumerate(imgs):
        cropped = img.crop((0, crop_top, w, h))
        canvas.alpha_composite(cropped, (i * w, 0))
        img.close()

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / f"{outfit}_3view.png"
    canvas.convert("RGB").save(out_path, format="PNG")
    return out_path


def main() -> None:
    parser = argparse.ArgumentParser(description="Stitch 3 NewRatkinPlus 3-view reference strips.")
    parser.add_argument(
        "--apparel-dir",
        type=Path,
        default=DEFAULT_RATKIN_APPAREL,
        help="Path to NewRatkinPlus Textures/Apparel folder.",
    )
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=DEFAULT_OUT_DIR,
        help="Directory to write the 3 stitched reference strips.",
    )
    parser.add_argument(
        "--outfits",
        nargs="+",
        default=list(DEFAULT_OUTFITS),
        metavar="OUTFIT",
        help="One or more NewRatkinPlus outfit prefixes (without _Thin_<view>.png).",
    )
    parser.add_argument(
        "--crop-top-ratio",
        type=float,
        default=0.28,
        help="Fraction of empty top head-padding to crop (default: 0.28).",
    )
    args = parser.parse_args()

    for outfit in args.outfits:
        out_path = build_strip(args.apparel_dir, outfit, args.out_dir, args.crop_top_ratio)
        print(f"SAVED: {out_path.resolve()}")


if __name__ == "__main__":
    main()
