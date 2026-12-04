#!/usr/bin/env python3
"""Run local, dependency-free checks on the mod's RimWorld data."""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
VERSION = Path("1.7")
LANGUAGES = ("English", "ChineseSimplified")
LITERAL_KEY = re.compile(r'"(LastAutumn_\w+)"\s*\.Translate(?:Named)?\s*\(')


def validate(root):
    errors, documents = [], {}
    xml_paths = {Path("LoadFolders.xml"), Path("About/About.xml")}
    xml_paths.update(p.relative_to(root) for p in (root / VERSION).rglob("*.xml"))
    for path in sorted(xml_paths):
        try:
            documents[path] = ET.parse(root / path).getroot()
        except (ET.ParseError, OSError) as error:
            errors.append(f"{path}: {error}")

    def definitions(node_type):
        items = {}
        for path, document in documents.items():
            if (VERSION / "Defs") not in path.parents or document.tag != "Defs":
                continue
            for element in document.findall(node_type):
                name = element.findtext("defName")
                if name:
                    if name in items:
                        errors.append(f"{path}: duplicate {node_type} {name}")
                    items[name] = element
        return items

    chapters = definitions("LastAutumn.ChapterDef")
    cutscenes = definitions("CutsceneFramework.CutsceneDef")
    upgrades = definitions("ThingDef")
    index = set()
    for name, chapter in sorted(chapters.items()):
        number = chapter.findtext("number")
        if not number or not number.isdecimal() or int(number) < 1:
            errors.append(f"{name}: invalid chapter number {number!r}")
            continue
        number = int(number)
        if number in index:
            errors.append(f"{name}: duplicate chapter number {number}")
        index.add(number)
        scene = chapter.findtext("entryCutscene")
        if scene not in cutscenes:
            errors.append(f"{name}: missing entry cutscene {scene!r}")
        upgrade = chapter.findtext("upgradeProject")
        if number > 1 and upgrade not in upgrades:
            errors.append(f"{name}: missing upgrade project {upgrade!r}")

    name, sequence = "LastAutumn_Chapter1", []
    visited = set()
    while name:
        if name not in chapters or name in visited:
            errors.append(f"Chapter chain: missing or cyclic reference at {name}")
            break
        visited.add(name)
        chapter = chapters[name]
        sequence.append(chapter.findtext("number"))
        name = chapter.findtext("nextChapter")
    if not chapters or visited != set(chapters) or sequence != [
        str(n) for n in range(1, len(chapters) + 1)
    ]:
        errors.append(f"Chapter chain does not visit all chapters in order: {sequence}")

    translations = {}
    for language in LANGUAGES:
        prefix = VERSION / "Languages" / language / "Keyed"
        keys = translations[language] = {}
        for path, document in documents.items():
            if prefix not in path.parents:
                continue
            for element in document:
                if element.tag in keys:
                    errors.append(f"{path}: duplicate key {element.tag} (also in {keys[element.tag]})")
                keys[element.tag] = path
    required = set()
    for path in (root / "Source").rglob("*.cs"):
        required.update(LITERAL_KEY.findall(path.read_text(encoding="utf-8-sig")))
    for language, keys in translations.items():
        if not keys:
            errors.append(f"{language}: no Keyed translations found")
        expected = required.union(*(set(other) for other in translations.values()))
        for key in sorted(expected - keys.keys()):
            errors.append(f"{language}: missing Keyed translation {key}")
    return errors, len(documents), len(chapters), len(required)


if __name__ == "__main__":
    errors, xml_count, chapter_count, key_count = validate(ROOT)
    if errors:
        print("\n".join(errors), file=sys.stderr)
        sys.exit(1)
    print(f"Validated {xml_count} XML files, {chapter_count} chapters, and "
          f"{key_count} literal translation keys in both languages.")
