from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class TestSteamAccumulator(unittest.TestCase):
    def test_is_a_constructible_heating_node_with_original_art(self):
        building = ET.parse(ROOT / "1.7/Defs/SteamAccumulator.xml").getroot().find("ThingDef")
        self.assertEqual(building.findtext("thingClass"), "LastAutumn.Building_SteamAccumulator")
        self.assertEqual(building.findtext("designationCategory"), "Temperature")
        self.assertEqual(building.findtext("researchPrerequisites/li"), "LastAutumn_SteamHubResearch")
        self.assertTrue((ROOT / "Textures" / (building.findtext("graphicData/texPath") + ".png")).is_file())
        self.assertEqual([c.attrib["Class"] for c in building.findall("comps/li")], ["CompProperties_Flickable"])

    def test_storage_inspection_is_localized(self):
        for locale in ("English", "ChineseSimplified"):
            keys = ET.parse(ROOT / "1.7/Languages" / locale / "Keyed/SteamAccumulator.xml").getroot()
            text = keys.findtext("LastAutumn_AccumulatorCharge")
            self.assertTrue(text)
            for value in range(4):
                self.assertIn("{" + str(value) + "}", text)
