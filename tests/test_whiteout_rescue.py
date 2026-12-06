"""Regression coverage for the native Chapter 5 culvert rescue content."""
from pathlib import Path
import re
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / "1.7"


class TestWhiteoutRescueContent(unittest.TestCase):
    def test_one_off_quest_has_tendable_mobility_injury(self):
        data = ET.parse(ROOT / "Defs/WhiteoutRescue.xml").getroot()
        quest = data.find("QuestScriptDef")
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.findtext("autoAccept"), "true")
        self.assertEqual(quest.find("root").get("Class"), "LastAutumn.QuestNode_WhiteoutRescue")
        injury = data.find("HediffDef")
        self.assertEqual(injury.findtext("tendable"), "true")
        self.assertIsNotNone(injury.find("comps/li[@Class='HediffCompProperties_TendDuration']"))
        self.assertEqual(injury.findtext(".//capMods/li/capacity"), "Moving")
        self.assertLess(float(injury.findtext(".//capMods/li/setMax")), 0.10)

    def test_all_outcomes_and_format_arguments_available_in_both_languages(self):
        def args(language):
            root = ET.parse(ROOT / "Languages" / language / "Keyed/WhiteoutRescue.xml").getroot()
            return {node.tag: sorted(re.findall(r"\{\d+\}", node.text or "")) for node in root}

        english = args("English")
        self.assertDictEqual(english, args("ChineseSimplified"))
        for result in ("Full", "Partial", "None"):
            self.assertIn("LastAutumn_WhiteoutRescue" + result, english)

    def test_patient_progress_includes_every_ward_and_carry_state(self):
        for locale in ("English", "ChineseSimplified"):
            keys = ET.parse(ROOT / "Languages" / locale / "Keyed/WhiteoutRescue.xml").getroot()
            for state in ("Haul", "Carrying", "Cold", "Tend", "Checking", "Stable", "Lost"):
                self.assertTrue(keys.findtext("LastAutumn_WhiteoutRescueWorker" + state))
            template = keys.findtext("LastAutumn_WhiteoutRescueWorkerStatus")
            self.assertEqual(sorted(re.findall(r"\{\d+\}", template)), ["{0}", "{1}"])
