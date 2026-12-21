using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace LastAutumn;

// ============================================================================
// Chapter 5 · R-E2: Rebel Suicide Bomber (自爆步兵特殊袭击方式)
// ============================================================================

internal static class RebelSuicideBomberTuning
{
    // Locked R-E0 / R-E2 / TBD-3.11 / TBD-3.12 / TBD-3.13 point costs, limits & spacing.
    internal const int BomberPointCost = 150;
    internal const int BomberMaxBudgetSharePercent = 15;
    internal const int MaxBombersPerWave = 15;
    internal const int RegularRebelPointCost = 75;
    internal const int EliteRebelPointCost = 110;
    internal const int MinMainForceBudget = 75;

    internal const float MinDistanceFromMainForce = 20f;
    internal const int MinDistanceFromMainForceSquared = 400; // 20^2
    internal const float MinDistanceBetweenBombers = 12f;
    internal const int MinDistanceBetweenBombersSquared = 144; // 12^2
    internal const int MainForceSpawnRadius = 6;

    // Locked R-E2 detonation parameters.
    internal const float BlastRadius = 3.9f;
    internal const int BlastDamageAmount = 140;
    internal const float BlastArmorPenetration = 0.45f;
    internal const float BlastFireChance = 0.35f;

    // Trigger 1: active proximity / low-HP trigger & 0.4s beep warning.
    internal const int ProximityCheckIntervalTicks = 10;
    internal const float ProximityTriggerRange = 1.5f;
    internal const float LowHealthFractionThreshold = 0.35f;
    internal const float LowHealthEnemyRange = 3.0f;
    internal const int FuseWarningTicks = 24; // 0.4s at 60 TPS
    internal const int FuseBeepIntervalTicks = 8;

    // §2.3 environment & combat adaptation constants.
    internal const int WarmthDurationTicks = 12 * GenDate.TicksPerHour;
    internal const float PervitinInitialSeverity = 1.0f; // Stage 2 (intense >= 0.505), lasts ~12h in stage 2
    internal const float SuicideBomberHowlingWindMovingFactor = 0.80f;

    // Main-force rebel infantry elite ratio tuning placeholders.
    internal const int EliteEnableMainBudget = 700;
    internal const float EliteBudgetShare = 0.36f;

    // Debug one-click fallback floor when testing on an early low-wealth map (<1000 pts).
    internal const int DebugOneClickMinTestPoints = 3000;

    internal static int GetUnitPointCost(PawnKindDef kind)
    {
        if (kind == null)
            return RegularRebelPointCost;
        if (kind == LastAutumnDefs.LastAutumn_RebelSuicideBomber)
            return BomberPointCost;
        int power = Mathf.RoundToInt(kind.combatPower);
        return power > 0 ? power : RegularRebelPointCost;
    }

    internal static bool IsEligibleMainForceKind(PawnKindDef kind)
    {
        if (kind == null)
            return false;
        if (kind == LastAutumnDefs.LastAutumn_RebelSuicideBomber ||
            kind == LastAutumnDefs.LastAutumn_BlizzardSniper ||
            QuestOnlyPawnKind.IsExcluded(kind))
        {
            return false;
        }
        return kind == LastAutumnDefs.RatkinRebel || kind == LastAutumnDefs.RatkinRebelElite;
    }

    /// <summary>
    /// Locked TBD-3.13 quota formula:
    /// N_planned = min(15, floor(P * 15 / (100 * 150))) = min(15, P / 1000).
    /// Returns 0 when disabled or P &lt; 1000 (no forced floor).
    /// </summary>
    internal static int ComputePlannedBomberCount(int wavePoints, bool allowSuicideBombers)
    {
        if (!allowSuicideBombers || wavePoints <= 0)
            return 0;

        int byBudget = (wavePoints * BomberMaxBudgetSharePercent) / (100 * BomberPointCost);
        return Mathf.Clamp(byBudget, 0, MaxBombersPerWave);
    }

    /// <summary>
    /// Drafts the regular rebel main force strictly from RatkinRebel (75) and RatkinRebelElite (110)
    /// within <paramref name="mainForceBudget"/>, excluding all special units per R-E0.
    /// </summary>
    internal static List<PawnKindDef> DraftMainForce(int mainForceBudget, out int spent)
    {
        var list = new List<PawnKindDef>();
        spent = 0;
        if (mainForceBudget < MinMainForceBudget)
            return list;

        PawnKindDef regular = LastAutumnDefs.RatkinRebel;
        PawnKindDef elite = LastAutumnDefs.RatkinRebelElite;
        if (!IsEligibleMainForceKind(regular))
            return list;

        int regularCost = GetUnitPointCost(regular);
        int eliteCost = IsEligibleMainForceKind(elite) ? GetUnitPointCost(elite) : 0;
        int remaining = mainForceBudget;

        if (eliteCost > 0 && mainForceBudget >= EliteEnableMainBudget)
        {
            int eliteBudget = Mathf.FloorToInt(mainForceBudget * EliteBudgetShare);
            int eliteRemaining = Math.Min(eliteBudget, remaining);
            int safety = 0;
            while (eliteRemaining >= eliteCost && remaining >= eliteCost && safety++ < 256)
            {
                list.Add(elite);
                eliteRemaining -= eliteCost;
                remaining -= eliteCost;
                spent += eliteCost;
            }
        }

        int regularSafety = 0;
        while (remaining >= regularCost && regularSafety++ < 512)
        {
            list.Add(regular);
            remaining -= regularCost;
            spent += regularCost;
        }

        // If leftover points can upgrade a regular rebel into an elite rebel, do so without exceeding budget.
        int upgradeDelta = eliteCost - regularCost;
        if (eliteCost > 0 && upgradeDelta > 0 && remaining >= upgradeDelta && mainForceBudget >= EliteEnableMainBudget)
        {
            for (int i = list.Count - 1; i >= 0 && remaining >= upgradeDelta; i--)
            {
                if (list[i] != regular)
                    continue;
                list[i] = elite;
                remaining -= upgradeDelta;
                spent += upgradeDelta;
            }
        }

        return list;
    }

    /// <summary>
    /// Plans the main force entry region first, then reserves up to <paramref name="plannedBomberCount"/>
    /// mutually dispersed edge entry cells strictly obeying:
    /// - dist(bomberEntry, every reserved main spawn cell) &gt;= 20
    /// - dist(bomberEntryA, bomberEntryB) &gt;= 12
    /// Never shrinks spacing and never falls back to the main entry or another bomber's entry.
    /// </summary>
    internal static bool TryPlanEntries(
        Map map,
        int plannedBomberCount,
        out List<IntVec3> mainEntryAnchors,
        out List<IntVec3> reservedMainSpawnCells,
        out List<IntVec3> bomberEntryCells)
    {
        mainEntryAnchors = new List<IntVec3>();
        reservedMainSpawnCells = new List<IntVec3>();
        bomberEntryCells = new List<IntVec3>();

        if (map == null)
            return false;

        if (!TryFindMainEntryCell(map, out IntVec3 mainAnchor))
            return false;

        mainEntryAnchors.Add(mainAnchor);
        CollectReservedMainSpawnCells(map, mainEntryAnchors, reservedMainSpawnCells);
        if (reservedMainSpawnCells.Count == 0)
            reservedMainSpawnCells.Add(mainAnchor);

        if (plannedBomberCount <= 0)
            return true;

        IntVec3 baseFocus = ResolveBaseFocusCell(map);
        List<IntVec3> candidates = CollectValidBomberEdgeCandidates(map, baseFocus, reservedMainSpawnCells);
        if (candidates.Count == 0)
            return true;

        var edgeCounts = new int[4]; // 0=North, 1=East, 2=South, 3=West
        for (int i = 0; i < mainEntryAnchors.Count; i++)
            edgeCounts[GetMapEdgeBucket(map, mainEntryAnchors[i])]++;

        var referenceAngles = new List<float>(plannedBomberCount + mainEntryAnchors.Count);
        for (int i = 0; i < mainEntryAnchors.Count; i++)
            referenceAngles.Add(AngleAroundFocus(baseFocus, mainEntryAnchors[i]));

        var pool = new List<IntVec3>(candidates);
        for (int slot = 0; slot < plannedBomberCount && pool.Count > 0; slot++)
        {
            IntVec3 bestCell = IntVec3.Invalid;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < pool.Count; i++)
            {
                IntVec3 c = pool[i];
                int edge = GetMapEdgeBucket(map, c);
                float angle = AngleAroundFocus(baseFocus, c);

                float minAngleDiff = 180f;
                for (int a = 0; a < referenceAngles.Count; a++)
                {
                    float diff = Mathf.Abs(Mathf.DeltaAngle(angle, referenceAngles[a]));
                    if (diff < minAngleDiff)
                        minAngleDiff = diff;
                }

                float minBomberDist = 999f;
                for (int b = 0; b < bomberEntryCells.Count; b++)
                {
                    float d = c.DistanceTo(bomberEntryCells[b]);
                    if (d < minBomberDist)
                        minBomberDist = d;
                }
                if (bomberEntryCells.Count == 0)
                    minBomberDist = c.DistanceTo(mainAnchor);

                // Strongly prefer unoccupied / less-used map edges and wide angular + spatial separation.
                float edgePenalty = edgeCounts[edge] * 42f;
                float score = (minAngleDiff * 1.4f) + Mathf.Min(minBomberDist, 80f) * 0.65f - edgePenalty + Rand.Range(0f, 3.5f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestCell = c;
                }
            }

            if (!bestCell.IsValid)
                break;

            bomberEntryCells.Add(bestCell);
            edgeCounts[GetMapEdgeBucket(map, bestCell)]++;
            referenceAngles.Add(AngleAroundFocus(baseFocus, bestCell));

            // Strictly enforce >= 12 cells between any two solo bomber entries.
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                if (pool[i].DistanceToSquared(bestCell) < MinDistanceBetweenBombersSquared)
                    pool.RemoveAt(i);
            }
        }

        return true;
    }

    internal static IntVec3 ResolveBaseFocusCell(Map map)
    {
        if (map == null)
            return IntVec3.Invalid;

        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower != null && tower.Spawned && tower.Map == map)
            return tower.Position;

        if (LastAutumnDefs.LastAutumn_EnergyTower != null)
        {
            List<Building> towers = map.listerBuildings.AllBuildingsColonistOfDef(LastAutumnDefs.LastAutumn_EnergyTower);
            if (!towers.NullOrEmpty())
                return towers[0].Position;
        }

        return map.Center;
    }

    private static bool TryFindMainEntryCell(Map map, out IntVec3 entryCell)
    {
        if (RCellFinder.TryFindRandomPawnEntryCell(out entryCell, map, CellFinder.EdgeRoadChance_Hostile))
            return true;

        return CellFinder.TryFindRandomEdgeCellWith(
            c => IsWalkableEdgeEntryCell(map, c),
            map,
            CellFinder.EdgeRoadChance_Hostile,
            out entryCell);
    }

    private static void CollectReservedMainSpawnCells(Map map, List<IntVec3> anchors, List<IntVec3> output)
    {
        output.Clear();
        var seen = new HashSet<IntVec3>();
        for (int a = 0; a < anchors.Count; a++)
        {
            IntVec3 anchor = anchors[a];
            foreach (IntVec3 c in GenRadial.RadialCellsAround(anchor, MainForceSpawnRadius, useCenter: true))
            {
                if (!c.InBounds(map) || !seen.Add(c))
                    continue;
                if (!c.Standable(map) || c.Fogged(map))
                    continue;
                if (!map.reachability.CanReach(anchor, c, PathEndMode.OnCell, TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly)))
                    continue;
                output.Add(c);
            }
        }
    }

    private static List<IntVec3> CollectValidBomberEdgeCandidates(
        Map map,
        IntVec3 baseFocus,
        List<IntVec3> reservedMainSpawnCells)
    {
        var result = new List<IntVec3>();
        IntVec3 probeDest = ResolveBreachProbeCell(map, baseFocus);
        TraverseParms breachTraverse = TraverseParms.For(TraverseMode.PassAllDestroyableThings, Danger.Deadly);

        int maxX = map.Size.x - 1;
        int maxZ = map.Size.z - 1;

        void Consider(IntVec3 c)
        {
            if (!IsWalkableEdgeEntryCell(map, c))
                return;

            for (int i = 0; i < reservedMainSpawnCells.Count; i++)
            {
                if (c.DistanceToSquared(reservedMainSpawnCells[i]) < MinDistanceFromMainForceSquared)
                    return;
            }

            if (probeDest.IsValid && !map.reachability.CanReach(c, probeDest, PathEndMode.OnCell, breachTraverse))
                return;

            result.Add(c);
        }

        for (int x = 0; x <= maxX; x++)
        {
            Consider(new IntVec3(x, 0, 0));
            Consider(new IntVec3(x, 0, maxZ));
        }

        for (int z = 1; z < maxZ; z++)
        {
            Consider(new IntVec3(0, 0, z));
            Consider(new IntVec3(maxX, 0, z));
        }

        return result;
    }

    private static bool IsWalkableEdgeEntryCell(Map map, IntVec3 c)
    {
        if (!c.InBounds(map) || !c.Standable(map) || c.Fogged(map))
            return false;

        if (!map.TileInfo.AllowRoofedEdgeWalkIn && map.roofGrid.Roofed(c))
            return false;

        return true;
    }

    private static IntVec3 ResolveBreachProbeCell(Map map, IntVec3 baseFocus)
    {
        if (baseFocus.IsValid && baseFocus.InBounds(map))
        {
            if (baseFocus.Standable(map))
                return baseFocus;

            foreach (IntVec3 c in GenRadial.RadialCellsAround(baseFocus, 6f, useCenter: false))
            {
                if (c.InBounds(map) && c.Standable(map))
                    return c;
            }
        }

        List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
        if (!colonists.NullOrEmpty())
            return colonists[0].Position;

        return IntVec3.Invalid;
    }

    private static int GetMapEdgeBucket(Map map, IntVec3 c)
    {
        int distSouth = c.z;
        int distNorth = (map.Size.z - 1) - c.z;
        int distWest = c.x;
        int distEast = (map.Size.x - 1) - c.x;

        int min = Math.Min(Math.Min(distNorth, distSouth), Math.Min(distEast, distWest));
        if (min == distNorth)
            return 0;
        if (min == distEast)
            return 1;
        if (min == distSouth)
            return 2;
        return 3;
    }

    private static float AngleAroundFocus(IntVec3 focus, IntVec3 cell)
    {
        Vector3 delta = (cell - focus).ToVector3();
        return delta.AngleFlat();
    }
}

