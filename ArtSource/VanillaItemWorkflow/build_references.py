"""Build stitched horizontal reference strips from vanilla RimWorld item textures.

Reads directly from RimWorld 1.7's Core and Biotech Assets.zip archives
(.dds.split BC7 stream-split textures), rejoins the BC7 blocks via
Waylith's Bc7StreamSplit.TryJoin algorithm, decodes via Pillow's DDS reader,
and packs 3 vanilla items per strip on a pure solid #FFFFFF background so we
can supply 3 strips x 3 items = 9 official RimWorld item references within
image-generator's maxItems=3 limit.
"""

from __future__ import annotations

import argparse
import io
import struct
import zipfile
from pathlib import Path
from PIL import Image

DEFAULT_RIMWORLD_DIR = Path(r"C:\SteamLibrary\steamapps\common\RimWorld")
DEFAULT_OUT_DIR = Path("ArtSource/VanillaItemWorkflow/References")

# Each strip packs 3 vanilla items as (archive_rel_path, internal_zip_path)
DEFAULT_STRIPS: dict[str, list[tuple[str, str]]] = {
    "Vanilla_ComponentsAndCores": [
        ("Assets.zip", "Resources/Textures/Things/Item/Resource/ComponentIndustrial/ComponentIndustrial.psd.dds.split"),
        ("Assets.zip", "Resources/Textures/Things/Item/Resource/ComponentSpacer/ComponentSpacer.psd.dds.split"),
        ("Assets.zip", "Resources/Textures/Things/Item/Equipment/Special/BroadshieldCore.psd.dds.split"),
    ],
    "Vanilla_TechDevices": [
        ("Assets.zip", "Resources/Textures/Things/Item/Equipment/WeaponSpecial/OrbitalTargeter.psd.dds.split"),
        ("Assets.zip", "Resources/Textures/Things/Item/Special/AIPersonaCore.psd.dds.split"),
        ("Assets.zip", "Resources/Textures/Things/Item/Special/SubpersonaCoreTechprof.psd.dds.split"),
    ],
    "Vanilla_ChipsAndSubcores": [
        ("Data/Biotech/Assets.zip", "Textures/Things/Item/Resource/SignalChip.png.dds.split"),
        ("Data/Biotech/Assets.zip", "Textures/Things/Item/Resource/PowerfocusChip.png.dds.split"),
        ("Data/Biotech/Assets.zip", "Textures/Things/Item/Resource/SubcoreHigh.png.dds.split"),
    ],
}

_ORDER = (9, 6, 10, 5, 1, 3, 4, 0, 2, 7, 8)
_ENDPOINT_BYTES = (8, 8, 8, 8, 8, 9, 9, 8, 8, 6, 7)
_INDEX_BYTES = (8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 4)


def _join_rgb(e: memoryview, position: int) -> int:
    g0 = e[2]
    g1 = (e[3] + g0) & 0x7F
    vals = (
        (e[0] + g0) & 0x7F,
        (e[1] + g1) & 0x7F,
        g0,
        g1,
        (e[4] + g0) & 0x7F,
        (e[5] + g1) & 0x7F,
    )
    out = 0
    for i, v in enumerate(vals):
        out |= v << (position + 7 * i)
    return out


def _unpad(padded: int) -> int:
    return (padded & 1) | ((padded >> 1) & 0x7FFFFFFE)


