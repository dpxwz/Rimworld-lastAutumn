"""Optional Odyssey generation-step references are gated on individual entries."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET


class OptionalMapGenerationTest(unittest.TestCase):
    def test_story_maps_require_odyssey_only_for_its_generator_steps(self):
        files = ["BlindSpotRelay", "Project141Recovery", "Project144Raid", "Snowpiercer", "SwitchThePrince"]
        defs = Path(__file__).resolve().parents[1] / "1.7" / "Defs"
        filters = []
        for file in files:
            data = ET.parse(defs / (file + ".xml")).getroot()
            filters.extend(data.findall("./GenStepDef/preventsGenSteps"))
        self.assertEqual(6, len(filters))
        for filters_for_map in filters:
            self.assertIsNone(filters_for_map.get("MayRequire"))
            self.assertIn("AncientDrillPlatform", [entry.text for entry in filters_for_map])
            for entry in filters_for_map:
                self.assertEqual("Ludeon.RimWorld.Odyssey", entry.get("MayRequire"), entry.text)