// ============================================================================
// Four-Point Idempotent Detonation Architecture (Comp + Hediff + Harmony Hooks)
// ============================================================================

public sealed class CompProperties_RebelSuicideCharge : CompProperties
{
    public CompProperties_RebelSuicideCharge()
    {
        compClass = typeof(CompRebelSuicideCharge);
    }
}

public sealed class CompRebelSuicideCharge : ThingComp
{
    private bool hasDetonated;

    public bool HasDetonated => hasDetonated;

    internal void MarkDetonated()
    {
        hasDetonated = true;
    }

    public bool TryDetonateOnce(Map map, IntVec3 pos, Pawn wearerOverride = null, string reason = null)
    {
        Pawn pawn = wearerOverride ?? (parent as Apparel)?.Wearer;
        return RebelSuicideDetonationUtility.TryDetonateOnce(
            pawn,
            this,
            hediff: null,
            map: map,
            pos: pos,
            reason: reason);
    }

    public override void Notify_Unequipped(Pawn pawn)
    {
        base.Notify_Unequipped(pawn);
        if (hasDetonated)
            return;

        // Trigger Point 4: unequipping an armed suicide vest immediately detonates.
        Map map = pawn?.MapHeld ?? parent?.MapHeld;
        IntVec3 pos = pawn != null && pawn.PositionHeld.IsValid
            ? pawn.PositionHeld
            : (parent != null ? parent.PositionHeld : IntVec3.Invalid);
        TryDetonateOnce(map, pos, wearerOverride: pawn, reason: "Unequipped");
    }

    public override void PostDestroy(DestroyMode mode, Map previousMap)
    {
        base.PostDestroy(mode, previousMap);
        if (hasDetonated)
            return;

        if (mode is DestroyMode.KillFinalize or DestroyMode.Vanish &&
            Current.ProgramState == ProgramState.Playing &&
            Scribe.mode == LoadSaveMode.Inactive &&
            !RebelSuicideBomberDetonationPatches.IsExitingMapNormally)
        {
            Pawn wearer = (parent as Apparel)?.Wearer;
            if (wearer != null && wearer.kindDef == LastAutumnDefs.LastAutumn_RebelSuicideBomber)
            {
                Map map = previousMap ?? wearer.MapHeld;
                IntVec3 pos = wearer.PositionHeld.IsValid ? wearer.PositionHeld : parent.PositionHeld;
                TryDetonateOnce(map, pos, wearerOverride: wearer, reason: $"VestDestroyed:{mode}");
            }
        }
    }

    public override string CompInspectStringExtra()
    {
        if (hasDetonated)
            return "LastAutumn_SuicideVestSpentInspect".Translate();
        return "LastAutumn_SuicideVestArmedInspect".Translate(RebelSuicideBomberTuning.BlastRadius.ToString("F1"));
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref hasDetonated, "hasDetonated", false);
    }
}

public sealed class Hediff_RebelSuicideCharge : HediffWithComps
{
    private bool hasDetonated;
    private int fuseStartTick = -1;
    private int nextBeepTick = -1;

    public bool HasDetonated => hasDetonated;
    public bool IsFusePrimed => fuseStartTick >= 0 && !hasDetonated;

    public float FuseProgress01
    {
        get
        {
            if (!IsFusePrimed)
                return 0f;
            int elapsed = Math.Max(0, Find.TickManager.TicksGame - fuseStartTick);
            return Mathf.Clamp01((float)elapsed / RebelSuicideBomberTuning.FuseWarningTicks);
        }
    }

    internal void MarkDetonated()
    {
        hasDetonated = true;
        fuseStartTick = -1;
        nextBeepTick = -1;
    }

    public bool TryDetonateOnce(Map map, IntVec3 pos, string reason = null)
    {
        return RebelSuicideDetonationUtility.TryDetonateOnce(
            pawn,
            vestComp: null,
            hediff: this,
            map: map,
            pos: pos,
            reason: reason);
    }

    public override void Tick()
    {
        base.Tick();
        if (hasDetonated || pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null)
            return;

        int now = Find.TickManager.TicksGame;

        // If 0.4s fuse warning is already primed, tick beep warnings and detonate at expiry.
        if (fuseStartTick >= 0)
        {
            if (now >= fuseStartTick + RebelSuicideBomberTuning.FuseWarningTicks)
            {
                TryDetonateOnce(pawn.Map, pawn.Position, reason: "ProximityFuseExpired");
                return;
            }

            if (now >= nextBeepTick)
            {
                PlayFuseBeep(pawn);
                nextBeepTick = now + RebelSuicideBomberTuning.FuseBeepIntervalTicks;
            }
            return;
        }

        // Trigger Point 1: check every 10 ticks for close targets or critical low HP near enemies.
        if ((now + pawn.thingIDNumber) % RebelSuicideBomberTuning.ProximityCheckIntervalTicks != 0)
            return;

        if (ShouldStartProximityFuse(pawn))
            StartFuseWarning(now);
    }

    public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
    {
        base.Notify_PawnDied(dinfo, culprit);
        if (hasDetonated || pawn == null)
            return;

        // Trigger Point 3: death must always detonate.
        Map map = pawn.MapHeld ?? pawn.Corpse?.MapHeld;
        IntVec3 pos = pawn.PositionHeld.IsValid ? pawn.PositionHeld : (pawn.Corpse?.PositionHeld ?? IntVec3.Invalid);
        TryDetonateOnce(map, pos, reason: "HediffNotifyPawnDied");
    }

    private void StartFuseWarning(int now)
    {
        if (fuseStartTick >= 0 || hasDetonated)
            return;

        fuseStartTick = now;
        nextBeepTick = now + RebelSuicideBomberTuning.FuseBeepIntervalTicks;
        PlayFuseBeep(pawn, initial: true);

        if (pawn != null && pawn.Spawned && pawn.Map != null)
        {
            MoteMaker.ThrowText(
                pawn.DrawPos + new Vector3(0f, 0f, 0.5f),
                pawn.Map,
                "LastAutumn_SuicideBomberFuseMote".Translate(),
                new Color(1f, 0.25f, 0.18f),
                0.7f);
            FleckMaker.ThrowMicroSparks(pawn.DrawPos, pawn.Map);
        }
    }

    private static void PlayFuseBeep(Pawn pawn, bool initial = false)
    {
        if (pawn == null || !pawn.Spawned || pawn.Map == null)
            return;

        SoundDef sound = initial ? SoundDefOf.TrapSpring : SoundDefOf.Tick_High;
        sound?.PlayOneShot(new TargetInfo(pawn.Position, pawn.Map));
    }

