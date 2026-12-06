from pathlib import Path
import unittest
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


class TestCulvertLamp(unittest.TestCase):
    def test_lamp_has_independent_light_and_a_real_fuel_cost(self):
        data = ET.parse(ROOT / "1.7/Defs/CulvertLamp.xml").getroot()
        lamp = data.find("ThingDef")
        self.assertEqual(lamp.findtext("tickerType"), "Normal")
        self.assertEqual(lamp.findtext(".//fuelFilter/thingDefs/li"), "LastAutumn_Coal")
        self.assertGreater(float(lamp.findtext(".//fuelConsumptionRate")), 0)
        self.assertGreater(float(lamp.findtext(".//glowRadius")), 0)
        self.assertIsNone(lamp.find("comps/li[@Class='CompProperties_Power']"))
        self.assertTrue((ROOT / "Textures" / (lamp.findtext("graphicData/texPath") + ".png")).exists())

    def test_each_epilogue_is_localized(self):
        for locale in ("English", "ChineseSimplified"):
            keys = ET.parse(ROOT / "1.7/Languages" / locale / "Keyed/CulvertLamp.xml").getroot()
            for ending in ("Full", "Partial", "Memorial"):
                self.assertTrue(keys.findtext("LastAutumn_CulvertLamp" + ending))
