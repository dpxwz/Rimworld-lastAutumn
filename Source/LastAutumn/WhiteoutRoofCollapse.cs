using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed class IncidentWorker_WhiteoutRoofCollapse : IncidentWorker, IDebugForceExecutableIncident
{
    protected override bool CanFireNowSub(IncidentParms parms)
    {
        if (parms?.target is not Map map || !map.IsPlayerHome || map.generatorDef.isUnderground)
            return false;

        GameCondition_Whiteout whiteout = map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>();
        if (whiteout == null || !whiteout.CanApplyOnMap(map))
            return false;

        return WhiteoutRoofCollapseUtility.HasAnyEligibleRoom(map);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        return parms?.target is Map map && WhiteoutRoofCollapseUtility.TryTriggerCollapse(map);
    }

    public bool ForceExecuteForDebug(IncidentParms parms)
    {
        return parms?.target is Map map && WhiteoutRoofCollapseUtility.TryTriggerCollapse(map);
    }
}

internal static class WhiteoutRoofCollapseUtility
{
    internal const int GracePeriodTicks = 2 * GenDate.TicksPerDay;
    internal const int PostNoticeBufferTicks = GenDate.TicksPerDay / 4;
    internal const int CheckIntervalTicks = GenTicks.TickRareInterval;
    internal const float CollapseMtbDays = 3.5f;
    internal const int MinCooldownTicks = (int)(1.5f * GenDate.TicksPerDay);

    private const int MinRoomCellCount = 9;
    private const int MinCollapseCells = 2;
    private const int MinPatchCells = 6;
    private const int MaxPatchCells = 16;
    private const float MaxRoomFractionPerCollapse = 0.22f;

    private const float ConstructedRoofWeight = 1.0f;
    private const float ThinRockRoofWeight = 0.5f;

    private const float CenterExtraSnowMin = 0.80f;
    private const float CenterExtraSnowMax = 1.00f;
    private const float EdgeExtraSnowMin = 0.50f;
    private const float EdgeExtraSnowMax = 0.75f;

    private static readonly IntRange PawnDamageRange = new(5, 10);
    private static readonly IntRange PawnStunTicksRange = new(45, 90);
    private static readonly FloatRange BuildingDamageRange = new(8f, 16f);
    private const float BuildingMaxDamageFraction = 0.15f;
    private static readonly IntRange PlantDamageRange = new(5, 10);

    private sealed class RoomCandidate
    {
        public Room Room;
        public List<IntVec3> EligibleCells;
        public float SelectionWeight;
    }

    internal static void SendRoofCollapseRiskLetter(Map map)
    {
        if (map == null || Find.LetterStack == null)
            return;

        Find.LetterStack.ReceiveLetter(
            "LastAutumn_WhiteoutRoofCollapseWarningLabel".Translate(),
            "LastAutumn_WhiteoutRoofCollapseWarningText".Translate(),
            LetterDefOf.NegativeEvent);
    }

    internal static bool HasAnyEligibleRoom(Map map)
    {
        if (map == null)
            return false;

        IReadOnlyList<Room> rooms = map.regionGrid?.AllRooms;
        if (rooms == null)
            return false;

        for (int i = 0; i < rooms.Count; i++)
        {
            if (TryBuildRoomCandidate(map, rooms[i]) != null)
                return true;
        }

        return false;
    }

    internal static bool TryTriggerCollapse(Map map)
    {
        if (map == null)
            return false;

        List<RoomCandidate> candidates = CollectRoomCandidates(map);
        if (candidates.Count == 0)
            return false;

        if (!candidates.TryRandomElementByWeight(c => c.SelectionWeight, out RoomCandidate chosen))
            return false;

        if (!TrySelectCollapsePatch(map, chosen, out List<IntVec3> patch, out IntVec3 center))
            return false;

        ExecuteLightweightCollapse(map, patch, center, out List<Pawn> struckPawns);
        SendCollapseLetter(map, center, patch.Count, struckPawns);
        return true;
    }

    private static List<RoomCandidate> CollectRoomCandidates(Map map)
    {
        var result = new List<RoomCandidate>();
        IReadOnlyList<Room> rooms = map.regionGrid?.AllRooms;
        if (rooms == null)
            return result;

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomCandidate candidate = TryBuildRoomCandidate(map, rooms[i]);
            if (candidate != null)
                result.Add(candidate);
        }

