"""Registration and mutual exclusion checks for the independent Chapter 5 ending."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "1.7"
SOURCE = ROOT / "Source" / "LastAutumn"


class IndependentCompactTest(unittest.TestCase):
    def test_the_quest_requires_a_campaign_offer_not_a_storyteller_roll(self):
        tree = ET.parse(DATA / "Defs" / "IndependentCompact.xml").getroot()
        quest = tree.find("QuestScriptDef")
        self.assertEqual(quest.findtext("defName"), "LastAutumn_IndependentCompact")
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.findtext("autoAccept"), "true")
        self.assertEqual(quest.findtext("endOnColonyMove"), "true")
        self.assertIsNotNone(quest.find("root/nodes/li[@Class='LastAutumn.QuestNode_IndependentCompact']"))
        memory = tree.find("ThoughtDef")
        self.assertEqual(memory.findtext("thoughtClass"), "Thought_Memory")
        self.assertEqual(memory.findtext("stackLimit"), "1")

    def test_text_is_available_in_both_languages(self):
        languages = DATA / "Languages"
        keys = []
        for lang in ("English", "ChineseSimplified"):
            file = languages / lang / "Keyed" / "IndependentCompact.xml"
            items = ET.parse(file).getroot()
            self.assertTrue(all((node.text or "").strip() for node in items))
            keys.append({node.tag for node in items})
        self.assertEqual(*keys)
        self.assertIn("LastAutumn_IndependentConfirm", keys[0])
        zh = languages / "ChineseSimplified" / "DefInjected" / "ThoughtDef" / "IndependentCompact.xml"
        self.assertEqual(len(ET.parse(zh).getroot()), 2)

    def test_saved_political_choice_gates_both_existing_finales(self):
        campaign = (SOURCE / "LastAutumnCampaign.cs").read_text(encoding="utf8")
        self.assertIn("ExposeIndependentCompact();", campaign)
        self.assertIn("TryIssueIndependentCompact();", campaign)
        for name in ("CrownCharter.cs", "PlateauAssembly.cs"):
            code = (SOURCE / name).read_text(encoding="utf8")
            self.assertIn("!independentCompactSigned", code.split("internal bool CanKeep", 1)[1])
        independent = (SOURCE / "IndependentCompact.cs").read_text(encoding="utf8")
        self.assertIn("Scribe_Values.Look(ref independentCompactSigned", independent)
        self.assertIn("!crownCharterSigned && !assemblyRatified", independent)
        self.assertIn("Dialog_MessageBox.CreateConfirmation", independent)


if __name__ == "__main__":
    unittest.main()