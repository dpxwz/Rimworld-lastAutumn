"""Check encounter layouts against the installed ThingDefs."""
from collections import Counter
import unittest
import xml.etree.ElementTree as ET

from preview import GAME, ROOT, definitions, layout, numbers, positions
from test_train import flood

SITES = {
    "BorderWeatherStation": ("BlindSpotRelay", 7, 18),
    "TransferStation": ("SwitchThePrince", 10, 11),
    "Project144": ("Project144Raid", 15, 7),
}
DEFS = ROOT / "1.7/Defs"


def cells(prefab, tag):
    return {p for node in prefab.findall("things/" + tag) for p in positions(node)}


def neighbors(p):
    x, z = p
    return {(x+1,z), (x-1,z), (x,z+1), (x,z-1)}


class Sites(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.defs = definitions(GAME)
        cls.prefabs = {name: ET.parse(DEFS / f"MapPrefabs/{name}Prefab.xml").find("PrefabDef")
                       for name in (*SITES, "SnowpiercerDecoy", "LostConvoy")}

    def test_map_bindings(self):
        for name, (file, _, _) in SITES.items():
            defs = ET.parse(DEFS / (file + ".xml"))
            site = defs.find(f"WorldObjectDef[defName='LastAutumn_{name}Site']")
            generator = defs.find(f"MapGeneratorDef[defName='{site.findtext('mapGenerator')}']")
            self.assertEqual(generator.get("ParentName"), "MapCommonBase")
            steps = [n.text for n in generator.findall("genSteps/li")]
            self.assertEqual(steps, ["RocksFromGrid_NoMinerals", f"LastAutumn_{name}Layout"])
            step = defs.find(f"GenStepDef[defName='{steps[-1]}']")
            self.assertEqual(step.find("genStep").get("Class"), "LastAutumn.GenStep_" + name)

    def test_layouts(self):
        for name, prefab in self.prefabs.items():
            with self.subTest(name=name):
                self.assertEqual(prefab.findtext("defName"), f"LastAutumn_{name}Prefab")
                _, buildings, objects, errors = layout(prefab, self.defs)
                self.assertFalse(errors, errors)
                w, h = numbers(prefab.findtext("size"))
                for node, _, (x,z,dx,dz) in objects:
                    self.assertTrue(0 <= x <= w-dx and 0 <= z <= h-dz, node.tag)
                if name not in SITES:
                    self.assertFalse(prefab.findall("modExtensions/li/guards"))
                    self.assertFalse(cells(prefab, "LastAutumn_EnergyTowerCore"))
                    continue
                _, guards, rooms = SITES[name]
                field = {(x,z) for x in range(-1,w+1) for z in range(-1,h+1)}
                walls = cells(prefab, "Wall") | cells(prefab, "LastAutumn_StationWall")
                doors = cells(prefab, "Door") | cells(prefab, "LastAutumn_StationSecurityDoor")
                outside = flood((-1,-1), field - walls - doors)
                inside = field - outside - walls - doors
                remaining = inside.copy()
                count = 0
                while remaining:
                    remaining -= flood(next(iter(remaining)), remaining)
                    count += 1
                self.assertEqual(count, rooms)
                reachable = flood((w//2,-1), (field - buildings.keys()) | doors)
                self.assertTrue(doors <= reachable)
                for tag in ("guards", "patrol"):
                    markers = [numbers(n.text)[::2] for n in prefab.findall(f"modExtensions/li/{tag}/li")]
                    if tag == "guards":
                        self.assertEqual(len(set(markers)), guards)
                    self.assertTrue(markers)
                    self.assertFalse(set(markers) - reachable)
                for tag in ("LastAutumn_SupplyCrate", "LastAutumn_OutpostKingdomRadio",
                            "LastAutumn_EnergyTowerCore", "LastAutumn_SteamHub"):
                    for p in cells(prefab, tag):
                        self.assertIn(p, inside)
                        self.assertTrue(neighbors(p) & reachable, (tag,p))
                if name == "Project144":
                    footprint = {p for p, building in buildings.items() if building == "LastAutumn_Project144EnergyTower"}
                    self.assertTrue(footprint <= outside)
                    self.assertTrue(any(neighbors(p) & reachable for p in footprint))

    def test_stations(self):
        for name, radiator_count in (("TransferStation",12), ("BorderWeatherStation",14)):
            prefab = self.prefabs[name]
            pipes = cells(prefab,"LastAutumn_HeatingPipe")
            radiators = cells(prefab,"LastAutumn_CastRadiatorSmall")
            self.assertEqual(len(radiators), radiator_count)
            hub, = cells(prefab,"LastAutumn_SteamHub")
            self.assertIn(hub, pipes)
            self.assertEqual(flood(hub,pipes), pipes)
            self.assertTrue(radiators <= pipes)
        transfer = self.prefabs["TransferStation"]
        self.assertEqual(len(cells(transfer,"LastAutumn_SupplyCrate")), 4)
        self.assertEqual(len(cells(transfer,"LastAutumn_OutpostKingdomRadio")), 1)
        self.assertEqual(len(cells(self.prefabs["BorderWeatherStation"],"LastAutumn_WeatherMonitoringDevice")), 1)

    def test_weather_station_security(self):
        prefab = self.prefabs["BorderWeatherStation"]
        w, h = numbers(prefab.findtext("size"))
        self.assertTrue(40 <= w <= 50 and 40 <= h <= 50)
        floor, buildings, _, _ = layout(prefab, self.defs)
        ext = prefab.find("modExtensions/li[@Class='LastAutumn.WeatherStationLayout']")
        x, z, right, top = numbers(ext.findtext("courtyard"))
        court = {(i,j) for i in range(x,right+1) for j in range(z,top+1)}
        device = {p for p, name in buildings.items() if name == "LastAutumn_WeatherMonitoringDevice"}
        self.assertEqual(device, {(i,j) for i in range(w//2-3,w//2+3) for j in range(h//2-3,h//2+3)})
        self.assertTrue(device < court <= floor.keys())
        walls = cells(prefab, "LastAutumn_StationWall")
        gates = cells(prefab, "LastAutumn_StationSecurityDoor")
        terminals = cells(prefab, "LastAutumn_StationAccessTerminal")
        self.assertEqual(flood((x,z), floor.keys() - walls - gates), court)
        pairs = [(numbers(n.findtext("door"))[::2], numbers(n.findtext("terminal"))[::2])
                 for n in ext.findall("locks/li")]
        self.assertEqual(len(pairs), 3)
        self.assertEqual({d for d, _ in pairs}, gates)
        self.assertEqual({t for _, t in pairs}, terminals)
        self.assertEqual(len(gates), 3)
        self.assertEqual(len(terminals), 3)
        for node in prefab.findall("things/LastAutumn_StationAccessTerminal"):
            self.assertEqual(node.findtext("relativeRotation"), "Opposite")
        # Each south-facing terminal has to be operable before its door opens.
        field = {(i,j) for i in range(-1,w+1) for j in range(-1,h+1)}
        path = (field - buildings.keys()) | cells(prefab, "Door")
        start = (w//2,-1)
        for gate, (tx,tz) in pairs:
            reachable = flood(start, path)
            self.assertIn((tx,tz-1), reachable)
            self.assertTrue(neighbors(gate) & reachable)
            # Even with every other gate open and all furnishings removed, no bypass exists.
            self.assertFalse(flood(start, field - walls - {gate}) & court)
            path.add(gate)
        reachable = flood(start, path)
        self.assertTrue(any(neighbors(p) & reachable for p in device))

    def test_weather_station_patrol_routes(self):
        prefab = self.prefabs["BorderWeatherStation"]
        floor, buildings, _, _ = layout(prefab, self.defs)
        ext = prefab.find("modExtensions/li[@Class='LastAutumn.WeatherStationLayout']")
        guards = [numbers(n.text)[::2] for n in prefab.findall("modExtensions/li[@Class='LastAutumn.OutpostStations']/guards/li")]
        routes = ext.findall("patrolRoutes/li")
        self.assertEqual(len(routes), len(guards))

        doors = cells(prefab, "Door")
        sec_doors = cells(prefab, "LastAutumn_StationSecurityDoor")
        blocked = buildings.keys() - doors
        valid_facings = {"North", "East", "South", "West"}
        seen_ids = set()

        for guard_spawn, route in zip(guards, routes):
            route_id = route.findtext("id")
            self.assertTrue(route_id)
            self.assertNotIn(route_id, seen_ids)
            seen_ids.add(route_id)

            ping_pong = (route.findtext("pingPong", "false").lower() == "true")
            wps = route.findall("waypoints/li")
            self.assertGreaterEqual(len(wps), 2, route_id)
            pts = []
            for wp in wps:
                pos = numbers(wp.findtext("cell"))[::2]
                wait = int(wp.findtext("waitTicks", "0"))
                facing = wp.findtext("facing")
                self.assertGreaterEqual(wait, 0, (route_id, pos))
                if facing is not None:
                    self.assertIn(facing, valid_facings, (route_id, pos, facing))
                self.assertIn(pos, floor, (route_id, pos))
                self.assertNotIn(pos, blocked, (route_id, pos))
                self.assertNotIn(pos, sec_doors, (route_id, pos))
                pts.append(pos)

            self.assertEqual(pts[0], guard_spawn, route_id)

            pairs = list(zip(pts, pts[1:]))
            if not ping_pong:
                pairs.append((pts[-1], pts[0]))
            for (x0, z0), (x1, z1) in pairs:
                dx, dz = x1 - x0, z1 - z0
                if abs(dx) == 1 and abs(dz) == 1:
                    step_cells = [(x1, z1)]
                else:
                    self.assertTrue(dx == 0 or dz == 0, f"Non-cardinal segment {(x0, z0)}->{(x1, z1)} in {route_id}")
                    sx = 0 if dx == 0 else (1 if dx > 0 else -1)
                    sz = 0 if dz == 0 else (1 if dz > 0 else -1)
                    step_cells = []
                    cx, cz = x0, z0
                    while (cx, cz) != (x1, z1):
                        cx += sx
                        cz += sz
                        step_cells.append((cx, cz))
                for c in step_cells:
                    self.assertIn(c, floor, (route_id, c))
                    self.assertNotIn(c, blocked, (route_id, c, buildings.get(c)))
                    self.assertNotIn(c, sec_doors, (route_id, c))

    def test_artillery_batteries(self):
        battery = ET.parse(DEFS / "KingdomCounterBattery.xml")
        layouts = [n.text for n in battery.findall("GenStepDef/genStep/layouts/li")]
        self.assertEqual(len(layouts), 3)
        self.assertEqual(len(set(layouts)), 3)
        self.assertIn("LastAutumn_KingdomArtilleryBatteryPrefab", layouts)
        gun = "LastAutumn_KingdomHeavyMortar"
        self.assertEqual(self.defs[gun]["rotatable"], "true")
        directions = {"North":(0,1), "East":(1,0), "South":(0,-1), "West":(-1,0)}
        used = set()
        for name in layouts:
            with self.subTest(name=name):
                path = DEFS / "MapPrefabs" / (name.removeprefix("LastAutumn_") + ".xml")
                prefab = ET.parse(path).find("PrefabDef")
                self.assertEqual(prefab.findtext("defName"), name)
                floor, buildings, _, errors = layout(prefab, self.defs)
                self.assertFalse(errors, errors)
                self.assertTrue(buildings.keys() <= floor.keys())
                self.assertEqual(list(buildings.values()).count(gun), 16)
                self.assertEqual(list(buildings.values()).count("LastAutumn_ArtilleryAmmoCrate"), 4)
                ext = prefab.find("modExtensions/li[@Class='LastAutumn.ArtilleryBatteryPrefabExtension']")
                guards = [numbers(n.text)[::2] for n in ext.findall("guardSpawns/li")]
                crew = []
                for pit in ext.findall("gunPits/li"):
                    x,z = numbers(pit.findtext("position"))[::2]
                    facing = pit.findtext("facing")
                    used.add(facing)
                    dx,dz = directions[facing]
                    crew.append((x-dx,z-dz))
                self.assertEqual(len(crew), 4)
                self.assertTrue(guards)
                self.assertEqual(len(set(crew+guards)), len(crew+guards))
                w,h = numbers(prefab.findtext("size"))
                field = {(x,z) for x in range(-1,w+1) for z in range(-1,h+1)}
                reachable = flood((w//2,-1), (field - buildings.keys()) | cells(prefab,"Door"))
                self.assertTrue(set(crew+guards) <= reachable & floor.keys())
                pipes = cells(prefab, "LastAutumn_HeatingPipe")
                hub, = cells(prefab, "LastAutumn_SteamHub")
                self.assertIn(hub, pipes)
                self.assertEqual(flood(hub,pipes), pipes)
                self.assertTrue(cells(prefab,"LastAutumn_CastRadiatorSmall") <= pipes)
        self.assertEqual(used, directions.keys())
        for direction in used:
            texture = self.defs[gun]["texPath"] + "_" + direction.lower() + ".png"
            self.assertTrue((ROOT / "Textures" / texture).is_file(), texture)

    def test_kingdom_outposts(self):
        raid = ET.parse(DEFS / "KingdomOutpostRaid.xml")
        layouts = [n.text for n in raid.findall("GenStepDef/genStep/layouts/li")]
        self.assertEqual(len(layouts), 5)
        self.assertEqual(len(set(layouts)), 5)
        for name in layouts:
            with self.subTest(name=name):
                path = DEFS / "MapPrefabs" / (name.removeprefix("LastAutumn_") + ".xml")
                prefab = ET.parse(path).find("PrefabDef")
                self.assertEqual(prefab.findtext("defName"), name)
                _, buildings, _, errors = layout(prefab, self.defs)
                self.assertFalse(errors, errors)
                w, h = numbers(prefab.findtext("size"))
                self.assertGreater(min(w, h), 16)
                field = {(x,z) for x in range(-1,w+1) for z in range(-1,h+1)}
                doors = cells(prefab, "Door")
                outside = flood((-1,-1), field - cells(prefab, "Wall") - doors)
                reachable = flood((-1,-1), (field - buildings.keys()) | doors)
                self.assertTrue(doors <= reachable)
                x, z, end_x, end_z = numbers(prefab.findtext("modExtensions/li/area"))
                stock = {(i,j) for i in range(x,end_x+1) for j in range(z,end_z+1)}
                self.assertGreaterEqual(len(stock), 14)
                self.assertTrue(stock <= reachable - outside - doors)
                turrets = cells(prefab, "Turret_MiniTurret")
                self.assertGreaterEqual(len(turrets), 4)
                self.assertTrue(turrets <= outside)
                self.assertTrue(cells(prefab, "TrapSpike"))
                self.assertTrue(cells(prefab, "Sandbags") and cells(prefab, "Barricade"))
                generator = {p for p, tag in buildings.items() if tag == "ChemfuelPoweredGenerator"}
                wires = cells(prefab, "PowerConduit")
                # A 1 kW generator drops to 200 W in the late ice age. Each mini-turret needs 80 W.
                self.assertGreaterEqual(200 * len(cells(prefab, "ChemfuelPoweredGenerator")), 80 * len(turrets))
                self.assertTrue(generator and generator.isdisjoint(wires))
                self.assertTrue(turrets <= flood(next(iter(generator)), generator | wires))

    def test_dispatch_office(self):
        prefab = self.prefabs["TransferStation"]
        floor, buildings, _, _ = layout(prefab, self.defs)
        officer = numbers(prefab.findtext("modExtensions/li/guards/li"))[::2]
        points = {numbers(n.text)[::2] for n in prefab.findall("modExtensions/li/officePatrol/li")}
        wood = {p for p, tile in floor.items() if tile == "WoodPlankFloor"}
        self.assertIn(officer, wood - buildings.keys())
        self.assertGreater(len(points), 1)
        self.assertTrue(points <= flood(officer, wood - buildings.keys()))

    def test_transfer_clearance(self):
        prefab = self.prefabs["TransferStation"]
        w, h = numbers(prefab.findtext("size"))
        self.assertTrue(50 <= w <= 75 and 50 <= h <= 75)
        floor, buildings, _, _ = layout(prefab, self.defs)
        areas = []
        for node in prefab.findall("modExtensions/li/restrictedAreas/li"):
            x, z, right, top = numbers(node.text)
            areas.append({(i,j) for i in range(x,right+1) for j in range(z,top+1)})
        restricted = set().union(*areas)
        self.assertEqual(restricted, {p for p, tile in floor.items() if tile == "MetalTile"})
        field = {(x,z) for x in range(w) for z in range(h)}
        doors = cells(prefab, "Door")
        red = {p for n in prefab.findall("things/Door[colorDef='Structure_Red']") for p in positions(n)}
        self.assertEqual(red, {p for p in doors if neighbors(p) & restricted})
        walkable = (field - buildings.keys()) | doors
        start = (w//2, 0)
        public = flood(start, walkable - restricted)
        self.assertIn(numbers(prefab.findtext("modExtensions/li/guards/li"))[::2], public)
        targets = cells(prefab, "LastAutumn_SupplyCrate") | cells(prefab, "LastAutumn_OutpostKingdomRadio")
        targets |= cells(prefab, "LastAutumn_SteamHub")
        patrol = {numbers(n.text)[::2] for n in prefab.findall("modExtensions/li/patrol/li")}
        self.assertTrue(targets <= restricted)
        for area in areas:
            target, = targets & area
            self.assertTrue(patrol & area)
            reachable = flood(start, walkable - (restricted - area))
            self.assertTrue(neighbors(target) & reachable)

    def test_decoder_vault(self):
        prefab = ET.parse(DEFS / "MapPrefabs/DecoderVaultPrefab.xml").find("PrefabDef")
        floor, buildings, _, errors = layout(prefab, self.defs)
        self.assertFalse(errors, errors)
        w, h = numbers(prefab.findtext("size"))
        gate = (w//2, 0)
        archive = (w//2, h-5)
        walls = cells(prefab, "LastAutumn_VaultWall")
        doors = cells(prefab, "LastAutumn_VaultBulkhead")
        self.assertEqual(cells(prefab, "LastAutumn_VaultDoor"), {gate})
        self.assertFalse(cells(prefab, "LastAutumn_VaultAuthTerminal"))
        perimeter = {(x,z) for x in range(w) for z in range(h)
                     if x in (0,w-1) or z in (0,h-1)}
        self.assertEqual(perimeter - walls, {gate})
        self.assertEqual(len(floor), w*h)

        # Every room and the reward must be reachable without stepping on a trap
        # or moving furniture, even treating low cover as fully impassable.
        route = flood(gate, (floor.keys() - buildings.keys()) | doors | {gate})
        self.assertIn(archive, route)
        self.assertTrue(doors <= route)
        remaining = floor.keys() - walls - doors - {gate}
        rooms = []
        while remaining:
            room = flood(next(iter(remaining)), remaining)
            self.assertTrue(room & route)
            rooms.append(room)
            remaining -= room
        self.assertEqual(len(rooms), 14)
        entry = next(room for room in rooms if (w//2, 1) in room)
        cache = next(room for room in rooms if archive in room)
        self.assertIsNot(entry, cache)
        for kind, count in (("Turret_AutoMiniTurret", 4), ("TrapSpike", 6), ("TrapIED_Smoke", 2)):
            defenses = cells(prefab, kind)
            self.assertEqual(len(defenses), count)
            self.assertFalse(defenses & (entry | cache))

    def test_project144(self):
        prefab = self.prefabs["Project144"]
        self.assertEqual(cells(prefab,"LastAutumn_Project144EnergyTower"), {(23,22)})
        self.assertEqual(len(cells(prefab,"LastAutumn_OutpostKingdomRadio")), 4)
        network = cells(prefab,"PowerConduit")
        self.assertEqual(flood(next(iter(network)),network), network)
        self.assertEqual(len(cells(prefab,"ChemfuelPoweredGenerator")), 2)
        for tag in ("ChemfuelPoweredGenerator","Heater","StandingLamp"):
            self.assertTrue(cells(prefab,tag) <= network)
        inventory = Counter()
        for node in prefab.findall("things/*"):
            if self.defs[node.tag].get("category") == "Item":
                for x,z in positions(node):
                    self.assertTrue(16 < x < 30 and 33 < z < 41, node.tag)
                    inventory[node.tag] += int(node.findtext("stackCountRange","1").split("~")[0])
        self.assertEqual(inventory, dict(LastAutumn_EnergyTowerCore=2, LastAutumn_Coal=150,
                         LastAutumn_PrefabricatedMaterial=150, Steel=250, Gold=40, ComponentSpacer=6,
                         ComponentIndustrial=20, MealSurvivalPack=30, MedicineIndustrial=15))


if __name__ == "__main__":
    unittest.main()
