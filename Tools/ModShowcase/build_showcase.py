#!/usr/bin/env python3
"""
Build Docs/ModShowcase.html from live Last-autumn repository contents.

Usage:
  python Tools/ModShowcase/build_showcase.py
  python Tools/ModShowcase/build_showcase.py --render-prefabs
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO_ROOT = HERE.parents[1]
OUT_HTML = REPO_ROOT / "Docs" / "ModShowcase.html"
TEMPLATE_HTML = HERE / "template.html"
PREFAB_DIR = REPO_ROOT / "1.7" / "Defs" / "MapPrefabs"
PREFAB_OUT_DIR = REPO_ROOT / "Docs" / "showcase-assets" / "prefabs"

sys.path.insert(0, str(HERE))
from extract_data import extract_all  # noqa: E402


def render_all_prefabs() -> None:
    PREFAB_OUT_DIR.mkdir(parents=True, exist_ok=True)
    preview_py = REPO_ROOT / "Tools" / "PrefabPreview" / "preview.py"
    for xml in sorted(PREFAB_DIR.glob("*.xml")):
        out_png = PREFAB_OUT_DIR / f"{xml.stem}.png"
        print(f"[PrefabPreview] Rendering {xml.name} -> {out_png.relative_to(REPO_ROOT)}")
        subprocess.run(
            [sys.executable, str(preview_py), str(xml), "--mode", "guards", "--scale", "24", "--out", str(out_png)],
            cwd=REPO_ROOT,
            check=True,
        )


def build(render_prefabs: bool = False) -> Path:
    if render_prefabs:
        render_all_prefabs()

    data = extract_all()
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    # Escape closing script tags safely for inline JSON
    payload = payload.replace("</", "<\\/")

    template = TEMPLATE_HTML.read_text(encoding="utf-8")
    if "__MOD_DATA_JSON__" not in template:
        raise RuntimeError("Placeholder __MOD_DATA_JSON__ missing in template.html")

    html = template.replace("__MOD_DATA_JSON__", payload)
    OUT_HTML.parent.mkdir(parents=True, exist_ok=True)
    OUT_HTML.write_text(html, encoding="utf-8")

    s = data["summary"]
    print(f"[OK] Built {OUT_HTML} ({OUT_HTML.stat().st_size / 1024:.1f} KB)")
    print(
        f"     Defs={s['totalDefs']} ({s['totalDefTypes']} types) | C#={s['totalCsFiles']} ({s['totalCsLoc']} LOC) | "
        f"Textures={s['totalTextures']} (used={s['usedTextures']}, unref={s['unreferencedTextures']}) | "
        f"ArtSource={s['totalArtSourceFiles']} | Prefabs={s['totalPrefabs']} | "
        f"Placeholders={s['totalPlaceholders']} | Commits={s['totalCommits']}"
    )
    return OUT_HTML


def main() -> None:
    parser = argparse.ArgumentParser(description="Build Last-autumn full HTML showcase.")
    parser.add_argument("--render-prefabs", action="store_true", help="Re-render all MapPrefab PNG previews first.")
    args = parser.parse_args()
    build(render_prefabs=args.render_prefabs)


if __name__ == "__main__":
    main()
