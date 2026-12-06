from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ET.parse(ROOT / "1.7/Defs/KingdomWorkwear.xml").getroot()
PATCH = ET.parse(ROOT / "1.7/Patches/KingdomWorkwear.xml").getroot()


class TestKingdomWorkwear(unittest.TestCase):
    def test_three_jobs_and_layers_are_distinct(self):
        items = DEFS.findall("ThingDef")
        self.assertEqual(len(items), 3)
        self.assertEqual({d.findtext("apparel/layers/li") for d in items},
                         {"OnSkin", "Middle", "Shell"})
        self.assertEqual({next(iter(d.find("equippedStatOffsets"))).tag for d in items},
                         {"CookSpeed", "MiningSpeed", "ResearchSpeed"})

    def test_all_thin_art_exists_and_is_ratkin_restricted(self):
        restricted = {n.text for n in PATCH.findall("./Operation")[0].findall("value/li")}
        for item in DEFS.findall("ThingDef"):
            self.assertIn(item.findtext("defName"), restricted)
            base = ROOT / "Textures" / item.findtext("apparel/wornGraphicPath")
            self.assertTrue(base.with_suffix(".png").is_file())
            for direction in ("north", "south", "east"):
                self.assertTrue(base.with_name(base.name + "_Thin_" + direction + ".png").is_file())
