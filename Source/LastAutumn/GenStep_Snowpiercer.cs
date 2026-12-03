using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class GenStep_Snowpiercer : GenStep
{
    public override int SeedPart => 14304;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        var site = map.Parent as Site_Snowpiercer;
        QuestPart_Snowpiercer questPart = site?.FindQuestPart();
        SnowpiercerVariant variant = site?.variant ?? questPart?.variant ?? SnowpiercerVariant.KingdomRescue;

        TerrainDef gravel = TerrainDef.Named("Gravel");
        TerrainDef trackBed = TerrainDef.Named("PackedDirt");
        TerrainDef carFloor = TerrainDef.Named("MetalTile");
        TerrainDef rockFloor = TerrainDef.Named("Sandstone_Rough");
        ThingDef stone = ThingDef.Named("Sandstone");

        // Base snowy gravel across the map with an east-west railway embankment through the center.
        foreach (IntVec3 cell in map.AllCells)
        {
            int z = cell.z - center.z;
            bool onRailCorridor = z >= -3 && z <= 3;
            map.terrainGrid.SetTerrain(cell, onRailCorridor ? trackBed : gravel);
            map.snowGrid.SetDepth(cell, onRailCorridor ? 0.55f : 0.90f);
        }

        // Decorative snowy rock outcrops far from map edges so caravan exit routes stay clear.
        Outcrop(-42, 30, 10, 6);
        Outcrop(40, 28, 11, 6);
        Outcrop(-40, -30, 10, 6);
        Outcrop(42, -28, 10, 6);

        // Placeholder 3-car train structure (west locomotive, center engineering car, east cargo car).
        // Each carriage is roofed to shelter survivors from howling wind outdoors.
        // West locomotive: x in [-21..-11], z in [-2..2] (11x5)
        Carriage(-21, 2,
            "###########",
            "#..S...S..#",
            "#.........+",
            "#..S...S..#",
            "###########");

        // Center engineering & passenger car: x in [-9..9], z in [-2..2] (19x5)
        Carriage(-9, 2,
            "#########+#########",
            "#.................#",
            "+....T.......B....+",
            "#.................#",
            "#########+#########");

        // East cargo car: x in [11..21], z in [-2..2] (11x5)
        Carriage(11, 2,
            "###########",
            "#.........#",
            "+.........+",
            "#.........#",
            "###########");

        // Short connecting gangway tiles between cars.
        foreach (int gx in new[] { -10, 10 })
        {
            for (int gz = -1; gz <= 1; gz++)
            {
                IntVec3 c = center + new IntVec3(gx, 0, gz);
                if (!c.InBounds(map))
                    continue;
                map.terrainGrid.SetTerrain(c, carFloor);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                map.snowGrid.SetDepth(c, 0f);
            }
        }

        // Spawn fixed quest loot: 1 complete blueprint (engineering car) + 2 energy tower cores (cargo car).
        Thing blueprint = null;
        ThingDef blueprintDef = LastAutumnDefs.LastAutumn_EnergyTowerBlueprintComplete
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerBlueprintComplete");
        if (blueprintDef != null)
        {
            IntVec3 bpCell = FindStandableNear(center + new IntVec3(-2, 0, 1), 3);
            blueprint = ThingMaker.MakeThing(blueprintDef);
            GenSpawn.Spawn(blueprint, bpCell, map);
        }

        var cores = new List<Thing>(2);
        ThingDef coreDef = LastAutumnDefs.LastAutumn_EnergyTowerCore
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerCore");
        if (coreDef != null)
        {
            var coreOffsets = new[] { new IntVec3(15, 0, 1), new IntVec3(17, 0, -1) };
            for (int i = 0; i < coreOffsets.Length; i++)
            {
                IntVec3 coreCell = FindStandableNear(center + coreOffsets[i], 3);
                Thing core = ThingMaker.MakeThing(coreDef);
                GenSpawn.Spawn(core, coreCell, map);
                cores.Add(core);
            }
        }

        if (variant == SnowpiercerVariant.KingdomRescue)
        {
            PawnKindDef engineerKind = LastAutumnDefs.LastAutumn_SnowpiercerEngineer ?? LastAutumnDefs.RatkinColonist;
            PawnKindDef workerKind = LastAutumnDefs.LastAutumn_SnowpiercerWorker ?? LastAutumnDefs.RatkinColonist;

            IntVec3 engineerCell = FindStandableNear(center + new IntVec3(-4, 0, 0), 4);
            Pawn engineer = SpawnTrainPawn(engineerKind, kingdom, engineerCell, mustFight: false);
            if (engineer?.story != null)
                engineer.story.title = "LastAutumn_EngineerTitle".Translate().RawText;
            SnowpiercerUtility.ApplyHandWarmerWarmth(engineer);

            var workerOffsets = new[]
            {
                new IntVec3(2, 0, 1),
                new IntVec3(4, 0, -1),
                new IntVec3(6, 0, 1),
                new IntVec3(14, 0, 0)
            };
            var workers = new List<Pawn>(workerOffsets.Length);
            for (int i = 0; i < workerOffsets.Length; i++)
            {
                IntVec3 wCell = FindStandableNear(center + workerOffsets[i], 4);
                Pawn worker = SpawnTrainPawn(workerKind, kingdom, wCell, mustFight: false);
                if (worker?.story != null)
                    worker.story.title = "LastAutumn_WorkerTitle".Translate().RawText;
                SnowpiercerUtility.ApplyHandWarmerWarmth(worker);
                if (worker != null)
                    workers.Add(worker);
            }

            var passengers = new List<Pawn>();
            if (engineer != null)
                passengers.Add(engineer);
            passengers.AddRange(workers);

            if (passengers.Count > 0 && kingdom != null)
                LordMaker.MakeNewLord(kingdom, new LordJob_SnowpiercerPassengers(center), map, passengers);

            questPart?.RegisterTrainContents(engineer, workers, blueprint, cores);
        }
        else
        {
            // Variants A & B: RatkinSoldier defenders with 12h hand warmer warmth.
            PawnKindDef soldierKind = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
            var soldierOffsets = new[]
            {
                new IntVec3(-14, 0, 5),
                new IntVec3(-4, 0, 5),
                new IntVec3(6, 0, 5),
                new IntVec3(-8, 0, -5),
                new IntVec3(4, 0, -5),
                new IntVec3(16, 0, -5)
            };

            var soldiers = new List<Pawn>(QuestPart_Snowpiercer.HostileSoldierCount);
            for (int i = 0; i < QuestPart_Snowpiercer.HostileSoldierCount; i++)
            {
                IntVec3 offset = soldierOffsets[i % soldierOffsets.Length];
                IntVec3 sCell = FindStandableNear(center + offset, 6);
                Pawn soldier = SpawnTrainPawn(soldierKind, kingdom, sCell, mustFight: true);
                SnowpiercerUtility.ApplyHandWarmerWarmth(soldier);
                if (soldier != null)
                    soldiers.Add(soldier);
            }

            if (soldiers.Count > 0 && kingdom != null)
                LordMaker.MakeNewLord(kingdom, new LordJob_SnowpiercerDefenders(center), map, soldiers);

            questPart?.RegisterTrainContents(null, null, blueprint, cores);
        }

        SnowpiercerUtility.EnsurePermanentWhiteout(map);
        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 52, 22));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -16);

        Pawn SpawnTrainPawn(PawnKindDef kind, Faction fac, IntVec3 cell, bool mustFight)
        {
            if (kind == null)
                return null;

            var req = new PawnGenerationRequest(
                kind,
                faction: fac,
                tile: map.Tile,
                mustBeCapableOfViolence: mustFight,
                forceGenerateNewPawn: true,
                allowPregnant: false,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn pawn = PawnGenerator.GeneratePawn(req);
            GenSpawn.Spawn(pawn, cell, map);
            return pawn;
        }

        IntVec3 FindStandableNear(IntVec3 preferred, int radius)
        {
            if (preferred.InBounds(map) && preferred.Standable(map))
                return preferred;

            if (CellFinder.TryFindRandomCellNear(preferred, map, radius,
                    c => c.InBounds(map) && c.Standable(map), out IntVec3 found))
            {
                return found;
            }

            return center;
        }

        void Carriage(int west, int north, params string[] rows)
        {
            for (int row = 0; row < rows.Length; row++)
            {
                for (int col = 0; col < rows[row].Length; col++)
                {
                    IntVec3 cell = center + new IntVec3(west + col, 0, north - row);
                    if (!cell.InBounds(map))
                        continue;

                    map.terrainGrid.SetTerrain(cell, carFloor);
                    map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
                    map.snowGrid.SetDepth(cell, 0f);

                    switch (rows[row][col])
                    {
                        case '#':
                            PlaceBuilding(ThingDefOf.Wall, cell, ThingDefOf.Steel);
                            break;
                        case '+':
                            PlaceBuilding(ThingDef.Named("Door"), cell, ThingDefOf.Steel);
                            break;
                        case 'S':
                            PlaceBuilding(ThingDef.Named("Steel") != null ? ThingDefOf.Column : ThingDefOf.Wall, cell, ThingDefOf.Steel);
                            break;
                        case 'T':
                            PlaceBuilding(ThingDef.Named("Table1x2c"), cell, ThingDefOf.Steel);
                            break;
                        case 'B':
                            PlaceBuilding(ThingDef.Named("Bed"), cell, ThingDefOf.Steel);
                            break;
                    }
                }
            }
        }

        void PlaceBuilding(ThingDef def, IntVec3 cell, ThingDef stuff = null)
        {
            if (def == null || cell.GetEdifice(map) != null)
                return;

            var building = (Building)ThingMaker.MakeThing(def, stuff);
            if (kingdom != null && def.CanHaveFaction)
                building.SetFactionDirect(kingdom);
            GenSpawn.Spawn(building, cell, map, Rot4.North);
        }

        void Outcrop(int offsetX, int offsetZ, int radiusX, int radiusZ)
        {
            for (int z = -radiusZ; z <= radiusZ; z++)
            {
                for (int x = -radiusX; x <= radiusX; x++)
                {
                    float dist = (float)(x * x) / (radiusX * radiusX) + (float)(z * z) / (radiusZ * radiusZ);
                    IntVec3 cell = center + new IntVec3(offsetX + x, 0, offsetZ + z);
                    if (dist > 1f || !cell.InBounds(map))
                        continue;
                    map.terrainGrid.SetTerrain(cell, rockFloor);
                    if (dist < 0.6f && cell.GetEdifice(map) == null)
                        GenSpawn.Spawn(stone, cell, map);
                }
            }
        }
    }
}

