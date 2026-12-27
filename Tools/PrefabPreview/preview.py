"""Preview north-facing RimWorld fixed prefabs with local assets."""
import argparse
from contextlib import ExitStack
import subprocess
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path
from zipfile import ZipFile

from PIL import Image, ImageDraw, ImageFont, ImageOps

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
GAME = Path(r"C:\SteamLibrary\steamapps\common\RimWorld")
ROT = ["None", "Clockwise", "Opposite", "Counterclockwise"]
WALLS = {"Wall", "LastAutumn_StationWall"}
DOORS = {"Door", "LastAutumn_StationSecurityDoor"}


def numbers(s):
    return tuple(map(int, s.strip("() ").split(",")))


def ratkin(game):
    return game.parent.parent / "workshop/content/294100/1578693166"


def definitions(game):
    named, defs = {}, {}
    for base in [*game.glob("Data/*/Defs"), ratkin(game) / "1.6/Defs/ThingDefs_Building", ROOT / "1.7/Defs"]:
        for path in base.rglob("*.xml"):
            for node in ET.parse(path).iterfind("ThingDef"):
                if node.get("Name"):
                    named[node.get("Name")] = node
                if node.findtext("defName"):
                    defs[node.findtext("defName")] = node
    result = {}
    for name, node in defs.items():
        fields = {}
        while node is not None:
            for key in ("size", "category", "interactionCellOffset", "rotatable", "defaultPlacingRot",
                        "graphicData/texPath", "graphicData/drawSize", "graphicData/drawOffset", "altitudeLayer"):
                if node.find(key) is not None:
                    fields.setdefault(key.split("/")[-1], node.findtext(key))
            node = named.get(node.get("ParentName"))
        result[name] = fields
    return result


def positions(node):
    for rect in node.findall("rects/li"):
        x, z, end_x, end_z = numbers(rect.text)
        for i in range(x, end_x + 1):
            for j in range(z, end_z + 1):
                yield i, j
    for p in node.findall("positions/li"):
        yield numbers(p.text)[::2]
    if not (node.findall("rects/li") or node.findall("positions/li")):
        yield numbers(node.findtext("position", "(0,0,0)"))[::2]


def footprint(x, z, size, r):
    w, h = size
    if r % 2:
        w, h = h, w
    left = x - (w - 1) // 2 - int(w % 2 == 0 and r in (2, 3))
    bottom = z - (h - 1) // 2 - int(h % 2 == 0 and r in (1, 2))
    return left, bottom, w, h


def sprites(game, defs, keys):
    images = {}
    with ExitStack() as stack, tempfile.TemporaryDirectory() as tmp:
        files = {}
        for source in [game / "Assets.zip", *game.glob("Data/*/Assets.zip")]:
            archive = stack.enter_context(ZipFile(source))
            for member in archive.namelist():
                if "Textures/" in member and member.endswith(".dds.split"):
                    files[member.split("Textures/")[1].split(".")[0].lower()] = archive, member
        local = {p.relative_to(base).with_suffix("").as_posix().lower(): p
                 for base in [ratkin(game) / "Contents/Textures", ROOT / "Textures"]
                 for p in base.rglob("*.png")}
        pending = {}
        for key in sorted(keys):
            name, r = key
            path = defs.get(name, {}).get("texPath", "").lower()
            if not path or name in WALLS or name in DOORS:
                continue
            directional = path + "_" + ("north", "east", "south", "west")[r]
            candidates = [directional]
            if r == 3:
                candidates.append(path + "_east")
            candidates += [path, path + "_south", path + "_north"]
            candidates += sorted(k for k in files if k.startswith(path + "/") and not k.endswith("m"))
            for k in candidates:
                if k in local:
                    images[key] = Image.open(local[k]).convert("RGBA")
                elif k in files:
                    src = Path(tmp) / f"{len(pending)}.split"
                    archive, member = files[k]
                    src.write_bytes(archive.read(member))
                    pending[key] = (src.with_suffix(".dds"), k)
                else:
                    continue
                break
        if pending:
            subprocess.run(["dotnet", "build", str(HERE / "Decode.csproj"), "-v:q",
                            "-p:UseSharedCompilation=false", f"-p:RimWorldDir={game}"], check=True)
            subprocess.run(["dotnet", "exec", "--runtimeconfig", str(HERE / "runtime.json"),
                            str(HERE / "bin/Debug/net9.0/Decode.dll"), tmp, str(game)], check=True)
            for key, (file, k) in pending.items():
                img = Image.open(file).convert("RGBA")
                if key[1] % 2 and k.endswith(("_north", "_south")):
                    img = img.rotate(-90 if key[1] == 1 else 90, expand=True)
                if key[1] == 3 and k.endswith("_east"):
                    img = ImageOps.mirror(img)
                images[key] = img
    return images


