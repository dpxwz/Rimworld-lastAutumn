"""Static regression checks for tower blueprint and component recovery."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET


ROOT = Path(__file__).resolve().parents[1] / "1.7"
DEFS = ROOT / "Defs"
RESEARCH = "LastAutumn_IndependentTowerEngineering"
FINAL_RESEARCH = "LastAutumn_FinalTowerReconstruction"
RECIPE_BASE = "LastAutumn_IndependentTowerEngineeringRecipe"
CORE = "LastAutumn_EnergyTowerCore"
FURNACE_PLAN = "LastAutumn_EnergyTowerBlueprintCore"
FINAL_PLAN = "LastAutumn_EnergyTowerBlueprintComplete"


def named_defs(path, tag):
    return {
        element.findtext("defName"): element
        for element in ET.parse(path).getroot().findall(tag)
    }


class TowerEngineeringTest(unittest.TestCase):
    def setUp(self):
        data = DEFS / "TowerEngineering.xml"
        self.projects = named_defs(data, "ResearchProjectDef")
        self.recipes = named_defs(data, "RecipeDef")
        self.base = ET.parse(data).getroot().find(f"RecipeDef[@Name='{RECIPE_BASE}']")
        self.upgrades = named_defs(DEFS / "EnergyTower.xml", "ThingDef")

    def test_research_is_independent_and_has_a_separate_endgame_step(self):
        self.assertEqual(RECIPE_BASE, self.base.get("Name"))
        self.assertEqual(RESEARCH, self.base.findtext("researchPrerequisite"))
        self.assertEqual("FabricationBench", self.base.findtext("recipeUsers/li"))
        self.assertEqual(
            {item.text for item in self.projects[RESEARCH].findall("prerequisites/li")},
            {"LastAutumn_AdvancedHeatingFacilities", "LastAutumn_FieldTowerDrafting",
             "AdvancedFabrication"},
        )
        self.assertEqual(
            [item.text for item in self.projects[FINAL_RESEARCH].findall("prerequisites/li")],
            [RESEARCH],
        )
        self.assertEqual(
            self.recipes["LastAutumn_DraftFinalTowerBlueprint"].findtext("researchPrerequisite"),
            FINAL_RESEARCH,
        )

    def test_material_fallback_recipes_do_not_require_the_lost_items(self):
        expected = {
            "LastAutumn_DraftFurnaceCoreBlueprint": FURNACE_PLAN,
            "LastAutumn_FabricateEnergyTowerCore": CORE,
            "LastAutumn_DraftFinalTowerBlueprint": FINAL_PLAN,
        }
        for name, product in expected.items():
            with self.subTest(recipe=name):
                recipe = self.recipes[name]
                self.assertEqual(recipe.get("ParentName"), RECIPE_BASE)
                allowed = {e.text for e in recipe.findall("fixedIngredientFilter/thingDefs/li")}
                actual = {e.text for e in recipe.findall("ingredients/li/filter/thingDefs/li")}
                self.assertTrue(actual)
                self.assertEqual(allowed, actual)
                self.assertFalse(actual.intersection(expected.values()))
                self.assertEqual([(e.tag, e.text) for e in recipe.find("products")], [(product, "1")])

    def test_early_blueprint_recovery_does_not_need_campaign_rewards(self):
        field_research = "LastAutumn_FieldTowerDrafting"
        field_base = "LastAutumn_FieldTowerDraftingRecipe"
        source = ET.parse(DEFS / "TowerEngineering.xml").getroot()
        base = source.find(f"RecipeDef[@Name='{field_base}']")
        self.assertEqual(base.findtext("recipeUsers/li"), "TableMachining")
        self.assertEqual(base.findtext("researchPrerequisite"), field_research)
        self.assertEqual(
            {element.text for element in self.projects[field_research].findall("prerequisites/li")},
            {"LastAutumn_BasicCoalMining", "Machining"},
        )
        for stage, upgrade, minimum_coal in (("Frame", "Rig", 200), ("Boiler", "Boiler", 300)):
            with self.subTest(stage=stage):
                recipe = self.recipes[f"LastAutumn_Draft{stage}Blueprint"]
                plan = f"LastAutumn_EnergyTowerBlueprint{stage}"
                self.assertEqual(recipe.get("ParentName"), field_base)
                self.assertEqual([(element.tag, element.text)
                                  for element in recipe.find("products")], [(plan, "1")])
                costs = {ingredient.findtext("filter/thingDefs/li"): int(ingredient.findtext("count"))
                         for ingredient in recipe.findall("ingredients/li")}
                self.assertEqual(set(costs), {"LastAutumn_Coal", "Steel", "ComponentIndustrial"})
                self.assertGreaterEqual(costs["LastAutumn_Coal"], minimum_coal)
                self.assertEqual(self.upgrades[f"LastAutumn_EnergyTowerUpgrade{upgrade}"]
                                 .findtext(f"costList/{plan}"), "1")

    def test_prefab_fallback_is_independent_but_less_efficient_than_the_techprint(self):
        prefab = "LastAutumn_PrefabricatedMaterial"
        fallback = self.recipes["LastAutumn_FieldMachinePrefabricatedMaterial"]
        original = named_defs(DEFS / "PrefabricatedMaterial.xml", "RecipeDef")[
            "LastAutumn_MakePrefabricatedMaterial"]
        self.assertEqual(fallback.findtext("recipeUsers/li"), original.findtext("recipeUsers/li"))
        self.assertEqual(fallback.findtext("researchPrerequisite"), "LastAutumn_FieldTowerDrafting")
        self.assertEqual(original.findtext("researchPrerequisite"), "LastAutumn_PrefabricatedMaterialResearch")
        self.assertEqual(fallback.findtext(f"products/{prefab}"), original.findtext(f"products/{prefab}"))
        self.assertEqual([e.text for e in fallback.findall("ingredients/li/filter/thingDefs/li")],
                         ["Steel"])
        self.assertEqual([e.text for e in fallback.findall("fixedIngredientFilter/thingDefs/li")],
                         ["Steel"])
        for field in ("ingredients/li/count", "workAmount"):
            self.assertGreater(int(fallback.findtext(field)), int(original.findtext(field)))

    def test_tower_costs_still_require_the_blueprints_and_cores(self):
        furnace = self.upgrades["LastAutumn_EnergyTowerUpgradeCore"]
        final = self.upgrades["LastAutumn_EnergyTowerUpgradeComplete"]
        self.assertEqual(furnace.findtext(f"costList/{FURNACE_PLAN}"), "1")
        self.assertEqual(furnace.findtext(f"costList/{CORE}"), "1")
        self.assertEqual(final.findtext(f"costList/{FINAL_PLAN}"), "1")
        self.assertEqual(final.findtext(f"costList/{CORE}"), "2")

    def test_all_new_player_facing_fields_have_chinese_translations(self):
        localization = ROOT / "Languages/ChineseSimplified/DefInjected"
        for folder, definitions, fields in (
            ("ResearchProjectDef", self.projects, ("label", "description")),
            ("RecipeDef", self.recipes, ("label", "description", "jobString")),
        ):
            strings = ET.parse(localization / folder / "TowerEngineering.xml").getroot()
            for name in filter(None, definitions):
                for field in fields:
                    with self.subTest(key=f"{name}.{field}"):
                        self.assertTrue(strings.findtext(f"{name}.{field}"))


if __name__ == "__main__":
    unittest.main()
