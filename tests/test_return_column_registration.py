"""Registration checks for the railway epilogue; gameplay is tested in RimWorld."""
import re
import unittest
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFS = ROOT / "1.7" / "Defs" / "ReturnColumn.xml"
CS = ROOT / "Source" / "LastAutumn" / "ReturnColumn.cs"


class ReturnColumnRegistrationTest(unittest.TestCase):
    def test_quest_site_and_layout_register_together(self):
        defs = {el.findtext("defName"): el for el in ET.parse(DEFS).getroot()}
        quest = defs["LastAutumn_ReturnColumn"]
        self.assertEqual(quest.findtext("randomlySelectable"), "false")
        self.assertEqual(quest.findtext("autoAccept"), "true")
        site = defs["LastAutumn_ReturnColumnSite"]
        map_def = defs[site.findtext("mapGenerator")]
        self.assertEqual(map_def.findtext("genSteps/li"), "LastAutumn_ReturnColumnLayout")
        self.assertEqual(defs["LastAutumn_ReturnColumnLayout"].find("genStep").attrib["Class"],
                         "LastAutumn.GenStep_ReturnColumn")
        self.assertEqual(defs["LastAutumn_ReturnCabinetWork"].findtext("driverClass"),
                         "LastAutumn.JobDriver_ReturnCabinetWork")

    def test_cabinet_and_rail_assets_exist(self):
        root = ET.parse(DEFS).getroot()
        paths = [el.text for el in root.findall(".//texturePath")] + [
            el.text for el in root.findall(".//texPath")]
        self.assertEqual(len(paths), 3)
        for path in paths:
            with self.subTest(path=path):
                asset = ROOT / "Textures" / f"{path}.png"
                self.assertTrue(asset.read_bytes().startswith(b"\x89PNG\r\n\x1a\n"))

    def test_choices_have_matching_translation_arguments(self):
        def language(lang):
            p = ROOT / "1.7" / "Languages" / lang / "Keyed" / "ReturnColumn.xml"
            return {el.tag: sorted(re.findall(r"\{(\d+)}", el.text or ""))
                    for el in ET.parse(p).getroot()}
        en = language("English")
        zh = language("ChineseSimplified")
        self.assertEqual(en, zh)
        self.assertEqual(en["LastAutumn_ReturnDescription"], ["0", "1", "2", "3"])
        self.assertEqual(en["LastAutumn_ReturnClinicChoice"], ["0", "1"])


if __name__ == "__main__":
    unittest.main()
