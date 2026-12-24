# 高功率通讯塔

[图格预览](Footprint.png)中，左侧黄框标出 2×2 占地。右侧雪地上的蒸汽枢纽、通讯塔和地磁气象记录仪按同一比例绘制。预览为静态合成，每格 96 像素。

主贴图为 384×1200 的透明 PNG，每格 192 像素。南北两排塔脚分布在占地中心两侧，塔身向北延伸。菜单图标为 256×256 的透明 PNG。

## 接入 ThingDef 时使用的参数

```xml
<size>(2, 2)</size>
<rotatable>false</rotatable>
<uiIconPath>Things/Building/LastAutumn/HighPowerCommsTower_MenuIcon</uiIconPath>
<graphicData>
  <texPath>Things/Building/LastAutumn/HighPowerCommsTower</texPath>
  <graphicClass>Graphic_Single</graphicClass>
  <drawSize>(2, 6.25)</drawSize>
  <drawOffset>(0, 0, 2.5)</drawOffset>
</graphicData>
```

## 生成记录

使用内置图像生成工具。三张参考图依次为用户提供的实景铁塔照片、[原版工业建筑](../VanillaBuildingWorkflow/References/Vanilla_StyleStrip_Industrial.png)和[原版建筑结构](../VanillaBuildingWorkflow/References/Vanilla_StyleStrip_Structures.png)。

Create ONE original high-power radio communications tower map sprite on a fully transparent background for a RimWorld mod. Tall portrait canvas. Image 1 is the real-life design reference for structure only. Images 2 and 3 are the art direction only: match their understated, very simple flat 2D game art, confident near-black outer contours, quiet matte surfaces, big color shapes and sparse low-contrast interior details.
Draw the entire tower from the tip to the footings centered with a little breathing room. Height from tip to feet is about 3.2 times its base width. Orthographic, straight-on from the south looking moderately DOWN from above, so that we see the tops of the antenna platforms and all FOUR separate feet on the ground. NO isometric diamond, no side rotation. Ground plan aligned to screen axes. Four substantial dark steel corner posts splay out towards the bottom, anchored to FOUR clearly identifiable individual chunky square beveled metal foot blocks in a square arrangement, two far feet higher in image, two near feet at the bottom left and bottom right. No floor slab. The main silhouette tapers upward just like the real tower. Open airy steel lattice: simplify to a few strong readable X cross braces and horizontal ties forming 3 or 4 large open bays, graphic bold beams with plenty of truly transparent negative space through them, thin secondary supports dark and recessed. Do NOT draw dense wire mesh. In the upper third, TWO distinct stacked narrow circular antenna decks seen as horizontal ellipses around the narrower neck, separated by a short lattice section, each with a few upright slim rectangular panel antennas distributed around the rim. Central vertical whip mast projecting above the top deck, a single tiny muted red aviation lamp at its tip. No dishes. Keep the reference's utilitarian industrial silhouette.
Color: dark charcoal gunmetal grey, medium graphite lit faces, pale dull grey faces of the aerial panels, muted steel top highlights. Flat cel shaded faces, restrained ambient shading, light upper left. Crisp continuous dark outlines of consistent thickness, broad enough to remain visible at 110 pixels wide. Simple, legible at a small game zoom. No glare or glows, no shiny chrome, NO realistic rendering or texture grain or tiny bolts, no sketchiness. No snow, no cables going to the ground, NO surrounding ground or shadow, no landscape or sky, no tile or border, no text, no additional objects. Genuine transparent alpha around and THROUGH all lattice openings.
