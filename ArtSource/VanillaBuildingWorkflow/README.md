# Vanilla RimWorld Building Art Reference Sheets

Canonical, representative official RimWorld building reference sheets for SVG and 2D building texture creation.

## Generated Reference Sheets (`References/`)

- `Vanilla_Buildings_Reference.png` — **24 official RimWorld buildings** across 4 categories (Power & Energy, Industrial Machinery & Tanks, Workbenches & Consoles, Climate/Utility & Structures), spanning `Core`, `Biotech`, `Anomaly`, and `Odyssey` and footprints from `1×1` to `6×7`.
- `Vanilla_PowerAndMachinery_Reference.png` — **12 official RimWorld power, thermal, tank, and heavy machinery buildings**, replacing the legacy `.scratch/generator-refs.png` sheet (which previously contained mostly non-vanilla Chemfuel generator variants plus Ideology lamps/shelves).

## Rebuild & Sync to `.scratch/`

```powershell
python ArtSource/VanillaBuildingWorkflow/build_references.py --sync-scratch
```

This reads directly from RimWorld 1.7's `Assets.zip` archives (reusing the BC7 `.dds.split` decoder in `ArtSource/VanillaItemWorkflow/build_references.py`), writes the canonical sheets into `ArtSource/VanillaBuildingWorkflow/References/`, and mirrors them to:

- `.scratch/vanilla-refs.png` → `Vanilla_Buildings_Reference.png`
- `.scratch/generator-refs.png` → `Vanilla_PowerAndMachinery_Reference.png`
