using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

internal static class LostConvoyEncounter
{
    internal static List<ThingDefCount> Generate(Map map, List<ThingDefCount> shipment)
    {
        IntVec3 center = FindReachableCenter(map);
        var manifest = new List<ThingDefCount>();
        if (!center.IsValid)
            return manifest;

        // MapGenerated can run after a gravship has landed. Never clear existing structures,
        // cargo or pawns to place the wreckage on this already populated map.
        FixedPrefabUtility.SpawnThingsInOrder(map, LastAutumnDefs.LastAutumn_LostConvoyPrefab,
            center, Rot4.North, faction: null, shouldSpawn: CanPlaceWreckage, onSpawned: null);

        bool CanPlaceWreckage(PrefabThingData data, IntVec3 anchor, Rot4 rot)
        {
            foreach (IntVec3 cell in GenAdj.OccupiedRect(anchor, rot, data.def.Size))
            {
                if (!cell.InBounds(map) || !cell.Standable(map) || cell.Roofed(map) ||
                    cell.GetFirstItem(map) != null || cell.GetFirstPawn(map) != null ||
                    cell.GetFirstBuilding(map) != null)
                    return false;
            }
            return true;
        }

        IntVec3 ScatterCell() => CellFinder.RandomClosewalkCellNear(center, map, 8,
            cell => cell.GetFirstItem(map) == null);

        foreach (ThingDefCount line in shipment)
        {
            int placed = 0;
            int pileSize = Math.Min(line.ThingDef.stackLimit, (line.Count + 1) / 2);
            for (int remaining = line.Count; remaining > 0; remaining -= pileSize)
            {
                Thing pile = ThingMaker.MakeThing(line.ThingDef);
                pile.stackCount = Math.Min(remaining, pileSize);
                if (!GenPlace.TryPlaceThing(pile, ScatterCell(), map, ThingPlaceMode.Near, (_, count) => placed += count))
                    pile.Destroy();
            }
            if (placed > 0 && line.ThingDef != ThingDefOf.MealSurvivalPack)
                manifest.Add(line.WithCount(placed));
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int crewSize = Rand.RangeInclusive(2, 4);
        for (int i = 0; i < crewSize; i++)
        {
            Pawn crew = PawnGenerator.GeneratePawn(new PawnGenerationRequest(LastAutumnDefs.RatkinMerchant,
                faction: kingdom, tile: map.Tile, forceGenerateNewPawn: true));
            crew.Kill(null);
            if (crew.Corpse is Corpse corpse && !GenPlace.TryPlaceThing(corpse, ScatterCell(), map, ThingPlaceMode.Near))
                corpse.Destroy();
        }

        if (ModsConfig.RoyaltyActive)
        {
            var research = LastAutumnDefs.ResolvePrefabricatedMaterialResearch();
            if (research != null && !research.IsFinished && !research.TechprintRequirementMet && Rand.Chance(0.1f)
                && LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef() is ThingDef printDef)
            {
                Thing print = ThingMaker.MakeThing(printDef);
                if (GenPlace.TryPlaceThing(print, ScatterCell(), map, ThingPlaceMode.Near))
                    manifest.Add(new ThingDefCount(printDef, 1));
                else
                    print.Destroy();
            }
        }
        return manifest;
    }

    private static IntVec3 FindReachableCenter(Map map)
    {
        TraverseParms traverse = TraverseParms.For(TraverseMode.NoPassClosedDoors);
        for (int radius = 0; radius <= Math.Max(map.Size.x, map.Size.z) / 2; radius++)
        {
            foreach (IntVec3 cell in CellRect.CenteredOn(map.Center, radius).EdgeCells)
            {
                if (cell.InBounds(map) && cell.Standable(map) && map.reachability.CanReachMapEdge(cell, traverse))
                    return cell;
            }
        }
        return IntVec3.Invalid;
    }

    internal static void Ambush(Map map)
    {
        var ambush = (SignalAction_Ambush)ThingMaker.MakeThing(ThingDefOf.SignalAction_Ambush);
        ambush.spawnPawnsOnEdge = true;
        ambush.ambushType = SignalActionAmbushType.Normal;
        ambush.points = StorytellerUtility.DefaultThreatPointsNow(new ArrivingParty(map));
        ambush.signalTag = "LastAutumnConvoyAmbush-" + Find.UniqueIDsManager.GetNextSignalTagID();
        GenSpawn.Spawn(ambush, map.Center, map);
        ambush.Notify_SignalReceived(new Signal(ambush.signalTag));
    }

    // A landed gravship counts as a home map. Use the caravan wealth calculation for every arrival
    // so the storyteller sizes the ambush from the people, animals and gear that actually arrived.
    private sealed class ArrivingParty(Map map) : IIncidentTarget
    {
        public IEnumerable<Pawn> PlayerPawnsForStoryteller => map.PlayerPawnsForStoryteller;
        public float PlayerWealthForStoryteller
        {
            get
            {
                float wealth = 0f;
                foreach (Pawn pawn in PlayerPawnsForStoryteller)
                    wealth += WealthWatcher.GetEquipmentApparelAndInventoryWealth(pawn)
                        + pawn.MarketValue * (pawn.IsSlave ? 0.75f : 1f);
                return wealth * 0.7f;
            }
        }

        public FloatRange IncidentPointsRandomFactorRange => StorytellerUtility.CaravanPointsRandomFactorRange;
        public PlanetTile Tile => map.Tile;
        public StoryState StoryState => map.StoryState;
        public GameConditionManager GameConditionManager => map.GameConditionManager;
        public int ConstantRandSeed => map.ConstantRandSeed;
        public IEnumerable<IncidentTargetTagDef> IncidentTargetTags() => map.IncidentTargetTags();
        public string GetUniqueLoadID() => map.GetUniqueLoadID();
    }
}
