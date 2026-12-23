"""Build 3 horizontal weapon reference strips for Rebel firearm generation.

Combines official RimWorld vanilla ranged weapons (decoded directly from
RimWorld 1.7's Assets.zip .dds.split BC7 archives), NewRatkinPlus horizontal
firearms, and Last Autumn's existing RebelEliteSniperRifle into 3 pure-#FFFFFF
strips (3 weapons each = 9 weapon style references within image-generator's
maxItems=3 limit).
"""

from __future__ import annotations

import argparse
import sys
from pathlib import Path
from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO_ROOT / "ArtSource" / "VanillaItemWorkflow"))
from build_references import DEFAULT_RIMWORLD_DIR, load_dds_from_zip  # noqa: E402

DEFAULT_RATKIN_WEAPON_DIR = Path(
    r"C:\SteamLibrary\steamapps\workshop\content\294100\1578693166"
    r"\1.6\Released\Contents\Textures\Weapon"
)
DEFAULT_OUT_DIR = REPO_ROOT / "ArtSource" / "RebelWeaponWorkflow" / "References"


def load_source_image(spec: tuple[str, str], rimworld_dir: Path, ratkin_dir: Path) -> Image.Image:
    kind, ref = spec
    if kind == "vanilla":
        return load_dds_from_zip(rimworld_dir / "Assets.zip", ref)
    if kind == "ratkin":
        return Image.open(ratkin_dir / ref).convert("RGBA")
    if kind == "local":
        return Image.open(REPO_ROOT / ref).convert("RGBA")
    raise ValueError(f"Unknown source kind: {kind}")


DEFAULT_STRIPS: dict[str, list[tuple[str, str]]] = {
    "Vanilla_RiflesAndLMG": [
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/BoltActionRifle.png.dds.split"),
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/AssaultRifle.png.dds.split"),
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/LMG.png.dds.split"),
    ],
    "Vanilla_SMGAndShotguns": [
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/HeavySMG.png.dds.split"),
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/Shotgun.png.dds.split"),
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/ChainShotgun.png.dds.split"),
    ],
    "RebelAndRatkin_Firearms": [
        ("local", "Textures/Things/Item/LastAutumn/RebelEliteSniperRifle.png"),
        ("vanilla", "Resources/Textures/Things/Item/Equipment/WeaponRanged/SniperRifle.png.dds.split"),
        ("ratkin", "RK_Texture_WeaponBolter.png"),
    ],
}


def build_strip(
    strip_name: str,
    entries: list[tuple[str, str]],
    rimworld_dir: Path,
    ratkin_dir: Path,
    out_dir: Path,
    cell_size: int = 256,
    pad: int = 18,
) -> Path:
    n = len(entries)
    canvas = Image.new("RGBA", (cell_size * n, cell_size), (255, 255, 255, 255))
    inner = cell_size - pad * 2

    for i, spec in enumerate(entries):
        img = load_source_image(spec, rimworld_dir, ratkin_dir)
        bbox = img.getbbox()
        if bbox:
            img = img.crop(bbox)
        sw, sh = img.size
        scale = min(inner / sw, inner / sh)
        nw = max(1, int(round(sw * scale)))
        nh = max(1, int(round(sh * scale)))
        resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
        px = i * cell_size + (cell_size - nw) // 2
        py = (cell_size - nh) // 2
        canvas.alpha_composite(resized, (px, py))

    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / f"{strip_name}.png"
    canvas.convert("RGB").save(out_path, format="PNG")
    return out_path


def main() -> None:
    parser = argparse.ArgumentParser(description="Build 3 RimWorld/Rebel weapon reference strips.")
    parser.add_argument("--rimworld-dir", type=Path, default=DEFAULT_RIMWORLD_DIR)
    parser.add_argument("--ratkin-dir", type=Path, default=DEFAULT_RATKIN_WEAPON_DIR)
    parser.add_argument("--out-dir", type=Path, default=DEFAULT_OUT_DIR)
    parser.add_argument("--cell-size", type=int, default=256)
    args = parser.parse_args()

    for name, entries in DEFAULT_STRIPS.items():
        out_path = build_strip(name, entries, args.rimworld_dir, args.ratkin_dir, args.out_dir, args.cell_size)
        print(f"SAVED: {out_path.resolve()}")


if __name__ == "__main__":
    main()