    internal static bool ShouldStartProximityFuse(Pawn pawn)
    {
        if (pawn == null || !pawn.Spawned || pawn.Map == null || pawn.Dead || pawn.Downed)
            return false;

        Map map = pawn.Map;
        IntVec3 pos = pawn.Position;

        // 1A. Current solo breach path wall ONLY (never detonate on unrelated walls per TBD-3.12 / EC-15).
        Thing breachWall = RebelSuicideBreachUtility.GetCurrentBreachTarget(pawn);
        if (breachWall != null && !breachWall.Destroyed && breachWall.Spawned && breachWall.Map == map)
        {
            if (DistanceToThing(pos, breachWall) <= RebelSuicideBomberTuning.ProximityTriggerRange)
                return true;
        }

        // 1B. Check within 1.5f for hostile pawns, player turrets, or the Energy Tower.
        if (HasHostileTargetWithin(pawn, map, pos, RebelSuicideBomberTuning.ProximityTriggerRange, includeBreachTarget: false))
            return true;

        // 1C. Health < 35% and hostile target within 3 cells.
        float summaryHealth = pawn.health?.summaryHealth?.SummaryHealthPercent ?? 1f;
        if (summaryHealth < RebelSuicideBomberTuning.LowHealthFractionThreshold)
        {
            if (breachWall != null && !breachWall.Destroyed && breachWall.Spawned && breachWall.Map == map &&
                DistanceToThing(pos, breachWall) <= RebelSuicideBomberTuning.LowHealthEnemyRange)
            {
                return true;
            }

            if (HasHostileTargetWithin(pawn, map, pos, RebelSuicideBomberTuning.LowHealthEnemyRange, includeBreachTarget: false))
                return true;
        }

        return false;
    }

    internal static bool HasHostileTargetWithin(Pawn bomber, Map map, IntVec3 pos, float radius, bool includeBreachTarget)
    {
        int maxCells = GenRadial.NumCellsInRadius(radius + 0.5f);
        for (int i = 0; i < maxCells; i++)
        {
            IntVec3 cell = pos + GenRadial.RadialPattern[i];
            if (!cell.InBounds(map))
                continue;

            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            for (int t = 0; t < things.Count; t++)
            {
                Thing thing = things[t];
                if (thing == bomber || thing.Destroyed)
                    continue;

                if (thing is Pawn other)
                {
                    if (IsValidDetonationPawnTarget(bomber, other) &&
                        pos.DistanceTo(other.Position) <= radius)
                    {
                        return true;
                    }
                }
                else if (thing is Building building)
                {
                    if (IsValidDetonationBuildingTarget(bomber, building, includeBreachTarget) &&
                        DistanceToThing(pos, building) <= radius)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    internal static bool IsValidDetonationPawnTarget(Pawn bomber, Pawn other)
    {
        if (other == null || other == bomber || other.Dead || other.Downed || !other.Spawned)
            return false;

        if (!other.HostileTo(bomber))
            return false;

        // Ignore passive non-combatant farm animals unless they are actively a combat threat.
        return other.RaceProps.Humanlike || other.RaceProps.IsMechanoid || !other.ThreatDisabled(bomber);
    }

    internal static bool IsValidDetonationBuildingTarget(Pawn bomber, Building building, bool includeBreachTarget)
    {
        if (building == null || building.Destroyed || !building.Spawned)
            return false;

        if (building.def == LastAutumnDefs.LastAutumn_EnergyTower || building is Building_EnergyTower)
            return true;

        if (building is Building_Turret && building.Faction != null && bomber.Faction != null && building.Faction.HostileTo(bomber.Faction))
            return true;

        if (includeBreachTarget && building == RebelSuicideBreachUtility.GetCurrentBreachTarget(bomber))
            return true;

        return false;
    }

    internal static float DistanceToThing(IntVec3 from, Thing thing)
    {
        if (thing == null)
            return float.MaxValue;
        CellRect rect = thing.OccupiedRect();
        IntVec3 closest = rect.ClosestCellTo(from);
        return from.DistanceTo(closest);
    }

    public override string TipStringExtra
    {
        get
        {
            if (hasDetonated)
                return "LastAutumn_SuicideHediffDetonatedTip".Translate();
            if (IsFusePrimed)
                return "LastAutumn_SuicideHediffPrimingTip".Translate();
            return "LastAutumn_SuicideHediffArmedTip".Translate(RebelSuicideBomberTuning.BlastRadius.ToString("F1"));
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref hasDetonated, "hasDetonated", false);
        Scribe_Values.Look(ref fuseStartTick, "fuseStartTick", -1);
        Scribe_Values.Look(ref nextBeepTick, "nextBeepTick", -1);
    }
}

internal static class RebelSuicideDetonationUtility
{
    internal static Hediff_RebelSuicideCharge GetChargeHediff(Pawn pawn)
    {
        if (pawn?.health?.hediffSet == null || LastAutumnDefs.LastAutumn_RebelSuicideCharge == null)
            return null;

        return pawn.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_RebelSuicideCharge) as Hediff_RebelSuicideCharge;
    }

    internal static CompRebelSuicideCharge GetVestComp(Pawn pawn, out Apparel vestApparel)
    {
        vestApparel = null;
        if (pawn?.apparel?.WornApparel == null || LastAutumnDefs.Apparel_RebelSuicideVest == null)
            return null;

        List<Apparel> worn = pawn.apparel.WornApparel;
        for (int i = 0; i < worn.Count; i++)
        {
            if (worn[i]?.def == LastAutumnDefs.Apparel_RebelSuicideVest)
            {
                vestApparel = worn[i];
                return vestApparel.GetComp<CompRebelSuicideCharge>();
            }
        }
        return null;
    }

    internal static bool IsArmedSuicideBomber(Pawn pawn)
    {
        if (pawn == null)
            return false;

        Hediff_RebelSuicideCharge hediff = GetChargeHediff(pawn);
        if (hediff != null && !hediff.HasDetonated)
            return true;

        CompRebelSuicideCharge vestComp = GetVestComp(pawn, out _);
        return vestComp != null && !vestComp.HasDetonated;
    }

    internal static bool TryDetonateForPawn(Pawn pawn, Map mapOverride = null, IntVec3? posOverride = null, string reason = null)
    {
        if (pawn == null)
            return false;

        Hediff_RebelSuicideCharge hediff = GetChargeHediff(pawn);
        CompRebelSuicideCharge vestComp = GetVestComp(pawn, out _);
        if (hediff == null && vestComp == null)
            return false;

        Map map = mapOverride ?? pawn.MapHeld ?? pawn.Corpse?.MapHeld;
        IntVec3 pos = posOverride ?? (pawn.PositionHeld.IsValid ? pawn.PositionHeld : (pawn.Corpse?.PositionHeld ?? IntVec3.Invalid));
        return TryDetonateOnce(pawn, vestComp, hediff, map, pos, reason);
    }

    /// <summary>
    /// Single idempotent detonation entry shared by Hediff_RebelSuicideCharge and CompRebelSuicideCharge.
    /// Synchronizes the persisted hasDetonated lock across both before spawning the blast or killing the bomber,
    /// guaranteeing 100% single detonation across proximity, downed, death, unequip, and abnormal vanish.
    /// </summary>
    internal static bool TryDetonateOnce(
        Pawn pawn,
        CompRebelSuicideCharge vestComp,
        Hediff_RebelSuicideCharge hediff,
        Map map,
        IntVec3 pos,
        string reason)
    {
        Apparel vestApparel = vestComp?.parent as Apparel;
        if (hediff == null && pawn != null)
            hediff = GetChargeHediff(pawn);
        if (vestComp == null && pawn != null)
            vestComp = GetVestComp(pawn, out vestApparel);

        if ((hediff != null && hediff.HasDetonated) || (vestComp != null && vestComp.HasDetonated))
            return false;

        // Resolve map and position fallbacks.
        if (map == null)
            map = pawn?.MapHeld ?? pawn?.Corpse?.MapHeld ?? vestApparel?.MapHeld;
        if (!pos.IsValid)
        {
            if (pawn != null && pawn.PositionHeld.IsValid)
                pos = pawn.PositionHeld;
            else if (pawn?.Corpse != null && pawn.Corpse.PositionHeld.IsValid)
                pos = pawn.Corpse.PositionHeld;
            else if (vestApparel != null && vestApparel.PositionHeld.IsValid)
                pos = vestApparel.PositionHeld;
        }

        if (map == null || !pos.IsValid || !pos.InBounds(map))
            return false;

        // Lock BOTH sides immediately before any side-effects to make re-entrant hooks strictly no-ops.
        hediff?.MarkDetonated();
        vestComp?.MarkDetonated();

        DamageDef damageDef = LastAutumnDefs.LastAutumn_RebelSuicideBomb ?? DamageDefOf.Bomb;
        GenExplosion.DoExplosion(
            center: pos,
            map: map,
            radius: RebelSuicideBomberTuning.BlastRadius,
            damType: damageDef,
            instigator: pawn,
            damAmount: RebelSuicideBomberTuning.BlastDamageAmount,
            armorPenetration: RebelSuicideBomberTuning.BlastArmorPenetration,
            explosionSound: null,
            chanceToStartFire: RebelSuicideBomberTuning.BlastFireChance,
            damageFalloff: true,
            screenShakeFactor: 1.35f,
            preExplosionSpawnSingleThingDef: ThingDefOf.Filth_BlastMark);

        // Destroy spent vest so corpses cannot be looted for spent suicide vests.
        if (vestApparel != null && !vestApparel.Destroyed)
        {
            if (pawn?.apparel != null && pawn.apparel.WornApparel.Contains(vestApparel))
                pawn.apparel.Remove(vestApparel);
            vestApparel.Destroy(DestroyMode.Vanish);
        }

        // Spec requirement: guarantee no survivor if explosion propagation hasn't killed the bomber yet.
        if (pawn != null && !pawn.Dead && !pawn.Destroyed && !(pawn.health?.isBeingKilled ?? false))
        {
            pawn.Kill(new DamageInfo(damageDef, 9999f, 999f, -1f, pawn));
        }

        Log.Message($"[Last Autumn][Suicide Bomber] Detonated at {pos} on map {map.Index} (pawn={pawn?.LabelShort ?? "none"}, reason={reason ?? "unknown"}).");
        return true;
    }
}

// ============================================================================
// Harmony Patches: EC-04 Four-Point Detonation Guarantees + Vest Lock Guard
// ============================================================================

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class RebelSuicideBomberDetonationPatches
{
    private static int normalExitMapDepth;

    internal static bool IsExitingMapNormally => normalExitMapDepth > 0;

    static RebelSuicideBomberDetonationPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RebelSuicideBomberDetonationPatches)).Patch();
    }