def battery_objects(prefab):
    # Preview the maximum allocation. In game, only the first 2-4 pits are occupied.
    for pit in prefab.findall("modExtensions/li/gunPits/li"):
        gun = ET.Element("LastAutumn_KingdomHeavyMortar")
        ET.SubElement(gun, "position").text = pit.findtext("position")
        r = ("North", "East", "South", "West").index(pit.findtext("facing"))
        ET.SubElement(gun, "relativeRotation").text = ROT[r]
        yield gun
    for marker in prefab.findall("modExtensions/li/ammoCratePositions/li"):
        crate = ET.Element("LastAutumn_ArtilleryAmmoCrate")
        ET.SubElement(crate, "position").text = marker.text
        yield crate


def layout(prefab, defs):
    width, height = numbers(prefab.findtext("size"))
    floor, occupied, objects, errors = {}, {}, [], []
    for node in prefab.findall("terrain/*"):
        for pos in positions(node):
            floor[pos] = node.tag
    for node in [*prefab.findall("things/*"), *battery_objects(prefab)]:
        name = node.tag
        info = defs.get(name, {})
        if not info:
            errors.append(f"Unknown ThingDef: {name}")
        r = ROT.index(node.findtext("relativeRotation", "None"))
        if info.get("rotatable", "").lower() == "false":
            r = ["North", "East", "South", "West"].index(info.get("defaultPlacingRot", "North"))
        for x, z in positions(node):
            rect = footprint(x, z, numbers(info.get("size", "(1,1)")), r)
            left, bottom, w, h = rect
            objects.append((node, r, rect))
            if info.get("category") != "Building" or info.get("altitudeLayer") == "Conduits":
                continue
            for i in range(left, left + w):
                for j in range(bottom, bottom + h):
                    if (i, j) in occupied:
                        errors.append(f"Overlap {(i,j)}: {occupied[i,j]} / {name}")
                    occupied[i, j] = name
    for x, z in floor.keys() | occupied.keys():
        if not (0 <= x < width and 0 <= z < height):
            errors.append(f"Outside prefab: {(x,z)}")
    return floor, occupied, objects, errors