def unsplit_bc7_dds(data: bytes) -> bytes:
    """Rejoin a RimWorld 1.7 .dds.split file into a standard BC7 DDS byte buffer."""
    magic, _size, _flags, height, width, _pitch, _depth, mips = struct.unpack_from("<4s7I", data, 0)
    if magic != b"DDS ":
        raise ValueError(f"Not a DDS stream: {magic!r}")
    _pf_size, _pf_flags, fourcc = struct.unpack_from("<2I4s", data, 76)
    header_len = 148 if fourcc == b"DX10" else 128

    # Compute total BC7 block count across mip levels
    num_mips = max(1, mips)
    total_blocks = 0
    mw, mh = width, height
    for _ in range(num_mips):
        total_blocks += max(1, (mw + 3) // 4) * max(1, (mh + 3) // 4)
        mw = max(1, mw // 2)
        mh = max(1, mh // 2)

    split = memoryview(data)[header_len:]
    cmds = split[:total_blocks]
    counts = [0] * 11
    for b in cmds:
        if b >= 11:
            raise ValueError(f"Invalid BC7 split command byte: {b}")
        counts[b] += 1

    endpoint_at = [0] * 11
    index_at = [0] * 11
    offset = total_blocks
    for idx in _ORDER:
        endpoint_at[idx] = offset
        offset += counts[idx] * _ENDPOINT_BYTES[idx]
    for idx in _ORDER:
        index_at[idx] = offset
        offset += counts[idx] * _INDEX_BYTES[idx]
    if offset != len(split):
        raise ValueError(f"Split payload size mismatch: expected {offset}, got {len(split)}")

    blocks = bytearray(total_blocks * 16)
    mask64 = (1 << 64) - 1

    for j in range(total_blocks):
        cmd = cmds[j]
        eb = _ENDPOINT_BYTES[cmd]
        ib = _INDEX_BYTES[cmd]
        ep = split[endpoint_at[cmd] : endpoint_at[cmd] + eb]
        ix = split[index_at[cmd] : index_at[cmd] + ib]
        endpoint_at[cmd] += eb
        index_at[cmd] += ib

        if cmd == 6:
            low = (
                0x40
                | _join_rgb(ep, 7)
                | (ep[6] << 49)
                | (ep[7] << 56)
                | (ep[8] << 63)
            ) & mask64
            high = struct.unpack_from("<Q", ix, 0)[0]
        elif cmd == 9:
            low = (0x40 | _join_rgb(ep, 7) | 0xFFFE000000000000) & mask64
            high = struct.unpack_from("<Q", ix, 0)[0]
        elif cmd == 5:
            low = (
                0x20
                | (ep[0] << 6)
                | _join_rgb(ep[1:], 8)
                | (ep[7] << 50)
                | (ep[8] << 58)
            ) & mask64
            i0, i1 = struct.unpack_from("<2I", ix, 0)
            high = ((ep[8] >> 6) | (_unpad(i0) << 2) | (_unpad(i1) << 33)) & mask64
        elif cmd == 10:
            low = (0x20 | _join_rgb(ep, 8) | 0x03FC000000000000 | (ep[6] << 58)) & mask64
            i0 = struct.unpack_from("<I", ix, 0)[0]
            high = ((ep[6] >> 6) | (_unpad(i0) << 2)) & mask64
        else:
            low = struct.unpack_from("<Q", ep, 0)[0]
            high = struct.unpack_from("<Q", ix, 0)[0]

        struct.pack_into("<2Q", blocks, j * 16, low, high)

    return data[:header_len] + bytes(blocks)


def load_dds_from_zip(zip_path: Path, internal_path: str) -> Image.Image:
    if not zip_path.exists():
        raise FileNotFoundError(f"Missing RimWorld archive: {zip_path}")
    with zipfile.ZipFile(zip_path, "r") as zf:
        raw = zf.read(internal_path)
    dds_bytes = unsplit_bc7_dds(raw) if internal_path.endswith(".dds.split") else raw
    return Image.open(io.BytesIO(dds_bytes)).convert("RGBA")


def build_strip(
    rimworld_dir: Path,
    strip_name: str,
    entries: list[tuple[str, str]],
    out_dir: Path,
    cell_size: int = 256,
    pad: int = 20,
) -> Path:
    n = len(entries)
    canvas = Image.new("RGBA", (cell_size * n, cell_size), (255, 255, 255, 255))
    inner = cell_size - pad * 2

    for i, (arc_rel, inner_path) in enumerate(entries):
        img = load_dds_from_zip(rimworld_dir / arc_rel, inner_path)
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
    parser = argparse.ArgumentParser(description="Build 3 vanilla RimWorld item reference strips.")
    parser.add_argument(
        "--rimworld-dir",
        type=Path,
        default=DEFAULT_RIMWORLD_DIR,
        help="Path to RimWorld installation folder.",
    )
    parser.add_argument(
        "--out-dir",
        type=Path,
        default=DEFAULT_OUT_DIR,
        help="Directory to write stitched reference strips.",
    )
    parser.add_argument(
        "--cell-size",
        type=int,
        default=256,
        help="Square cell size per item in the strip (default: 256).",
    )
    args = parser.parse_args()

    for name, entries in DEFAULT_STRIPS.items():
        out_path = build_strip(args.rimworld_dir, name, entries, args.out_dir, args.cell_size)
        print(f"SAVED: {out_path.resolve()}")


if __name__ == "__main__":
    main()
