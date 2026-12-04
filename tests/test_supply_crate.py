"""The crate uses RimWorld's compact ThingDefCountClass XML format."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET


class SupplyCrateTest(unittest.TestCase):
    def test_supply_crate_default_meals_match_engine_count_format(self):
        defs = Path(__file__).resolve().parents[1] / "1.7" / "Defs"
        root = ET.parse(defs / "SupplyCrate.xml").getroot()
        loot = root.find("./ThingDef/modExtensions/li[@Class='LastAutumn.SupplyCrateExtension']/defaultLoot")
        self.assertIsNotNone(loot)
        self.assertIn(("MealSurvivalPack", "2"), [(item.tag, item.text) for item in loot])
