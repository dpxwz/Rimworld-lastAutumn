# Ratkin Rebel Weapon Sprite Workflow (`image-generator`)

Reusable pipeline for generating RimWorld-ready `128x128` horizontal side-profile firearm textures matching Last Autumn's Ratkin Rebel aesthetic (`RebelEliteSniperRifle`) and RimWorld's 2D flat-color cel-shaded weapon sprite language.

---

## Why This Workflow Works

1. **`image-generator` 3-reference cap (`maxItems: 3`)**: Packing 3 official weapons per horizontal strip gives **3 strips × 3 weapons = 9 weapon style references**:
   - `Vanilla_RiflesAndLMG.png` (`BoltActionRifle`, `AssaultRifle`, `LMG`)
   - `Vanilla_SMGAndShotguns.png` (`HeavySMG`, `Shotgun`, `ChainShotgun`)
   - `RebelAndRatkin_Firearms.png` (`RebelEliteSniperRifle`, vanilla `SniperRifle`, NewRatkinPlus `RK_Texture_WeaponBolter`)
2. **Strict Horizontal Right-Facing Single-Weapon Guard**: Locks RimWorld's native ranged weapon orientation (buttstock/rear left, muzzle right) and flat orthographic 2D profile (`二维平面平涂风`) with thick uniform black ink outlines.
3. **Snow-Grey / Gunmetal / Crimson-Red + Brass Accent Palette**: Keeps off-white snow-painted panels slightly tinted (`#DCDFE2`) so border flood-fill alpha keying cleanly removes `#FFFFFF` backgrounds without punching holes into white paint.
4. **Dark Checkerboard + Contact Sheet Inspection**: `export_weapon.py` exports `128x128` RGBA PNGs, punches enclosed pure-`#FFFFFF` trigger-guard holes safely, and generates both per-weapon `2x / 1x` checker previews and a combined showcase sheet.

---

## Step-by-Step Procedure

### Step 1: Build (or Reuse) the 3 Weapon Reference Strips

```powershell
python ArtSource/RebelWeaponWorkflow/build_references.py
```

### Step 2: Generate a Single Centered Weapon Sprite (`image-generator`)

Pass all 3 strips from `ArtSource/RebelWeaponWorkflow/References/` in `ImagePaths`, explicitly stating they are **art-style references only** and requesting **ONE SINGLE centered firearm, strictly horizontal side-profile facing RIGHT** on `#FFFFFF` white background in `二维平面平涂风 (2D flat-color cel-shaded game sprite style)`.

### Step 3: Key Background, Export `128x128` PNG, and Inspect

```powershell
python ArtSource/RebelWeaponWorkflow/export_weapon.py `
  --input "<path-to-generated-image>" `
  --name "<WeaponName>" `
  --out-dir "ArtSource/RebelWeaponWorkflow/Exports" `
  --preview-dir ".scratch/rebel-weapon-workflow/previews"
```