    // Track normal Pawn.ExitMap so DeSpawn(DestroyMode.Vanish) inside normal map exit does not detonate.
    [HarmonyPrefix, HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static void BeforeExitMap()
    {
        normalExitMapDepth++;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static void AfterExitMap()
    {
        if (normalExitMapDepth > 0)
            normalExitMapDepth--;
    }

    // Trigger Point 2: Any downed pathway (pain, blood loss, hypothermia, anesthesia, EMP, shock lance, etc.) must detonate.
    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
    private static void OnPawnDowned(Pawn ___pawn)
    {
        if (___pawn == null || Current.ProgramState != ProgramState.Playing)
            return;

        if (RebelSuicideDetonationUtility.IsArmedSuicideBomber(___pawn))
            RebelSuicideDetonationUtility.TryDetonateForPawn(___pawn, reason: "MakeDowned");
    }

    // Trigger Point 3: Instant kill / headshot / torso destruction skipping MakeDowned must detonate.
    private struct KillSnapshot
    {
        public Map Map;
        public IntVec3 Pos;
        public bool WasArmed;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void BeforePawnKill(Pawn __instance, out KillSnapshot __state)
    {
        __state = default;
        if (__instance == null || Current.ProgramState != ProgramState.Playing)
            return;

        if (RebelSuicideDetonationUtility.IsArmedSuicideBomber(__instance))
        {
            __state = new KillSnapshot
            {
                Map = __instance.MapHeld,
                Pos = __instance.PositionHeld,
                WasArmed = true
            };
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void AfterPawnKill(Pawn __instance, KillSnapshot __state)
    {
        if (!__state.WasArmed || __instance == null)
            return;

        RebelSuicideDetonationUtility.TryDetonateForPawn(__instance, __state.Map, __state.Pos, reason: "PawnKill");
    }

    // Trigger Point 4: Abnormal DeSpawn (KillFinalize / Vanish outside normal ExitMap) must detonate before disappearing.
    [HarmonyPrefix, HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
    private static void BeforePawnDeSpawn(Pawn __instance, DestroyMode mode)
    {
        if (__instance == null ||
            Current.ProgramState != ProgramState.Playing ||
            Scribe.mode != LoadSaveMode.Inactive ||
            IsExitingMapNormally)
        {
            return;
        }

        if (mode != DestroyMode.KillFinalize && mode != DestroyMode.Vanish)
            return;

        Map map = __instance.Map;
        if (map == null || !Find.Maps.Contains(map))
            return;

        if (RebelSuicideDetonationUtility.IsArmedSuicideBomber(__instance))
            RebelSuicideDetonationUtility.TryDetonateForPawn(__instance, map, __instance.Position, reason: $"DeSpawn:{mode}");
    }

    // Prevent vanilla <50% HP apparel auto-unlock from unlocking an armed suicide vest while worn alive.
    [HarmonyPrefix, HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Unlock))]
    private static bool PreventArmedVestAutoUnlock(Pawn_ApparelTracker __instance, Apparel apparel)
    {
        if (apparel?.def != LastAutumnDefs.Apparel_RebelSuicideVest || __instance?.pawn == null)
            return true;

        Pawn wearer = __instance.pawn;
        if (wearer.Dead || !__instance.WornApparel.Contains(apparel))
            return true;

        CompRebelSuicideCharge comp = apparel.GetComp<CompRebelSuicideCharge>();
        if (comp != null && !comp.HasDetonated)
            return false;

        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    private static void AppendSuicideBomberInspectString(Pawn __instance, ref string __result)
    {
        if (__instance == null || __instance.Dead)
            return;

        Hediff_RebelSuicideCharge charge = RebelSuicideDetonationUtility.GetChargeHediff(__instance);
        if (charge == null || charge.HasDetonated)
            return;

        string line;
        if (charge.IsFusePrimed)
        {
            line = "LastAutumn_SuicideBomberInspectPriming".Translate();
        }
        else
        {
            Thing breachTarget = RebelSuicideBreachUtility.GetCurrentBreachTarget(__instance);
            line = breachTarget != null && !breachTarget.Destroyed
                ? "LastAutumn_SuicideBomberInspectBreaching".Translate(breachTarget.LabelShortCap)
                : "LastAutumn_SuicideBomberInspectAdvancing".Translate();
        }

        __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
    }
}

// ============================================================================
// Solo Breaching AI: LordJob + LordToil + BreachingGrid + Dedicated JobGiver
// ============================================================================

internal static class RebelSuicideBreachUtility
{
    internal static LordToil_RebelSuicideBreach GetBreachToil(Pawn pawn)
    {
        return pawn?.GetLord()?.CurLordToil as LordToil_RebelSuicideBreach;
    }

    internal static Thing GetCurrentBreachTarget(Pawn pawn)
    {
        LordToil_RebelSuicideBreach toil = GetBreachToil(pawn);
        Thing target = toil?.CurrentBreachTarget;
        return target != null && !target.Destroyed && target.Spawned ? target : null;
    }

    internal static IntVec3 SelectBreachDestination(Map map, IntVec3 startCell, Faction bomberFaction)
    {
        if (map == null || !startCell.IsValid)
            return IntVec3.Invalid;

        TraverseParms breachTraverse = TraverseParms.For(TraverseMode.PassAllDestroyableThings, Danger.Deadly);
        var weightedTargets = new List<(IntVec3 cell, float weight)>();

        // 1. Dense player turret clusters (highest priority per R-E2 AI rules).
        List<Building> playerBuildings = map.listerBuildings.allBuildingsColonist;
        var turrets = new List<Building_Turret>();
        for (int i = 0; i < playerBuildings.Count; i++)
        {
            if (playerBuildings[i] is Building_Turret turret &&
                turret.Spawned && !turret.Destroyed &&
                (bomberFaction == null || turret.Faction == null || turret.Faction.HostileTo(bomberFaction)))
            {
                turrets.Add(turret);
            }
        }

        for (int i = 0; i < turrets.Count; i++)
        {
            Building_Turret turret = turrets[i];
            IntVec3 approach = FindStandableCellNear(map, turret, breachTraverse, startCell);
            if (!approach.IsValid)
                continue;

            int nearbyCluster = 1;
            for (int j = 0; j < turrets.Count; j++)
            {
                if (i != j && turret.Position.DistanceToSquared(turrets[j].Position) <= 36)
                    nearbyCluster++;
            }

            float distFactor = 1f / (1f + startCell.DistanceTo(approach) * 0.015f);
            weightedTargets.Add((approach, (2.4f + nearbyCluster * 1.1f) * distFactor));
        }

        // 2. Energy Tower (prime strategic target).
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower != null && tower.Spawned && tower.Map == map)
        {
            IntVec3 towerApproach = FindStandableCellNear(map, tower, breachTraverse, startCell);
            if (towerApproach.IsValid)
                weightedTargets.Add((towerApproach, 3.0f));
        }

        // 3. Standing hostile colonists / combatants (pulls bombers toward defense gaps & defenders).
        List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn c = colonists[i];
            if (c.Dead || c.Downed || !c.Position.InBounds(map))
                continue;
            if (!map.reachability.CanReach(startCell, c.Position, PathEndMode.OnCell, breachTraverse))
                continue;

            float distFactor = 1f / (1f + startCell.DistanceTo(c.Position) * 0.015f);
            weightedTargets.Add((c.Position, 1.5f * distFactor));
        }

        // 4. Vanilla raid destination (colony interior / beds / buildings).
        IntVec3 vanillaDest = GenAI.RandomRaidDest(startCell, map);
        if (vanillaDest.IsValid)
            weightedTargets.Add((vanillaDest, 1.6f));

        if (weightedTargets.Count > 0)
            return weightedTargets.RandomElementByWeight(x => x.weight).cell;

        return map.Center;
    }

    internal static IntVec3 FindStandableCellNear(Map map, Thing target, TraverseParms traverse, IntVec3 fromCell)
    {
        if (map == null || target == null || !target.Spawned)
            return IntVec3.Invalid;

        IntVec3 best = IntVec3.Invalid;
        int bestDistSq = int.MaxValue;
        foreach (IntVec3 c in target.OccupiedRect().ExpandedBy(1).EdgeCells)
        {
            if (!c.InBounds(map) || !c.Standable(map))
                continue;
            if (!map.reachability.CanReach(fromCell, c, PathEndMode.OnCell, traverse))
                continue;

            int d = c.DistanceToSquared(fromCell);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = c;
            }
        }
        return best;
    }

    internal static IntVec3 FindBestDirectReachableTargetCell(Pawn pawn, float maxRange, bool requireDirectNoClosedDoors)
    {
        if (pawn == null || !pawn.Spawned || pawn.Map == null)
            return IntVec3.Invalid;

        Map map = pawn.Map;
        IntVec3 pos = pawn.Position;
        TraverseMode mode = requireDirectNoClosedDoors ? TraverseMode.NoPassClosedDoors : TraverseMode.ByPawn;
        TraverseParms traverse = TraverseParms.For(pawn, Danger.Deadly, mode);

        Thing bestThing = null;
        IntVec3 bestApproachCell = IntVec3.Invalid;
        float bestScore = float.NegativeInfinity;
        float maxDistSq = maxRange * maxRange;

        // Evaluate hostile turrets first (prioritizing clustered turrets).
        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] is not Building_Turret turret || !turret.Spawned || turret.Destroyed)
                continue;
            if (pawn.Faction != null && turret.Faction != null && !turret.Faction.HostileTo(pawn.Faction))
                continue;

            float dSq = pos.DistanceToSquared(turret.Position);
            if (dSq > maxDistSq)
                continue;

            IntVec3 adj = FindClosestReachableAdjacentCell(pawn, turret, traverse);
            if (!adj.IsValid)
                continue;

            float dist = Mathf.Sqrt(dSq);
            float score = 90f - dist * 2.2f;
            if (score > bestScore)
            {
                bestScore = score;
                bestThing = turret;
                bestApproachCell = adj;
            }
        }

        // Evaluate standing hostile pawns (colonists, mechs, guard animals, hostile Kingdom units in EC-09).
        List<IAttackTarget> potentialTargets = map.attackTargetsCache.GetPotentialTargetsFor(pawn);
        for (int i = 0; i < potentialTargets.Count; i++)
        {
            if (potentialTargets[i]?.Thing is not Pawn other || !Hediff_RebelSuicideCharge.IsValidDetonationPawnTarget(pawn, other))
                continue;

            float dSq = pos.DistanceToSquared(other.Position);
            if (dSq > maxDistSq)
                continue;

            if (!map.reachability.CanReach(pos, other.Position, PathEndMode.Touch, traverse))
                continue;

            float dist = Mathf.Sqrt(dSq);
            float score = (other.RaceProps.Humanlike ? 85f : 70f) - dist * 2.4f;
            if (score > bestScore)
            {
                bestScore = score;
                bestThing = other;
                bestApproachCell = other.Position;
            }
        }

