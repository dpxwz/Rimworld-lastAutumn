"""Content invariants for craftable plateau apparel; native game QA covers actual wear."""
from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ET.parse(ROOT / "1.7/Defs/PlateauApparel.xml").getroot()
APPAREL = {d.findtext("defName"): d for d in DEFS.findall("ThingDef") if d.find("defName") is not None}
NAMES = ("LastAutumn_RebelWinterCoat", "LastAutumn_RebelSapperTunic", "LastAutumn_RebelCommissarCoat")


class TestPlateauApparel(unittest.TestCase):
    def test_each_rebel_garment_has_an_icon_and_three_ratkin_views(self):
        for name in NAMES:
            with self.subTest(name=name):
                d = APPAREL[name]
                texture = ROOT / "Textures" / d.findtext("graphicData/texPath")
                worn = ROOT / "Textures" / d.findtext("apparel/wornGraphicPath")
                self.assertTrue(texture.with_suffix(".png").is_file())
                for facing in ("south", "north", "east"):
                    self.assertTrue(worn.with_name(worn.name + f"_Thin_{facing}.png").is_file())

    def test_worker_tunic_layers_under_shell_and_officer_bonus_is_distinct(self):
        winter, sapper, officer = (APPAREL[n] for n in NAMES)
        self.assertEqual(sapper.findtext("apparel/layers/li"), "Middle")
        self.assertEqual(winter.findtext("apparel/layers/li"), "Shell")
        self.assertEqual(officer.findtext("apparel/layers/li"), "Shell")
        self.assertGreater(float(winter.findtext("statBases/Insulation_Cold")),
                           float(officer.findtext("statBases/Insulation_Cold")))
        self.assertGreater(float(sapper.findtext("equippedStatOffsets/ConstructionSpeed")), 0)
        self.assertGreater(float(officer.findtext("equippedStatOffsets/SocialImpact")), 0)

    def test_race_restriction_lists_every_thin_only_garment(self):
        patch = ET.parse(ROOT / "1.7/Patches/RebelFieldApparel.xml").getroot()
        restriction = {elem.text for elem in patch.findall(".//value/li")}
        self.assertTrue(set(NAMES).issubset(restriction))
