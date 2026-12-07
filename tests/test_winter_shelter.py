"""Check translation and save migration contracts for the shelter checklist."""
from pathlib import Path
import re
import unittest
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]


class WinterShelterContent(unittest.TestCase):
    def test_preparation_and_hourly_sample_are_localized(self):
        for lang in ("English", "ChineseSimplified"):
            keys = ET.parse(ROOT / "1.7" / "Languages" / lang / "Keyed/WinterShelter.xml").getroot()
            for key, args in {"Preparation": ["0", "1", "2", "3"],
                              "Progress": ["0", "1", "2", "3"],
                              "Sample": ["0", "1"]}.items():
                value = keys.findtext("LastAutumn_WinterShelter" + key)
                self.assertEqual(sorted(re.findall(r"\{(\d+)\}", value)), args)

    def test_save_keeps_old_progress_when_loading_a_legacy_sample(self):
        source = (ROOT / "Source/LastAutumn/WinterShelter.cs").read_text(encoding="utf-8")
        self.assertIn('Scribe_Values.Look(ref hours, "hours")', source)
        self.assertIn('Scribe_Values.Look(ref roofedBeds, "roofedBeds", -1)', source)
        self.assertIn("roofedBeds = beds;", source)
