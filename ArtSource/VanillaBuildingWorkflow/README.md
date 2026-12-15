# Vanilla RimWorld Building Art Workflow (`image-generator`)

Canonical official RimWorld building reference sheets plus a reusable `image-generator` pipeline for 2.5D flat-color cel-shaded RimWorld building textures (including tall/overhanging buildings aligned to exact RimWorld tile footprints).

## Generated Reference Sheets (`References/`)

- `Vanilla_Buildings_Reference.png` — **24 official RimWorld buildings** across 4 categories (Power & Energy, Industrial Machinery & Tanks, Workbenches & Consoles, Climate/Utility & Structures), spanning `Core`, `Biotech`, `Anomaly`, and `Odyssey` and footprints from `1×1` to `6×7`.
- `Vanilla_PowerAndMachinery_Reference.png` — **12 official RimWorld power, thermal, tank, and heavy machinery buildings**.
- `Vanilla_StyleStrip_Industrial.png` & `Vanilla_StyleStrip_Structures.png` — borderless, text-free `#FFFFFF`-backed 4-building style strips (8 official vanilla buildings total) sized for `image-generator`'s `maxItems=3` cap.
- `HotAirBalloon_Silhouette_Guide.png` — 2.5D top-down silhouette blueprint aligned to a `2×2` ground footprint with an oversized upper balloon envelope.

## Silhouette-Guided Building Generation Pipeline (`image-generator`)

1. **Build 2 vanilla style strips + 1 footprint-calibrated silhouette guide** (3 images total = `maxItems=3` cap):
   ```powershell
   python ArtSource/VanillaBuildingWorkflow/build_balloon_references.py
   ```
   Keep the 3 images passed to `image-generator` free of text labels and grid lines on pure `#FFFFFF` so the generator locks onto the silhouette and vanilla 2.5D flat-color art style without copying guides or captions.
2. **Generate via `image-generator`** with explicit 2.5D top-down oblique perspective and `二维平面平涂画风` (2D flat-color cel-shaded game sprite style) constraints, specifying that Images 1–2 are art-style references only and Image 3 is the exact silhouette/proportion lock.
3. **Key background (including enclosed rope/truss white gaps), align to tile grid, export PNG + MenuIcon, and inspect previews**:
   ```powershell
   python ArtSource/VanillaBuildingWorkflow/export_building.py `
     --input "<path-to-generated-image>" `
     --out "Textures/Things/Building/LastAutumn/HotAirBalloon.png" `
     --icon-out "Textures/Things/Building/LastAutumn/HotAirBalloon_MenuIcon.png" `
     --draw-w 3.25 --draw-h 4.5 --draw-offset-z 1.25 --ppu 192 `
     --preview-dir ".scratch/hot-air-balloon"
   ```
   Verify both `*_checker_preview.png` (zero white halos or trapped white triangles between cables) and `*_ingame_preview.png` (exact `2×2` footprint fill and 1:1 scale/style match against vanilla RimWorld buildings).

## Rebuild Overview Contact Sheets & Sync to `.scratch/`

```powershell
python ArtSource/VanillaBuildingWorkflow/build_references.py --sync-scratch
```

This reads directly from RimWorld 1.7's `Assets.zip` archives (reusing the BC7 `.dds.split` decoder in `ArtSource/VanillaItemWorkflow/build_references.py`), writes the canonical sheets into `ArtSource/VanillaBuildingWorkflow/References/`, and mirrors them to:

- `.scratch/vanilla-refs.png` → `Vanilla_Buildings_Reference.png`
- `.scratch/generator-refs.png` → `Vanilla_PowerAndMachinery_Reference.png`