        return result;
    }

    private static RoomCandidate TryBuildRoomCandidate(Map map, Room room)
    {
        if (room == null || room.PsychologicallyOutdoors || room.IsDoorway || room.UsesOutdoorTemperature)
            return null;

        if (room.CellCount < MinRoomCellCount)
            return null;

        if (!IsPlayerRoom(map, room))
            return null;

        var eligibleCells = new List<IntVec3>();
        float weightedRoofSum = 0f;
        RoofGrid roofGrid = map.roofGrid;

        foreach (IntVec3 cell in room.Cells)
        {
            float weight = GetCellRoofWeight(map, roofGrid, cell);
            if (weight <= 0f)
                continue;

            eligibleCells.Add(cell);
            weightedRoofSum += weight;
        }

        if (eligibleCells.Count < MinCollapseCells || weightedRoofSum <= 0f)
            return null;

        return new RoomCandidate
        {
            Room = room,
            EligibleCells = eligibleCells,
            // Sublinear scaling prevents one giant room from monopolizing every collapse while still favoring larger constructed roofs.
            SelectionWeight = Mathf.Pow(weightedRoofSum, 0.7f)
        };
    }

    private static bool IsPlayerRoom(Map map, Room room)
    {
        Area_Home homeArea = map.areaManager?.Home;
        if (homeArea != null)
        {
            foreach (IntVec3 cell in room.Cells)
            {
                if (homeArea[cell])
                    return true;
            }
        }

        foreach (Thing thing in room.ContainedAndAdjacentThings)
        {
            if (thing is Building && thing.Faction == Faction.OfPlayer)
                return true;
        }

        return false;
    }

    private static float GetCellRoofWeight(Map map, RoofGrid roofGrid, IntVec3 cell)
    {
        if (!cell.InBounds(map))
            return 0f;

        RoofDef roof = roofGrid.RoofAt(cell);
        if (roof == null || roof.isThickRoof || !roof.VanishOnCollapse)
            return 0f;

        Building edifice = cell.GetEdifice(map);
        if (edifice != null && edifice.def.holdsRoof)
            return 0f;

        if (roof == RoofDefOf.RoofConstructed || !roof.isNatural)
            return ConstructedRoofWeight;

        if (roof == RoofDefOf.RoofRockThin || roof.isNatural)
            return ThinRockRoofWeight;

        return 0f;
    }

    private static bool TrySelectCollapsePatch(
        Map map,
        RoomCandidate candidate,
        out List<IntVec3> patch,
        out IntVec3 center)
    {
        patch = new List<IntVec3>();
        center = IntVec3.Invalid;

        RoofGrid roofGrid = map.roofGrid;
        if (!candidate.EligibleCells.TryRandomElementByWeight(
                c => GetCellRoofWeight(map, roofGrid, c),
                out IntVec3 seed))
        {
            return false;
        }

        int rawTarget = Rand.RangeInclusive(MinPatchCells, MaxPatchCells);
        int roomCap = Mathf.FloorToInt(candidate.Room.CellCount * MaxRoomFractionPerCollapse);
        int targetCount = Mathf.Min(rawTarget, Mathf.Max(MinCollapseCells, roomCap));
        targetCount = Mathf.Min(targetCount, candidate.EligibleCells.Count);

        var eligibleSet = new HashSet<IntVec3>(candidate.EligibleCells);
        var selectedSet = new HashSet<IntVec3> { seed };
        var frontierSet = new HashSet<IntVec3>();
        var frontier = new List<IntVec3>();

        patch.Add(seed);
        center = seed;
        AddCardinalNeighborsToFrontier(seed, eligibleSet, selectedSet, frontierSet, frontier);

        while (patch.Count < targetCount && frontier.Count > 0)
        {
            int chosenIndex = PickWeightedFrontierIndex(map, roofGrid, frontier, seed);
            IntVec3 next = frontier[chosenIndex];
            frontier.RemoveAt(chosenIndex);
            frontierSet.Remove(next);

            if (!selectedSet.Add(next))
                continue;

            patch.Add(next);
            AddCardinalNeighborsToFrontier(next, eligibleSet, selectedSet, frontierSet, frontier);
        }

        return patch.Count > 0;
    }

    private static void AddCardinalNeighborsToFrontier(
        IntVec3 origin,
        HashSet<IntVec3> eligibleSet,
        HashSet<IntVec3> selectedSet,
        HashSet<IntVec3> frontierSet,
        List<IntVec3> frontier)
    {
        for (int i = 0; i < 4; i++)
        {
            IntVec3 neighbor = origin + GenAdj.CardinalDirections[i];
            if (eligibleSet.Contains(neighbor) && !selectedSet.Contains(neighbor) && frontierSet.Add(neighbor))
                frontier.Add(neighbor);
        }
    }

    private static int PickWeightedFrontierIndex(Map map, RoofGrid roofGrid, List<IntVec3> frontier, IntVec3 seed)
    {
        float totalWeight = 0f;
        float[] weights = new float[frontier.Count];

        for (int i = 0; i < frontier.Count; i++)
        {
            IntVec3 cell = frontier[i];
            float distSq = cell.DistanceToSquared(seed);
            float roofWeight = GetCellRoofWeight(map, roofGrid, cell);
            float weight = (roofWeight / (0.6f + distSq)) * Rand.Range(0.55f, 1.45f);
            weights[i] = Mathf.Max(0.001f, weight);
            totalWeight += weights[i];
        }

        float roll = Rand.Range(0f, totalWeight);
        float acc = 0f;
        for (int i = 0; i < weights.Length; i++)
        {
            acc += weights[i];
            if (roll <= acc)
                return i;
        }

        return frontier.Count - 1;
    }

    private static void ExecuteLightweightCollapse(
        Map map,
        List<IntVec3> cells,
        IntVec3 center,
        out List<Pawn> struckPawns)
    {
        struckPawns = new List<Pawn>();
        var struckSet = new HashSet<Pawn>();
        var cellSet = new HashSet<IntVec3>(cells);

        float maxDistSq = 0f;
        for (int i = 0; i < cells.Count; i++)
        {
            float d = cells[i].DistanceToSquared(center);
            if (d > maxDistSq)
                maxDistSq = d;
        }

        // Phase 1: light impact damage & dust puffs while roofs are still read.
        for (int i = 0; i < cells.Count; i++)
        {
            IntVec3 cell = cells[i];
            RoofDef roofDef = map.roofGrid.RoofAt(cell);
            if (roofDef == null)
                continue;

            ApplyCellImpact(map, cell, struckSet, struckPawns);
            FleckMaker.ThrowDustPuff(cell.ToVector3Shifted() + Gen.RandomHorizontalVector(0.5f), map, 1.8f);
        }

        // Phase 2: remove roofs, leave light debris filth, and deposit extreme snow mound.
        MapComponent_DeepSnow deepSnow = map.GetComponent<MapComponent_DeepSnow>();
        for (int i = 0; i < cells.Count; i++)
        {
            IntVec3 cell = cells[i];
            RoofDef roofDef = map.roofGrid.RoofAt(cell);
            if (roofDef == null)
                continue;

            if (roofDef.filthLeaving != null && Rand.Chance(0.5f))
                FilthMaker.TryMakeFilth(cell, map, roofDef.filthLeaving);

            map.roofGrid.SetRoof(cell, null);
            DepositExtremeSnow(map, deepSnow, cell, center, cellSet, maxDistSq);
        }

        // Record CollapseDodged tales for nearby unharmed pawns.
        CellRect nearby = CellRect.CenteredOn(center, 3);
        IReadOnlyList<Pawn> allPawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn pawn = allPawns[i];
            if (nearby.Contains(pawn.Position) && !struckSet.Contains(pawn))
                TaleRecorder.RecordTale(TaleDefOf.CollapseDodged, pawn);
        }

        SoundDefOf.Roof_Collapse.PlayOneShot(new TargetInfo(center, map));
    }

    private static void ApplyCellImpact(Map map, IntVec3 cell, HashSet<Pawn> struckSet, List<Pawn> struckPawns)
    {
        List<Thing> things = cell.GetThingList(map);
        for (int i = things.Count - 1; i >= 0; i--)
        {
            Thing thing = things[i];
            if (thing == null || thing.Destroyed)
                continue;

            if (thing is Pawn pawn)
            {
                if (!struckSet.Add(pawn))
                    continue;

                struckPawns.Add(pawn);
                var battleLog = new BattleLogEntry_DamageTaken(pawn, RulePackDefOf.DamageEvent_Ceiling);
                Find.BattleLog.Add(battleLog);

                var dinfo = new DamageInfo(
                    DamageDefOf.Crush,
                    PawnDamageRange.RandomInRange,
                    armorPenetration: 0f,
                    angle: -1f,
                    instigator: null,
                    hitPart: null,
                    weapon: null,
                    category: DamageInfo.SourceCategory.Collapse);
                dinfo.SetBodyRegion(BodyPartHeight.Top, BodyPartDepth.Outside);
                pawn.TakeDamage(dinfo).AssociateWithLog(battleLog);

                if (!pawn.Dead)
                    pawn.stances?.stunner?.StunFor(PawnStunTicksRange.RandomInRange, null, addBattleLog: false, showMote: true);
            }
            else if (thing is Building building)
            {
                if (!building.def.destroyable || !building.def.useHitPoints || building.def.holdsRoof)
                    continue;

                float mult = building.def.building?.roofCollapseDamageMultiplier ?? 1f;
                int rawDmg = Mathf.RoundToInt(BuildingDamageRange.RandomInRange * mult);
                int maxAllowed = Mathf.Max(1, Mathf.FloorToInt(building.MaxHitPoints * BuildingMaxDamageFraction));
                int finalDmg = Mathf.Min(rawDmg, maxAllowed);
                if (finalDmg <= 0)
                    continue;

                // Never one-shot a healthy/moderately damaged building from a snow roof breach.
                if (building.HitPoints > finalDmg)
                {
                    var dinfo = new DamageInfo(
                        DamageDefOf.Crush,
                        finalDmg,
                        armorPenetration: 0f,
                        angle: -1f,
                        instigator: null,
                        hitPart: null,
                        weapon: null,
                        category: DamageInfo.SourceCategory.Collapse);
                    building.TakeDamage(dinfo);
                }
            }
            else if (thing.def.category == ThingCategory.Plant && thing.def.destroyable && thing.def.useHitPoints)
            {
                var dinfo = new DamageInfo(
                    DamageDefOf.Crush,
                    PlantDamageRange.RandomInRange,
                    armorPenetration: 0f,
                    angle: -1f,
                    instigator: null,
                    hitPart: null,
                    weapon: null,
                    category: DamageInfo.SourceCategory.Collapse);
                thing.TakeDamage(dinfo);
            }
            // Stored items are intentionally spared to avoid silent item destruction without pre-collapse warning.
        }
    }

    private static void DepositExtremeSnow(
        Map map,
        MapComponent_DeepSnow deepSnow,
        IntVec3 cell,
        IntVec3 center,
        HashSet<IntVec3> cellSet,
        float maxDistSq)
    {
        if (!DeepSnowUtility.CanCellHoldSnow(map, cell))
            return;

        bool isCenter = IsInteriorOrCoreCell(cell, center, cellSet, maxDistSq);
        float extraDepth = isCenter
            ? Rand.Range(CenterExtraSnowMin, CenterExtraSnowMax)
            : Rand.Range(EdgeExtraSnowMin, EdgeExtraSnowMax);

        // Must fill vanilla snow to 100% BEFORE setting extraDepth (SnowGrid_SetDepth_Patch clears extra snow if < 0.999).
        map.snowGrid.SetDepth(cell, 1f);
        if (deepSnow != null)
        {
            float existing = deepSnow.GetExtraDepth(cell);
            deepSnow.SetExtraDepth(cell, Mathf.Max(existing, extraDepth));
        }
    }

    private static bool IsInteriorOrCoreCell(IntVec3 cell, IntVec3 center, HashSet<IntVec3> cellSet, float maxDistSq)
    {
        if (cell == center)
            return true;

        bool surrounded = true;
        for (int i = 0; i < 4; i++)
        {
            if (!cellSet.Contains(cell + GenAdj.CardinalDirections[i]))
            {
                surrounded = false;
                break;
            }
        }

        if (surrounded)
            return true;

        return maxDistSq > 0.01f && cell.DistanceToSquared(center) <= maxDistSq * 0.35f;
    }

    private static void SendCollapseLetter(Map map, IntVec3 center, int tileCount, List<Pawn> struckPawns)
    {
        if (Find.LetterStack == null)
            return;

        string text;
        if (struckPawns != null && struckPawns.Count > 0)
        {
            var names = new List<string>(struckPawns.Count);
            for (int i = 0; i < struckPawns.Count; i++)
                names.Add(struckPawns[i].LabelShortCap);
            text = "LastAutumn_WhiteoutRoofCollapseTextWithPawns".Translate(tileCount, string.Join(", ", names));
        }
        else
        {
            text = "LastAutumn_WhiteoutRoofCollapseText".Translate(tileCount);
        }

        Find.LetterStack.ReceiveLetter(
            "LastAutumn_WhiteoutRoofCollapseLabel".Translate(),
            text,
            LetterDefOf.NegativeEvent,
            new LookTargets(center, map));
    }
}
