"""Check repair-crew clothes ship with correct art, layers, and localization."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ET.parse(ROOT / "1.7/Defs/WinterOutfitting.xml").getroot()
PATCH = ET.parse(ROOT / "1.7/Patches/WinterOutfitting.xml").getroot()
ZH = ET.parse(ROOT / "1.7/Languages/ChineseSimplified/DefInjected/ThingDef/WinterOutfitting.xml").getroot()


class WinterOutfittingTest(unittest.TestCase):
    def test_outfit_parts_have_distinct_tradeoffs(self):
        breeches, jacket = DEFS.findall("ThingDef")
        self.assertEqual(breeches.findtext("apparel/layers/li"), "OnSkin")
        self.assertEqual(breeches.findtext("apparel/bodyPartGroups/li"), "Legs")
        self.assertEqual(jacket.findtext("apparel/layers/li"), "Shell")
        self.assertGreater(float(breeches.findtext("equippedStatOffsets/MoveSpeed")), 0)
        self.assertLess(float(jacket.findtext("equippedStatOffsets/MoveSpeed")), 0)
        self.assertGreater(float(jacket.findtext("equippedStatOffsets/MiningSpeed")), 0)

    def test_both_new_patterns_have_wearable_and_inventory_art(self):
        allowed = {item.text for item in PATCH.findall("Operation/value/li")}
        for item in DEFS.findall("ThingDef"):
            name = item.findtext("defName")
            with self.subTest(name=name):
                self.assertIn(name, allowed)
                self.assertTrue(ZH.findtext(name + ".label"))
                self.assertTrue(ZH.findtext(name + ".description"))
                tex = ROOT / "Textures" / item.findtext("apparel/wornGraphicPath")
                self.assertTrue(tex.with_suffix(".png").is_file())
                for side in ("north", "east", "south"):
                    self.assertTrue(tex.with_name(f"{tex.name}_Thin_{side}.png").is_file())
