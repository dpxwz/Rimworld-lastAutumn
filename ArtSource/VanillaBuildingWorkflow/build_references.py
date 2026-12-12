"""Build comprehensive vanilla RimWorld building art-style reference sheets.

Reads official RimWorld 1.7 Core and DLC (Biotech, Anomaly, Odyssey) building
textures directly from Assets.zip (.dds.split BC7 stream-split textures),
decodes them with Waylith's Bc7StreamSplit.TryJoin algorithm, and composes
labeled, categorized contact sheets on a neutral mid-grey RimWorld ground tone
so both dark outlines and bright metallic highlights read clearly.

Outputs (by default):
  - ArtSource/VanillaBuildingWorkflow/References/Vanilla_Buildings_Reference.png
      24 representative official RimWorld buildings across 4 categories
      (Power, Heavy Machinery & Tanks, Workbenches & Consoles, Utility & Structures).
  - ArtSource/VanillaBuildingWorkflow/References/Vanilla_PowerAndMachinery_Reference.png
      12 official RimWorld power, heating, and industrial machinery buildings.

Optionally mirrors the generated sheets into `.scratch/vanilla-refs.png` and
`.scratch/generator-refs.png` (`--sync-scratch`) so legacy scratch lookups
always land on representative official vanilla art.
"""

from __future__ import annotations

import argparse
import os
import shutil
import sys
from dataclasses import dataclass
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

# Reuse the verified BC7 .dds.split decoder from VanillaItemWorkflow.
_REPO_ROOT = Path(__file__).resolve().parents[2]
_ITEM_WORKFLOW_DIR = _REPO_ROOT / "ArtSource" / "VanillaItemWorkflow"
if str(_ITEM_WORKFLOW_DIR) not in sys.path:
    sys.path.insert(0, str(_ITEM_WORKFLOW_DIR))

from build_references import DEFAULT_RIMWORLD_DIR, load_dds_from_zip  # noqa: E402

DEFAULT_OUT_DIR = Path("ArtSource/VanillaBuildingWorkflow/References")


@dataclass(frozen=True)
class BuildingRef:
    label: str
    footprint: str
    source: str
    archive: str
    inner_path: str
    tint: tuple[int, int, int] | None = None


