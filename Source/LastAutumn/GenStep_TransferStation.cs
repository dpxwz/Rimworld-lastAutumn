using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_TransferStation : GenStep
{
    public override int SeedPart => 14302;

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
            bool accessRoad = (x >= -2 && x <= 2 && z <= 14) ||
                              (x >= -20 && x <= 20 && z >= -1 && z <= 1);
            map.terrainGrid.SetTerrain(cell, accessRoad ? road : gravel);
        }

        // Courtyard floor
        foreach (IntVec3 cell in CellRect.CenteredOn(center, 15, 13))
            map.terrainGrid.SetTerrain(cell, concrete);

        // Decorative outcrops away from map edges so caravans always have clear exits.
        Outcrop(-40, 28, 12, 6);
        Outcrop(38, 25, 10, 6);
        Outcrop(-36, -32, 11, 5);
        Outcrop(36, -30, 12, 6);

        var crateCells = new List<IntVec3>(4);
        var radiatorCells = new List<IntVec3>(5);
        Building_OutpostKingdomRadio outpostRadio = null;
        Building_SteamHub steamHub = null;

        // Placeholder fixed transfer station layout:
        // - Central Boiler House (holds coal-filled steam hub + radiator)
        // - NW Comms Office (holds kingdom comms radio + crate #0 + radiator)
        // - NE Warehouse (crate #1 + radiator)
        // - SW Guard Barracks (crate #2 + radiator)
        // - SE Supply Depot (crate #3 + radiator)

        // Central Boiler Room: x in [-3..3], z in [-2..3] (7x6)
        Room(-3, 3,
            "###+###",
            "#.....#",
            "#..H..#",
            "#....R#",
            "#.....#",
            "###+###");

        // NW Comms Office: x in [-15..-6], z in [11..5] (10x7)
        Room(-15, 11,
            "##########",
            "#K......R#",
            "#........#",
            "#..T..h..#",
            "#........#",
            "#..X.....#",
            "####+#####");

        // NE Warehouse: x in [6..15], z in [11..5] (10x7)
        Room(6, 11,
            "##########",
            "#R......X#",
            "#........#",
            "#..T.....#",
            "#........#",
            "#........#",
            "#####+####");

        // SW Guard Barracks: x in [-15..-6], z in [-5..-11] (10x7)
        Room(-15, -5,
            "####+#####",
            "#.......R#",
            "#..B..B..#",
            "#........#",
            "#..X.....#",
            "#..h.....#",
            "##########");

        // SE Supply Depot: x in [6..15], z in [-5..-11] (10x7)
        Room(6, -5,
            "#####+####",
            "#R.......#",
            "#........#",
            "#.....T..#",
            "#......X.#",
            "#........#",
            "##########");

        // Connect SteamHub (center at (0, 1)) to all 5 radiators via a clean continuous heating pipe spine.
        // Boiler room SteamHub footprint occupies x=[0..1], z=[0..1] (2x2 centered at (0, 1) -> check OccupiedRect!).
        // Lay pipes on the central axes and branches directly to every radiator cell so every room is guaranteed connected.
        IntVec3 hubAnchor = steamHub != null ? steamHub.Position : center;
        for (int i = 0; i < radiatorCells.Count; i++)
            LayPipeLine(hubAnchor, radiatorCells[i]);

        // Fill the steam hub completely with coal.
        if (steamHub != null)
        {
            CompRefuelable refuelable = steamHub.GetComp<CompRefuelable>();
            if (refuelable != null)
                refuelable.Refuel(refuelable.Props.fuelCapacity);
        }

        // Spawn 4 supply crates; 1 randomly has EnergyTowerBlueprintCore, 1 randomly has PersonnelRoster, 2 have placeholder supplies.
        var crates = new List<Building_SupplyCrate>(4);
        var indices = new List<int> { 0, 1, 2, 3 };
        indices.Shuffle();

        Building_SupplyCrate blueprintCrate = null;
        Building_SupplyCrate rosterCrate = null;

        for (int i = 0; i < crateCells.Count; i++)
        {
            var crate = (Building_SupplyCrate)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_SupplyCrate);
            GenSpawn.Spawn(crate, crateCells[i], map, Rot4.North);

            if (i == indices[0])
            {
                crate.Configure(600f, new[]
                {
                    new ThingDefCountClass(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore, 1)
                });
                blueprintCrate = crate;
            }
            else if (i == indices[1])
            {
                crate.Configure(600f, new[]
                {
                    new ThingDefCountClass(LastAutumnDefs.LastAutumn_PersonnelRoster, 1)
                });
                rosterCrate = crate;
            }
            else
            {
                // Placeholder supplies for decoy crates.
                crate.Configure(600f, new[]
                {
                    new ThingDefCountClass(ThingDefOf.MealSurvivalPack, 2),
                    new ThingDefCountClass(ThingDefOf.Steel, 25)
                });
            }

            crates.Add(crate);
        }

        // Patrol waypoints across courtyard and room entrances/interiors.
        var patrolPoints = new List<IntVec3>
        {
            center + new IntVec3(-10, 0, 4),
            center + new IntVec3(10, 0, 4),
            center + new IntVec3(-10, 0, -4),
            center + new IntVec3(10, 0, -4),
            center + new IntVec3(0, 0, 5),
            center + new IntVec3(0, 0, -5),
            center + new IntVec3(-5, 0, 0),
            center + new IntVec3(5, 0, 0),
            center + new IntVec3(-11, 0, 8),
            center + new IntVec3(11, 0, 8),
            center + new IntVec3(-11, 0, -8),
            center + new IntVec3(11, 0, -8)
        };

        // Spawn 5 RatkinSoldier guards belonging to the Ratkin Kingdom.
        PawnKindDef guardKind = LastAutumnDefs.RatkinSoldier
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinSoldier")
            ?? LastAutumnDefs.RatkinColonist;

        var guardSpawns = new[]
        {
            center + new IntVec3(0, 0, -5),   // Officer (front courtyard)
            center + new IntVec3(-7, 0, 3),
            center + new IntVec3(7, 0, 3),
            center + new IntVec3(-7, 0, -3),
            center + new IntVec3(7, 0, -3)
        };

        var guards = new List<Pawn>(5);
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

        Pawn officer = guards.Count > 0 ? guards[0] : null;
        MapComponent_TransferStation comp = map.GetComponent<MapComponent_TransferStation>();
        comp?.InitializeStation(kingdom, outpostRadio, blueprintCrate, rosterCrate, crates, guards, officer, patrolPoints);

        if (guards.Count > 0 && kingdom != null)
        {
            var lordJob = new LordJob_TransferStationGuard(kingdom, officer);
            LordMaker.MakeNewLord(kingdom, lordJob, map, guards);
        }

        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 40, 32));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -18);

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
                        case 'K':
                            outpostRadio = (Building_OutpostKingdomRadio)PlaceBuilding(LastAutumnDefs.LastAutumn_OutpostKingdomRadio, cell);
                            break;
                        case 'X':
                            crateCells.Add(cell);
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
                if (things[i] is Building_HeatingPipe)
                    return;
            }

            var pipe = (Building)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_HeatingPipe);
            if (kingdom != null && pipe.def.CanHaveFaction)
                pipe.SetFactionDirect(kingdom);
            GenSpawn.Spawn(pipe, cell, map, Rot4.North);
        }
    }
}
