"""Check the three ending films' camera targets and translated timelines."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / "1.7"
TYPE = "CutsceneFramework.CutsceneDef"
FILE = "EndingFilms.xml"


class EndingFilmTest(unittest.TestCase):
    def test_each_route_gets_a_distinct_complete_film(self):
        defs = ET.parse(ROOT / "Defs" / FILE).getroot()
        translations = ET.parse(
            ROOT / "Languages/ChineseSimplified/DefInjected" / TYPE / FILE
        ).getroot()
        parent = defs.find(f"./{TYPE}[@Name='LastAutumn_EndingFilm']")
        for option in ("restoreCameraOnEnd", "restoreTimeSpeedOnEnd", "allowEscSkip"):
            self.assertEqual(parent.findtext(option), "true")

        names = set()
        title_texts = set()
        translation_keys = set()
        for scene in defs.findall(f"./{TYPE}[@ParentName='LastAutumn_EndingFilm']"):
            name = scene.findtext("defName")
            with self.subTest(name=name):
                names.add(name)
                title_texts.add(scene.findtext("label"))
                targets = [frame.findtext("to/targetKey") for frame in scene.findall("cameraTrack/li")]
                self.assertEqual(targets, ["energyTower", "signingSite", "signingSite", "energyTower"])
                captions = scene.findall("subtitles/li")
                self.assertEqual(len(captions), 4)
                self.assertEqual(captions[0].findtext("text"), scene.findtext("label"))
                self.assertEqual(translations.findtext(f"{name}.label"),
                                 translations.findtext(f"{name}.subtitles.0.text"))
                end = 0
                translation_keys.add(f"{name}.label")
                for index, line in enumerate(captions):
                    start, length = (float(line.findtext(k)) for k in ("startTime", "duration"))
                    self.assertGreaterEqual(start, end)
                    self.assertGreaterEqual(length, 2)
                    self.assertTrue(line.findtext("text"))
                    key = f"{name}.subtitles.{index}.text"
                    self.assertTrue(translations.findtext(key))
                    translation_keys.add(key)
                    end = start + length

        self.assertEqual(names, {f"LastAutumn_{route}EndingFilm"
                                 for route in ("Crown", "Rebel", "Independent")})
        self.assertEqual(len(title_texts), 3)
        self.assertEqual(translation_keys, {entry.tag for entry in translations})