MASTER_ROWS: list[tuple[str, list[BuildingRef]]] = [
    (
        "发电与能源  ·  Power & Energy",
        [
            BuildingRef(
                "GeothermalPlant", "6×6", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/GeothermalPlant.psd.dds.split",
            ),
            BuildingRef(
                "WoodFiredGenerator", "2×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/WoodFiredGenerator.psd.dds.split",
            ),
            BuildingRef(
                "SolarCollector", "4×4", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/SolarCollector.psd.dds.split",
            ),
            BuildingRef(
                "Battery", "1×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/Battery_north.psd.dds.split",
            ),
            BuildingRef(
                "ToxifierGenerator", "2×2", "Biotech", "Data/Biotech/Assets.zip",
                "Textures/Things/Building/Power/ToxifierGenerator.png.dds.split",
            ),
            BuildingRef(
                "BioferriteGenerator", "3×2", "Anomaly", "Data/Anomaly/Assets.zip",
                "Textures/Things/Building/BioferriteGenerator/BioferriteGenerator_south.png.dds.split",
            ),
        ],
    ),
    (
        "工业机械与储罐  ·  Industrial Machinery & Tanks",
        [
            BuildingRef(
                "BiofuelRefinery", "3×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/Refinery_south.psd.dds.split",
            ),
            BuildingRef(
                "ElectricSmelter", "3×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/ElectricSmelter_south.psd.dds.split",
            ),
            BuildingRef(
                "DeepDrill", "1×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/DeepDrill.png.dds.split",
            ),
            BuildingRef(
                "AtmosphericHeater", "3×3", "Anomaly", "Data/Anomaly/Assets.zip",
                "Textures/Things/Building/AtmosphericHeater/AtmosphericHeater_A.png.dds.split",
            ),
            BuildingRef(
                "LargeChemfuelTank", "3×3", "Odyssey", "Data/Odyssey/Assets.zip",
                "Textures/Things/Building/LargeChemfuelTank/LargeChemfuelTank_south.png.dds.split",
            ),
            BuildingRef(
                "FuelOptimizer", "2×2", "Odyssey", "Data/Odyssey/Assets.zip",
                "Textures/Things/Building/FuelOptimizer/FuelOptimizer_south.png.dds.split",
            ),
        ],
    ),
    (
        "工作台与技术设备  ·  Workbenches & Consoles",
        [
            BuildingRef(
                "TableMachining", "3×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/TableMachining_south.psd.dds.split",
            ),
            BuildingRef(
                "FabricationBench", "5×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/FabricationBench_south.psd.dds.split",
            ),
            BuildingRef(
                "ResearchBenchHiTech", "5×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/ResearchBenchHiTech_south.psd.dds.split",
            ),
            BuildingRef(
                "CommsConsole", "3×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/CommsConsole_south.psd.dds.split",
            ),
            BuildingRef(
                "MineralScanner", "3×3", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/LongRangeMineralScanner_south.psd.dds.split",
            ),
            BuildingRef(
                "SubcoreEncoder", "3×2", "Biotech", "Data/Biotech/Assets.zip",
                "Textures/Things/Building/Production/SubcoreEncoder_south.png.dds.split",
            ),
        ],
    ),
    (
        "温控、公用设施与大型结构  ·  Climate, Utility & Structures",
        [
            BuildingRef(
                "Heater", "1×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/TempControl/Heater.psd.dds.split",
            ),
            BuildingRef(
                "Cooler", "1×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/TempControl/Cooler_south.psd.dds.split",
            ),
            BuildingRef(
                "MoisturePump", "1×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/MoisturePump.psd.dds.split",
            ),
            BuildingRef(
                "ToolCabinet", "2×1", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/ToolCabinet_north.psd.dds.split",
                tint=(96, 114, 95),
            ),
            BuildingRef(
                "MultiAnalyzer", "2×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Misc/MultiAnalyzer.psd.dds.split",
            ),
            BuildingRef(
                "ShipReactor", "6×7", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Ship/ShipReactor_north.psd.dds.split",
            ),
        ],
    ),
]


POWER_MACHINERY_ROWS: list[tuple[str, list[BuildingRef]]] = [
    (
        "原版发电设施  ·  Vanilla Power Generators",
        [
            BuildingRef(
                "GeothermalPlant", "6×6", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/GeothermalPlant.psd.dds.split",
            ),
            BuildingRef(
                "WoodFiredGenerator", "2×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/WoodFiredGenerator.psd.dds.split",
            ),
            BuildingRef(
                "ChemfuelGenerator", "2×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/ChemfuelPoweredGenerator.psd.dds.split",
            ),
            BuildingRef(
                "SolarCollector", "4×4", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/SolarCollector.psd.dds.split",
            ),
        ],
    ),
    (
        "现代 DLC 发电与供热  ·  Modern DLC Power & Thermal",
        [
            BuildingRef(
                "ToxifierGenerator", "2×2", "Biotech", "Data/Biotech/Assets.zip",
                "Textures/Things/Building/Power/ToxifierGenerator.png.dds.split",
            ),
            BuildingRef(
                "BioferriteGenerator", "3×2", "Anomaly", "Data/Anomaly/Assets.zip",
                "Textures/Things/Building/BioferriteGenerator/BioferriteGenerator_south.png.dds.split",
            ),
            BuildingRef(
                "AtmosphericHeater", "3×3", "Anomaly", "Data/Anomaly/Assets.zip",
                "Textures/Things/Building/AtmosphericHeater/AtmosphericHeater_A.png.dds.split",
            ),
            BuildingRef(
                "Battery", "1×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Power/Battery_north.psd.dds.split",
            ),
        ],
    ),
    (
        "泵站、储罐与重工反应堆  ·  Pumps, Tanks & Heavy Industrial",
        [
            BuildingRef(
                "BiofuelRefinery", "3×2", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Production/Refinery_south.psd.dds.split",
            ),
            BuildingRef(
                "LargeChemfuelTank", "3×3", "Odyssey", "Data/Odyssey/Assets.zip",
                "Textures/Things/Building/LargeChemfuelTank/LargeChemfuelTank_south.png.dds.split",
            ),
            BuildingRef(
                "FuelOptimizer", "2×2", "Odyssey", "Data/Odyssey/Assets.zip",
                "Textures/Things/Building/FuelOptimizer/FuelOptimizer_south.png.dds.split",
            ),
            BuildingRef(
                "ShipReactor", "6×7", "Core", "Assets.zip",
                "Resources/Textures/Things/Building/Ship/ShipReactor_north.psd.dds.split",
            ),
        ],
    ),
]


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    fonts_dir = Path(os.environ.get("WINDIR", r"C:\Windows")) / "Fonts"
    candidates = (
        ("msyhbd.ttc", "simhei.ttf", "segoeuib.ttf", "arialbd.ttf")
        if bold
        else ("msyh.ttc", "segoeui.ttf", "arial.ttf")
    )
    for name in candidates:
        path = fonts_dir / name
        if path.exists():
            try:
                return ImageFont.truetype(str(path), size)
            except OSError:
                pass
    return ImageFont.load_default()