public sealed class GenStep_SnowpiercerDecoy : GenStep
{
    public override int SeedPart => 14305;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        TerrainDef gravel = TerrainDef.Named("Gravel");
        TerrainDef trackBed = TerrainDef.Named("PackedDirt");

        foreach (IntVec3 cell in map.AllCells)
        {
            int z = cell.z - center.z;
            bool buriedTrack = z >= -1 && z <= 1 && (cell.x - center.x) >= -16 && (cell.x - center.x) <= 16;
            map.terrainGrid.SetTerrain(cell, buriedTrack ? trackBed : gravel);
            map.snowGrid.SetDepth(cell, buriedTrack ? 0.70f : 0.95f);
        }

        // Scattered placeholder rail/wreckage debris so the snowfield looks like an abandoned false lead.
        var debrisWallOffsets = new[]
        {
            new IntVec3(-6, 0, 2), new IntVec3(-5, 0, 2), new IntVec3(-6, 0, 1),
            new IntVec3(5, 0, -2), new IntVec3(6, 0, -2)
        };
        for (int i = 0; i < debrisWallOffsets.Length; i++)
        {
            IntVec3 cell = center + debrisWallOffsets[i];
            if (cell.InBounds(map) && cell.GetEdifice(map) == null)
            {
                Thing wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel);
                wall.HitPoints = Mathf.Max(1, wall.MaxHitPoints / 3);
                GenSpawn.Spawn(wall, cell, map);
            }
        }

        ThingDef slagDef = ThingDefOf.ChunkSlagSteel;
        if (slagDef != null)
        {
            var slagOffsets = new[]
            {
                new IntVec3(-3, 0, 0), new IntVec3(2, 0, 1), new IntVec3(8, 0, -1), new IntVec3(-9, 0, -2)
            };
            for (int i = 0; i < slagOffsets.Length; i++)
            {
                IntVec3 cell = center + slagOffsets[i];
                if (cell.InBounds(map) && cell.Standable(map))
                    GenSpawn.Spawn(ThingMaker.MakeThing(slagDef), cell, map);
            }
        }

        SnowpiercerUtility.EnsurePermanentWhiteout(map);
        MapGenerator.UsedRects.Add(CellRect.CenteredOn(center, 24, 16));
        MapGenerator.PlayerStartSpot = center + new IntVec3(0, 0, -14);
    }
}
