using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class SnowpiercerStations : DefModExtension
{
    public IntVec3 engineer;
    public List<IntVec3> workers;
    public List<IntVec3> guards;
}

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

        PrefabDef train = LastAutumnDefs.LastAutumn_SnowpiercerPrefab;
        SnowpiercerStations stations = train.GetModExtension<SnowpiercerStations>();
        IntVec3 root = PrefabUtility.GetRoot(train, center, Rot4.North);
        Thing blueprint = null;
        var cores = new List<Thing>(2);

        // Unclaimed doors let rescuers board from either side, regardless of diplomacy.
        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(map, train, center, Rot4.North, clearMargin: 3, onSpawned: thing =>
        {
            if (thing.def == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintComplete)
                blueprint = thing;
            else if (thing.def == LastAutumnDefs.LastAutumn_EnergyTowerCore)
                cores.Add(thing);
        });
        // The outer three cells include the side doors and all six guard stations.
        FixedPrefabUtility.EnsureSolidGround(map, footprint.ExpandedBy(3));
        const int exposedLength = 12;
        SnowpiercerTrack.Lay(map, footprint.minX - exposedLength, exposedLength, 0.55f);
        SnowpiercerTrack.Lay(map, footprint.maxX + 1, exposedLength, 0.55f);
        foreach (IntVec3 cell in footprint.ClipInsideMap(map))
        {
            if (cell.Roofed(map))
                map.snowGrid.SetDepth(cell, 0f);
        }

        if (variant == SnowpiercerVariant.KingdomRescue)
        {
            PawnKindDef engineerKind = LastAutumnDefs.LastAutumn_SnowpiercerEngineer ?? LastAutumnDefs.RatkinColonist;
            PawnKindDef workerKind = LastAutumnDefs.LastAutumn_SnowpiercerWorker ?? LastAutumnDefs.RatkinColonist;

            IntVec3 engineerCell = FindStandableNear(root + stations.engineer, 4);
            Pawn engineer = SpawnTrainPawn(engineerKind, kingdom, engineerCell, mustFight: false);
            if (engineer?.story != null)
                engineer.story.title = "LastAutumn_EngineerTitle".Translate().RawText;
            SnowpiercerUtility.ApplyHandWarmerWarmth(engineer);

            var workers = new List<Pawn>(stations.workers.Count);
            foreach (IntVec3 station in stations.workers)
            {
                IntVec3 wCell = FindStandableNear(root + station, 4);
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
            var soldiers = new List<Pawn>(QuestPart_Snowpiercer.HostileSoldierCount);
            for (int i = 0; i < QuestPart_Snowpiercer.HostileSoldierCount; i++)
            {
                IntVec3 offset = stations.guards[i % stations.guards.Count];
                IntVec3 sCell = FindStandableNear(root + offset, 6);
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
        IntVec3 start = new IntVec3(center.x, 0, footprint.minZ - 2);
        if (start.InBounds(map) && start.Standable(map))
            MapGenerator.PlayerStartSpot = start;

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
    }
}

internal static class SnowpiercerTrack
{
    // Place only the exposed rails. Leave the surrounding biome and its snow intact.
    internal static void Lay(Map map, int west, int length, float snowDepth)
    {
        IntVec3 center = map.Center;
        CellRect strip = new CellRect(west, center.z - 2, length, 5).ClipInsideMap(map);
        FixedPrefabUtility.ClearArea(map, strip);
        FixedPrefabUtility.EnsureSolidGround(map, strip);
        TerrainDef bed = TerrainDef.Named("PackedDirt");
        TerrainDef rail = TerrainDef.Named("MetalTile");
        TerrainDef sleeper = TerrainDef.Named("WoodPlankFloor");
        foreach (IntVec3 cell in strip)
        {
            bool onRail = Mathf.Abs(cell.z - center.z) == 1;
            bool onSleeper = (cell.x - center.x) % 3 == 0;
            map.terrainGrid.SetTerrain(cell, onRail ? rail : onSleeper ? sleeper : bed);
            map.snowGrid.SetDepth(cell, snowDepth);
        }
        MapGenerator.UsedRects.Add(strip.ExpandedBy(1).ClipInsideMap(map));
    }
}

public sealed class GenStep_SnowpiercerDecoy : GenStep
{
    public override int SeedPart => 14305;

    public override void Generate(Map map, GenStepParams parms)
    {
        IntVec3 center = map.Center;
        SnowpiercerTrack.Lay(map, center.x - 16, 33, 0.70f);

        // Only the buried track and wreckage mark the false signal.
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
        IntVec3 start = center + new IntVec3(0, 0, -2);
        if (start.InBounds(map) && start.Standable(map))
            MapGenerator.PlayerStartSpot = start;
    }
}