def render_sheet(
    rimworld_dir: Path,
    title: str,
    subtitle: str,
    rows: list[tuple[str, list[BuildingRef]]],
    out_path: Path,
    card_w: int = 260,
    card_h: int = 250,
    caption_h: int = 46,
) -> Path:
    cols = max(len(items) for _, items in rows)
    outer_pad = 32
    gap_x = 16
    gap_y = 18
    header_h = 84
    section_h = 38

    total_w = outer_pad * 2 + cols * card_w + (cols - 1) * gap_x
    total_h = (
        header_h
        + outer_pad
        + len(rows) * (section_h + card_h)
        + (len(rows) - 1) * gap_y
        + outer_pad
    )

    canvas = Image.new("RGBA", (total_w, total_h), "#212524")
    draw = ImageDraw.Draw(canvas)

    # Top header bar
    draw.rectangle((0, 0, total_w, header_h), fill="#181c1b")
    draw.rectangle((outer_pad, 20, outer_pad + 6, header_h - 20), fill="#b87d4b")
    draw.text((outer_pad + 20, 20), title, font=load_font(26, bold=True), fill="#f0eee6")
    draw.text((outer_pad + 20, 52), subtitle, font=load_font(15), fill="#a8b0aa")

    section_font = load_font(17, bold=True)
    name_font = load_font(15, bold=True)
    meta_font = load_font(13)

    sprite_area_h = card_h - caption_h
    sprite_pad = 18

    y = header_h + outer_pad
    for section_title, items in rows:
        # Section heading + subtle rule
        draw.text((outer_pad, y + 8), section_title, font=section_font, fill="#dde2dc")
        rule_y = y + 32
        draw.line((outer_pad, rule_y, total_w - outer_pad, rule_y), fill="#363c3a", width=1)
        y += section_h

        for col, ref in enumerate(items):
            cx = outer_pad + col * (card_w + gap_x)
            cy = y

            # Neutral RimWorld stone-soil ground card so black outlines & bright bevels both read clearly
            draw.rounded_rectangle(
                (cx, cy, cx + card_w, cy + card_h),
                radius=8,
                fill="#7b7a72",
                outline="#424846",
                width=2,
            )
            # Caption strip at bottom of card
            draw.rounded_rectangle(
                (cx + 1, cy + sprite_area_h, cx + card_w - 1, cy + card_h - 1),
                radius=7,
                fill="#2b302f",
            )
            draw.rectangle(
                (cx + 1, cy + sprite_area_h, cx + card_w - 1, cy + sprite_area_h + 8),
                fill="#2b302f",
            )
            draw.line(
                (cx + 1, cy + sprite_area_h, cx + card_w - 1, cy + sprite_area_h),
                fill="#424846",
                width=1,
            )

            # Decode and place official RimWorld sprite
            img = load_dds_from_zip(rimworld_dir / ref.archive, ref.inner_path)
            if ref.tint is not None:
                tr, tg, tb = ref.tint
                r, g, b, a = img.split()
                r = r.point(lambda v: (v * tr) // 255)
                g = g.point(lambda v: (v * tg) // 255)
                b = b.point(lambda v: (v * tb) // 255)
                img = Image.merge("RGBA", (r, g, b, a))
            bbox = img.getbbox()
            if bbox:
                img = img.crop(bbox)
            sw, sh = img.size
            max_w = card_w - sprite_pad * 2
            max_h = sprite_area_h - sprite_pad * 2
            # Cap upscaling on small 64px sprites so they stay crisp and show honest detail density
            max_scale = 2.4 if max(sw, sh) <= 96 else 2.0
            scale = min(max_w / sw, max_h / sh, max_scale)
            nw = max(1, int(round(sw * scale)))
            nh = max(1, int(round(sh * scale)))
            resized = img.resize((nw, nh), Image.Resampling.LANCZOS)

            px = cx + (card_w - nw) // 2
            py = cy + (sprite_area_h - nh) // 2
            canvas.alpha_composite(resized, (px, py))

            # Text metadata
            draw.text(
                (cx + card_w // 2, cy + sprite_area_h + 14),
                ref.label,
                font=name_font,
                fill="#f0eee6",
                anchor="mm",
            )
            draw.text(
                (cx + card_w // 2, cy + sprite_area_h + 33),
                f"{ref.footprint}  ·  {ref.source}",
                font=meta_font,
                fill="#aeb6b0",
                anchor="mm",
            )

        y += card_h + gap_y

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path, format="PNG", optimize=True)
    return out_path


def main() -> None:
    parser = argparse.ArgumentParser(
        description="Build representative official RimWorld vanilla building reference sheets."
    )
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
        help="Output directory for tracked reference sheets.",
    )
    parser.add_argument(
        "--sync-scratch",
        action="store_true",
        help="Also replace .scratch/vanilla-refs.png and .scratch/generator-refs.png.",
    )
    args = parser.parse_args()

    out_dir = args.out_dir if args.out_dir.is_absolute() else (_REPO_ROOT / args.out_dir)

    master_path = render_sheet(
        rimworld_dir=args.rimworld_dir,
        title="RimWorld 原版建筑画风参考图  ·  Vanilla Building Art Reference (24 Official Sprites)",
        subtitle="100% 官方原版/DLC 建筑贴图 (Core / Biotech / Anomaly / Odyssey)  ·  用于 2.5D 透视、轮廓线宽、材质明暗与低饱和配色标定",
        rows=MASTER_ROWS,
        out_path=out_dir / "Vanilla_Buildings_Reference.png",
        card_w=256,
        card_h=246,
    )
    print(f"SAVED: {master_path}")

    power_path = render_sheet(
        rimworld_dir=args.rimworld_dir,
        title="RimWorld 原版能源与工业机械参考图  ·  Power & Machinery Reference (12 Official Sprites)",
        subtitle="100% 官方原版/DLC 发电、供热、储罐与重工机械贴图  ·  避免单一参考旧版化合燃料发电机",
        rows=POWER_MACHINERY_ROWS,
        out_path=out_dir / "Vanilla_PowerAndMachinery_Reference.png",
        card_w=280,
        card_h=264,
    )
    print(f"SAVED: {power_path}")

    if args.sync_scratch:
        scratch = _REPO_ROOT / ".scratch"
        scratch.mkdir(parents=True, exist_ok=True)
        shutil.copy2(master_path, scratch / "vanilla-refs.png")
        shutil.copy2(power_path, scratch / "generator-refs.png")
        print(f"SYNCED: {scratch / 'vanilla-refs.png'}")
        print(f"SYNCED: {scratch / 'generator-refs.png'}")
        dup = scratch / "generator-refs-small.png"
        if dup.exists():
            dup.unlink()
            print(f"REMOVED duplicate: {dup}")


if __name__ == "__main__":
    main()
