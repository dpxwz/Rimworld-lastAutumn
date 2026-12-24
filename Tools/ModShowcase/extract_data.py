#!/usr/bin/env python3
"""
Extract literally everything from the Last-autumn RimWorld 1.7 mod repository
into a structured JSON payload for the HTML showcase & progress tracker.
"""

from __future__ import annotations

import copy
import datetime as dt
import glob
import json
import os
import re
import subprocess
import wave
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path
from typing import Any

from PIL import Image

REPO_ROOT = Path(__file__).resolve().parents[2]
DOCS_DIR = REPO_ROOT / "Docs"
PREFAB_PREVIEW_DIR = DOCS_DIR / "showcase-assets" / "prefabs"


def rel_posix(path: Path, base: Path = REPO_ROOT) -> str:
    return path.relative_to(base).as_posix()


def rel_from_docs(path: Path) -> str:
    """Path relative to Docs/ModShowcase.html."""
    return os.path.relpath(path, DOCS_DIR).replace("\\", "/")


def file_uri(path: Path) -> str:
    return "file:///" + path.resolve().as_posix()


def read_text_safe(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig", errors="replace")


def clean_text(text: str | None) -> str:
    if not text:
        return ""
    return text.replace("\\n", "\n").strip()


# ---------------------------------------------------------------------------
# 1. Localization Loader (Keyed EN & ZH + DefInjected ZH)
# ---------------------------------------------------------------------------

def load_localization() -> dict[str, Any]:
    lang_root = REPO_ROOT / "1.7" / "Languages"
    en_keyed: dict[str, str] = {}
    zh_keyed: dict[str, str] = {}
    keyed_files: list[dict[str, Any]] = []

    en_dir = lang_root / "English" / "Keyed"
    zh_dir = lang_root / "ChineseSimplified" / "Keyed"

    all_keyed_names = sorted(
        {p.name for p in en_dir.glob("*.xml")} | {p.name for p in zh_dir.glob("*.xml")}
    )

    for fname in all_keyed_names:
        en_map: dict[str, str] = {}
        zh_map: dict[str, str] = {}
        en_p = en_dir / fname
        zh_p = zh_dir / fname

        if en_p.exists():
            try:
                root = ET.parse(en_p).getroot()
                for child in root:
                    en_map[child.tag] = clean_text(child.text)
                    en_keyed[child.tag] = en_map[child.tag]
            except Exception:
                pass
        if zh_p.exists():
            try:
                root = ET.parse(zh_p).getroot()
                for child in root:
                    zh_map[child.tag] = clean_text(child.text)
                    zh_keyed[child.tag] = zh_map[child.tag]
            except Exception:
                pass

        en_keys = set(en_map.keys())
        zh_keys = set(zh_map.keys())
        missing_zh = sorted(en_keys - zh_keys)
        missing_en = sorted(zh_keys - en_keys)
        keyed_files.append({
            "file": fname,
            "enCount": len(en_keys),
            "zhCount": len(zh_keys),
            "missingZh": missing_zh,
            "missingEn": missing_en,
            "coverage": round((len(en_keys & zh_keys) / len(en_keys) * 100), 1) if en_keys else 100.0,
            "enPath": rel_posix(en_p) if en_p.exists() else None,
            "zhPath": rel_posix(zh_p) if zh_p.exists() else None,
        })

    # DefInjected ChineseSimplified
    # Structure: def_injected[defType][defName][subPath] = value
    def_injected: dict[str, dict[str, dict[str, str]]] = defaultdict(lambda: defaultdict(dict))
    def_injected_files: list[dict[str, Any]] = []
    di_root = lang_root / "ChineseSimplified" / "DefInjected"
    if di_root.exists():
        for type_dir in sorted(di_root.iterdir()):
            if not type_dir.is_dir():
                continue
            def_type = type_dir.name
            for xml_file in sorted(type_dir.glob("*.xml")):
                count = 0
                try:
                    root = ET.parse(xml_file).getroot()
                    for child in root:
                        tag = child.tag
                        val = clean_text(child.text)
                        if "." in tag:
                            dn, field = tag.split(".", 1)
                            def_injected[def_type][dn][field] = val
                        else:
                            def_injected[def_type][tag]["_self"] = val
                        count += 1
                except Exception:
                    pass
                def_injected_files.append({
                    "defType": def_type,
                    "file": xml_file.name,
                    "path": rel_posix(xml_file),
                    "entries": count,
                })

    return {
        "enKeyed": en_keyed,
        "zhKeyed": zh_keyed,
        "keyedFiles": keyed_files,
        "defInjected": {k: dict(v) for k, v in def_injected.items()},
        "defInjectedFiles": def_injected_files,
    }


# ---------------------------------------------------------------------------
# 2. Texture Index & Resolution
# ---------------------------------------------------------------------------

def scan_textures() -> tuple[dict[str, dict[str, Any]], set[str]]:
    tex_root = REPO_ROOT / "Textures"
    tex_index: dict[str, dict[str, Any]] = {}
    tex_set: set[str] = set()

    for p in sorted(tex_root.rglob("*")):
        if not p.is_file():
            continue
        rel = p.relative_to(tex_root).as_posix()
        tex_set.add(rel)
        w, h = 0, 0
        if p.suffix.lower() in {".png", ".jpg", ".jpeg", ".webp"}:
            try:
                with Image.open(p) as im:
                    w, h = im.size
            except Exception:
                pass
        parts = rel.split("/")
        folder = "/".join(parts[:-1]) if len(parts) > 1 else ""
        tex_index[rel] = {
            "rel": rel,
            "path": rel_posix(p),
            "src": rel_from_docs(p),
            "fileUri": file_uri(p),
            "folder": folder,
            "name": p.name,
            "sizeBytes": p.stat().st_size,
            "width": w,
            "height": h,
            "usedByXml": [],
            "usedByCs": [],
        }
    return tex_index, tex_set


def resolve_tex_variants(tex_path: str | None, tex_set: set[str]) -> list[str]:
    """Return matching relative paths inside Textures/ for a RimWorld texPath."""
    if not tex_path:
        return []
    tp = tex_path.strip().replace("\\", "/").lstrip("/")
    if not tp:
        return []

    found: list[str] = []
    # Exact or common RimWorld suffixes
    ordered_suffixes = [
        ".png",
        "_south.png",
        "_north.png",
        "_east.png",
        "_west.png",
        "_Thin_south.png",
        "_Thin_north.png",
        "_Thin_east.png",
        "_Thin_west.png",
        "_Female_south.png",
        "_Female_north.png",
        "_Female_east.png",
        "_Female_west.png",
        "_Male_south.png",
        "_Male_north.png",
        "_Male_east.png",
        "_Male_west.png",
        "_Hulk_south.png",
        "_Fat_south.png",
        "_MenuIcon.png",
        "_a.png",
        "_b.png",
        "_c.png",
        "A.png",
        "B.png",
        "C.png",
    ]
    for suf in ordered_suffixes:
        cand = tp + suf
        if cand in tex_set and cand not in found:
            found.append(cand)

    # Also match prefix variants like _0, _Atlas, folder contents (Graphic_StackCount / Graphic_Random)
    folder_prefix = tp.rstrip("/") + "/"
    for f in sorted(tex_set):
        if f.startswith(folder_prefix) and f.endswith(".png") and f not in found:
            found.append(f)
        elif f.startswith(tp + "_") and f.endswith(".png") and f not in found:
            found.append(f)

    return found


def pick_primary_tex(variants: list[str]) -> str | None:
    if not variants:
        return None
    # Prefer non-directional base icon first, then _south, then _Thin_south, then first
    for v in variants:
        base = os.path.basename(v)
        if not re.search(r"_(south|north|east|west|Thin|Male|Female|Fat|Hulk)\b", base):
            return v
    for pref in ("_south.png", "_Thin_south.png", "_east.png", "_north.png"):
        for v in variants:
            if v.endswith(pref):
                return v
    return variants[0]


# ---------------------------------------------------------------------------
# 3. XML Def Parser with ParentName Inheritance
# ---------------------------------------------------------------------------

def merge_xml_elements(parent: ET.Element, child: ET.Element) -> ET.Element:
    """RimWorld-style shallow/deep XML inheritance merge."""
    merged = copy.deepcopy(parent)
    # Remove Abstract attribute unless explicitly on child
    if "Abstract" in merged.attrib:
        del merged.attrib["Abstract"]
    for k, v in child.attrib.items():
        merged.attrib[k] = v

    for c_el in child:
        tag = c_el.tag
        inherit_attr = c_el.attrib.get("Inherit", "True")
        existing = merged.find(tag)

        if existing is None or inherit_attr == "False":
            if existing is not None:
                merged.remove(existing)
            merged.append(copy.deepcopy(c_el))
        else:
            # If list of <li>, append child's <li> unless empty
            c_children = list(c_el)
            e_children = list(existing)
            if c_children and all(x.tag == "li" for x in c_children) and (not e_children or all(x.tag == "li" for x in e_children)):
                for li in c_children:
                    existing.append(copy.deepcopy(li))
            elif c_children and e_children:
                # Dict-like container (statBases, graphicData, apparel, costList, etc.)
                new_sub = merge_xml_elements(existing, c_el)
                merged.remove(existing)
                merged.append(new_sub)
            else:
                merged.remove(existing)
                merged.append(copy.deepcopy(c_el))
    return merged


def elem_to_kv(el: ET.Element | None) -> dict[str, Any]:
    if el is None:
        return {}
    out: dict[str, Any] = {}
    for ch in el:
        if len(ch) == 0:
            out[ch.tag] = clean_text(ch.text)
        elif all(x.tag == "li" for x in ch):
            vals = []
            for li in ch:
                if len(li) == 0:
                    vals.append(clean_text(li.text))
                else:
                    d = elem_to_kv(li)
                    if li.attrib.get("Class"):
                        d["_class"] = li.attrib["Class"]
                    vals.append(d)
            out[ch.tag] = vals
        else:
            out[ch.tag] = elem_to_kv(ch)
    return out


def extract_xml_placeholder_comments(xml_files: list[Path]) -> list[dict[str, Any]]:
    pattern = re.compile(r"placeholder|temp|temporary|todo|fixme|wip|pending balance|draft|stub|调整|占位|临时", re.I)
    findings: list[dict[str, Any]] = []
    for p in xml_files:
        txt = read_text_safe(p)
        rel = rel_posix(p)
        for m in re.finditer(r"<!--(.*?)-->", txt, re.S):
            body = " ".join(m.group(1).split())
            if pattern.search(body):
                line_no = txt[: m.start()].count("\n") + 1
                findings.append({
                    "source": "XML",
                    "file": rel,
                    "fileUri": file_uri(p),
                    "line": line_no,
                    "text": body,
                })
    return findings


def parse_all_defs(loc: dict[str, Any], tex_index: dict[str, dict[str, Any]], tex_set: set[str]) -> tuple[list[dict[str, Any]], list[dict[str, Any]]]:
    defs_root = REPO_ROOT / "1.7" / "Defs"
    xml_files = sorted(defs_root.rglob("*.xml"))
    xml_placeholders = extract_xml_placeholder_comments(xml_files)
    placeholder_by_file: dict[str, list[str]] = defaultdict(list)
    for ph in xml_placeholders:
        placeholder_by_file[ph["file"]].append(f"L{ph['line']}: {ph['text']}")

    raw_nodes: list[tuple[Path, ET.Element, str]] = []
    named_nodes: dict[str, ET.Element] = {}

    for p in xml_files:
        txt = read_text_safe(p)
        try:
            root = ET.parse(p).getroot()
        except Exception as e:
            print(f"[WARN] Failed parsing {p}: {e}")
            continue
        for ch in root:
            raw_xml = ET.tostring(ch, encoding="unicode")
            raw_nodes.append((p, ch, raw_xml))
            name_attr = ch.attrib.get("Name")
            if name_attr:
                named_nodes[name_attr] = ch

    # Resolve inheritance chain (only internal Parents; vanilla parents like BuildingBase / BaseHumanMakeableGun stay noted)
    resolved_cache: dict[str, ET.Element] = {}

    def resolve_parent(el: ET.Element, depth: int = 0) -> tuple[ET.Element, list[str]]:
        if depth > 10:
            return el, []
        parent_name = el.attrib.get("ParentName")
        if not parent_name:
            return el, []
        chain = [parent_name]
        if parent_name in named_nodes:
            if parent_name not in resolved_cache:
                p_res, _ = resolve_parent(named_nodes[parent_name], depth + 1)
                resolved_cache[parent_name] = p_res
            p_el = resolved_cache[parent_name]
            _, up_chain = resolve_parent(named_nodes[parent_name], depth + 1)
            chain.extend(up_chain)
            return merge_xml_elements(p_el, el), chain
        return el, chain

    def_injected = loc["defInjected"]
    en_keyed = loc["enKeyed"]
    zh_keyed = loc["zhKeyed"]

    all_defs: list[dict[str, Any]] = []

    for p, raw_el, raw_xml in raw_nodes:
        rel_file = rel_posix(p)
        def_type = raw_el.tag
        is_abstract = raw_el.attrib.get("Abstract") == "True"
        def_name = raw_el.findtext("defName") or raw_el.attrib.get("Name") or "(anonymous)"
        el, parent_chain = resolve_parent(raw_el)

        en_label = clean_text(el.findtext("label"))
        en_desc = clean_text(el.findtext("description"))

        # Lookup Chinese DefInjected
        di_map = def_injected.get(def_type, {}).get(def_name, {})
        if not di_map and "." in def_type:
            short_type = def_type.split(".")[-1]
            di_map = def_injected.get(short_type, {}).get(def_name, {})

        zh_label = di_map.get("label", "")
        zh_desc = di_map.get("description", "")

        # Special QuestScriptDef localization from Keyed!
        if def_type == "QuestScriptDef":
            base_key = def_name
            for suf in ("Name", "Title", "_Name", "_Title", "QuestName"):
                if not zh_label and (base_key + suf) in zh_keyed:
                    zh_label = zh_keyed[base_key + suf]
                if not en_label and (base_key + suf) in en_keyed:
                    en_label = en_keyed[base_key + suf]
            for suf in ("Description", "Desc", "_Description", "DescEntryA", "DescEntryC"):
                if not zh_desc and (base_key + suf) in zh_keyed:
                    zh_desc = zh_keyed[base_key + suf]
                if not en_desc and (base_key + suf) in en_keyed:
                    en_desc = en_keyed[base_key + suf]
            # Fallback: try stem of xml file + Name/Description
            stem = "LastAutumn_" + p.stem
            if not zh_label and (stem + "Name") in zh_keyed:
                zh_label = zh_keyed[stem + "Name"]
            if not en_label and (stem + "Name") in en_keyed:
                en_label = en_keyed[stem + "Name"]
            if not zh_desc and (stem + "Description") in zh_keyed:
                zh_desc = zh_keyed[stem + "Description"]
            if not en_desc and (stem + "Description") in en_keyed:
                en_desc = en_keyed[stem + "Description"]
            # Try questNameRules / questDescriptionRules
            if not en_label:
                qnr = el.findtext(".//questNameRules/rulesStrings/li")
                if qnr:
                    en_label = qnr.split("->")[-1].strip()
            if not en_desc:
                qdr = el.findtext(".//questDescriptionRules/rulesStrings/li")
                if qdr:
                    en_desc = qdr.split("->")[-1].strip()

        # Also check ThoughtDef / HediffDef / HistoryEventDef / InteractionDef labels
        if def_type == "ThoughtDef":
            stage0 = el.find("./stages/li")
            if stage0 is not None:
                if not en_label:
                    en_label = clean_text(stage0.findtext("label"))
                if not en_desc:
                    en_desc = clean_text(stage0.findtext("description"))
            if not zh_label:
                zh_label = di_map.get("stages.0.label", "")
            if not zh_desc:
                zh_desc = di_map.get("stages.0.description", "")

        if def_type == "JobDef" and not en_label:
            en_label = clean_text(el.findtext("reportString"))
            if not zh_label:
                zh_label = di_map.get("reportString", "")

        if def_type == "ScenarioDef":
            scen = el.find("scenario")
            if scen is not None:
                en_label = en_label or clean_text(scen.findtext("name"))
                en_desc = en_desc or clean_text(scen.findtext("summary")) or clean_text(scen.findtext("description"))
                zh_label = zh_label or di_map.get("scenario.name", "")
                zh_desc = zh_desc or di_map.get("scenario.summary", "") or di_map.get("scenario.description", "")

        if def_type == "FactionDef" and not en_label:
            en_label = clean_text(el.findtext("fixedName"))

        # Collect texture paths (including custom modExtensions like HeatingPipeGraphic)
        raw_tex_paths: list[str] = []
        tex_tag_re = re.compile(r"(texPath|GraphicPath|IconPath|Texture|TexturePrefix|fuelIconPath|openTexPath)$", re.I)
        for node in el.iter():
            if tex_tag_re.search(node.tag) and node.text and node.text.strip():
                tp = node.text.strip()
                if tp not in raw_tex_paths:
                    raw_tex_paths.append(tp)

        resolved_tex_list: list[str] = []
        worn_tex_list: list[str] = []
        for tp in raw_tex_paths:
            vs = resolve_tex_variants(tp, tex_set)
            # Also handle prefix-style paths like HeatingPipe_Junction -> HeatingPipe_JunctionNE.png
            if not vs:
                tp_norm = tp.strip().replace("\\", "/").lstrip("/")
                vs = sorted(f for f in tex_set if f.startswith(tp_norm) and f.endswith(".png"))
            for v in vs:
                if v not in resolved_tex_list:
                    resolved_tex_list.append(v)
                if def_name not in tex_index[v]["usedByXml"]:
                    tex_index[v]["usedByXml"].append(def_name)

        worn_gp = clean_text(el.findtext("./apparel/wornGraphicPath"))
        if worn_gp:
            worn_tex_list = resolve_tex_variants(worn_gp, tex_set)

        primary_tex_rel = pick_primary_tex(resolved_tex_list)
        if primary_tex_rel:
            tex_status = "custom"
            primary_tex_src = tex_index[primary_tex_rel]["src"]
        elif raw_tex_paths:
            tex_status = "vanilla"
            primary_tex_src = None
        else:
            tex_status = "none"
            primary_tex_src = None

        # Extract rich structured fields
        stat_bases = elem_to_kv(el.find("statBases"))
        equipped_offsets = elem_to_kv(el.find("equippedStatOffsets"))
        cost_list = elem_to_kv(el.find("costList"))
        research_prereqs = [clean_text(x.text) for x in el.findall("./researchPrerequisites/li") if x.text]
        rm_req = clean_text(el.findtext("./recipeMaker/researchPrerequisite"))
        if rm_req and rm_req not in research_prereqs:
            research_prereqs.append(rm_req)
        recipe_req = clean_text(el.findtext("researchPrerequisite"))
        if recipe_req and recipe_req not in research_prereqs:
            research_prereqs.append(recipe_req)

        mod_exts = []
        for li in el.findall("./modExtensions/li"):
            d = elem_to_kv(li)
            d["_class"] = li.attrib.get("Class", "")
            mod_exts.append(d)

        comps = []
        for li in el.findall("./comps/li"):
            d = elem_to_kv(li)
            d["_class"] = li.attrib.get("Class", "")
            comps.append(d)

        # Build details dictionary per DefType
        details: dict[str, Any] = {
            "statBases": stat_bases,
            "equippedStatOffsets": equipped_offsets,
            "costList": cost_list,
            "researchPrerequisites": research_prereqs,
            "modExtensions": mod_exts,
            "comps": comps,
            "size": clean_text(el.findtext("size")),
            "thingClass": clean_text(el.findtext("thingClass")),
            "designationCategory": clean_text(el.findtext("designationCategory")),
            "techLevel": clean_text(el.findtext("techLevel")),
            "stackLimit": clean_text(el.findtext("stackLimit")),
            "tradeTags": [clean_text(x.text) for x in el.findall("./tradeTags/li") if x.text],
            "thingCategories": [clean_text(x.text) for x in el.findall("./thingCategories/li") if x.text],
        }

        # Categorize ThingDef
        thing_subcat = ""
        if def_type == "ThingDef":
            has_apparel = el.find("apparel") is not None
            has_proj = el.find("projectile") is not None
            has_verbs = el.find("verbs") is not None
            has_building = el.find("building") is not None
            has_ingest = el.find("ingestible") is not None
            cat = clean_text(el.findtext("category"))
            tc = details["thingClass"]
            pstr = " ".join(parent_chain)

            if is_abstract:
                thing_subcat = "abstract"
            elif has_apparel:
                thing_subcat = "apparel"
                ap = el.find("apparel")
                details["apparel"] = {
                    "bodyPartGroups": [clean_text(x.text) for x in ap.findall("./bodyPartGroups/li") if x.text],
                    "layers": [clean_text(x.text) for x in ap.findall("./layers/li") if x.text],
                    "tags": [clean_text(x.text) for x in ap.findall("./tags/li") if x.text],
                    "wornGraphicPath": worn_gp,
                    "wornSprites": [tex_index[v]["src"] for v in worn_tex_list],
                }
                if el.find("recipeMaker") is not None:
                    details["recipeMaker"] = elem_to_kv(el.find("recipeMaker"))
            elif has_proj:
                thing_subcat = "projectile"
                details["projectile"] = elem_to_kv(el.find("projectile"))
            elif has_verbs or any(k in pstr for k in ("BaseHumanMakeableGun", "BaseWeapon", "BaseGun", "BaseMelee")):
                thing_subcat = "weapon"
                details["weaponTags"] = [clean_text(x.text) for x in el.findall("./weaponTags/li") if x.text]
                details["weaponClasses"] = [clean_text(x.text) for x in el.findall("./weaponClasses/li") if x.text]
                details["verbs"] = [elem_to_kv(li) for li in el.findall("./verbs/li")]
                details["tools"] = [elem_to_kv(li) for li in el.findall("./tools/li")]
                if el.find("recipeMaker") is not None:
                    details["recipeMaker"] = elem_to_kv(el.find("recipeMaker"))
            elif (
                "BlueprintBase" not in pstr
                and (
                    has_building
                    or cat == "Building"
                    or any(k in pstr for k in ("BuildingBase", "Wall", "EnergyTowerBase", "DevEnergyTower", "Radiator", "CoalDrill", "HeatingPipe", "WaterTank", "SteamGenerator", "BalloonBase", "UpgradeProject"))
                )
            ):
                thing_subcat = "building"
                details["buildingGroup"] = classify_building(def_name, pstr, rel_file, details)
                details["building"] = elem_to_kv(el.find("building"))
                details["placeWorkers"] = [clean_text(x.text) for x in el.findall("./placeWorkers/li") if x.text]
            elif has_ingest or "Drug" in pstr:
                thing_subcat = "consumable"
                details["ingestible"] = elem_to_kv(el.find("ingestible"))
                if el.find("recipeMaker") is not None:
                    details["recipeMaker"] = elem_to_kv(el.find("recipeMaker"))
            elif cat in ("Ethereal", "Mote", "Projectile") or any(k in pstr for k in ("Skyfaller", "BalloonFlight", "XueFlyer")) or any(k in tc for k in ("Skyfaller", "Flyer", "Spawner", "Mote")):
                thing_subcat = "ethereal"
            else:
                thing_subcat = "item"
                if el.find("recipeMaker") is not None:
                    details["recipeMaker"] = elem_to_kv(el.find("recipeMaker"))

        # Type-specific extraction for non-ThingDefs
        if def_type == "LastAutumn.ChapterDef":
            details["chapter"] = {
                "number": int(el.findtext("number") or 0),
                "heatOutputPerSecond": clean_text(el.findtext("heatOutputPerSecond")) or "0",
                "coalCapacity": clean_text(el.findtext("coalCapacity")) or "0",
                "maxSteamHubs": clean_text(el.findtext("maxSteamHubs")) or "0",
                "entryCutscene": clean_text(el.findtext("entryCutscene")),
                "upgradeProject": clean_text(el.findtext("upgradeProject")),
                "nextChapter": clean_text(el.findtext("nextChapter")),
                "randomAdd": [clean_text(x.text) for x in el.findall("./randomIncidents/add/li") if x.text],
                "randomRemove": [clean_text(x.text) for x in el.findall("./randomIncidents/remove/li") if x.text],
                "fixedAdd": [clean_text(x.text) for x in el.findall("./fixedIncidents/add/li") if x.text],
                "timedAdd": [clean_text(x.text) for x in el.findall("./timedIncidents/add/li") if x.text],
            }

        elif def_type == "CutsceneFramework.CutsceneDef":
            is_placeholder_cutscene = "LastAutumn_ChapterIntro" in parent_chain
            details["cutscene"] = {
                "isPlaceholder": is_placeholder_cutscene,
                "playbackMode": clean_text(el.findtext("playbackMode")),
                "font": clean_text(el.findtext("font")),
                "showLetterbox": clean_text(el.findtext("showLetterbox")),
            }

        elif def_type == "ResearchProjectDef":
            details["research"] = {
                "tab": clean_text(el.findtext("tab")),
                "baseCost": float(el.findtext("baseCost") or 0),
                "techLevel": clean_text(el.findtext("techLevel")),
                "x": float(el.findtext("researchViewX") or 0),
                "y": float(el.findtext("researchViewY") or 0),
                "prerequisites": [clean_text(x.text) for x in el.findall("./prerequisites/li") if x.text],
                "hiddenPrerequisites": [clean_text(x.text) for x in el.findall("./hiddenPrerequisites/li") if x.text],
                "requiredResearchBuilding": clean_text(el.findtext("requiredResearchBuilding")),
                "techprintCount": clean_text(el.findtext("techprintCount")),
                "unlocks": [],  # populated in post-pass
            }

        elif def_type == "QuestScriptDef":
            ext_classes = [e.get("_class", "") for e in mod_exts]
            if "LastAutumn.KingdomQuest" in ext_classes:
                q_track = "kingdom"
            elif "LastAutumn.RebelQuest" in ext_classes:
                q_track = "rebel"
            elif any(k in def_name for k in ("Project141", "Project144", "Snowpiercer", "RoyalHearing", "WinterTax", "SwitchThePrince", "GhostParcel", "WhoIsTheMole")):
                q_track = "story"
            else:
                q_track = "world"
            details["quest"] = {
                "track": q_track,
                "rootSelectionWeight": clean_text(el.findtext("rootSelectionWeight")),
                "expireDaysRange": clean_text(el.findtext("expireDaysRange")),
                "autoAccept": clean_text(el.findtext("autoAccept")),
                "randomlySelectable": clean_text(el.findtext("randomlySelectable")),
                "rootClass": el.find("root").attrib.get("Class", "") if el.find("root") is not None else "",
                "extClasses": ext_classes,
            }

        elif def_type == "PawnKindDef":
            skills = []
            for li in el.findall("./skills/li"):
                skills.append(f"{clean_text(li.findtext('skill'))}: {clean_text(li.findtext('range'))}")
            forced_traits = []
            ft_node = el.find("forcedTraits")
            if ft_node is not None:
                for ch_t in ft_node:
                    forced_traits.append(f"{ch_t.tag}({clean_text(ch_t.text)})" if clean_text(ch_t.text) and clean_text(ch_t.text) != "0" else ch_t.tag)
            details["pawnKind"] = {
                "faction": clean_text(el.findtext("defaultFactionType")),
                "combatPower": clean_text(el.findtext("combatPower")),
                "itemQuality": clean_text(el.findtext("itemQuality")),
                "gender": clean_text(el.findtext("fixedGender")),
                "minAge": clean_text(el.findtext("minGenerationAge")),
                "maxAge": clean_text(el.findtext("maxGenerationAge")),
                "questOnly": any("QuestOnlyPawnKind" in e.get("_class", "") for e in mod_exts),
                "apparelRequired": [clean_text(x.text) for x in el.findall("./apparelRequired/li") if x.text],
                "apparelTags": [clean_text(x.text) for x in el.findall("./apparelTags/li") if x.text],
                "weaponTags": [clean_text(x.text) for x in el.findall("./weaponTags/li") if x.text],
                "startingHediffs": [clean_text(x.findtext("def")) for x in el.findall("./startingHediffs/li") if x.findtext("def")],
                "skills": skills,
                "forcedTraits": forced_traits,
            }

        elif def_type == "FactionDef":
            details["faction"] = {
                "fixedName": clean_text(el.findtext("fixedName")),
                "leaderTitle": clean_text(el.findtext("leaderTitle")),
                "techLevel": clean_text(el.findtext("techLevel")),
                "hidden": clean_text(el.findtext("hidden")),
                "basicMemberKind": clean_text(el.findtext("basicMemberKind")),
                "permanentEnemies": [clean_text(x.text) for x in el.findall("./modExtensions/li/factions/li") if x.text],
                "allowedTemp": clean_text(el.findtext("allowedArrivalTemperatureRange")),
                "color": clean_text(el.findtext("./colorSpectrum/li")),
            }

        elif def_type == "HediffDef":
            stages = []
            for st in el.findall("./stages/li"):
                stages.append(elem_to_kv(st))
            details["hediff"] = {
                "hediffClass": clean_text(el.findtext("hediffClass")),
                "isBad": clean_text(el.findtext("isBad")),
                "abilities": [clean_text(x.text) for x in el.findall("./abilities/li") if x.text],
                "stages": stages,
            }

        elif def_type == "AbilityDef":
            vp = elem_to_kv(el.find("verbProperties"))
            details["ability"] = {
                "groupDef": clean_text(el.findtext("groupDef")),
                "cooldownTicksRange": clean_text(el.findtext("cooldownTicksRange")),
                "charges": clean_text(el.findtext("charges")),
                "verbProperties": vp,
            }

        elif def_type == "ThoughtDef":
            stages = [elem_to_kv(st) for st in el.findall("./stages/li")]
            details["thought"] = {
                "durationDays": clean_text(el.findtext("durationDays")),
                "stackLimit": clean_text(el.findtext("stackLimit")),
                "stages": stages,
            }

        elif def_type == "IncidentDef":
            details["incident"] = {
                "category": clean_text(el.findtext("category")),
                "workerClass": clean_text(el.findtext("workerClass")),
                "baseChance": clean_text(el.findtext("baseChance")),
                "earliestDay": clean_text(el.findtext("earliestDay")),
                "minRefireDays": clean_text(el.findtext("minRefireDays")),
                "letterLabel": clean_text(el.findtext("letterLabel")),
                "letterDef": clean_text(el.findtext("letterDef")),
                "gameCondition": clean_text(el.findtext("gameCondition")),
                "questScriptDef": clean_text(el.findtext("questScriptDef")),
            }

        elif def_type == "GameConditionDef":
            details["gameCondition"] = {
                "conditionClass": clean_text(el.findtext("conditionClass")),
                "canBePermanent": clean_text(el.findtext("canBePermanent")),
                "letterText": clean_text(el.findtext("letterText")),
            }

        elif def_type == "RecipeDef":
            details["recipe"] = {
                "workAmount": clean_text(el.findtext("workAmount")),
                "workSpeedStat": clean_text(el.findtext("workSpeedStat")),
                "workSkill": clean_text(el.findtext("workSkill")),
                "recipeUsers": [clean_text(x.text) for x in el.findall("./recipeUsers/li") if x.text],
                "products": elem_to_kv(el.find("products")),
                "ingredients": [elem_to_kv(li) for li in el.findall("./ingredients/li")],
            }

        elif def_type == "PrefabDef":
            things = el.findall("./things/*")
            terrain = el.findall("./terrain/*")
            preview_png = PREFAB_PREVIEW_DIR / f"{p.stem}.png"
            pw, ph = 0, 0
            if preview_png.exists():
                try:
                    with Image.open(preview_png) as im:
                        pw, ph = im.size
                except Exception:
                    pass
            details["prefab"] = {
                "size": clean_text(el.findtext("size")),
                "thingGroups": len(things),
                "terrainGroups": len(terrain),
                "previewSrc": rel_from_docs(preview_png) if preview_png.exists() else None,
                "previewWidth": pw,
                "previewHeight": ph,
            }

        elif def_type == "WorldObjectDef":
            details["worldObject"] = {
                "worldObjectClass": clean_text(el.findtext("worldObjectClass")),
                "expandingIcon": clean_text(el.findtext("expandingIcon")),
                "canBePlayerHome": clean_text(el.findtext("canBePlayerHome")),
            }

        elif def_type == "SitePartDef":
            details["sitePart"] = {
                "workerClass": clean_text(el.findtext("workerClass")),
                "wantsThreatPoints": clean_text(el.findtext("wantsThreatPoints")),
                "tags": [clean_text(x.text) for x in el.findall("./tags/li") if x.text],
            }

        elif def_type == "ScenarioDef":
            scen = el.find("scenario")
            parts = []
            if scen is not None:
                for li in scen.findall("./parts/li"):
                    parts.append({
                        "class": li.attrib.get("Class", ""),
                        "def": clean_text(li.findtext("def")),
                        "thingDef": clean_text(li.findtext("thingDef")),
                        "count": clean_text(li.findtext("count")),
                    })
            details["scenario"] = {"parts": parts}

        elif def_type in ("JobDef", "DutyDef", "WorkGiverDef"):
            details["ai"] = {
                "driverClass": clean_text(el.findtext("driverClass")),
                "giverClass": clean_text(el.findtext("giverClass")),
                "workType": clean_text(el.findtext("workType")),
                "reportString": clean_text(el.findtext("reportString")),
                "verb": clean_text(el.findtext("verb")),
                "thinkNodeClass": el.find("thinkNode").attrib.get("Class", "") if el.find("thinkNode") is not None else "",
            }

        # Check placeholder warnings for this def
        def_warnings: list[str] = []
        if def_type == "CutsceneFramework.CutsceneDef" and details.get("cutscene", {}).get("isPlaceholder"):
            def_warnings.append("Placeholder chapter cutscene (inherits generic LastAutumn_ChapterIntro)")
        if tex_status == "vanilla" and thing_subcat in ("building", "weapon", "apparel", "item"):
            def_warnings.append(f"Uses vanilla texture: {raw_tex_paths[0]}")
        # Look for nearby XML comment directly mentioning placeholder in raw_xml or file
        if re.search(r"placeholder|temporary|todo|wip", raw_xml, re.I):
            def_warnings.append("Contains inline placeholder/temporary comment")

        # Check if translation exists where expected
        needs_zh = (not is_abstract) and bool(en_label) and def_type not in (
            "PrefabDef", "MapGeneratorDef", "GenStepDef", "ShaderDef", "ShaderTypeDef",
            "FleckDef", "SoundDef", "DutyDef", "ThinkTreeDef", "LetterDef",
            "CutsceneFramework.CutsceneDef",
        )
        has_zh = bool(zh_label) or not needs_zh

        all_defs.append({
            "id": f"{def_type}:{def_name}",
            "defType": def_type,
            "defName": def_name,
            "isAbstract": is_abstract,
            "parentChain": parent_chain,
            "thingSubcat": thing_subcat,
            "enLabel": en_label,
            "zhLabel": zh_label,
            "displayName": zh_label or en_label or def_name,
            "enDesc": en_desc,
            "zhDesc": zh_desc,
            "sourceFile": rel_file,
            "fileUri": file_uri(p),
            "texPaths": raw_tex_paths,
            "texStatus": tex_status,
            "primaryTex": primary_tex_src,
            "allTex": [tex_index[v]["src"] for v in resolved_tex_list],
            "hasZh": has_zh,
            "needsZh": needs_zh,
            "warnings": def_warnings,
            "filePlaceholders": placeholder_by_file.get(rel_file, []),
            "details": details,
            "rawXml": raw_xml,
        })

    # Post-pass 1: Link weapons to projectiles & compute DPS
    proj_by_name = {d["defName"]: d for d in all_defs if d["defType"] == "ThingDef" and d["thingSubcat"] == "projectile"}
    for d in all_defs:
        if d["defType"] == "ThingDef" and d["thingSubcat"] == "weapon":
            verbs = d["details"].get("verbs") or []
            if verbs:
                v0 = verbs[0]
                p_name = v0.get("defaultProjectile", "")
                p_def = proj_by_name.get(p_name)
                if p_def:
                    proj = p_def["details"].get("projectile", {})
                    d["details"]["linkedProjectile"] = {
                        "defName": p_name,
                        "damageDef": proj.get("damageDef", ""),
                        "damage": proj.get("damageAmountBase", ""),
                        "ap": proj.get("armorPenetrationBase", ""),
                        "stoppingPower": proj.get("stoppingPower", ""),
                        "speed": proj.get("speed", ""),
                        "explosionRadius": proj.get("explosionRadius", ""),
                    }
                    try:
                        dmg = float(proj.get("damageAmountBase", 0))
                        burst = float(v0.get("burstShotCount", 1) or 1)
                        warmup = float(v0.get("warmupTime", 0) or 0)
                        cooldown = float(d["details"]["statBases"].get("RangedWeapon_Cooldown", 0) or 0)
                        tbb = float(v0.get("ticksBetweenBurstShots", 0) or 0)
                        cycle = warmup + cooldown + max(0.0, burst - 1.0) * (tbb / 60.0)
                        if cycle > 0 and dmg > 0:
                            d["details"]["computedDps"] = round((dmg * burst) / cycle, 2)
                            d["details"]["burstDamage"] = round(dmg * burst, 1)
                            d["details"]["cycleSeconds"] = round(cycle, 2)
                    except Exception:
                        pass

    # Post-pass 2: Reverse-map ResearchProjectDef unlocks
    research_by_name = {d["defName"]: d for d in all_defs if d["defType"] == "ResearchProjectDef"}
    for d in all_defs:
        if d["isAbstract"]:
            continue
        for rp in d["details"].get("researchPrerequisites") or []:
            if rp in research_by_name:
                research_by_name[rp]["details"]["research"]["unlocks"].append({
                    "id": d["id"],
                    "defName": d["defName"],
                    "defType": d["defType"],
                    "subcat": d["thingSubcat"],
                    "displayName": d["displayName"],
                    "primaryTex": d["primaryTex"],
                })

    return all_defs, xml_placeholders


def classify_building(def_name: str, parent_str: str, rel_file: str, details: dict[str, Any]) -> str:
    dn = def_name.lower()
    ps = parent_str.lower()
    if "devenergytower" in ps or any(dn.endswith(x) for x in ("foundation", "rig", "boiler", "furnacecore", "complete")):
        if "upgrade" in dn:
            return "Energy Tower & Upgrades"
        return "Dev / Testing Towers"
    if "energytower" in dn or "upgradeproject" in ps:
        return "Energy Tower & Upgrades"
    if any(k in dn or k in ps for k in ("radiator", "pipe", "steamhub", "watertank", "steamgenerator", "insulatedwall")):
        return "Heating & Thermal Network"
    if "coal" in dn or "drill" in dn:
        return "Coal Mining"
    if "balloon" in dn:
        return "Hot Air Balloons"
    if any(k in dn for k in ("radio", "weather", "monument")):
        return "Comms, Weather & Outpost"
    if any(k in dn for k in ("crate", "mortar", "ammo", "turret", "switch")):
        return "Military, Artillery & Crates"
    return "Other Buildings"


# ---------------------------------------------------------------------------
# 4. C# Source Code Analyzer (LOC, Classes, Harmony Patches, DebugActions, TODOs)
# ---------------------------------------------------------------------------

def classify_cs_domain(filename: str) -> str:
    f = filename.lower()
    if f.startswith("xue") or "rebelxue" in f:
        return "Boss Xue Combat & AI"
    if any(k in f for k in ("energytower", "chapter", "scenpart", "campaign", "cutscene")):
        return "Campaign, Chapters & Energy Tower"
    if any(k in f for k in ("heating", "radiator", "steam", "watertank", "insulatedwall", "globalheat", "thermal", "vanillatemperature")):
        return "Heating Network & Steam Power"
    if any(k in f for k in ("whiteout", "iceage", "deepsnow", "freezing", "coldstress", "indoorfrost", "maptemperature", "worldclimate", "travelwarmth", "handwarmer")):
        return "Ice Age, Whiteout & Cold Survival"
    if any(k in f for k in ("coal", "vodka", "paperwork", "reportfile", "researchmanual", "prefab")):
        return "Coal, Industry & Items"
    if any(k in f for k in ("refugee",)):
        return "Refugees & Refugee Camps"
    if any(k in f for k in ("project141", "project144", "snowpiercer", "switchtheprince", "ghostparcel", "whoisthemole", "blindspot", "deserter", "grayaccomplice", "royalhearing", "wintertax", "lostsurveyor", "lostconvoy")):
        return "Major Story Arcs & Setpiece Quests"
    if any(k in f for k in ("kingdomcommissar", "counterbattery", "subterranean", "blizzardsniper", "suicidebomber", "stealthcoat", "illuminationflare", "elitesniper", "permanentenemy")):
        return "Faction Combat & Ch5 Endgame Units"
    if any(k in f for k in ("kingdom", "rebel", "radio", "orbital", "delivery", "hospitality", "emergency", "crosssite", "coverproject", "casualty", "localstone", "mineral", "propaganda", "sitelabor", "supplyrecovery", "temporaryagitator", "weatherdetection")):
        return "Kingdom / Rebel Comms & Quests"
    if any(k in f for k in ("balloon",)):
        return "Hot Air Balloons"
    if any(k in f for k in ("genstep", "outpost", "fixedprefab", "crate", "weather")):
        return "Map Generation & Sites"
    if any(k in f for k in ("ui", "overlay", "sectionlayer", "marker")):
        return "UI & Map Overlays"
    if any(k in f for k in ("debug", "concealment", "mod", "defs", "compat", "revision", "questonly")):
        return "Core Systems, Concealment & Debug"
    return "Other Systems"


def analyze_csharp(tex_index: dict[str, dict[str, Any]], tex_set: set[str]) -> dict[str, Any]:
    src_root = REPO_ROOT / "Source" / "LastAutumn"
    cs_files = sorted(
        p for p in src_root.rglob("*.cs")
        if "obj" not in p.parts and "bin" not in p.parts
    )

    files_data: list[dict[str, Any]] = []
    harmony_patches: list[dict[str, Any]] = []
    debug_actions: list[dict[str, Any]] = []
    cs_placeholders: list[dict[str, Any]] = []
    total_loc = 0

    type_re = re.compile(r"^\s*(?:public|internal|private|protected)?\s*(?:static|abstract|sealed|partial)?\s*(?:partial\s+)?(class|struct|enum|interface)\s+([A-Za-z0-9_]+)", re.M)
    harmony_re = re.compile(r"\[HarmonyPatch\(([^]]*)\)\]", re.S)
    debug_attr_re = re.compile(r"\[DebugAction\s*\(([^]]*)\)\]\s*(?:public|private|internal)?\s*static\s+\S+\s+(\w+)", re.S)
    debug_node_re = re.compile(r'new\s+DebugActionNode\s*\(\s*"([^"]+)"\s*\)')
    todo_re = re.compile(r"//.*\b(TODO|FIXME|HACK|PLACEHOLDER|WIP|TEMP)\b", re.I)
    str_lit_re = re.compile(r'"((?:Things|Weather|World|UI|Icon)/[A-Za-z0-9_/\-]+)"')

    for p in cs_files:
        rel = rel_posix(p)
        txt = read_text_safe(p)
        lines = txt.splitlines()
        loc = len(lines)
        total_loc += loc
        domain = classify_cs_domain(p.name)

        types = [{"kind": m.group(1), "name": m.group(2)} for m in type_re.finditer(txt)]

        # Harmony patches
        file_patches = []
        for m in harmony_re.finditer(txt):
            args = " ".join(m.group(1).split())
            line_no = txt[: m.start()].count("\n") + 1
            entry = {
                "file": p.name,
                "path": rel,
                "fileUri": file_uri(p),
                "line": line_no,
                "args": args,
            }
            file_patches.append(entry)
            harmony_patches.append(entry)

        # DebugAction attributes
        file_debug_count = 0
        for m in debug_attr_re.finditer(txt):
            args = " ".join(m.group(1).split())
            fn = m.group(2)
            line_no = txt[: m.start()].count("\n") + 1
            # Try to extract label string (2nd quoted arg or first after Category)
            q_strs = re.findall(r'"([^"]+)"', args)
            label = q_strs[-1] if q_strs else fn
            debug_actions.append({
                "kind": "DebugAction",
                "file": p.name,
                "path": rel,
                "fileUri": file_uri(p),
                "line": line_no,
                "method": fn,
                "label": label,
                "raw": args,
            })
            file_debug_count += 1

        # DebugActionNode inside DebugActionYielder
        if "DebugActionYielder" in txt:
            for m in debug_node_re.finditer(txt):
                line_no = txt[: m.start()].count("\n") + 1
                debug_actions.append({
                    "kind": "DebugActionNode",
                    "file": p.name,
                    "path": rel,
                    "fileUri": file_uri(p),
                    "line": line_no,
                    "method": "YieldTriggerActions",
                    "label": m.group(1),
                    "raw": m.group(0),
                })
                file_debug_count += 1

        # TODO / Placeholder comments
        file_todos = []
        for i, line in enumerate(lines, 1):
            if todo_re.search(line):
                item = {
                    "source": "C#",
                    "file": rel,
                    "fileUri": file_uri(p),
                    "line": i,
                    "text": line.strip(),
                }
                file_todos.append(item)
                cs_placeholders.append(item)

        # Cross-reference texture paths used in C#
        for m in str_lit_re.finditer(txt):
            tp = m.group(1)
            for v in resolve_tex_variants(tp, tex_set):
                if p.name not in tex_index[v]["usedByCs"]:
                    tex_index[v]["usedByCs"].append(p.name)

        files_data.append({
            "name": p.name,
            "path": rel,
            "fileUri": file_uri(p),
            "domain": domain,
            "loc": loc,
            "sizeBytes": p.stat().st_size,
            "types": types,
            "harmonyCount": len(file_patches),
            "debugCount": file_debug_count,
            "todoCount": len(file_todos),
            "todos": file_todos,
        })

    return {
        "totalFiles": len(files_data),
        "totalLoc": total_loc,
        "files": files_data,
        "harmonyPatches": harmony_patches,
        "debugActions": debug_actions,
        "placeholders": cs_placeholders,
    }


# ---------------------------------------------------------------------------
# 5. Patches, Shaders, Sounds, ArtSource, Docs & Git History
# ---------------------------------------------------------------------------

def extract_patches() -> list[dict[str, Any]]:
    patch_files = sorted((REPO_ROOT / "1.7" / "Patches").glob("*.xml"))
    compat_root = REPO_ROOT / "1.7" / "Compatibility"
    if compat_root.exists():
        patch_files.extend(sorted(compat_root.rglob("*.xml")))

    out = []
    for p in patch_files:
        raw = read_text_safe(p)
        is_compat = "Compatibility" in p.parts
        compat_mod = p.parts[p.parts.index("Compatibility") + 1] if is_compat else None
        ops = []
        xpaths = []
        try:
            root = ET.parse(p).getroot()
            for op in root.findall(".//Operation"):
                cls = op.attrib.get("Class", "Operation")
                ops.append(cls)
            for li in root.findall(".//operations/li"):
                cls = li.attrib.get("Class", "li")
                ops.append(cls)
            for xp in root.findall(".//xpath"):
                if xp.text and xp.text.strip():
                    xpaths.append(xp.text.strip())
        except Exception:
            pass
        out.append({
            "name": p.name,
            "path": rel_posix(p),
            "fileUri": file_uri(p),
            "isCompat": is_compat,
            "compatMod": compat_mod,
            "operations": ops,
            "xpaths": xpaths,
            "rawXml": raw,
        })
    return out


def extract_shaders() -> list[dict[str, Any]]:
    shaders_root = REPO_ROOT / "1.7" / "Shaders"
    out = []
    if shaders_root.exists():
        for p in sorted(shaders_root.rglob("*")):
            if not p.is_file():
                continue
            code = read_text_safe(p)
            out.append({
                "name": p.name,
                "path": rel_posix(p),
                "fileUri": file_uri(p),
                "stage": "Vertex" if ".vert" in p.name else ("Fragment" if ".frag" in p.name else "Shader"),
                "loc": len(code.splitlines()),
                "sizeBytes": p.stat().st_size,
                "code": code,
            })
    return out


def extract_sounds() -> list[dict[str, Any]]:
    sounds_root = REPO_ROOT / "1.7" / "Sounds"
    out = []
    if sounds_root.exists():
        for p in sorted(sounds_root.rglob("*")):
            if not p.is_file():
                continue
            info: dict[str, Any] = {
                "name": p.name,
                "path": rel_posix(p),
                "src": rel_from_docs(p),
                "fileUri": file_uri(p),
                "sizeBytes": p.stat().st_size,
                "durationSec": None,
                "sampleRate": None,
                "channels": None,
            }
            if p.suffix.lower() == ".wav":
                try:
                    with wave.open(str(p), "rb") as wf:
                        frames = wf.getnframes()
                        rate = wf.getframerate()
                        info["sampleRate"] = rate
                        info["channels"] = wf.getnchannels()
                        info["durationSec"] = round(frames / float(rate), 2) if rate else None
                except Exception:
                    pass
            out.append(info)
    return out


def extract_art_source() -> list[dict[str, Any]]:
    art_root = REPO_ROOT / "ArtSource"
    groups: list[dict[str, Any]] = []
    if not art_root.exists():
        return groups

    for sub in sorted(art_root.iterdir()):
        if not sub.is_dir():
            continue
        files = []
        for p in sorted(sub.rglob("*")):
            if not p.is_file() or "__pycache__" in p.parts:
                continue
            ext = p.suffix.lower()
            kind = (
                "image" if ext in {".png", ".jpg", ".jpeg", ".webp"}
                else "svg" if ext == ".svg"
                else "doc" if ext in {".md", ".txt"}
                else "script" if ext in {".py", ".cjs", ".js", ".ps1"}
                else "other"
            )
            w, h = 0, 0
            if kind == "image":
                try:
                    with Image.open(p) as im:
                        w, h = im.size
                except Exception:
                    pass
            files.append({
                "name": p.name,
                "rel": p.relative_to(sub).as_posix(),
                "path": rel_posix(p),
                "src": rel_from_docs(p),
                "fileUri": file_uri(p),
                "kind": kind,
                "width": w,
                "height": h,
                "sizeBytes": p.stat().st_size,
            })
        groups.append({
            "group": sub.name,
            "totalFiles": len(files),
            "imageCount": sum(1 for f in files if f["kind"] == "image"),
            "svgCount": sum(1 for f in files if f["kind"] == "svg"),
            "scriptCount": sum(1 for f in files if f["kind"] == "script"),
            "files": files,
        })
    return groups


def parse_chapter5_spec(cs_files_set: set[str]) -> dict[str, Any]:
    spec_path = DOCS_DIR / "Chapter5白幕终局设计与开发规格书.md"
    if not spec_path.exists():
        return {"exists": False}

    txt = read_text_safe(spec_path)
    ver_m = re.search(r"文档版本[^`]*`([^`]+)`", txt)
    version = ver_m.group(1) if ver_m else "unknown"

    # Extract §9 TBD table
    tbds: list[dict[str, Any]] = []
    sec9_m = re.search(r"## 9\. 待拍板决策总表.*?\n(.*)", txt, re.S)
    if sec9_m:
        for line in sec9_m.group(1).splitlines():
            line = line.strip()
            if not line.startswith("|") or line.startswith("| 编号") or line.startswith("| :---"):
                continue
            cols = [c.strip() for c in line.strip("|").split("|")]
            if len(cols) >= 4:
                code = re.sub(r"[`*]", "", cols[0]).strip()
                status_raw = cols[3]
                locked = "已锁定" in status_raw or "✅" in status_raw
                tbds.append({
                    "id": code,
                    "topic": cols[1],
                    "recommendation": cols[2],
                    "statusRaw": status_raw,
                    "locked": locked,
                })

    # Extract §7 Edge Cases table
    edge_cases: list[dict[str, Any]] = []
    sec7_m = re.search(r"## 7\. 全边界条件清单.*?\n(.*?)\n---", txt, re.S)
    if sec7_m:
        for line in sec7_m.group(1).splitlines():
            line = line.strip()
            if not line.startswith("|") or line.startswith("| 编号") or line.startswith("| :---"):
                continue
            cols = [c.strip() for c in line.strip("|").split("|")]
            if len(cols) >= 3:
                code = re.sub(r"[`*]", "", cols[0]).strip()
                edge_cases.append({
                    "id": code,
                    "scenario": cols[1],
                    "behavior": cols[2],
                })

    # Extract §6 Schedules (Table A, B, C)
    def parse_md_table(section_regex: str) -> list[list[str]]:
        m = re.search(section_regex, txt, re.S)
        if not m:
            return []
        rows = []
        for line in m.group(1).splitlines():
            line = line.strip()
            if not line.startswith("|"):
                continue
            if ":---" in line or "槽位 ID" in line or "独立事件 ID" in line:
                continue
            cols = [re.sub(r"[`*]", "", c).strip() for c in line.strip("|").split("|")]
            if cols:
                rows.append(cols)
        return rows

    schedules = {
        "pureRebelWaves": parse_md_table(r"##### 起义军常规袭击与终局波.*?\n(.*?)\n##### 起义军独立事件"),
        "pureRebelIndep": parse_md_table(r"##### 起义军独立事件.*?\n(.*?)\n### 6\.2"),
        "pureKingdomWaves": parse_md_table(r"##### 王国组合袭击与终局波.*?\n(.*?)\n### 6\.3"),
        "mixedWaves": parse_md_table(r"##### 混打常规/组合袭击与终局波.*?\n(.*?)\n##### 混打表起义军独立事件"),
        "mixedIndep": parse_md_table(r"##### 混打表起义军独立事件.*?\n(.*?)\n### 6\.4"),
    }

    # Combat elements implementation checklist cross-referenced against actual C# files
    combat_elements = [
        {"id": "K-E0", "faction": "Kingdom", "name": "王国组合袭击与点数分配 (4选2~3)", "specStatus": "Locked", "codeFiles": [], "implStatus": "Spec Locked / Pending Director"},
        {"id": "K-E1", "faction": "Kingdom", "name": "反炮兵作战 (Counter-Battery Ops)", "specStatus": "Locked", "codeFiles": ["KingdomCounterBattery.cs"], "implStatus": "Implemented" if "KingdomCounterBattery.cs" in cs_files_set else "Pending"},
        {"id": "K-E2", "faction": "Kingdom", "name": "督军督战推进 (Commissar-Driven Push)", "specStatus": "Locked", "codeFiles": ["KingdomCommissarPush.cs"], "implStatus": "Implemented" if "KingdomCommissarPush.cs" in cs_files_set else "Pending"},
        {"id": "K-E3", "faction": "Kingdom", "name": "钻地作战 (Subterranean Assault)", "specStatus": "Locked", "codeFiles": ["KingdomSubterraneanAssault.cs"], "implStatus": "Implemented" if "KingdomSubterraneanAssault.cs" in cs_files_set else "Pending"},
        {"id": "K-E4", "faction": "Kingdom", "name": "氛围照明弹 (Illumination Flare)", "specStatus": "Locked", "codeFiles": ["IlluminationFlare.cs"], "implStatus": "Implemented" if "IlluminationFlare.cs" in cs_files_set else "Pending"},
        {"id": "K-E5", "faction": "Kingdom", "name": "王国决战兵器 (Kingdom Final Boss)", "specStatus": "TBD-8", "codeFiles": [], "implStatus": "Design TBD (K1/K2/K3)"},
        {"id": "R-E0", "faction": "Rebel", "name": "起义军常规轮次与独立事件调度", "specStatus": "Locked", "codeFiles": [], "implStatus": "Spec Locked / Pending Director"},
        {"id": "R-E1", "faction": "Rebel", "name": "无报警渗透/刺杀 (Silent Assassination)", "specStatus": "Locked", "codeFiles": ["GuerrillaStealthCoat.cs"], "implStatus": "Coat/Skill Ready, Squad Pending"},
        {"id": "R-E2", "faction": "Rebel", "name": "自爆步兵 (Suicide Bomber)", "specStatus": "Locked", "codeFiles": ["RebelSuicideBomber.cs"], "implStatus": "Implemented" if "RebelSuicideBomber.cs" in cs_files_set else "Pending"},
        {"id": "R-E3", "faction": "Rebel", "name": "雪雾狙击手 (Blizzard Sniper)", "specStatus": "Locked (TBD-3.15/16)", "codeFiles": ["BlizzardSniperAssault.cs", "BlizzardSniperKite.cs", "RebelEliteSniperRifle.cs"], "implStatus": "Implemented" if "BlizzardSniperAssault.cs" in cs_files_set else "Pending"},
        {"id": "R-E4", "faction": "Rebel", "name": "起义军决战兵器 (Rebel Final Boss)", "specStatus": "TBD-8", "codeFiles": ["RebelXue.cs", "XueCombatAI.cs"], "implStatus": "Xue Boss Ready / R1-R3 TBD"},
    ]

    branches = [
        {"id": "KingdomAlly", "name": "路线 1 · 王国盟友线", "event": "皇室迁都至 143 工程 (W5)", "pool": "起义军袭击池 (表 A)", "endings": ["新王都 (NewCapital)", "新王朝 (NewDynasty)"], "status": "TBD-4"},
        {"id": "KingdomNonAlly", "name": "路线 2 · 王国非盟友线", "event": "皇室索取控制权 (W6)", "pool": "起义军池 → 拒绝后切混打表 C", "endings": ["鸠占鹊巢失败 (HostileTakeoverFail)", "孤岛 (IsolatedBastion)"], "status": "TBD-5"},
        {"id": "RebelAligned", "name": "路线 3 · 起义军线", "event": "皇室迁都另一工程斩首作战 (W7)", "pool": "王国袭击池 (表 B)", "endings": ["起义军的遗产 (RebelLegacy)", "南北朝之争 (DividedRealm)"], "status": "TBD-6"},
        {"id": "BothHostile", "name": "路线 4 · 双方敌对线", "event": "双线死守 (无专属事件链)", "pool": "王国 + 起义军混打表 C", "endings": ["焦土孤城 / 独行者 (IsolatedBastion)"], "status": "Locked"},
    ]

    return {
        "exists": True,
        "path": rel_posix(spec_path),
        "fileUri": file_uri(spec_path),
        "version": version,
        "tbds": tbds,
        "lockedCount": sum(1 for t in tbds if t["locked"]),
        "pendingCount": sum(1 for t in tbds if not t["locked"]),
        "edgeCases": edge_cases,
        "schedules": schedules,
        "combatElements": combat_elements,
        "branches": branches,
    }


def extract_git_history() -> dict[str, Any]:
    def run_git(args: list[str]) -> str:
        return subprocess.check_output(["git", *args], cwd=REPO_ROOT).decode("utf-8", errors="replace").strip()

    try:
        branch = run_git(["rev-parse", "--abbrev-ref", "HEAD"])
        head = run_git(["rev-parse", "--short", "HEAD"])
        log_raw = run_git(["log", "--format=%h|%ad|%s", "--date=short"])
        commits = []
        by_day = Counter()
        for line in log_raw.splitlines():
            parts = line.split("|", 2)
            if len(parts) == 3:
                h, d, s = parts
                commits.append({"hash": h, "date": d, "subject": s})
                by_day[d] += 1
        daily = [{"date": d, "count": by_day[d]} for d in sorted(by_day.keys())]
        return {
            "branch": branch,
            "head": head,
            "totalCommits": len(commits),
            "firstDate": daily[0]["date"] if daily else "",
            "lastDate": daily[-1]["date"] if daily else "",
            "daily": daily,
            "commits": commits,
        }
    except Exception as e:
        return {"error": str(e), "totalCommits": 0, "daily": [], "commits": []}


def extract_about_metadata() -> dict[str, Any]:
    about_p = REPO_ROOT / "About" / "About.xml"
    root = ET.parse(about_p).getroot()
    deps = []
    for li in root.findall("./modDependencies/li"):
        deps.append({
            "packageId": clean_text(li.findtext("packageId")),
            "displayName": clean_text(li.findtext("displayName")),
            "url": clean_text(li.findtext("steamWorkshopUrl")),
        })
    load_after = [clean_text(x.text) for x in root.findall("./loadAfter/li") if x.text]
    return {
        "name": clean_text(root.findtext("name")),
        "author": clean_text(root.findtext("author")),
        "packageId": clean_text(root.findtext("packageId")),
        "supportedVersions": [clean_text(x.text) for x in root.findall("./supportedVersions/li") if x.text],
        "description": clean_text(root.findtext("description")),
        "dependencies": deps,
        "loadAfter": load_after,
    }


def extract_all() -> dict[str, Any]:
    about = extract_about_metadata()
    loc = load_localization()
    tex_index, tex_set = scan_textures()
    all_defs, xml_placeholders = parse_all_defs(loc, tex_index, tex_set)
    csharp = analyze_csharp(tex_index, tex_set)
    patches = extract_patches()
    shaders = extract_shaders()
    sounds = extract_sounds()
    art_source = extract_art_source()
    cs_names = {f["name"] for f in csharp["files"]}
    ch5 = parse_chapter5_spec(cs_names)
    git_info = extract_git_history()

    # Build localization coverage summary by DefType
    def_loc_by_type: dict[str, dict[str, Any]] = {}
    for d in all_defs:
        if not d["needsZh"]:
            continue
        t = d["defType"]
        if t not in def_loc_by_type:
            def_loc_by_type[t] = {"defType": t, "total": 0, "translated": 0, "missing": []}
        def_loc_by_type[t]["total"] += 1
        if d["hasZh"]:
            def_loc_by_type[t]["translated"] += 1
        else:
            def_loc_by_type[t]["missing"].append({
                "defName": d["defName"],
                "enLabel": d["enLabel"],
                "sourceFile": d["sourceFile"],
            })

    # Texture list with usage flags
    textures_list = sorted(tex_index.values(), key=lambda x: x["rel"])
    for t in textures_list:
        if t["usedByXml"] and t["usedByCs"]:
            t["usage"] = "xml+cs"
        elif t["usedByXml"]:
            t["usage"] = "xml"
        elif t["usedByCs"]:
            t["usage"] = "cs"
        else:
            t["usage"] = "unreferenced"

    # Compute high-level KPI stats
    def_counts = Counter(d["defType"] for d in all_defs)
    thing_counts = Counter(d["thingSubcat"] for d in all_defs if d["defType"] == "ThingDef")

    custom_tex_defs = [d for d in all_defs if d["texStatus"] == "custom"]
    vanilla_tex_defs = [d for d in all_defs if d["texStatus"] == "vanilla"]
    vanilla_art_todo = [d for d in vanilla_tex_defs if d["thingSubcat"] in ("building", "weapon", "apparel", "item")]

    total_en_keys = sum(f["enCount"] for f in loc["keyedFiles"])
    total_zh_keys = sum(f["zhCount"] for f in loc["keyedFiles"])
    missing_zh_key_total = sum(len(f["missingZh"]) for f in loc["keyedFiles"])
    total_loc_defs = sum(v["total"] for v in def_loc_by_type.values())
    translated_loc_defs = sum(v["translated"] for v in def_loc_by_type.values())

    cutscenes = [d for d in all_defs if d["defType"] == "CutsceneFramework.CutsceneDef" and not d["isAbstract"]]
    custom_cutscenes = sum(1 for c in cutscenes if not c["details"].get("cutscene", {}).get("isPlaceholder"))

    all_placeholders = xml_placeholders + csharp["placeholders"]

    return {
        "generatedAt": dt.datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "repoRoot": REPO_ROOT.as_posix(),
        "about": about,
        "summary": {
            "totalDefs": len(all_defs),
            "totalDefTypes": len(def_counts),
            "defCounts": dict(def_counts.most_common()),
            "thingCounts": dict(thing_counts.most_common()),
            "totalCsFiles": csharp["totalFiles"],
            "totalCsLoc": csharp["totalLoc"],
            "totalHarmonyPatches": len(csharp["harmonyPatches"]),
            "totalDebugActions": len(csharp["debugActions"]),
            "totalTextures": len(textures_list),
            "usedTextures": sum(1 for t in textures_list if t["usage"] != "unreferenced"),
            "unreferencedTextures": sum(1 for t in textures_list if t["usage"] == "unreferenced"),
            "customTexDefs": len(custom_tex_defs),
            "vanillaTexDefs": len(vanilla_tex_defs),
            "vanillaArtTodoCount": len(vanilla_art_todo),
            "totalArtSourceFiles": sum(g["totalFiles"] for g in art_source),
            "totalArtSourceGroups": len(art_source),
            "totalPatches": len(patches),
            "totalShaders": len(shaders),
            "totalSounds": len(sounds),
            "totalPrefabs": def_counts.get("PrefabDef", 0),
            "totalQuests": def_counts.get("QuestScriptDef", 0),
            "totalResearch": def_counts.get("ResearchProjectDef", 0),
            "totalKeyedFiles": len(loc["keyedFiles"]),
            "totalDefInjectedFiles": len(loc["defInjectedFiles"]),
            "totalEnKeys": total_en_keys,
            "totalZhKeys": total_zh_keys,
            "missingZhKeys": missing_zh_key_total,
            "locDefsTotal": total_loc_defs,
            "locDefsTranslated": translated_loc_defs,
            "cutscenesTotal": len(cutscenes),
            "cutscenesCustom": custom_cutscenes,
            "totalPlaceholders": len(all_placeholders),
            "ch5Locked": ch5.get("lockedCount", 0),
            "ch5Pending": ch5.get("pendingCount", 0),
            "totalCommits": git_info.get("totalCommits", 0),
        },
        "defs": all_defs,
        "csharp": csharp,
        "patches": patches,
        "shaders": shaders,
        "sounds": sounds,
        "textures": textures_list,
        "artSource": art_source,
        "localization": {
            "keyedFiles": loc["keyedFiles"],
            "defInjectedFiles": loc["defInjectedFiles"],
            "defCoverageByType": sorted(def_loc_by_type.values(), key=lambda x: x["defType"]),
        },
        "placeholders": {
            "xml": xml_placeholders,
            "csharp": csharp["placeholders"],
            "vanillaArtTodo": [
                {
                    "id": d["id"],
                    "defName": d["defName"],
                    "displayName": d["displayName"],
                    "subcat": d["thingSubcat"],
                    "texPaths": d["texPaths"],
                    "sourceFile": d["sourceFile"],
                }
                for d in vanilla_art_todo
            ],
        },
        "chapter5": ch5,
        "git": git_info,
    }


if __name__ == "__main__":
    data = extract_all()
    print(json.dumps(data["summary"], indent=2, ensure_ascii=False))
