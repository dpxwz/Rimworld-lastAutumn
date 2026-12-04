"""Check data consumed by the late campaign cutscenes."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1] / "1.7"
CUTSCENE_TYPE = "CutsceneFramework.CutsceneDef"
CUTSCENE_FILE = "ChapterCutscenes.xml"


class ChapterCutsceneTest(unittest.TestCase):
    def setUp(self):
        self.scenes = ET.parse(ROOT / "Defs" / CUTSCENE_FILE).getroot()
        self.translations = ET.parse(
            ROOT / "Languages/ChineseSimplified/DefInjected" / CUTSCENE_TYPE / CUTSCENE_FILE
        ).getroot()

    def test_late_intros_keep_the_tower_target_and_return_the_camera(self):
        parent = self.scenes.find(f"./{CUTSCENE_TYPE}[@Name='LastAutumn_ChapterIntro']")
        self.assertEqual(parent.findtext("cameraTrack/li/to/targetKey"), "energyTower")
        self.assertEqual(parent.findtext("restoreCameraOnEnd"), "true")
        self.assertEqual(parent.findtext("font"), "CF_SourceHanSans")

    def test_all_late_captions_are_ordered_and_translated(self):
        expected_counts = {3: 2, 4: 2, 5: 4}
        expected_keys = set()
        for chapter, count in expected_counts.items():
            name = f"LastAutumn_Chapter{chapter}Intro"
            with self.subTest(chapter=chapter):
                scene = next(scene for scene in self.scenes if scene.findtext("defName") == name)
                self.assertEqual(scene.get("ParentName"), "LastAutumn_ChapterIntro")
                captions = scene.findall("subtitles/li")
                self.assertEqual(len(captions), count)
                self.assertEqual(captions[0].findtext("text"), "{chapterTitle}")
                previous_end = 0
                for i, caption in enumerate(captions):
                    start = float(caption.findtext("startTime"))
                    duration = float(caption.findtext("duration"))
                    self.assertGreater(duration, 0)
                    self.assertGreaterEqual(start, previous_end)
                    self.assertTrue(caption.findtext("text"))
                    previous_end = start + duration
                    if i:
                        key = f"{name}.subtitles.{i}.text"
                        self.assertTrue(self.translations.findtext(key))
                        expected_keys.add(key)
        self.assertEqual(expected_keys, {entry.tag for entry in self.translations})
