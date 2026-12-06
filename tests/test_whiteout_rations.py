"""Data and localization checks for the Chapter 5 ration exchange."""
from pathlib import Path
import re
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class TestWhiteoutRations(unittest.TestCase):
    def test_dispatch_and_cabinet_are_registered(self):
        data = ET.parse(ROOT / "1.7/Defs/WhiteoutRations.xml").getroot()
        quest = data.find("QuestScriptDef")
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.findtext("autoAccept"), "true")
        self.assertEqual(quest.find("root").attrib["Class"], "LastAutumn.QuestNode_WhiteoutRations")
        cabinet = data.find("ThingDef")
        self.assertEqual(cabinet.findtext("thingClass"), "LastAutumn.Building_RationCabinet")
        self.assertEqual(cabinet.findtext("hasInteractionCell"), "true")
        self.assertEqual(
            [item.text for item in cabinet.findall(".//fixedStorageSettings/filter/categories/li")],
            ["FoodMeals", "Medicine"],
        )
        self.assertEqual(cabinet.findtext(".//defaultStorageSettings/filter/thingDefs/li"), "MealSurvivalPack")
        sprite = cabinet.findtext("graphicData/texPath")
        self.assertTrue((ROOT / "Textures" / (sprite + ".png")).is_file())

    def test_each_choice_and_timeout_are_localized(self):
        def keys(locale):
            loc = ET.parse(ROOT / "1.7/Languages" / locale / "Keyed/WhiteoutRations.xml").getroot()
            return {n.tag: sorted(re.findall(r"\{\d+\}", n.text or "")) for n in loc}

        english = keys("English")
        self.assertEqual(english, keys("ChineseSimplified"))
        for suffix in ("ChooseCoal", "ChooseMedicine", "CoalResult", "MedicineResult", "Closed"):
            self.assertIn("LastAutumn_WhiteoutRations" + suffix, english)