        // Evaluate Energy Tower.
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower != null && tower.Spawned && tower.Map == map)
        {
            float dSq = pos.DistanceToSquared(tower.Position);
            if (dSq <= maxDistSq)
            {
                IntVec3 adj = FindClosestReachableAdjacentCell(pawn, tower, traverse);
                if (adj.IsValid)
                {
                    float dist = Mathf.Sqrt(dSq);
                    float score = 88f - dist * 2.0f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestThing = tower;
                        bestApproachCell = adj;
                    }
                }
            }
        }

        return bestThing != null ? bestApproachCell : IntVec3.Invalid;
    }

    internal static IntVec3 FindClosestReachableAdjacentCell(Pawn pawn, Thing target, TraverseParms traverse, BreachingGrid preferredGrid = null)
    {
        if (pawn == null || target == null || !target.Spawned || pawn.Map == null)
            return IntVec3.Invalid;

        Map map = pawn.Map;
        IntVec3 bestOnGrid = IntVec3.Invalid;
        int bestOnGridDistSq = int.MaxValue;
        IntVec3 bestAny = IntVec3.Invalid;
        int bestAnyDistSq = int.MaxValue;

        foreach (IntVec3 c in target.OccupiedRect().ExpandedBy(1).EdgeCells)
        {
            if (!c.InBounds(map) || !c.Standable(map))
                continue;

            if (c != pawn.Position && !map.reachability.CanReach(pawn.Position, c, PathEndMode.OnCell, traverse))
                continue;

            int distSq = c.DistanceToSquared(pawn.Position);
            if (preferredGrid != null && preferredGrid.ReachableGrid[c])
            {
                if (distSq < bestOnGridDistSq)
                {
                    bestOnGridDistSq = distSq;
                    bestOnGrid = c;
                }
            }

            if (distSq < bestAnyDistSq)
            {
                bestAnyDistSq = distSq;
                bestAny = c;
            }
        }

        return bestOnGrid.IsValid ? bestOnGrid : bestAny;
    }
}

public sealed class LordJob_RebelSuicideBomber : LordJob
{
    private Faction assaulterFaction;
    private int waveId;
    private int bomberIndex;
    private IntVec3 assignedEntryCell = IntVec3.Invalid;

    public int WaveId => waveId;
    public int BomberIndex => bomberIndex;
    public IntVec3 AssignedEntryCell => assignedEntryCell;

    public override bool GuiltyOnDowned => true;

    // R-E2 AI rule: suicide bombers NEVER flee or give up.
    public override bool AddFleeToil => false;

    public LordJob_RebelSuicideBomber()
    {
    }

    public LordJob_RebelSuicideBomber(Faction assaulterFaction, int waveId, int bomberIndex, IntVec3 assignedEntryCell)
    {
        this.assaulterFaction = assaulterFaction;
        this.waveId = waveId;
        this.bomberIndex = bomberIndex;
        this.assignedEntryCell = assignedEntryCell;
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var breachToil = new LordToil_RebelSuicideBreach
        {
            useAvoidGrid = false
        };
        graph.StartingToil = breachToil;
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref assaulterFaction, "assaulterFaction");
        Scribe_Values.Look(ref waveId, "waveId", 0);
        Scribe_Values.Look(ref bomberIndex, "bomberIndex", 0);
        Scribe_Values.Look(ref assignedEntryCell, "assignedEntryCell", IntVec3.Invalid);
    }
}

public sealed class LordToilData_RebelSuicideBreach : LordToilData
{
    public IntVec3 breachStart = IntVec3.Invalid;
    public IntVec3 breachDest = IntVec3.Invalid;
    public BreachingGrid breachingGrid;
    public Thing currentBreachTarget;
    public int lastPathBuildTick = -1;

    public LordToilData_RebelSuicideBreach()
    {
    }

    public LordToilData_RebelSuicideBreach(Lord lord)
    {
        breachingGrid = new BreachingGrid(lord.Map, lord);
    }

    public void Reset()
    {
        breachStart = IntVec3.Invalid;
        breachDest = IntVec3.Invalid;
        currentBreachTarget = null;
        breachingGrid?.Reset();
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref breachStart, "breachStart", IntVec3.Invalid);
        Scribe_Values.Look(ref breachDest, "breachDest", IntVec3.Invalid);
        Scribe_Deep.Look(ref breachingGrid, "breachingGrid");
        Scribe_References.Look(ref currentBreachTarget, "currentBreachTarget");
        Scribe_Values.Look(ref lastPathBuildTick, "lastPathBuildTick", -1);
    }
}

public sealed class LordToil_RebelSuicideBreach : LordToil
{
    private const int PeriodicRefreshIntervalTicks = 60;

    public LordToilData_RebelSuicideBreach Data
    {
        get
        {
            if (data == null)
                data = new LordToilData_RebelSuicideBreach(lord);
            return (LordToilData_RebelSuicideBreach)data;
        }
    }

    public Thing CurrentBreachTarget =>
        Data.currentBreachTarget != null && !Data.currentBreachTarget.Destroyed && Data.currentBreachTarget.Spawned
            ? Data.currentBreachTarget
            : null;

    public override bool ForceHighStoryDanger => true;
    public override bool AllowSatisfyLongNeeds => false;

    public override void Notify_BuildingSpawnedOnMap(Building b)
    {
        EnsureBreachingGrid();
        Data.breachingGrid.Notify_BuildingStateChanged(b);
    }

    public override void Notify_BuildingDespawnedOnMap(Building b)
    {
        EnsureBreachingGrid();
        Data.breachingGrid.Notify_BuildingStateChanged(b);
        if (Data.currentBreachTarget == b || (Data.currentBreachTarget != null && Data.currentBreachTarget.Destroyed))
        {
            Data.currentBreachTarget = null;
            Pawn bomber = GetSoloBomber();
            if (bomber != null)
                RefreshBreachTarget(bomber);
        }
    }

    public override void Notify_ReachedDutyLocation(Pawn pawn)
    {
        RebuildBreachPathFrom(pawn);
        UpdateAllDuties();
    }

    public override void LordToilTick()
    {
        if (lord == null || lord.ownedPawns.Count == 0)
            return;

        if (lord.ticksInToil % PeriodicRefreshIntervalTicks == 0)
        {
            Pawn bomber = GetSoloBomber();
            if (bomber != null)
                RefreshBreachTarget(bomber);
        }
    }

    public override void UpdateAllDuties()
    {
        Pawn bomber = GetSoloBomber();
        if (bomber == null || Map == null)
            return;

        EnsureBreachingGrid();
        if (!Data.breachDest.IsValid || !Data.breachStart.IsValid)
            RebuildBreachPathFrom(bomber);
        else
            RefreshBreachTarget(bomber);

        bomber.mindState.duty = new PawnDuty(LastAutumnDefs.LastAutumn_RebelSuicideBreach, Data.breachDest);
    }

    internal void RebuildBreachPathFrom(Pawn bomber)
    {
        if (bomber == null || !bomber.Spawned || Map == null)
            return;

        EnsureBreachingGrid();
        Data.Reset();
        Data.breachStart = bomber.Position;
        Data.breachDest = RebelSuicideBreachUtility.SelectBreachDestination(Map, Data.breachStart, lord?.faction);
        if (!Data.breachDest.IsValid)
            Data.breachDest = Map.Center;

        Data.breachingGrid.CreateBreachPath(Data.breachStart, Data.breachDest, breachRadius: 1, walkMargin: 2, useAvoidGrid: false);
        Data.lastPathBuildTick = Find.TickManager.TicksGame;
        Data.currentBreachTarget = Data.breachingGrid.FindBuildingToBreach();

        if (bomber.mindState != null)
            bomber.mindState.duty = new PawnDuty(LastAutumnDefs.LastAutumn_RebelSuicideBreach, Data.breachDest);
    }

    internal void RefreshBreachTarget(Pawn bomber)
    {
        if (bomber == null || !bomber.Spawned || Map == null)
            return;

        EnsureBreachingGrid();
        if (!Data.breachStart.IsValid || !Data.breachDest.IsValid)
        {
            RebuildBreachPathFrom(bomber);
            return;
        }

        // If the current breach wall was destroyed by another squad/explosion (EC-15), clear and re-query immediately.
        if (Data.currentBreachTarget != null &&
            (Data.currentBreachTarget.Destroyed || !Data.currentBreachTarget.Spawned))
        {
            Data.currentBreachTarget = null;
        }

        if (Data.currentBreachTarget == null)
        {
            Data.currentBreachTarget = Data.breachingGrid.FindBuildingToBreach();
        }

        // If the bomber can no longer reach the chosen breach target (e.g., new obstruction behind/around it), rebuild from current position.
        if (Data.currentBreachTarget != null)
        {
            TraverseParms walkTraverse = TraverseParms.For(bomber, Danger.Deadly, TraverseMode.ByPawn);
            IntVec3 approach = RebelSuicideBreachUtility.FindClosestReachableAdjacentCell(
                bomber, Data.currentBreachTarget, walkTraverse, Data.breachingGrid);
            if (!approach.IsValid && Find.TickManager.TicksGame - Data.lastPathBuildTick >= 30)
            {
                RebuildBreachPathFrom(bomber);
            }
        }
    }

    private void EnsureBreachingGrid()
    {
        if (Data.breachingGrid == null && lord != null && Map != null)
            Data.breachingGrid = new BreachingGrid(Map, lord);
    }

    private Pawn GetSoloBomber()
    {
        if (lord?.ownedPawns == null)
            return null;

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn p = lord.ownedPawns[i];
            if (p != null && !p.Dead && !p.Downed && p.Spawned)
                return p;
        }
        return null;
    }
}