def render(prefab, defs, game, scale, mode, grid):
    width, height = numbers(prefab.findtext("size"))
    floor, occupied, objects, errors = layout(prefab, defs)
    textures = sprites(game, defs, {(node.tag, r) for node, r, _ in objects})
    pad = 4 if mode == "guards" else 1
    image = Image.new("RGB", ((width+2)*scale, (height+pad*2)*scale), "#d2dfe5")
    draw = ImageDraw.Draw(image)
    font = ImageFont.truetype("segoeuib.ttf", max(10, scale//2))

    def point(x, z):
        return round((x+1)*scale), round((height+pad-z)*scale)

    def box(x, z, w=1, h=1, inset=0):
        a, b = point(x, z+h)
        c, d = point(x+w, z)
        return a+inset, b+inset, c-1-inset, d-1-inset

    for (x, z), name in floor.items():
        color = {"MetalTile": "#818c91", "WoodPlankFloor": "#b28c68",
                 "SterileTile": "#bcc4c3", "Concrete": "#989894", "PackedDirt": "#927e63", "PavedTile": "#aaa69b"}.get(name, "#999484")
        draw.rectangle(box(x,z), color, "#616568")
        if name == "WoodPlankFloor":
            draw.line([point(x,z+.5), point(x+1,z+.5)], "#84664f")
    missing = set()
    networks = {name: {(x,z) for node, _, (x,z,_,_) in objects if node.tag == name}
                for name in ("PowerConduit", "LastAutumn_HeatingPipe")}
    # Draw networks first so the machines and walls above them remain legible.
    for name, cells in networks.items():
        for x, z in cells:
            for dx, dz in [(1,0), (0,1)]:
                if (x+dx,z+dz) in cells:
                    line = [point(x+.5,z+.5), point(x+dx+.5,z+dz+.5)]
                    draw.line(line, "#35393a", max(3, scale//4))
                    draw.line(line, "#b48664" if name.endswith("Pipe") else "#849ca4", max(1, scale//9))
    for node, r, (x,z,w,h) in objects:
        if node.tag in networks:
            continue
        name = node.tag
        center = point(x+w/2,z+h/2)
        if name in WALLS or name in DOORS:
            color = {"Structure_Orange":"#b67332", "Structure_Blue":"#254d79",
                     "Structure_Red":"#ac4941", "Structure_Black":"#353c40"}.get(
                node.findtext("colorDef"), "#667780" if name in WALLS else "#a6b3b7")
            draw.rectangle(box(x,z), "#23343f")
            draw.rectangle(box(x,z,inset=2), color)
            draw.line([point(x+.1,z+.9), point(x+.9,z+.9)], "#a1afb3", 2)
            if name in DOORS:
                vertical = occupied.get((x+1,z)) in WALLS | DOORS
                for t in (.2,.5,.8):
                    line = [(t,.08),(t,.92)] if vertical else [(.08,t),(.92,t)]
                    draw.line([point(x+a,z+b) for a,b in line], "#283238", 2)
        elif (name,r) in textures:
            sprite = textures[name,r]
            if name in ("Sandbags", "Barricade"):
                # Linked cover uses a 4x4 atlas indexed by N/E/S/W neighbour bits.
                mask = sum(1 << i for i, (dx,dz) in enumerate(((0,1),(1,0),(0,-1),(-1,0)))
                           if occupied.get((x+dx,z+dz)) == name)
                tile = sprite.width // 4
                u, v = mask % 4 * tile, (3 - mask // 4) * tile
                sprite = sprite.crop((u, v, u+tile, v+tile))
                tint = ImageOps.colorize(sprite.convert("L"), "#1a2122",
                                         "#bdad8e" if name == "Sandbags" else "#9babb0")
                tint.putalpha(sprite.getchannel("A"))
                sprite = tint
            if defs[name].get("drawOffset"):
                dx, _, dz = map(float, defs[name]["drawOffset"].strip("()").split(","))
                center = point(x+w/2+dx, z+h/2+dz)
            dimensions = defs[name].get("drawSize","(1,1)").strip("()").split(",")
            dw, dh = float(dimensions[0]), float(dimensions[-1])
            if r % 2:
                dw, dh = dh, dw
            sprite = sprite.resize((round(dw*scale),round(dh*scale)), Image.Resampling.LANCZOS)
            if node.findtext("stuff") == "WoodLog":
                tint = ImageOps.colorize(sprite.convert("L"), "#181311", "#bc946b")
                tint.putalpha(sprite.getchannel("A"))
                sprite = tint
            image.paste(sprite, (center[0]-sprite.width//2,center[1]-sprite.height//2), sprite)
        else:
            missing.add(name)
            draw.rectangle(box(x,z,w,h,2), "#4e536a")
            draw.text(center, name.removeprefix("LastAutumn_")[:2], "white", font, anchor="mm")
        if name in ("LastAutumn_EnergyTowerBlueprintComplete","LastAutumn_EnergyTowerCore"):
            draw.ellipse(box(x,z,inset=-2), outline="#ffca51", width=3)
    if grid:
        for x in range(width):
            for z in range(height):
                draw.rectangle(box(x,z), outline="#485764")
    for key, label, color in [("engineer","E","#19768e"), ("workers/li","W","#246d4b"),
                              ("guards/li","G","#932e36"), ("guardSpawns/li","G","#932e36")]:
        if mode != ("guards" if label == "G" else "rescue"):
            continue
        for marker in prefab.findall("modExtensions/li/" + key):
            x, _, z = numbers(marker.text)
            if (x,z) in occupied:
                errors.append(f"Blocked {label}: {(x,z)}")
            draw.ellipse(box(x,z,inset=1), color, "white", 2)
            draw.text(point(x+.5,z+.5), label, "white", font, anchor="mm")
    if mode == "guards":
        for i, pair in enumerate(prefab.findall("modExtensions/li/locks/li"), 1):
            for kind, color in (("door", "#a4271f"), ("terminal", "#007365")):
                x, _, z = numbers(pair.findtext(kind))
                draw.rectangle(box(x,z), color, "white", 1)
                draw.text(point(x+.5,z+.5), str(i), "white", font, anchor="mm")
    if missing:
        print("Symbol fallback:", ", ".join(sorted(missing)))
    return image, errors


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("xml", type=Path, nargs="?", default=ROOT/"1.7/Defs/MapPrefabs/SnowpiercerPrefab.xml")
    parser.add_argument("--game", type=Path, default=GAME)
    parser.add_argument("--out", type=Path, default=Path("preview.png"))
    parser.add_argument("--scale", type=int, default=40)
    parser.add_argument("--mode", choices=["rescue","guards","empty"], default="rescue")
    parser.add_argument("--grid", action="store_true")
    args = parser.parse_args()
    prefab = ET.parse(args.xml).find("PrefabDef")
    img, issues = render(prefab, definitions(args.game), args.game, args.scale, args.mode, args.grid)
    img.save(args.out)
    print(args.out, img.size)
    if issues:
        raise SystemExit("\n".join(dict.fromkeys(issues)))
