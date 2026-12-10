# Vanilla RimWorld Item Texture Workflow (`image-generator`)

Reusable pipeline for generating RimWorld vanilla-style `128x128` item textures (`Textures/Things/Item/LastAutumn/<ItemName>.png`) using Antigravity's built-in `image-generator` subagent.

---

## Why This Workflow Works

1. **`image-generator` hard limit (`maxItems: 3`)**: Packing 3 official vanilla RimWorld items per horizontal strip lets us feed **3 strips × 3 items = 9 official vanilla RimWorld item sprites** as art-style references within the 3-image cap.
2. **Direct RimWorld 1.7 `.dds.split` Decoding**: `build_references.py` reads directly from `RimWorld/Assets.zip` and `Data/Biotech/Assets.zip`, rejoins Waylith BC7 stream-split blocks in pure Python, and writes crisp `#FFFFFF`-backed reference strips.
3. **Single-Item Center Guard + RimWorld Flat 2D Constraints**: Explicitly instructing the generator to output **one single centered item** (not a strip) with thick uniform black outer outlines, flat 2D RimWorld top-down icon style, and zero cast shadows keeps the sprite game-ready.
4. **Flood-Fill Alpha Keying + Dark Checkerboard Verification**: `export_item.py` keys pure `#FFFFFF` background via border flood-fill + dark-ink edge unmixing and renders a 2×/1× dark checkerboard preview to catch any white halo or transparency leaks.

---

## Step-by-Step Procedure

### Step 1: Build (or Reuse) the 3 Vanilla Reference Strips

```powershell
python ArtSource/VanillaItemWorkflow/build_references.py
```

Produces in `ArtSource/VanillaItemWorkflow/References/`:
- `Vanilla_ComponentsAndCores.png` — `ComponentIndustrial`, `ComponentSpacer`, `BroadshieldCore`
- `Vanilla_TechDevices.png` — `OrbitalTargeter`, `AIPersonaCore`, `SubpersonaCoreTechprof`
- `Vanilla_ChipsAndSubcores.png` — `SignalChip`, `PowerfocusChip`, `SubcoreHigh`

### Step 2: Generate the Item Sprite (`image-generator`)

Pass all 3 reference strips in `ImagePaths` (never exceed 3 paths), explicitly stating that they are **art-style references only** and the output must be **ONE single centered item** on a pure solid `#FFFFFF` white background.

### Step 3: Key Background, Export `128x128` PNG, and Inspect

```powershell
python ArtSource/VanillaItemWorkflow/export_item.py `
  --input "<path-to-generated-image>" `
  --name "<ItemName>" `
  --out-dir "Textures/Things/Item/LastAutumn" `
  --preview-dir ".scratch/vanilla-item-workflow/previews"
```

### Step 4: Visual Checklist & Ship

1. Inspect `<preview-dir>/<ItemName>_checker_preview.png`: zero white fringe/halo, clean thick black outline, readable at `128x128` and `64x64`.
2. Sync to `C:\SteamLibrary\steamapps\common\RimWorld\Mods\LastAutumn` and commit changes.
