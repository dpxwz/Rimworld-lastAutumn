from pathlib import Path
import unittest
from xml.etree import ElementTree as ET


class SteamGrainDryerTest(unittest.TestCase):
    def setUp(self):
        self.root = Path(__file__).resolve().parents[1]
        self.defs = ET.parse(self.root / "1.7/Defs/SteamGrainDryer.xml").getroot()
        self.dryer = self.defs.find("ThingDef[defName='LastAutumn_SteamGrainDryer']")
        self.corn = self.defs.find("ThingDef[defName='LastAutumn_DriedCorn']")

    def test_native_refueling_only_loads_the_intended_crop(self):
        hopper = self.dryer.find("comps/li[@Class='CompProperties_Refuelable']")
        self.assertEqual(hopper.findtext("fuelCapacity"), "16")
        self.assertEqual(hopper.findtext("consumeFuelOnlyWhenUsed"), "true")
        self.assertEqual([d.text for d in hopper.findall("fuelFilter/thingDefs/li")], ["RawCorn"])
        self.assertEqual(self.dryer.findtext("researchPrerequisites/li"), "LastAutumn_AdvancedHeatingFacilities")
        self.assertEqual(self.dryer.findtext("size"), "(2, 1)")
        self.assertEqual(self.dryer.findtext("hasInteractionCell"), "true")

    def test_non_rotting_cooking_ingredient_and_original_assets(self):
        self.assertEqual(self.corn.get("ParentName"), "PlantFoodRawBase")
        self.assertEqual(self.corn.findtext("ingestible/foodType"), "VegetableOrFruit")
        self.assertIsNone(self.corn.find("comps/li[@Class='CompProperties_Rottable']"))
        for definition in (self.dryer, self.corn):
            image = definition.findtext("graphicData/texPath") + ".png"
            self.assertTrue((self.root / "Textures" / image).is_file())

    def test_relief_order_is_a_nonrandom_campaign_quest(self):
        quest = self.defs.find("QuestScriptDef[defName='LastAutumn_GrainLedger']")
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.find("root").get("Class"), "LastAutumn.QuestNode_GrainLedger")
        self.assertEqual(quest.findtext("endOnColonyMove"), "true")