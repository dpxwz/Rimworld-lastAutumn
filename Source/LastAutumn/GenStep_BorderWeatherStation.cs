using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_BorderWeatherStation : GenStep
{
    public override int SeedPart => 14303;

    public override void Generate(Map map, GenStepParams parms)
    {
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        IntVec3 center = map.Center;
        var gravel = TerrainDef.Named("Gravel");
        var road = TerrainDef.Named("PackedDirt");
        var concrete = TerrainDef.Named("Concrete");
        var stone = ThingDef.Named("Sandstone");
        var rockFloor = TerrainDef.Named("Sandstone_Rough");

        foreach (IntVec3 cell in map.AllCells)
        {
            int x = cell.x - center.x;
            int z = cell.z - center.z;
            bool accessRoad = (x >= -2 && x <= 2 && z <= 10) ||
                              (x >= -18 && x <= 18 && z >= -1 && z <= 1);
            map.terrainGrid.SetTerrain(cell, accessRoad ? road : gravel);
        }

        // Station concrete pad covering both the duty building and the weather monitoring device.
        foreach (IntVec3 cell in CellRect.CenteredOn(center, 27, 19))
            map.terrainGrid.SetTerrain(cell, concrete);

        // Decorative outcrops far from map edges so caravans always have clear entry and exit routes.
        Outcrop(-38, 28, 11, 6);
        Outcrop(38, 26, 10, 5);
        Outcrop(-36, -30, 10, 6);
        Outcrop(36, -28, 11, 5);

        var radiatorCells = new List<IntVec3>(2);
        Building_SteamHub steamHub = null;

        // Placeholder frontier weather station building on the west side: x in [-12..-2], z in [-4..5] (11x10).
        Room(-12, 5,
            "#####+#####",
            "#R.......R#",
            "#.........#",
            "#..H......#",
            "#.........#",
            "#......T..+",
            "#.........#",
            "#.B..B..h.#",
            "#.........#",
            "#####+#####");

        // Short windbreak wall corners on the east side for outpost silhouette and stealth sightline cover.
        PlaceWindbreakCorner(center + new IntVec3(12, 0, 7), -1, -1);
        PlaceWindbreakCorner(center + new IntVec3(12, 0, -7), -1, 1);

        // Connect SteamHub to radiators and fill with coal so the station stays heated during Ice Age.
        IntVec3 hubAnchor = steamHub != null ? steamHub.Position : center + new IntVec3(-9, 0, 2);
        for (int i = 0; i < radiatorCells.Count; i++)
            LayPipeLine(hubAnchor, radiatorCells[i]);

        if (steamHub != null)
        {
            CompRefuelable refuelable = steamHub.GetComp<CompRefuelable>();
            if (refuelable != null)
                refuelable.Refuel(refuelable.Props.fuelCapacity);
        }

        // Spawn the 6x6 weather monitoring device on the east pad (occupies x in [4..9], z in [-2..3]).
        IntVec3 devicePos = center + new IntVec3(6, 0, 0);
        var weatherDevice = (Building_WeatherMonitoringDevice)PlaceBuilding(
            LastAutumnDefs.LastAutumn_WeatherMonitoringDevice, devicePos);

        // Patrol waypoints looping around the courtyard, weather monitoring device, and station building.
        var patrolPoints = new List<IntVec3>
        {
            center + new IntVec3(1, 0, 5),
            center + new IntVec3(1, 0, 0),
            center + new IntVec3(1, 0, -5),
            center + new IntVec3(7, 0, 6),
            center + new IntVec3(12, 0, 1),
            center + new IntVec3(7, 0, -5),
            center + new IntVec3(-7, 0, 7),
            center + new IntVec3(-7, 0, -6),
            center + new IntVec3(-14, 0, 0),
            center + new IntVec3(-6, 0, 1)
        };

        // Fixed 2 patrolling Commissariat members (same PawnKind resolution as Deserter / GrayAccomplice).
        PawnKindDef guardKind = QuestNode_Deserter.ResolveSearcherPawnKind();
        var guardSpawns = new[]
        {
            center + new IntVec3(1, 0, 5),
            center + new IntVec3(7, 0, -5)
        };

        var guards = new List<Pawn>(2);
        for (int i = 0; i < guardSpawns.Length; i++)
        {
            IntVec3 spawnCell = guardSpawns[i];
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
            {
                CellFinder.TryFindRandomCellNear(center, map, 12,
                    c => c.InBounds(map) && c.Standable(map), out spawnCell);
            }

            var request = new PawnGenerationRequest(
                guardKind,
                faction: kingdom,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn guard = PawnGenerator.GeneratePawn(request);
            GenSpawn.Spawn(guard, spawnCell, map);
            guards.Add(guard);
        }

        MapComponent_BorderWeatherStation comp = map.GetComponent<MapComponent_BorderWeatherStation>();
        comp?.InitializeStation(kingdom, weatherDevice, guards, patrolPoints);

        if (guards.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_WeatherStationGuard(kingdom);
            LordMaker.MakeNewLord(kingdom, lordJob, map, guards);
        }

        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 36, 26));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -16);

        void Outcrop(int offsetX, int offsetZ, int radiusX, int radiusZ)
        {
            for (int z = -radiusZ; z <= radiusZ; z++)
            {
                for (int x = -radiusX; x <= radiusX; x++)
                {
                    float distance = (float)(x * x) / (radiusX * radiusX) + (float)(z * z) / (radiusZ * radiusZ);
                    IntVec3 cell = center + new IntVec3(offsetX + x, 0, offsetZ + z);
                    if (distance > 1f || !cell.InBounds(map))
                        continue;
                    map.terrainGrid.SetTerrain(cell, rockFloor);
                    if (distance < 0.6f && cell.GetEdifice(map) == null)
                        GenSpawn.Spawn(stone, cell, map);
                }
            }
        }

        void PlaceWindbreakCorner(IntVec3 corner, int dirX, int dirZ)
        {
            for (int step = 0; step < 3; step++)
            {
                IntVec3 horizontal = corner + new IntVec3(dirX * step, 0, 0);
                if (horizontal.InBounds(map) && horizontal.GetEdifice(map) == null)
                    PlaceBuilding(ThingDefOf.Wall, horizontal, ThingDefOf.Steel);

                if (step > 0)
                {
                    IntVec3 vertical = corner + new IntVec3(0, 0, dirZ * step);
                    if (vertical.InBounds(map) && vertical.GetEdifice(map) == null)
                        PlaceBuilding(ThingDefOf.Wall, vertical, ThingDefOf.Steel);
                }
            }
        }

        void Room(int west, int north, params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < rows[row].Length; col++)
                {
                    IntVec3 cell = center + new IntVec3(west + col, 0, north - row);
                    if (!cell.InBounds(map))
                        continue;

                    map.terrainGrid.SetTerrain(cell, concrete);
                    map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);

                    switch (rows[row][col])
                    {
                        case '#':
                            PlaceBuilding(ThingDefOf.Wall, cell, ThingDefOf.Steel);
                            break;
                        case '+':
                            PlaceBuilding(ThingDef.Named("Door"), cell, ThingDefOf.Steel);
                            break;
                        case 'H':
                            steamHub = (Building_SteamHub)PlaceBuilding(LastAutumnDefs.LastAutumn_SteamHub, cell);
                            break;
                        case 'R':
                            PlaceBuilding(LastAutumnDefs.LastAutumn_CastRadiatorSmall, cell);
                            radiatorCells.Add(cell);
                            break;
                        case 'B':
                            PlaceBuilding(ThingDef.Named("Bed"), cell, ThingDefOf.WoodLog);
                            break;
                        case 'T':
                            PlaceBuilding(ThingDef.Named("Table2x2c"), cell, ThingDefOf.WoodLog);
                            break;
                        case 'h':
                            PlaceBuilding(ThingDef.Named("Stool"), cell, ThingDefOf.WoodLog);
                            break;
                    }
                }
            }
        }

        Building PlaceBuilding(ThingDef def, IntVec3 cell, ThingDef stuff = null)
        {
            var building = (Building)ThingMaker.MakeThing(def, stuff);
            if (kingdom != null && def.CanHaveFaction)
                building.SetFactionDirect(kingdom);
            GenSpawn.Spawn(building, cell, map, Rot4.North);
            return building;
        }

        void LayPipeLine(IntVec3 from, IntVec3 to)
        {
            IntVec3 cur = from;
            PlacePipe(cur);
            while (cur.x != to.x)
            {
                cur.x += cur.x < to.x ? 1 : -1;
                PlacePipe(cur);
            }
            while (cur.z != to.z)
            {
                cur.z += cur.z < to.z ? 1 : -1;
                PlacePipe(cur);
            }
        }

        void PlacePipe(IntVec3 cell)
        {
            if (!cell.InBounds(map))
                return;

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i] is Building_HeatingNode { IsPipe: true })
                    return;
            }

            var pipe = (Building)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_HeatingPipe);
            if (kingdom != null && pipe.def.CanHaveFaction)
                pipe.SetFactionDirect(kingdom);
            GenSpawn.Spawn(pipe, cell, map, Rot4.North);
        }
    }
}
