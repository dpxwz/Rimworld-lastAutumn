# Ratkin Thin Apparel 3-View Texture Workflow (`image-generator`)

Reusable pipeline for generating RimWorld / NewRatkinPlus `Thin`-body 3-view apparel textures (`_Thin_south.png`, `_Thin_east.png`, `_Thin_north.png`, plus `72x72` item icon) using Antigravity's built-in `image-generator` subagent.

---

## Why This Workflow Works

1. **`image-generator` hard limit (`maxItems: 3`)**: `generate_image` rejects more than 3 paths in `ImagePaths`.
2. **3×3 Stitched Strip Trick**: Stitching each reference outfit's `south + east + north` textures into **1 horizontal 3-view strip** lets us feed **3 outfits × 3 views = 9 views** inside the 3-image cap, while simultaneously locking the exact 3-column layout, spacing, and RimWorld `east`-view forward bell lean.
3. **Armless Silhouette + Flat 2D Style Constraints**: Explicitly requiring `二维平面平涂风` (2D flat-color cel-shaded game sprite style) and a strict armless compact bell/A-line cone silhouette prevents the model from drawing protruding sleeves/arms or gritty 3D shading.
4. **Flood-Fill Alpha Keying + `Naked_Thin` Fit Verification**: Slicing from pure `#FFFFFF` background via border flood-fill + dark-ink edge unmixing prevents white halos and preserves bright interior highlights; overlaying against NewRatkinPlus `Naked_Thin_{south,east,north}.png` catches neckline/hem clipping before syncing to the mod.

---

## Step-by-Step Procedure

### Step 1: Pick 3 Reference Strips from `References/` (or Regenerate)

Pre-built 3-view reference strips (10 NewRatkinPlus outfits, each with `south + east + north` on one `768x184` image) live in `ArtSource/RatkinApparelWorkflow/References/`:
- `RK_WinterRobe_3view.png` — winter fur-trimmed cloak/coat
- `RK_ExplorerWear_3view.png` — outdoor utility coat with shoulder capelet and big pockets
- `RK_OrderUniform_3view.png` — military uniform with strap, pouches, and trim
- `RK_BattleSuit_3view.png` — combat tactical outfit
- `RK_Plate_3view.png` — heavy armored plate silhouette
- `RK_FlatColorCoat_3view.png` — buttoned long coat
- `RK_WorkerWear_3view.png` — industrial/field workwear
- `RK_WhiteCoat_3view.png` — lab/medical long coat
- `RK_Cardigan_3view.png` — layered knitwear/casual silhouette
- `RK_RoyalRobe_3view.png` — ceremonial/officer long robe

Pick **up to 3** strips that best match the target garment when calling `image-generator` (e.g., `RK_WinterRobe` + `RK_ExplorerWear` + `RK_OrderUniform` for guerrilla winter uniforms).

To regenerate or add more outfits from local Steam Workshop `NewRatkinPlus` (`1578693166`):

```powershell
python ArtSource/RatkinApparelWorkflow/build_references.py
```

Or specify custom prefixes with `--outfits` (e.g. `--outfits RK_ApronSkirt RK_ChefSuit RK_ResearchGown`).

---

### Step 2: Generate the 3-View Sheet (`image-generator`)

Pass all 3 generated reference strips in `ImagePaths` (never exceed 3 paths) and fill in the prompt template below.

#### Reusable Prompt Template

```text
二维平面平涂风 (2D flat-color cel-shaded game sprite style). RimWorld mod apparel 3-view sprite sheet for a '<EN_NAME>' (<ZH_NAME>), arranged horizontally on a pure solid white background in the EXACT same 3-column layout, spacing, and scale as the 3 reference strips: left = front (south) view, middle = side (east, facing right with the exact angled bell-cone lean) view, right = back (north) view. Strictly match the exact silhouette, proportions, thick bold black hand-drawn outer outlines, and NewRatkinPlus 2D flat-color art style of the 3 reference strips. CRITICAL SILHOUETTE RULE: strictly armless compact bell/cone-shaped RimWorld Thin-body torso garment ONLY — absolutely NO sleeves sticking out to the sides, NO arms, NO protruding blocky shoulders, NO head, NO hands, NO legs; the outer contour must remain a tight smooth bell/A-line cone identical to the 3 reference strips. Design details (matching the item description '<ITEM_DESCRIPTION>'): <COLOR_PALETTE_AND_MATERIAL>; <COLLAR_AND_SHOULDER_DETAILS>; <FRONT_PLACKET_BELT_AND_ACCESSORIES>; <POCKETS_HEM_AND_WEAR_DETAILS> visible consistently across front, side, and back views. Clean flat 2D color fills, minimal simple cel-shading, bold uniform dark ink linework, crisp RimWorld game-ready sprite look, pure solid #FFFFFF white background, no 3D rendering, no realistic noise, no shadows on background, no text.
```

