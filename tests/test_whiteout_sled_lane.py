from pathlib import Path
import re
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class TestWhiteoutSledLane(unittest.TestCase):
    def test_only_campaign_rolls_and_ends_on_colony_move(self):
        defs = ET.parse(ROOT / "1.7/Defs/WhiteoutSledLane.xml").find("QuestScriptDef")
        self.assertEqual(defs.findtext("defName"), "LastAutumn_WhiteoutSledLane")
        self.assertEqual(defs.findtext("autoAccept"), "true")
        self.assertEqual(defs.findtext("randomlySelectable"), "false")
        self.assertEqual(defs.findtext("endOnColonyMove"), "true")
        self.assertEqual(defs.find("root").get("Class"), "LastAutumn.QuestNode_WhiteoutSledLane")

    def test_instruction_and_progress_arguments_match_both_languages(self):
        loc = ROOT / "1.7/Languages"
        by_lang = []
        for lang in ("English", "ChineseSimplified"):
            keys = ET.parse(loc / lang / "Keyed/WhiteoutSledLane.xml").getroot()
            by_lang.append({n.tag: sorted(re.findall(r"\{\d+\}", n.text or "")) for n in keys})
        self.assertEqual(*by_lang)
        self.assertEqual(by_lang[0]["LastAutumn_WhiteoutSledLaneProgress"], ["{0}", "{1}", "{2}"])
