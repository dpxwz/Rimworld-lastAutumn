from pathlib import Path
import unittest
from xml.etree import ElementTree as ET


class CivicLedgerTest(unittest.TestCase):
    def setUp(self):
        self.root = Path(__file__).resolve().parents[1]
        self.defs = ET.parse(self.root / "1.7/Defs/CivicLedger.xml").getroot()

    def test_board_uses_new_asset_and_native_job(self):
        board = self.defs.find("ThingDef[defName='LastAutumn_CivicNoticeboard']")
        self.assertEqual(board.findtext("thingClass"), "LastAutumn.Building_CivicNoticeboard")
        self.assertEqual(board.findtext("designationCategory"), "Misc")
        path = board.findtext("graphicData/texPath") + ".png"
        self.assertGreater((self.root / "Textures" / path).stat().st_size, 1000)
        job = self.defs.find("JobDef[defName='LastAutumn_CivicSign']")
        self.assertEqual(job.findtext("driverClass"), "LastAutumn.JobDriver_CivicVote")

    def test_quest_is_campaign_only(self):
        quest = self.defs.find("QuestScriptDef[defName='LastAutumn_CivicLedger']")
        for field, expected in (("randomlySelectable", "false"), ("endOnColonyMove", "true"), ("autoAccept", "true")):
            self.assertEqual(quest.findtext(field), expected)
        self.assertEqual(quest.find("root").get("Class"), "LastAutumn.QuestNode_CivicLedger")

    def test_native_stat_adds_part_without_replacing_existing_parts(self):
        operation = ET.parse(self.root / "1.7/Patches/CivicWard.xml").getroot().find("Operation")
        self.assertEqual(operation.get("Class"), "PatchOperationConditional")
        self.assertEqual(operation.findtext("xpath"), 'Defs/StatDef[defName="MedicalTendSpeed"]/parts')
        self.assertEqual(operation.find("match").get("Class"), "PatchOperationAdd")
        self.assertEqual(operation.find("match/value/li").get("Class"), "LastAutumn.StatPart_CivicWard")
        self.assertEqual(operation.find("nomatch/value/parts/li").get("Class"), "LastAutumn.StatPart_CivicWard")