/// <summary>
/// Dedicated movement JobGiver for weaponless solo suicide bombers (R-E2 / EC-15):
/// - Uses BreachingGrid.CreateBreachPath + FindBuildingToBreach() directly without needing a breaching weapon or escorts.
/// - Approaches either close direct high-value targets (through open gaps) or the active breach-path wall.
/// - Continues advancing through gaps when no blocking wall remains.
/// </summary>
public sealed class JobGiver_RebelSuicideBreachApproach : ThinkNode_JobGiver
{
    private const float CloseDirectChargeRange = 14f;
    private const float OpenPathChargeRange = 120f;
    private const int MoveJobExpiryTicks = 90;

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Map == null)
            return null;

        Map map = pawn.Map;
        LordToil_RebelSuicideBreach toil = RebelSuicideBreachUtility.GetBreachToil(pawn);
        if (toil != null)
            toil.RefreshBreachTarget(pawn);

        // Priority 1: If a live hostile pawn, turret, or Energy Tower is close and directly reachable through open ground/gap, sprint straight at it!
        IntVec3 closeTargetCell = RebelSuicideBreachUtility.FindBestDirectReachableTargetCell(
            pawn, CloseDirectChargeRange, requireDirectNoClosedDoors: true);
        if (closeTargetCell.IsValid)
        {
            return MakeSprintJob(pawn, closeTargetCell, canBashDoors: false);
        }

        // Priority 2: Follow this solo bomber's independent BreachingGrid target wall.
        Thing breachWall = toil?.CurrentBreachTarget;
        if (breachWall != null && !breachWall.Destroyed && breachWall.Spawned)
        {
            if (Hediff_RebelSuicideCharge.DistanceToThing(pawn.Position, breachWall) <= RebelSuicideBomberTuning.ProximityTriggerRange)
            {
                // Already touching the selected breach wall; hold position briefly while 0.4s fuse completes.
                Job hold = JobMaker.MakeJob(JobDefOf.Wait, 30);
                hold.expiryInterval = 30;
                return hold;
            }

            TraverseParms walkTraverse = TraverseParms.For(pawn, Danger.Deadly, TraverseMode.ByPawn);
            IntVec3 approachCell = RebelSuicideBreachUtility.FindClosestReachableAdjacentCell(
                pawn, breachWall, walkTraverse, toil.Data.breachingGrid);
            if (!approachCell.IsValid)
            {
                toil.RebuildBreachPathFrom(pawn);
                breachWall = toil.CurrentBreachTarget;
                if (breachWall != null && !breachWall.Destroyed && breachWall.Spawned)
                {
                    approachCell = RebelSuicideBreachUtility.FindClosestReachableAdjacentCell(
                        pawn, breachWall, walkTraverse, toil.Data.breachingGrid);
                }
            }

            if (approachCell.IsValid)
            {
                return MakeSprintJob(pawn, approachCell, canBashDoors: false);
            }
        }

        // Priority 3: Breach path is already open (no blocking wall) -> advance toward best reachable turret/colonist/tower.
        IntVec3 openTargetCell = RebelSuicideBreachUtility.FindBestDirectReachableTargetCell(
            pawn, OpenPathChargeRange, requireDirectNoClosedDoors: false);
        if (openTargetCell.IsValid)
        {
            return MakeSprintJob(pawn, openTargetCell, canBashDoors: false);
        }

        // Priority 4: Move toward breachDest or rebuild a new breach path if already reached.
        IntVec3 dest = toil != null ? toil.Data.breachDest : (pawn.mindState?.duty?.focus.Cell ?? IntVec3.Invalid);
        if (dest.IsValid)
        {
            if (dest.DistanceToSquared(pawn.Position) <= 25 &&
                dest.GetRoom(map) == pawn.GetRoom() &&
                toil != null)
            {
                toil.RebuildBreachPathFrom(pawn);
                dest = toil.Data.breachDest;
            }

            if (dest.IsValid && pawn.CanReach(dest, PathEndMode.OnCell, Danger.Deadly))
                return MakeSprintJob(pawn, dest, canBashDoors: false);
        }

        // Fallback: rebuild from current cell if path was severed by newly built structures.
        if (toil != null && Find.TickManager.TicksGame - toil.Data.lastPathBuildTick >= 60)
        {
            toil.RebuildBreachPathFrom(pawn);
            Thing rebuiltWall = toil.CurrentBreachTarget;
            if (rebuiltWall != null && !rebuiltWall.Destroyed && rebuiltWall.Spawned)
            {
                IntVec3 adj = RebelSuicideBreachUtility.FindClosestReachableAdjacentCell(
                    pawn, rebuiltWall, TraverseParms.For(pawn, Danger.Deadly, TraverseMode.ByPawn), toil.Data.breachingGrid);
                if (adj.IsValid)
                    return MakeSprintJob(pawn, adj, canBashDoors: false);
            }
        }

        return null;
    }

    private static Job MakeSprintJob(Pawn pawn, IntVec3 destCell, bool canBashDoors)
    {
        if (destCell == pawn.Position)
        {
            Job wait = JobMaker.MakeJob(JobDefOf.Wait, 20);
            wait.expiryInterval = 20;
            return wait;
        }

        Job job = JobMaker.MakeJob(JobDefOf.Goto, destCell);
        job.locomotionUrgency = LocomotionUrgency.Sprint;
        job.expiryInterval = MoveJobExpiryTicks;
        job.checkOverrideOnExpire = true;
        job.canBashDoors = canBashDoors;
        job.collideWithPawns = false;
        return job;
    }
}

// ============================================================================
// Persistent Wave Record & GameComponent Orchestrator (R-E0 / R-E2 / §8 / EC-14)
// ============================================================================

public sealed class BomberSoloSquadRecord : IExposable
{
    public int bomberIndex;
    public IntVec3 entryCell = IntVec3.Invalid;
    public bool spawned;
    public Pawn bomberPawn;

    public void ExposeData()
    {
        Scribe_Values.Look(ref bomberIndex, "bomberIndex", 0);
        Scribe_Values.Look(ref entryCell, "entryCell", IntVec3.Invalid);
        Scribe_Values.Look(ref spawned, "spawned", false);
        Scribe_References.Look(ref bomberPawn, "bomberPawn");
    }
}

public sealed class RebelSuicideAssaultWaveRecord : IExposable
{
    public int waveId;
    public int triggeredTick;
    public Map targetMap;
    public float rawThreatPoints;
    public float waveMultiplier;
    public float powerShiftMultiplier;
    public int finalPoints;
    public int plannedBomberCount;
    public int actualBomberCount;
    public int bomberSpent;
    public int mainForceBudget;
    public int mainForceSpent;
    public IntVec3 mainEntryCell = IntVec3.Invalid;
    public List<Pawn> mainForcePawns = new();
    public List<BomberSoloSquadRecord> bomberSquads = new();

