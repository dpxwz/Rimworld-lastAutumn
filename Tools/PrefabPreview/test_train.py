"""Run with python Tools/PrefabPreview/test_train.py from the project root."""
import unittest
import xml.etree.ElementTree as ET

from preview import GAME, ROOT, ROT, definitions, layout, numbers, positions


def flood(start, cells):
    seen, queue = {start}, [start]
    while queue:
        x, z = queue.pop()
        for p in [(x+1,z), (x-1,z), (x,z+1), (x,z-1)]:
            if p in cells and p not in seen:
                queue.append(p)
                seen.add(p)
    return seen


class Train(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.train = ET.parse(ROOT / "1.7/Defs/MapPrefabs/SnowpiercerPrefab.xml").find("PrefabDef")
        cls.defs = definitions(GAME)
        cls.floor, cls.buildings, _, cls.errors = layout(cls.train, cls.defs)
        cls.walls = {p for p, name in cls.buildings.items() if name in ("Wall", "Door")}
        cls.interior = cls.floor.keys() - cls.walls
        cls.walkable = cls.floor.keys() - {p for p, name in cls.buildings.items() if name != "Door"}
        cls.reached = flood((42,3), cls.walkable)

    def test_site_generators(self):
        defs = ET.parse(ROOT / "1.7/Defs/Snowpiercer.xml")
        for suffix in ("Snowpiercer", "SnowpiercerDecoy"):
            name = "LastAutumn_" + suffix
            site = defs.find(f"WorldObjectDef[defName='{name}Site']")
            generator = defs.find(f"MapGeneratorDef[defName='{site.findtext('mapGenerator')}']")
            self.assertEqual(generator.get("ParentName"), "MapCommonBase")
            steps = [node.text for node in generator.findall("genSteps/li")]
            self.assertEqual(steps, ["RocksFromGrid_NoMinerals", name + "Layout"])
            step = defs.find(f"GenStepDef[defName='{steps[-1]}']")
            self.assertEqual(step.find("genStep").get("Class"), "LastAutumn.GenStep_" + suffix)

    def test_shell(self):
        self.assertFalse(self.errors, self.errors)
        self.assertTrue(self.buildings.keys() <= self.floor.keys())
        w, h = numbers(self.train.findtext("size"))
        padded = {(x,z) for x in range(-1,w+1) for z in range(-1,h+1)}
        outside = flood((-1,-1), padded - self.walls)
        self.assertFalse(self.interior & outside, "Roof leak")
        self.assertEqual(self.walkable, self.reached)
        self.assertEqual(sum(self.buildings.get((x,z)) == "Door"
                             for x in range(w) for z in (0,h-1)), 7)

    def test_stations_and_loot(self):
        targets = []
        for key, count in [("engineer",1), ("workers/li",4), ("guards/li",6)]:
            markers = self.train.findall("modExtensions/li/" + key)
            self.assertEqual(len(markers), count)
            for marker in markers:
                pos = numbers(marker.text)[::2]
                if key == "guards/li":
                    self.assertNotIn(pos, self.floor)
                else:
                    self.assertIn(pos, self.interior & self.reached)
                targets.append(pos)
        for item, count in [("EnergyTowerBlueprintComplete",1), ("EnergyTowerCore",2)]:
            loot = [p for n in self.train.findall("things/LastAutumn_" + item) for p in positions(n)]
            self.assertEqual(len(loot), count)
            self.assertTrue(set(loot) <= self.interior & self.reached)
            targets.extend(loot)
        self.assertEqual(len(targets), len(set(targets)))

    def test_interaction_cells(self):
        for node in self.train.findall("things/*"):
            offset = self.defs[node.tag].get("interactionCellOffset")
            if offset:
                dx, _, dz = numbers(offset)
                for _ in range(ROT.index(node.findtext("relativeRotation", "None"))):
                    dx, dz = dz, -dx
                for x, z in positions(node):
                    self.assertIn((x+dx,z+dz), self.reached, node.tag)


if __name__ == "__main__":
    unittest.main()
