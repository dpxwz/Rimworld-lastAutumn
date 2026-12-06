"""Check clinic epilogue registrations, art and bilingual substitution."""
import re
import unittest
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
PATH = ROOT / "1.7"
DEFS = {node.findtext("defName"): node
        for node in ET.parse(PATH / "Defs" / "ClinicShift.xml").getroot()}


class ClinicShiftRegistrationTest(unittest.TestCase):
    def test_desk_job_and_mood_memory(self):
        item = DEFS["LastAutumn_ClinicRosteringDesk"]
        self.assertEqual(item.findtext("size"), "(2,1)")
        self.assertEqual(item.findtext("designationCategory"), "Misc")
        self.assertIn("CompPowerTrader", [x.text for x in item.findall("./comps/li/compClass")])
        tex = ROOT / "Textures" / (item.findtext("graphicData/texPath") + ".png")
        self.assertEqual(tex.read_bytes()[:8], b"\x89PNG\r\n\x1a\n")
        self.assertEqual(DEFS["LastAutumn_ClinicShiftWork"].findtext("driverClass"),
                         "LastAutumn.JobDriver_ClinicShift")
        memory = DEFS["LastAutumn_ClinicShiftNews"]
        self.assertEqual(memory.findtext("thoughtClass"), "Thought_Memory")
        self.assertEqual(memory.findtext("stackLimit"), "1")

    def test_quest_is_not_in_the_random_pool(self):
        quest = DEFS["LastAutumn_ClinicShift"]
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.findtext("autoAccept"), "true")
        self.assertEqual(quest.find("root").attrib["Class"], "LastAutumn.QuestNode_ClinicShift")

    def test_both_languages_use_same_arguments(self):
        def keys(lang):
            f = PATH / "Languages" / lang / "Keyed" / "ClinicShift.xml"
            return {x.tag: sorted(re.findall(r"\{(\d+)\}", x.text or ""))
                    for x in ET.parse(f).getroot()}
        en = keys("English")
        self.assertEqual(en, keys("ChineseSimplified"))
        self.assertEqual(en["LastAutumn_ClinicShiftDescription"], ["0", "1", "2", "3"])
        self.assertEqual(en["LastAutumn_ClinicShiftEnding"], ["0", "1"])


if __name__ == "__main__":
    unittest.main()
