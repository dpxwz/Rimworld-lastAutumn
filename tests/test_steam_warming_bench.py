"""Validate steam bench registration and generated art."""
from pathlib import Path
import struct
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class SteamWarmingBenchTest(unittest.TestCase):
    def test_connects_research_work_and_a_timed_non_stacking_buff(self):
        defs = ET.parse(ROOT / "1.7/Defs/SteamWarmingBench.xml").getroot()
        building, job, warmth = defs
        self.assertEqual(building.findtext("thingClass"), "LastAutumn.Building_SteamWarmingBench")
        self.assertEqual(building.findtext("researchPrerequisites/li"), "LastAutumn_AdvancedHeatingFacilities")
        self.assertEqual(building.findtext("size"), "(2, 1)")
        self.assertEqual(job.findtext("driverClass"), "LastAutumn.JobDriver_SteamWarmingBench")
        self.assertEqual(warmth.findtext("stages/li/statOffsets/ComfyTemperatureMin"), "-8")
        self.assertEqual(warmth.findtext("comps/li/disappearsAfterTicks"), "15000")
        file = ROOT / ("Textures/" + building.findtext("graphicData/texPath") + ".png")
        signature = file.read_bytes()[:29]
        self.assertEqual(signature[:8], b"\x89PNG\r\n\x1a\n")
        self.assertEqual(struct.unpack(">II", signature[16:24]), (224, 112))
        self.assertEqual(signature[25], 6)  # RGBA

    def test_localization_covers_named_player_facing_defs(self):
        base = ROOT / "1.7/Languages/ChineseSimplified/DefInjected"
        for category, prefix, keys in (
            ("ThingDef", "LastAutumn_SteamWarmingBench", ("label", "description")),
            ("HediffDef", "LastAutumn_PredepartureWarmth", ("label", "description")),
            ("JobDef", "LastAutumn_WarmAtSteamBench", ("reportString",)),
        ):
            lang = ET.parse(base / category / "SteamWarmingBench.xml").getroot()
            for key in keys:
                self.assertTrue(lang.findtext(prefix + "." + key))


if __name__ == "__main__":
    unittest.main()