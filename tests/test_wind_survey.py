"""Content checks for the pre-whiteout survey."""
from pathlib import Path
import re
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class TestWindSurvey(unittest.TestCase):
    def test_asset_and_native_registrations(self):
        doc = ET.parse(ROOT / "1.7/Defs/PlateauWindSurvey.xml").getroot()
        post = doc.find("ThingDef")
        self.assertEqual(post.findtext("thingClass"), "LastAutumn.Building_WindSurveyPost")
        sprite = ROOT / "Textures" / (post.findtext("graphicData/texPath") + ".png")
        self.assertEqual(sprite.read_bytes()[:8], b"\x89PNG\r\n\x1a\n")
        self.assertEqual(doc.findtext("JobDef/driverClass"), "LastAutumn.JobDriver_ReadWindPost")
        self.assertEqual(doc.findtext("QuestScriptDef/autoAccept"), "true")
        self.assertEqual(doc.findtext("QuestScriptDef/randomlySelectable"), "false")
        self.assertTrue(doc.find("QuestScriptDef/root").get("Class").endswith("PlateauWindSurvey"))

    def test_translation_arguments(self):
        args_by_locale = []
        for lang in ("English", "ChineseSimplified"):
            data = ET.parse(ROOT / f"1.7/Languages/{lang}/Keyed/PlateauWindSurvey.xml").getroot()
            args_by_locale.append({node.tag: sorted(re.findall(r"\{\d+\}", node.text)) for node in data})
        self.assertDictEqual(*args_by_locale)
        self.assertIn("LastAutumn_WindSurveyExpired", args_by_locale[0])
        for channel in ("Depot", "Public"):
            self.assertEqual(args_by_locale[0]["LastAutumn_WindSurvey"+channel+"Result"], ["{0}", "{1}"])
