"""Registry checks for the actual folded medical bed, not a decorative prop."""
from pathlib import Path
from xml.etree import ElementTree as ET
import unittest

ROOT = Path(__file__).resolve().parents[1]


class TestFoldingAidCot(unittest.TestCase):
    def test_native_bed_is_portable_without_replacing_a_hospital(self):
        cot = ET.parse(ROOT / "1.7/Defs/FoldingAidCot.xml").find("ThingDef")
        self.assertEqual(cot.get("ParentName"), "BedBase")
        self.assertEqual(cot.findtext("thingClass"), "Building_Bed")
        self.assertEqual(cot.findtext("size"), "(1,2)")
        self.assertEqual(cot.findtext("building/bed_humanlike"), "true")
        self.assertEqual(cot.findtext("building/bed_defaultMedical"), "true")
        self.assertEqual(cot.findtext("researchPrerequisites/li"), "ComplexFurniture")
        self.assertEqual(cot.findtext("statBases/ImmunityGainSpeedFactor"), "1")
        self.assertEqual(cot.findtext("statBases/SurgerySuccessChanceFactor"), "1")
        self.assertLess(float(cot.findtext("statBases/BedRestEffectiveness")), 1)
        art = ROOT / "Textures" / cot.findtext("graphicData/texPath")
        for facing in ("north", "south", "east", "west"):
            with self.subTest(facing=facing):
                self.assertEqual(art.with_name(f"{art.name}_{facing}.png").read_bytes()[:8], b"\x89PNG\r\n\x1a\n")
        translations = ET.parse(ROOT / "1.7/Languages/ChineseSimplified/DefInjected/ThingDef/FoldingAidCot.xml")
        self.assertTrue(translations.findtext("LastAutumn_FoldingAidCot.label"))
        self.assertTrue(translations.findtext("LastAutumn_FoldingAidCot.description"))