    public void ExposeData()
    {
        Scribe_Values.Look(ref waveId, "waveId", 0);
        Scribe_Values.Look(ref triggeredTick, "triggeredTick", 0);
        Scribe_References.Look(ref targetMap, "targetMap");
        Scribe_Values.Look(ref rawThreatPoints, "rawThreatPoints", 0f);
        Scribe_Values.Look(ref waveMultiplier, "waveMultiplier", 1f);
        Scribe_Values.Look(ref powerShiftMultiplier, "powerShiftMultiplier", 1f);
        Scribe_Values.Look(ref finalPoints, "finalPoints", 0);
        Scribe_Values.Look(ref plannedBomberCount, "plannedBomberCount", 0);
        Scribe_Values.Look(ref actualBomberCount, "actualBomberCount", 0);
        Scribe_Values.Look(ref bomberSpent, "bomberSpent", 0);
        Scribe_Values.Look(ref mainForceBudget, "mainForceBudget", 0);
        Scribe_Values.Look(ref mainForceSpent, "mainForceSpent", 0);
        Scribe_Values.Look(ref mainEntryCell, "mainEntryCell", IntVec3.Invalid);
        Scribe_Collections.Look(ref mainForcePawns, "mainForcePawns", LookMode.Reference);
        Scribe_Collections.Look(ref bomberSquads, "bomberSquads", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            mainForcePawns ??= new List<Pawn>();
            bomberSquads ??= new List<BomberSoloSquadRecord>();
            mainForcePawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class RebelSuicideAssaultResult
{
    public int waveId;
    public Map targetMap;
    public float rawThreatPoints;
    public float waveMultiplier;
    public float powerShiftMultiplier;
    public int finalPoints;
    public int plannedBomberCount;
    public int actualBomberCount;
    public int bomberSpent;
    public int mainForceBudget;
    public int mainForceSpent;
    public IntVec3 mainEntryCell;
    public Lord mainForceLord;
    public List<Pawn> mainForcePawns = new();
    public List<Lord> bomberLords = new();
    public List<Pawn> bomberPawns = new();
    public RebelSuicideAssaultWaveRecord record;

    public int TotalSpent => mainForceSpent + bomberSpent;
    public int TotalPawns => mainForcePawns.Count + bomberPawns.Count;
}

public sealed class GameComponent_RebelSuicideAssault : GameComponent
{
    private int nextWaveId = 1;
    private List<RebelSuicideAssaultWaveRecord> waveHistory = new();

    public GameComponent_RebelSuicideAssault(Game game)
    {
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref nextWaveId, "nextWaveId", 1);
        Scribe_Collections.Look(ref waveHistory, "waveHistory", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            waveHistory ??= new List<RebelSuicideAssaultWaveRecord>();
    }

    /// <summary>
    /// Standard Chapter 5 entry point: evaluates §2.2 wave points ONCE on the home map using
    /// Project144RebelPowerShift, then plans and spawns the main force plus dispersed solo suicide bombers.
    /// </summary>
    internal bool TryTriggerRebelSuicideAssault(
        Map homeMapOverride,
        float waveMultiplier,
        bool allowSuicideBombers,
        bool sendLetter,
        bool ensureHostile,
        out RebelSuicideAssaultResult result,
        out string failReason)
    {
        result = null;
        failReason = null;

        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(homeMapOverride);
        if (homeMap == null)
        {
            failReason = "LastAutumn_SuicideAssaultFailNoHomeMap".Translate();
            return false;
        }

        if ((Find.Storyteller?.difficulty?.threatScale ?? 1f) <= 0f)
        {
            failReason = "LastAutumn_SuicideAssaultFailZeroThreatScale".Translate();
            return false;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        FactionPowerShift rebelShift = campaign?.Project144RebelPowerShift ?? FactionPowerShift.Normal;
        float powerShiftMult = LastAutumnThreatPoints.GetPowerShiftMultiplier(rebelShift);

        float finalPointsFloat = LastAutumnThreatPoints.EvaluateChapter5WavePoints(
            homeMap, waveMultiplier, powerShiftMult, out float rawPoints);
        int finalPoints = Mathf.FloorToInt(finalPointsFloat);

        return TryTriggerWithBudget(
            homeMap,
            rawPoints: rawPoints,
            waveMultiplier: waveMultiplier,
            powerShiftMultiplier: powerShiftMult,
            finalPoints: finalPoints,
            allowSuicideBombers: allowSuicideBombers,
            sendLetter: sendLetter,
            ensureHostile: ensureHostile,
            out result,
            out failReason);
    }

    /// <summary>
    /// Budgeted entry point shared with future Chapter5Director and debug presets.
    /// Strictly follows R-E0, TBD-3.12, TBD-3.13, and EC-14.
    /// </summary>
    internal bool TryTriggerWithBudget(
        Map homeMap,
        float rawPoints,
        float waveMultiplier,
        float powerShiftMultiplier,
        int finalPoints,
        bool allowSuicideBombers,
        bool sendLetter,
        bool ensureHostile,
        out RebelSuicideAssaultResult result,
        out string failReason)
    {
        result = null;
        failReason = null;

        homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(homeMap);
        if (homeMap == null)
        {
            failReason = "LastAutumn_SuicideAssaultFailNoHomeMap".Translate();
            return false;
        }

        if (finalPoints < RebelSuicideBomberTuning.MinMainForceBudget)
        {
            failReason = "LastAutumn_SuicideAssaultFailLowBudget".Translate(
                finalPoints, RebelSuicideBomberTuning.MinMainForceBudget);
            return false;
        }

        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        if (rebels == null)
        {
            failReason = "LastAutumn_SuicideAssaultFailNoFaction".Translate();
            return false;
        }

        // Step 1: Compute planned suicide bomber quota per TBD-3.13.
        int plannedBombers = RebelSuicideBomberTuning.ComputePlannedBomberCount(finalPoints, allowSuicideBombers);

        // Step 2: Plan main entry region and dispersed bomber edge entries BEFORE spawning anything.
        if (!RebelSuicideBomberTuning.TryPlanEntries(
                homeMap,
                plannedBombers,
                out List<IntVec3> mainEntryAnchors,
                out List<IntVec3> reservedMainSpawnCells,
                out List<IntVec3> bomberEntryCells))
        {
            failReason = "LastAutumn_SuicideAssaultFailNoEntryCell".Translate();
            return false;
        }

        // Step 3: Settle exact bomber count & refund unused/insufficient-entry points to main force.
        int actualBombers = Math.Min(plannedBombers, bomberEntryCells.Count);
        int bomberSpent = actualBombers * RebelSuicideBomberTuning.BomberPointCost;
        int mainForceBudget = finalPoints - bomberSpent;

        List<PawnKindDef> mainForceKinds = RebelSuicideBomberTuning.DraftMainForce(mainForceBudget, out int mainForceSpent);
        if (mainForceKinds.Count == 0 && actualBombers == 0)
        {
            failReason = "LastAutumn_SuicideAssaultFailLowBudget".Translate(
                finalPoints, RebelSuicideBomberTuning.MinMainForceBudget);
            return false;
        }

        if (ensureHostile && !rebels.HostileTo(Faction.OfPlayer))
            rebels.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, canSendHostilityLetter: false);

        int waveId = nextWaveId++;
        IntVec3 mainAnchor = mainEntryAnchors[0];
        Rot4 mainRot = Rot4.FromAngleFlat((homeMap.Center - mainAnchor).AngleFlat);

        // Step 4: Spawn main force strictly inside reservedMainSpawnCells (guaranteed >= 20 from every bomber entry).
        var mainForcePawns = new List<Pawn>(mainForceKinds.Count);
        for (int i = 0; i < mainForceKinds.Count; i++)
        {
            Pawn soldier = GenerateMainForceRebel(mainForceKinds[i], rebels, homeMap.Tile);
            if (soldier == null)
                continue;

            IntVec3 spawnCell = reservedMainSpawnCells[Rand.Range(0, reservedMainSpawnCells.Count)];
            GenSpawn.Spawn(soldier, spawnCell, homeMap, mainRot);
            mainForcePawns.Add(soldier);
        }

        TravelWarmth.Equip(homeMap, mainForcePawns, caravan: false, durationTicksOverride: RebelSuicideBomberTuning.WarmthDurationTicks);

        Lord mainForceLord = null;
        if (mainForcePawns.Count > 0)
        {
            var mainJob = new LordJob_AssaultColony(
                rebels,
                canKidnap: false,
                canTimeoutOrFlee: true,
                sappers: false,
                useAvoidGridSmart: true,
                canSteal: false);
            mainForceLord = LordMaker.MakeNewLord(rebels, mainJob, homeMap, mainForcePawns);
        }

        // Step 5: Spawn N_actual suicide bombers, each at its own dispersed entry cell with its own solo Lord!
        var bomberPawns = new List<Pawn>(actualBombers);
        var bomberLords = new List<Lord>(actualBombers);
        var bomberSquadRecords = new List<BomberSoloSquadRecord>(actualBombers);
        var singlePawnWarmthBuffer = new List<Pawn>(1);

        for (int i = 0; i < actualBombers; i++)
        {
            IntVec3 entryCell = bomberEntryCells[i];
            Pawn bomber = GenerateSuicideBomber(rebels, homeMap.Tile);
            if (bomber == null)
                continue;

            Rot4 bomberRot = Rot4.FromAngleFlat((homeMap.Center - entryCell).AngleFlat);
            GenSpawn.Spawn(bomber, entryCell, homeMap, bomberRot);

            singlePawnWarmthBuffer.Clear();
            singlePawnWarmthBuffer.Add(bomber);
            TravelWarmth.Equip(homeMap, singlePawnWarmthBuffer, caravan: false, durationTicksOverride: RebelSuicideBomberTuning.WarmthDurationTicks);
            ApplySuicideBomberCombatState(bomber);

            var soloJob = new LordJob_RebelSuicideBomber(rebels, waveId, i + 1, entryCell);
            Lord soloLord = LordMaker.MakeNewLord(rebels, soloJob, homeMap, new[] { bomber });

            bomberPawns.Add(bomber);
            bomberLords.Add(soloLord);
            bomberSquadRecords.Add(new BomberSoloSquadRecord
            {
                bomberIndex = i + 1,
                entryCell = entryCell,
                spawned = true,
                bomberPawn = bomber
            });
        }

        if (mainForcePawns.Count == 0 && bomberPawns.Count == 0)
        {
            failReason = "LastAutumn_SuicideAssaultFailNoPawns".Translate();
            return false;
        }

        int actualSpawnedBombers = bomberPawns.Count;
        int actualBomberSpent = actualSpawnedBombers * RebelSuicideBomberTuning.BomberPointCost;

        var record = new RebelSuicideAssaultWaveRecord
        {
            waveId = waveId,
            triggeredTick = Find.TickManager.TicksGame,
            targetMap = homeMap,
            rawThreatPoints = rawPoints,
            waveMultiplier = waveMultiplier,
            powerShiftMultiplier = powerShiftMultiplier,
            finalPoints = finalPoints,
            plannedBomberCount = plannedBombers,
            actualBomberCount = actualSpawnedBombers,
            bomberSpent = actualBomberSpent,
            mainForceBudget = mainForceBudget,
            mainForceSpent = mainForceSpent,
            mainEntryCell = mainAnchor,
            mainForcePawns = new List<Pawn>(mainForcePawns),
            bomberSquads = bomberSquadRecords
        };
        waveHistory.Add(record);

        // Trim very old history entries if needed while keeping recent waves intact.
        if (waveHistory.Count > 32)
            waveHistory.RemoveAt(0);

        result = new RebelSuicideAssaultResult
        {
            waveId = waveId,
            targetMap = homeMap,
            rawThreatPoints = rawPoints,
            waveMultiplier = waveMultiplier,
            powerShiftMultiplier = powerShiftMultiplier,
            finalPoints = finalPoints,
            plannedBomberCount = plannedBombers,
            actualBomberCount = actualSpawnedBombers,
            bomberSpent = actualBomberSpent,
            mainForceBudget = mainForceBudget,
            mainForceSpent = mainForceSpent,
            mainEntryCell = mainAnchor,
            mainForceLord = mainForceLord,
            mainForcePawns = mainForcePawns,
            bomberLords = bomberLords,
            bomberPawns = bomberPawns,
            record = record
        };

        if (sendLetter)
            SendRaidLetter(result);

        Log.Message(
            $"[Last Autumn][Rebel Suicide Assault] Wave #{waveId} triggered: raw={rawPoints:F1}, " +
            $"waveMult={waveMultiplier:F2}, powerShift={powerShiftMultiplier:F2}, final={finalPoints}, " +
            $"bombers={actualSpawnedBombers}/{plannedBombers} (spent={actualBomberSpent}), " +
            $"mainForce={mainForcePawns.Count} (spent={mainForceSpent}/{mainForceBudget}), " +
            $"totalSpent={mainForceSpent + actualBomberSpent}/{finalPoints}.");
        return true;
    }

    private static Pawn GenerateMainForceRebel(PawnKindDef kind, Faction rebels, PlanetTile tile)
    {
        var request = new PawnGenerationRequest(
            kind,
            faction: rebels,
            tile: tile,
            mustBeCapableOfViolence: true,
            allowDowned: false,
            forceGenerateNewPawn: true,
            developmentalStages: DevelopmentalStage.Adult);
        Pawn pawn = PawnGenerator.GeneratePawn(request);
        if (pawn == null)
            return null;

        if (pawn.equipment != null && pawn.equipment.Primary == null)
        {
            ThingDef fallbackWeapon = DefDatabase<ThingDef>.GetNamedSilentFail("RK_Rifle")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle");
            if (fallbackWeapon != null &&
                ThingMaker.MakeThing(fallbackWeapon, fallbackWeapon.MadeFromStuff ? ThingDefOf.Steel : null) is ThingWithComps eq)
            {
                pawn.equipment.AddEquipment(eq);
            }
        }

        return pawn;
    }

    private static Pawn GenerateSuicideBomber(Faction rebels, PlanetTile tile)
    {
        PawnKindDef kind = LastAutumnDefs.LastAutumn_RebelSuicideBomber;
        if (kind == null || rebels == null)
            return null;

        var request = new PawnGenerationRequest(
            kind,
            faction: rebels,
            tile: tile,
            mustBeCapableOfViolence: true,
            allowDowned: false,
            forceGenerateNewPawn: true,
            developmentalStages: DevelopmentalStage.Adult);
        Pawn pawn = PawnGenerator.GeneratePawn(request);
        if (pawn == null)
            return null;

        // Suicide bombers carry no ranged/melee weapon; their vest IS their breach charge.
        if (pawn.equipment != null && pawn.equipment.Primary != null)
            pawn.equipment.DestroyEquipment(pawn.equipment.Primary);

        // Guarantee Apparel_RebelSuicideVest is worn and lock all apparel so it cannot be stripped normally.
        if (pawn.apparel != null && LastAutumnDefs.Apparel_RebelSuicideVest != null)
        {
            bool hasVest = false;
            List<Apparel> worn = pawn.apparel.WornApparel;
            for (int i = 0; i < worn.Count; i++)
            {
                if (worn[i]?.def == LastAutumnDefs.Apparel_RebelSuicideVest)
                {
                    hasVest = true;
                    break;
                }
            }

            if (!hasVest && ThingMaker.MakeThing(LastAutumnDefs.Apparel_RebelSuicideVest) is Apparel vest)
                pawn.apparel.Wear(vest, dropReplacedApparel: false, locked: true);

            pawn.apparel.LockAll();
        }

        return pawn;
    }

    private static void ApplySuicideBomberCombatState(Pawn bomber)
    {
        if (bomber?.health?.hediffSet == null)
            return;

        // Attach the armed suicide charge controller hediff.
        if (LastAutumnDefs.LastAutumn_RebelSuicideCharge != null &&
            !bomber.health.hediffSet.HasHediff(LastAutumnDefs.LastAutumn_RebelSuicideCharge))
        {
            bomber.health.AddHediff(LastAutumnDefs.LastAutumn_RebelSuicideCharge);
        }

        // §2.3: Spawn with stage 2 LastAutumn_PervitinHigh (pain x0.1, deep snow hypothermia immunity).
        if (LastAutumnDefs.LastAutumn_PervitinHigh != null)
        {
            Hediff pervitin = bomber.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_PervitinHigh)
                ?? HediffMaker.MakeHediff(LastAutumnDefs.LastAutumn_PervitinHigh, bomber);
            pervitin.Severity = RebelSuicideBomberTuning.PervitinInitialSeverity;
            if (!bomber.health.hediffSet.HasHediff(LastAutumnDefs.LastAutumn_PervitinHigh))
                bomber.health.AddHediff(pervitin);
        }
    }

    private static void SendRaidLetter(RebelSuicideAssaultResult result)
    {
        var targets = new List<Thing>(result.bomberPawns.Count + result.mainForcePawns.Count);
        for (int i = 0; i < result.bomberPawns.Count; i++)
            targets.Add(result.bomberPawns[i]);
        for (int i = 0; i < result.mainForcePawns.Count; i++)
            targets.Add(result.mainForcePawns[i]);

        LookTargets lookTargets = new LookTargets(targets);

        if (result.actualBomberCount > 0)
        {
            Find.LetterStack.ReceiveLetter(
                "LastAutumn_SuicideAssaultLetterLabel".Translate(),
                "LastAutumn_SuicideAssaultLetterText".Translate(
                    result.mainForcePawns.Count,
                    result.actualBomberCount,
                    result.TotalPawns),
                LetterDefOf.ThreatBig,
                lookTargets);
        }
        else
        {
            Find.LetterStack.ReceiveLetter(
                "LastAutumn_SuicideAssaultNoBombersLetterLabel".Translate(),
                "LastAutumn_SuicideAssaultNoBombersLetterText".Translate(result.mainForcePawns.Count),
                LetterDefOf.ThreatBig,
                lookTargets);
        }
    }

    internal static List<Pawn> CollectActiveSuicideBombers()
    {
        var bombers = new List<Pawn>();
        List<Map> maps = Find.Maps;
        if (maps == null)
            return bombers;

        for (int m = 0; m < maps.Count; m++)
        {
            IReadOnlyList<Pawn> allPawns = maps[m]?.mapPawns?.AllPawnsSpawned;
            if (allPawns == null)
                continue;

            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn p = allPawns[i];
                if (p != null && !p.Dead && p.Spawned && RebelSuicideDetonationUtility.IsArmedSuicideBomber(p))
                    bombers.Add(p);
            }
        }
        return bombers;
    }

    internal static int DebugDownAllActiveBombers()
    {
        List<Pawn> bombers = CollectActiveSuicideBombers();
        int count = 0;
        for (int i = 0; i < bombers.Count; i++)
        {
            Pawn p = bombers[i];
            if (p == null || p.Dead || !p.Spawned)
                continue;

            p.health?.AddHediff(HediffDefOf.Anesthetic);
            count++;
        }
        return count;
    }

    internal static int DebugInstantKillAllActiveBombers()
    {
        List<Pawn> bombers = CollectActiveSuicideBombers();
        int count = 0;
        for (int i = 0; i < bombers.Count; i++)
        {
            Pawn p = bombers[i];
            if (p == null || p.Dead || !p.Spawned)
                continue;

            p.Kill(new DamageInfo(DamageDefOf.Bullet, 9999f, 999f));
            count++;
        }
        return count;
    }

    internal static int DebugForceStripAllActiveBombers()
    {
        List<Pawn> bombers = CollectActiveSuicideBombers();
        int count = 0;
        for (int i = 0; i < bombers.Count; i++)
        {
            Pawn p = bombers[i];
            if (p == null || p.Dead || !p.Spawned || p.apparel == null)
                continue;

            RebelSuicideDetonationUtility.GetVestComp(p, out Apparel vest);
            if (vest != null)
            {
                p.apparel.TryDrop(vest, out _, p.PositionHeld, forbid: false);
                count++;
            }
        }
        return count;
    }

    internal string BuildDebugSummary()
    {
        var sb = new StringBuilder();
        List<Pawn> activeBombers = CollectActiveSuicideBombers();
        sb.AppendLine($"Active armed suicide bombers on maps: {activeBombers.Count}");

        for (int i = 0; i < activeBombers.Count; i++)
        {
            Pawn p = activeBombers[i];
            Lord lord = p.GetLord();
            var job = lord?.LordJob as LordJob_RebelSuicideBomber;
            Thing breachTarget = RebelSuicideBreachUtility.GetCurrentBreachTarget(p);
            Hediff_RebelSuicideCharge charge = RebelSuicideDetonationUtility.GetChargeHediff(p);
            sb.AppendLine(
                $"  Bomber #{job?.BomberIndex ?? 0} (Wave #{job?.WaveId ?? 0}) | Pos={p.Position} | " +
                $"LordOwned={lord?.ownedPawns?.Count ?? 0} | Priming={charge?.IsFusePrimed ?? false} | " +
                $"BreachTarget={breachTarget?.LabelShort ?? "None"} | HP={p.health?.summaryHealth?.SummaryHealthPercent:P0}");
        }

        if (waveHistory.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Recent recorded waves:");
            int start = Math.Max(0, waveHistory.Count - 5);
            for (int i = start; i < waveHistory.Count; i++)
            {
                RebelSuicideAssaultWaveRecord w = waveHistory[i];
                sb.AppendLine(
                    $"  Wave #{w.waveId} | Final={w.finalPoints} | Bombers={w.actualBomberCount}/{w.plannedBomberCount} (spent={w.bomberSpent}) | " +
                    $"MainBudget={w.mainForceBudget} (spent={w.mainForceSpent}, pawns={w.mainForcePawns.Count}) | MainEntry={w.mainEntryCell}");
            }
        }

        return sb.ToString().TrimEnd();
    }
}

// ============================================================================
// Map Overlay & Critical Alert for Active Suicide Bombers
// ============================================================================

public sealed class MapComponent_RebelSuicideBomberVisuals : MapComponent
{
    private static readonly Color ArmedLabelColor = new(1f, 0.32f, 0.24f);
    private static readonly Color PrimingLabelColor = new(1f, 0.85f, 0.15f);

