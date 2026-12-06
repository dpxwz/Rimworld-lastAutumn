from pathlib import Path
import unittest
from xml.etree import ElementTree as ET


class SteamThawGrateTest(unittest.TestCase):
    def test_walk_over_grate_with_construction_and_art(self):
        root = Path(__file__).resolve().parents[1]
        grate = ET.parse(root / "1.7/Defs/SteamThawGrate.xml").getroot().find("ThingDef")
        self.assertEqual(grate.findtext("passability"), "Standable")
        self.assertEqual(grate.findtext("size"), "(1, 1)")
        self.assertEqual(grate.findtext("placeWorkers/li"), "LastAutumn.PlaceWorker_SteamThawGrate")
        self.assertEqual(grate.findtext("researchPrerequisites/li"), "LastAutumn_AdvancedHeatingFacilities")
        tex = grate.findtext("graphicData/texPath") + ".png"
        self.assertTrue((root / "Textures" / tex).is_file())
        self.assertEqual(grate.find("comps/li").get("Class"), "CompProperties_Flickable")