#### Prompt Authoring Tips
- **Describe collar, shoulders, belt, pockets, and hem in order** (top-to-bottom), explicitly stating that asymmetrical items (cross-strap, pouch, armband, patch) appear consistently across front, east side, and back.
- **Keep shoulders contoured inside the bell**: for armored pieces (like `GuerrillaVeteranUniform` steel pauldrons), explicitly state `contoured tightly along the upper bell shoulders (fitting inside the RimWorld bell silhouette without sticking out)`.
- **Always end with negative cleanliness guards**: `pure solid #FFFFFF white background, no 3D rendering, no realistic noise, no shadows on background, no text.`

---

### Step 3: Slice, Alpha-Key, Align, and Fit-Check

Run `export_apparel.py` on the generated 3-view sheet:

```powershell
python ArtSource/RatkinApparelWorkflow/export_apparel.py `
  --input "<path-to-generated-sheet.jpg>" `
  --name "<ApparelName>" `
  --out-dir "Textures/Things/Pawn/Apparel/RatkinInsurgency/<ApparelName>" `
  --preview-dir ".scratch/ratkin-apparel-workflow/previews"
```

This produces:
- `<ApparelName>_Thin_south.png` (`256x256` RGBA)
- `<ApparelName>_Thin_east.png` (`256x256` RGBA)
- `<ApparelName>_Thin_north.png` (`256x256` RGBA)
- `<ApparelName>.png` (`72x72` RGBA ground/UI icon from `south`)
- `<preview-dir>/<ApparelName>_checker_preview.png` (dark checkerboard edge/halo inspection)
- `<preview-dir>/<ApparelName>_fit_check.png` (overlaid directly on NewRatkinPlus `Naked_Thin_{south,east,north}.png`)

#### Verified Ratkin `Thin` Pixel Bounds (`256x256` Canvas)

Measured directly from NewRatkinPlus `Naked_Thin`:
- `Naked_Thin_south.png`: `x=[102..154]` (`cx=128.0`), `y=[88..218]` (`h=131`)
- `Naked_Thin_east.png`: `x=[91..149]` (`cx=120.0`), `y=[88..214]` (`h=127`)
- `Naked_Thin_north.png`: `x=[102..154]` (`cx=128.0`), `y=[87..217]` (`h=131`)

Default placement parameters in `export_apparel.py` (covers `Naked_Thin` cleanly with zero neckline or hem leakage):
- `south`: `cx=128.0`, `y_bottom=226`, `h=140`, `max_w=120`
- `east`: `cx=112.0`, `y_bottom=225`, `h=139`, `max_w=116`
- `north`: `cx=128.0`, `y_bottom=225`, `h=139`, `max_w=120`
- `icon` (`72x72`): `cx=35.5`, `y_bottom=64`, `h=56`, `max_w=56`

---

### Step 4: Visual Checklist & Ship

Before syncing to `C:\SteamLibrary\steamapps\common\RimWorld\Mods\LastAutumn` and committing:
1. Check `*_checker_preview.png`: zero white fringe/halo on dark squares, no accidentally transparent interior highlights.
2. Check `*_fit_check.png`: zero `Naked_Thin` black outline peeking above the collar or out the sides/bottom in all 3 directions.
3. Sync updated textures to the game mod folder and commit the changes.

---

## Worked Examples (Proven in Production)

### `GuerrillaUniform` (`LastAutumn_RatkinGuerrillaUniform`)
> `A winter field coat with reinforced shoulders, a high burgundy collar, and two flap pockets.`
- Key design clause: `practical winter field greatcoat in muted weathered olive-drab and warm grey-brown canvas; prominent high burgundy / wine-red stand collar wrapping cleanly around the open neckline; reinforced dark-brown quilted/layered shoulder storm-capelet panels fitted snugly over the upper bell torso; buttoned central storm placket and dark leather waist strap/belt; two neat buttoned lower flap utility pockets visible consistently across front, side, and back; subtle winter field wear and clean stitched seam lines (no metal armor plates yet — standard guerrilla soldier coat).`

### `GuerrillaVeteranUniform` (`LastAutumn_RatkinGuerrillaVeteranUniform`)
> `A well-used field coat worn by Ratkin guerrilla veterans, with steel shoulder guards, a burgundy collar, and stitched repairs along the hem.`
- Key design clause: `heavier battle-hardened winter field coat in deep charcoal-olive and dark slate cloth; prominent high burgundy / wine-red stand collar wrapping cleanly around the open neckline; riveted matte gunmetal-steel shoulder guard plates contoured tightly along the upper bell shoulders (fitting inside the RimWorld bell silhouette without sticking out); asymmetric double-breasted front with brass buttons, sturdy leather cross-strap and buckled waist belt with small field ammo pouches; two rugged buttoned lower flap pockets; clear contrasting brown/tan stitched cloth repair patches and rough field-darning stitches along the bottom hem visible across the views.`