    public MapComponent_RebelSuicideBomberVisuals(Map map) : base(map)
    {
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;

        IReadOnlyList<Pawn> pawns = map.mapPawns?.AllPawnsSpawned;
        if (pawns == null || pawns.Count == 0)
            return;

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.realtimeSinceStartup * 8f);
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead || pawn.kindDef != LastAutumnDefs.LastAutumn_RebelSuicideBomber)
                continue;

            Hediff_RebelSuicideCharge charge = RebelSuicideDetonationUtility.GetChargeHediff(pawn);
            if (charge == null || charge.HasDetonated)
                continue;

            Vector3 pos = pawn.DrawPos;
            pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            if (charge.IsFusePrimed)
            {
                float ring = Mathf.Lerp(0.8f, RebelSuicideBomberTuning.BlastRadius, charge.FuseProgress01);
                GenDraw.DrawCircleOutline(pos, RebelSuicideBomberTuning.BlastRadius, SimpleColor.Red);
                GenDraw.DrawCircleOutline(pos, ring, SimpleColor.Yellow);
            }
            else
            {
                GenDraw.DrawCircleOutline(pos, 0.62f + pulse * 0.14f, SimpleColor.Red);
            }
        }
    }

    public override void MapComponentOnGUI()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;

        IReadOnlyList<Pawn> pawns = map.mapPawns?.AllPawnsSpawned;
        if (pawns == null || pawns.Count == 0)
            return;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead || pawn.kindDef != LastAutumnDefs.LastAutumn_RebelSuicideBomber)
                continue;

            Hediff_RebelSuicideCharge charge = RebelSuicideDetonationUtility.GetChargeHediff(pawn);
            if (charge == null || charge.HasDetonated)
                continue;

            Vector2 screenPos = GenMapUI.LabelDrawPosFor(pawn, -0.65f);
            string tag = charge.IsFusePrimed
                ? "LastAutumn_SuicideBomberPrimingTag".Translate()
                : "LastAutumn_SuicideBomberOverlayTag".Translate();
            GenMapUI.DrawThingLabel(screenPos, tag, charge.IsFusePrimed ? PrimingLabelColor : ArmedLabelColor);
        }
    }
}

public sealed class Alert_RebelSuicideBombers : Alert_Critical
{
    public Alert_RebelSuicideBombers()
    {
        defaultPriority = AlertPriority.High;
    }

    public override string GetLabel()
    {
        List<Pawn> bombers = GameComponent_RebelSuicideAssault.CollectActiveSuicideBombers();
        if (bombers.Count == 0)
            return string.Empty;

        return "LastAutumn_SuicideBomberAlertLabel".Translate(bombers.Count);
    }

    public override TaggedString GetExplanation()
    {
        List<Pawn> bombers = GameComponent_RebelSuicideAssault.CollectActiveSuicideBombers();
        if (bombers.Count == 0)
            return TaggedString.Empty;

        return "LastAutumn_SuicideBomberAlertExplanation".Translate(
            bombers.Count,
            RebelSuicideBomberTuning.BlastRadius.ToString("F1"));
    }

    public override AlertReport GetReport()
    {
        List<Pawn> bombers = GameComponent_RebelSuicideAssault.CollectActiveSuicideBombers();
        if (bombers.Count == 0)
            return false;

        return AlertReport.CulpritsAre(bombers);
    }
}
