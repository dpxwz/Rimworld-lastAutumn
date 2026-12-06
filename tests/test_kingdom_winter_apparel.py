from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ET.parse(ROOT / "1.7/Defs/KingdomWinterApparel.xml").getroot()
PATCH = ET.parse(ROOT / "1.7/Patches/KingdomWinterApparel.xml").getroot()
ZH = ET.parse(ROOT / "1.7/Languages/ChineseSimplified/DefInjected/ThingDef/KingdomWinterApparel.xml").getroot()


class TestKingdomWinterApparel(unittest.TestCase):
    def test_original_directional_art_matches_layer_and_has_chinese_text(self):
        restricted = {n.text for n in PATCH.findall("./Operation")[0].findall("value/li")}
        npc_tags = {n.text for op in PATCH.findall("./Operation")[1:] for n in op.findall("value/li")}
        for item in DEFS.findall("ThingDef"):
            name = item.findtext("defName")
            with self.subTest(name=name):
                self.assertIn(name, restricted)
                self.assertIn(item.findtext("apparel/tags/li"), npc_tags)
                self.assertTrue(ZH.findtext(name + ".label"))
                self.assertTrue(ZH.findtext(name + ".description"))
                base = ROOT / "Textures" / item.findtext("apparel/wornGraphicPath")
                suffix = "" if item.findtext("apparel/layers/li") == "Overhead" else "_Thin"
                self.assertTrue(base.with_suffix(".png").is_file())
                for facing in ("north", "east", "south"):
                    self.assertTrue(base.with_name(f"{base.name}{suffix}_{facing}.png").is_file())

    def test_medic_and_courier_have_different_roles_and_tailoring_cost(self):
        hood, smock = DEFS.findall("ThingDef")
        self.assertEqual(hood.findtext("apparel/countsAsClothingForNudity"), "false")
        self.assertEqual(hood.findtext("apparel/layers/li"), "Overhead")
        self.assertEqual(smock.findtext("apparel/layers/li"), "Middle")
        self.assertGreater(float(hood.findtext("equippedStatOffsets/MoveSpeed")), 0)
        self.assertLess(float(smock.findtext("equippedStatOffsets/MoveSpeed")), 0)
        self.assertGreater(float(smock.findtext("equippedStatOffsets/MedicalTendSpeed")), 0)
        self.assertGreater(int(smock.findtext("costStuffCount")), int(hood.findtext("costStuffCount")))
