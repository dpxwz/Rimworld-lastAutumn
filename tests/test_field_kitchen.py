"""Coal field kitchen balance and asset checks."""
from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ET.parse(ROOT / "1.7/Defs/FieldKitchen.xml").getroot()


class TestFieldKitchen(unittest.TestCase):
    def test_compact_coal_only_kitchen_has_texture_and_no_power_comp(self):
        kitchen = DEFS.find("ThingDef")
        self.assertEqual(kitchen.findtext("size"), "(2,1)")
        self.assertIsNone(kitchen.find("comps/li[@Class='CompProperties_Power']"))
        self.assertEqual(kitchen.findtext("comps/li/fuelFilter/thingDefs/li"), "LastAutumn_Coal")
        self.assertEqual(kitchen.findtext("comps/li/consumeFuelOnlyWhenUsed"), "true")
        tex = ROOT / "Textures" / (kitchen.findtext("graphicData/texPath") + ".png")
        self.assertTrue(tex.is_file())

    def test_plant_rations_have_a_real_nutrition_cost_and_research_gate(self):
        recipe = DEFS.find("RecipeDef")
        self.assertEqual(recipe.findtext("products/MealSurvivalPack"), "4")
        self.assertEqual(recipe.findtext("ingredients/li/filter/categories/li"), "PlantFoodRaw")
        self.assertEqual(recipe.findtext("fixedIngredientFilter/categories/li"), "PlantFoodRaw")
        self.assertGreater(float(recipe.findtext("ingredients/li/count")), 2.4)
        self.assertEqual(recipe.findtext("researchPrerequisite"), "PackagedSurvivalMeal")

    def test_field_stove_has_a_regular_cooking_work_giver(self):
        giver = DEFS.find("WorkGiverDef")
        self.assertEqual(giver.findtext("giverClass"), "WorkGiver_DoBill")
        self.assertEqual(giver.findtext("workType"), "Cooking")
        self.assertEqual(giver.findtext("fixedBillGiverDefs/li"), "LastAutumn_FieldKitchen")
