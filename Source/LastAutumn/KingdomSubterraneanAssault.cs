using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI.Group;
using Verse.Sound;

namespace LastAutumn;

/// <summary>
/// Reusable drill-tunnel warning spawner extracted from Project 144 for Chapter 5 K-E3.
/// Always suppresses NewRatkinPlus's default Building_GuerrillaTunnel + bomb-planting + follow-up raid pipeline.
/// </summary>
public abstract class LastAutumnTunnelSpawner : NewRatkin.GuerrillaTunnelSpawner
{
    private static readonly FieldInfo SecondarySpawnTickField =
        AccessTools.Field(typeof(NewRatkin.GuerrillaTunnelSpawner), "secondarySpawnTick");

    private static readonly FieldInfo SustainerField =
        AccessTools.Field(typeof(NewRatkin.GuerrillaTunnelSpawner), "sustainer");

    private int customEmergeTick = -1;

    internal int SecondarySpawnTick
    {
        get => SecondarySpawnTickField != null ? (int)SecondarySpawnTickField.GetValue(this) : 0;
        set => SecondarySpawnTickField?.SetValue(this, value);
    }

    internal int TicksUntilEmerge => Math.Max(0, SecondarySpawnTick - Find.TickManager.TicksGame);

    internal void SetCustomEmergeTick(int tick)
    {
        customEmergeTick = tick;
        if (Spawned && tick > 0)
            SecondarySpawnTick = tick;
    }

    internal void EndSustainerAndVanish()
    {
        if (SustainerField?.GetValue(this) is Sustainer sustainer && !sustainer.Ended)
            sustainer.End();

        spawnTunnel = false;
        if (!Destroyed)
            Destroy(DestroyMode.Vanish);
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        // Apply synchronized emergence tick only on initial spawn; save/load retains persisted secondarySpawnTick.
        if (!respawningAfterLoad && customEmergeTick > 0)
            SecondarySpawnTick = customEmergeTick;
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        Map map = Map;
        IntVec3 cell = Position;
        // Suppress NewRatkinPlus's default tunnel/bomb-planting spawn before base.Tick() destroys this spawner.
        spawnTunnel = false;
        base.Tick();
        if (!Destroyed)
            return;

        OnTunnelEmerged(map, cell);
    }

    protected virtual void OnTunnelEmerged(Map map, IntVec3 cell)
    {
    }

    internal static NewRatkin.Building_GuerrillaTunnel SpawnSilentGuerrillaTunnel(Map map, IntVec3 cell, Faction faction)
    {
        if (map == null || !cell.InBounds(map) || NewRatkin.RatkinBuildingDefOf.RK_GuerrillaTunnel == null)
            return null;

        var tunnel = (NewRatkin.Building_GuerrillaTunnel)ThingMaker.MakeThing(NewRatkin.RatkinBuildingDefOf.RK_GuerrillaTunnel);
        tunnel.canSpawnPawns = false;
        tunnel.active = true;
        tunnel.eventPoint = 0f;
        if (faction != null)
            tunnel.SetFactionDirect(faction);

        GenSpawn.Spawn(tunnel, cell, map, WipeMode.Vanish);
        return tunnel;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref customEmergeTick, "customEmergeTick", -1);
    }
}

/// <summary>
/// Chapter 5 K-E3 synchronized multi-point warning spawner.
/// Visual/audio warning runs here; batch revalidation, tunnel placement, and squad spawning run in
/// MapComponent_KingdomSubterraneanAssault on the shared emergeTick.
/// </summary>
public sealed class SubterraneanTunnelSpawner : LastAutumnTunnelSpawner
{
    public int waveId = -1;
    public int exitIndex = -1;

    public override string GetInspectString()
    {
        string baseStr = base.GetInspectString();
        float secondsLeft = TicksUntilEmerge / (float)GenTicks.TicksPerRealSecond;
        string countdown = "LastAutumn_SubterraneanSpawnerInspect".Translate(
            exitIndex + 1,
            secondsLeft.ToString("0.0"));
        return baseStr.NullOrEmpty() ? countdown : baseStr + "\n" + countdown;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref waveId, "waveId", -1);
        Scribe_Values.Look(ref exitIndex, "exitIndex", -1);
    }
}

internal static class SubterraneanAssaultTuning
{
    // Locked K-E0 / K-E3 budget & troop sizing constants (TBD-3.9, TBD-3.10).
    internal const int DrillBudgetSharePercent = 24;
    internal const int MinDrillBudget = 100;
    internal const int MinStandardExitBudget = 200;
    internal const int MinTroopersPerStandardExit = 2;
    internal const int DefaultMaxExits = 3;
    internal const int MaxAllowedExits = 3;

    // Synchronized emergence warning window (~10..15 real seconds at 1x).
    internal const int MinEmergeDelayTicks = 600;
    internal const int MaxEmergeDelayTicks = 900;

    // Placement geometry (K-E3 & EC-07).
    internal const int TowerExclusionRadius = 5;
    internal const int TowerExclusionRadiusSq = TowerExclusionRadius * TowerExclusionRadius;
    internal const int PreferredMinDistFromTower = 12;
    internal const int PreferredMaxDistFromTower = 32;
    internal const int InnerFallbackMinDistFromTower = 8;
    internal const int MinExitSpacing = 15;
    internal const int MinExitSpacingSq = MinExitSpacing * MinExitSpacing;
    internal const int PowerFacilityCandidateRadius = 4;
    internal const int HeatingFacilityCandidateRadius = 4;
    internal const int DefenseFacilityCandidateRadius = 5;
    internal const int RevalidationSearchRadius = 6;
    internal const int PawnSpawnRadius = 2;
    internal const int MinWalkableNeighbors = 2;
    internal const int MapEdgeMargin = 2;

    // Explicit commissar exclusion guard (K-E0 §5.1).
    internal const string ExcludedCommissarDefName = "LastAutumn_KingdomEliteCommissar";

    // Chance to pick a RatkinDemonMan (120) over RatkinEliteSoldier (100) during main roster fill.
    internal const float DemonManFillChance = 0.50f;

    internal static int ComputeDefaultDrillBudget(int finalPoints) =>
        (Math.Max(0, finalPoints) * DrillBudgetSharePercent) / 100;

    internal static int ComputeMaxExitsSupportedByBudget(int drillBudget, int maxExits)
    {
        int cappedMax = Mathf.Clamp(maxExits, 1, MaxAllowedExits);
        if (drillBudget < MinDrillBudget)
            return 0;
        if (drillBudget < MinStandardExitBudget)
            return 1; // Special single-trooper case for 100 <= D < 200.

        int byBudget = drillBudget / MinStandardExitBudget;
        return Math.Min(cappedMax, byBudget);
    }

    internal static bool IsExcludedKind(PawnKindDef kind) =>
        kind == null || string.Equals(kind.defName, ExcludedCommissarDefName, StringComparison.Ordinal);

    internal static PawnKindDef ResolveBaseTrooperKind()
    {
        PawnKindDef elite = NewRatkin.RatkinPawnKindDefOf.RatkinEliteSoldier
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinEliteSoldier");
        if (!IsExcludedKind(elite))
            return elite;

        PawnKindDef knight = DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinKnight");
        if (!IsExcludedKind(knight))
            return knight;

        PawnKindDef soldier = LastAutumnDefs.RatkinSoldier ?? NewRatkin.RatkinPawnKindDefOf.RatkinSoldier;
        return !IsExcludedKind(soldier) ? soldier : null;
    }

    internal static PawnKindDef ResolveUpgradedTrooperKind()
    {
        PawnKindDef demoman = NewRatkin.RatkinPawnKindDefOf.RatkinDemonMan
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinDemonMan");
        if (!IsExcludedKind(demoman))
            return demoman;

        return ResolveBaseTrooperKind();
    }

    internal static int GetTrooperCost(PawnKindDef kind)
    {
        if (kind == null)
            return MinDrillBudget;

        int cost = Mathf.RoundToInt(kind.combatPower);
        return Math.Max(1, cost);
    }

    /// <summary>
    /// Builds deterministic-budget squad rosters across all exits per TBD-3.9:
    /// - 100 &lt;= D &lt; 200 (1 exit): single affordable assault trooper.
    /// - D &gt;= 200 * E: reserves 2 base (100pt) troopers per exit, splits remainder evenly across exits,
    ///   then fills additional troopers and upgrades 100pt slots to 120pt troopers within each exit's budget.
    /// Guarantees totalSpent &lt;= drillBudget and excludes elite commissars.
    /// </summary>
    internal static bool TryBuildExitRosters(
        int drillBudget,
        int exitCount,
        out List<List<PawnKindDef>> rosters,
        out int[] exitBudgets,
        out int[] exitSpents,
        out int totalSpent)
    {
        rosters = null;
        exitBudgets = null;
        exitSpents = null;
        totalSpent = 0;

        if (drillBudget < MinDrillBudget || exitCount <= 0)
            return false;

        PawnKindDef baseKind = ResolveBaseTrooperKind();
        PawnKindDef upgradeKind = ResolveUpgradedTrooperKind() ?? baseKind;
        if (baseKind == null)
            return false;

        int baseCost = GetTrooperCost(baseKind);
        int upgradeCost = GetTrooperCost(upgradeKind);
        if (upgradeCost < baseCost)
        {
            (baseKind, upgradeKind) = (upgradeKind, baseKind);
            (baseCost, upgradeCost) = (upgradeCost, baseCost);
        }

        int upgradeDelta = upgradeCost - baseCost;
        if (drillBudget < baseCost)
            return false;

        // Special single-trooper case (100 <= D < 200): 1 exit, 1 affordable trooper.
        if (drillBudget < baseCost * MinTroopersPerStandardExit)
        {
            if (exitCount != 1)
                return false;

            PawnKindDef chosen = upgradeKind != baseKind && drillBudget >= upgradeCost && Rand.Chance(DemonManFillChance)
                ? upgradeKind
                : baseKind;
            int cost = GetTrooperCost(chosen);

            rosters = new List<List<PawnKindDef>>(1) { new List<PawnKindDef> { chosen } };
            exitBudgets = new[] { drillBudget };
            exitSpents = new[] { cost };
            totalSpent = cost;
            return cost <= drillBudget;
        }

        int minTotalForExits = exitCount * MinTroopersPerStandardExit * baseCost;
        if (drillBudget < minTotalForExits)
            return false;

        int remainder = drillBudget - minTotalForExits;
        int evenExtra = remainder / exitCount;
        int leftoverExtra = remainder % exitCount;

        rosters = new List<List<PawnKindDef>>(exitCount);
        exitBudgets = new int[exitCount];
        exitSpents = new int[exitCount];

        for (int i = 0; i < exitCount; i++)
        {
            int extraForExit = evenExtra + (i < leftoverExtra ? 1 : 0);
            int budgetForExit = MinTroopersPerStandardExit * baseCost + extraForExit;
            exitBudgets[i] = budgetForExit;

            var squad = new List<PawnKindDef> { baseKind, baseKind };
            int spent = MinTroopersPerStandardExit * baseCost;
            int rem = budgetForExit - spent;

            // Phase 1: fill additional troopers while affordable.
            while (rem >= baseCost)
            {
                bool pickUpgrade = upgradeKind != baseKind &&
                                   rem >= upgradeCost &&
                                   Rand.Chance(DemonManFillChance);
                PawnKindDef nextKind = pickUpgrade ? upgradeKind : baseKind;
                int nextCost = pickUpgrade ? upgradeCost : baseCost;
                squad.Add(nextKind);
                spent += nextCost;
                rem -= nextCost;
            }

            // Phase 2: spend leftover upgrade deltas by promoting 100pt troopers to 120pt troopers.
            if (upgradeDelta > 0 && upgradeKind != baseKind && rem >= upgradeDelta)
            {
                for (int j = 0; j < squad.Count && rem >= upgradeDelta; j++)
                {
                    if (squad[j] == baseKind)
                    {
                        squad[j] = upgradeKind;
                        spent += upgradeDelta;
                        rem -= upgradeDelta;
                    }
                }
            }

            exitSpents[i] = spent;
            totalSpent += spent;
            rosters.Add(squad);
        }

        // Hard safety verification: never exceed drillBudget or include excluded kinds.
        if (totalSpent > drillBudget)
            return false;

        for (int i = 0; i < rosters.Count; i++)
        {
            for (int j = 0; j < rosters[i].Count; j++)
            {
                if (IsExcludedKind(rosters[i][j]))
                    return false;
            }
        }

        return true;
    }
}

public sealed class SubterraneanExitRecord : IExposable
{
    public int exitIndex;
    public IntVec3 plannedCell = IntVec3.Invalid;
    public IntVec3 actualCell = IntVec3.Invalid;
    public string selectionCategory;
    public SubterraneanTunnelSpawner spawnerRef;
    public List<PawnKindDef> plannedPawnKinds = new();
    public int allocatedPoints;
    public int spentPoints;
    public bool emerged;
    public bool cancelledOrMerged;
    public int mergedIntoExitIndex = -1;
    public NewRatkin.Building_GuerrillaTunnel spawnedTunnel;
    public List<Pawn> spawnedPawns = new();

    public void ExposeData()
    {
        Scribe_Values.Look(ref exitIndex, "exitIndex", 0);
        Scribe_Values.Look(ref plannedCell, "plannedCell", IntVec3.Invalid);
        Scribe_Values.Look(ref actualCell, "actualCell", IntVec3.Invalid);
        Scribe_Values.Look(ref selectionCategory, "selectionCategory");
        Scribe_References.Look(ref spawnerRef, "spawnerRef");
        Scribe_Collections.Look(ref plannedPawnKinds, "plannedPawnKinds", LookMode.Def);
        Scribe_Values.Look(ref allocatedPoints, "allocatedPoints", 0);
        Scribe_Values.Look(ref spentPoints, "spentPoints", 0);
        Scribe_Values.Look(ref emerged, "emerged", false);
        Scribe_Values.Look(ref cancelledOrMerged, "cancelledOrMerged", false);
        Scribe_Values.Look(ref mergedIntoExitIndex, "mergedIntoExitIndex", -1);
        Scribe_References.Look(ref spawnedTunnel, "spawnedTunnel");
        Scribe_Collections.Look(ref spawnedPawns, "spawnedPawns", LookMode.Reference);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            plannedPawnKinds ??= new List<PawnKindDef>();
            spawnedPawns ??= new List<Pawn>();
            plannedPawnKinds.RemoveAll(k => k == null);
            spawnedPawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class SubterraneanAssaultWave : IExposable
{
    public int waveId;
    public float rawThreatPoints;
    public float waveMultiplier = 1f;
    public float powerShiftMultiplier = 1f;
    public int finalPoints;
    public int allocatedBudget;
    public int totalPlannedSpent;
    public int emergeTick;
    public bool flaresSpawned;
    public bool emerged;
    public List<SubterraneanExitRecord> exits = new();

    public bool IsPendingEmergence => !emerged;

    public int TicksUntilEmerge => Math.Max(0, emergeTick - Find.TickManager.TicksGame);

    public int TotalPlannedTroopers
    {
        get
        {
            int total = 0;
            for (int i = 0; i < exits.Count; i++)
                total += exits[i].plannedPawnKinds?.Count ?? 0;
            return total;
        }
    }

    public int TotalSpawnedTroopers
    {
        get
        {
            int total = 0;
            for (int i = 0; i < exits.Count; i++)
                total += exits[i].spawnedPawns?.Count ?? 0;
            return total;
        }
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref waveId, "waveId", 0);
        Scribe_Values.Look(ref rawThreatPoints, "rawThreatPoints", 0f);
        Scribe_Values.Look(ref waveMultiplier, "waveMultiplier", 1f);
        Scribe_Values.Look(ref powerShiftMultiplier, "powerShiftMultiplier", 1f);
        Scribe_Values.Look(ref finalPoints, "finalPoints", 0);
        Scribe_Values.Look(ref allocatedBudget, "allocatedBudget", 0);
        Scribe_Values.Look(ref totalPlannedSpent, "totalPlannedSpent", 0);
        Scribe_Values.Look(ref emergeTick, "emergeTick", 0);
        Scribe_Values.Look(ref flaresSpawned, "flaresSpawned", false);
        Scribe_Values.Look(ref emerged, "emerged", false);
        Scribe_Collections.Look(ref exits, "exits", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            exits ??= new List<SubterraneanExitRecord>();
            exits.RemoveAll(e => e == null);
        }
    }
}

public sealed class MapComponent_KingdomSubterraneanAssault : MapComponent
{
    private const int MaxStoredCompletedWaves = 8;

    private int nextWaveId = 1;
    private List<SubterraneanAssaultWave> waves = new();

    public MapComponent_KingdomSubterraneanAssault(Map map) : base(map)
    {
    }

    internal IReadOnlyList<SubterraneanAssaultWave> Waves => waves;

    internal bool HasPendingWave
    {
        get
        {
            for (int i = 0; i < waves.Count; i++)
            {
                if (waves[i] != null && waves[i].IsPendingEmergence)
                    return true;
            }
            return false;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref nextWaveId, "nextWaveId", 1);
        Scribe_Collections.Look(ref waves, "waves", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            waves ??= new List<SubterraneanAssaultWave>();
            waves.RemoveAll(w => w == null);
        }
    }

    public override void MapComponentTick()
    {
        if (waves.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        for (int i = 0; i < waves.Count; i++)
        {
            SubterraneanAssaultWave wave = waves[i];
            if (wave == null || wave.emerged)
                continue;

            if (now >= wave.emergeTick)
                ExecuteWaveEmergence(wave);
        }
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || !HasPendingWave)
            return;

        float pulse = 0.60f + 0.40f * Mathf.Sin(Time.realtimeSinceStartup * 7f);
        Color ringColor = new Color(1f, 0.25f, 0.14f, pulse);

        for (int i = 0; i < waves.Count; i++)
        {
            SubterraneanAssaultWave wave = waves[i];
            if (wave == null || !wave.IsPendingEmergence)
                continue;

            for (int j = 0; j < wave.exits.Count; j++)
            {
                SubterraneanExitRecord exit = wave.exits[j];
                if (exit == null || exit.emerged || !exit.plannedCell.IsValid)
                    continue;

                IntVec3 cell = exit.plannedCell;
                GenDraw.DrawRadiusRing(cell, 2.4f, ringColor);
                Vector3 center = cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays);
                GenDraw.DrawCircleOutline(center, 1.15f + 0.2f * pulse, SimpleColor.Red);
            }
        }
    }

    public override void MapComponentOnGUI()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected || !HasPendingWave)
            return;

        for (int i = 0; i < waves.Count; i++)
        {
            SubterraneanAssaultWave wave = waves[i];
            if (wave == null || !wave.IsPendingEmergence)
                continue;

            float secondsLeft = wave.TicksUntilEmerge / (float)GenTicks.TicksPerRealSecond;
            string timeText = secondsLeft.ToString("0.0");

            for (int j = 0; j < wave.exits.Count; j++)
            {
                SubterraneanExitRecord exit = wave.exits[j];
                if (exit == null || exit.emerged || !exit.plannedCell.IsValid)
                    continue;

                Vector2 screenPos = GenMapUI.LabelDrawPosFor(exit.plannedCell);
                string label = "LastAutumn_SubterraneanExitOverlayLabel".Translate(exit.exitIndex + 1, timeText);
                GenMapUI.DrawThingLabel(screenPos, label, new Color(1f, 0.36f, 0.22f));
            }
        }
    }

    internal static MapComponent_KingdomSubterraneanAssault GetOrCreate(Map targetMap)
    {
        if (targetMap == null)
            return null;

        MapComponent_KingdomSubterraneanAssault comp = targetMap.GetComponent<MapComponent_KingdomSubterraneanAssault>();
        if (comp == null)
        {
            comp = new MapComponent_KingdomSubterraneanAssault(targetMap);
            targetMap.components.Add(comp);
        }
        return comp;
    }

    /// <summary>
    /// Feasibility pre-check usable by future K-E0 combined-raid orchestrator before spawning any component.
    /// </summary>
    internal bool CanExecuteWithBudget(int allocatedDrillBudget, int maxExits, out int feasibleExitCount)
    {
        feasibleExitCount = 0;
        int desired = SubterraneanAssaultTuning.ComputeMaxExitsSupportedByBudget(allocatedDrillBudget, maxExits);
        if (desired <= 0)
            return false;

        List<SelectedExitCandidate> candidates = SelectExitCells(desired);
        feasibleExitCount = candidates.Count;
        return feasibleExitCount > 0;
    }

    /// <summary>
    /// Standalone / Debug entry point: evaluates Chapter 5 §2.2 points once, allocates K-E0's 24% drill share D,
    /// and launches synchronized multi-point subterranean assault.
    /// </summary>
    internal static bool TryTriggerSubterraneanAssault(
        Map homeMapOverride,
        float waveMultiplier,
        int maxExits,
        bool spawnFlares,
        out SubterraneanAssaultWave createdWave,
        out string failReason)
    {
        createdWave = null;
        failReason = null;

        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(homeMapOverride);
        if (homeMap == null)
        {
            failReason = "LastAutumn_SubterraneanFailNoHomeMap".Translate();
            return false;
        }

        if ((Find.Storyteller?.difficulty?.threatScale ?? 1f) <= 0f)
        {
            failReason = "LastAutumn_SubterraneanFailZeroThreatScale".Translate();
            return false;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        FactionPowerShift kingdomShift = campaign?.Project144KingdomPowerShift ?? FactionPowerShift.Normal;
        float powerShiftMult = LastAutumnThreatPoints.GetPowerShiftMultiplier(kingdomShift);

        float finalPointsFloat = LastAutumnThreatPoints.EvaluateChapter5WavePoints(
            homeMap, waveMultiplier, powerShiftMult, out float rawPoints);
        int finalPoints = Mathf.FloorToInt(finalPointsFloat);
        int drillBudget = SubterraneanAssaultTuning.ComputeDefaultDrillBudget(finalPoints);

        MapComponent_KingdomSubterraneanAssault comp = GetOrCreate(homeMap);
        return comp.TryTriggerWithBudget(
            rawPoints,
            waveMultiplier,
            powerShiftMult,
            finalPoints,
            allocatedDrillBudget: drillBudget,
            maxExits: maxExits,
            spawnFlares: spawnFlares,
            out createdWave,
            out failReason);
    }

    /// <summary>
    /// Budgeted entry point shared with future K-E0 combined-raid orchestrator and debug presets.
    /// Never multiplies allocatedDrillBudget by 24% again.
    /// </summary>
    internal bool TryTriggerWithBudget(
        float rawPoints,
        float waveMultiplier,
        float powerShiftMultiplier,
        int finalPoints,
        int allocatedDrillBudget,
        int maxExits,
        bool spawnFlares,
        out SubterraneanAssaultWave createdWave,
        out string failReason,
        List<SelectedExitCandidate> plannedExits = null)
    {
        createdWave = null;
        failReason = null;

        if (map == null || !Find.Maps.Contains(map))
        {
            failReason = "LastAutumn_SubterraneanFailNoHomeMap".Translate();
            return false;
        }

        if (allocatedDrillBudget < SubterraneanAssaultTuning.MinDrillBudget)
        {
            failReason = "LastAutumn_SubterraneanFailLowBudget".Translate(
                allocatedDrillBudget, SubterraneanAssaultTuning.MinDrillBudget);
            return false;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            failReason = "LastAutumn_SubterraneanFailNoFaction".Translate();
            return false;
        }

        if (LastAutumnDefs.LastAutumn_SubterraneanTunnelSpawner == null ||
            NewRatkin.RatkinBuildingDefOf.RK_GuerrillaTunnel == null)
        {
            failReason = "LastAutumn_SubterraneanFailMissingDefs".Translate();
            return false;
        }

        int desiredExits = SubterraneanAssaultTuning.ComputeMaxExitsSupportedByBudget(allocatedDrillBudget, maxExits);
        if (desiredExits <= 0)
        {
            failReason = "LastAutumn_SubterraneanFailLowBudget".Translate(
                allocatedDrillBudget, SubterraneanAssaultTuning.MinDrillBudget);
            return false;
        }

        // Select all exit locations BEFORE creating any warning spawners, flares, or letters.
        List<SelectedExitCandidate> selectedExits = plannedExits ?? SelectExitCells(desiredExits);
        if (selectedExits.Count == 0)
        {
            failReason = "LastAutumn_SubterraneanFailNoSafeCell".Translate();
            return false;
        }

        // Keep total budget unchanged and re-allocate rosters across the actual selected exit count.
        if (!SubterraneanAssaultTuning.TryBuildExitRosters(
                allocatedDrillBudget,
                selectedExits.Count,
                out List<List<PawnKindDef>> rosters,
                out int[] exitBudgets,
                out int[] exitSpents,
                out int totalSpent))
        {
            failReason = "LastAutumn_SubterraneanFailLowBudget".Translate(
                allocatedDrillBudget, SubterraneanAssaultTuning.MinDrillBudget);
            return false;
        }

        int now = Find.TickManager.TicksGame;
        int delayTicks = Rand.RangeInclusive(
            SubterraneanAssaultTuning.MinEmergeDelayTicks,
            SubterraneanAssaultTuning.MaxEmergeDelayTicks);
        int emergeTick = now + delayTicks;
        int waveId = nextWaveId++;

        var wave = new SubterraneanAssaultWave
        {
            waveId = waveId,
            rawThreatPoints = rawPoints,
            waveMultiplier = waveMultiplier,
            powerShiftMultiplier = powerShiftMultiplier,
            finalPoints = finalPoints,
            allocatedBudget = allocatedDrillBudget,
            totalPlannedSpent = totalSpent,
            emergeTick = emergeTick,
            flaresSpawned = false,
            emerged = false
        };

        var warningLookTargets = new List<GlobalTargetInfo>(selectedExits.Count);
        for (int i = 0; i < selectedExits.Count; i++)
        {
            SelectedExitCandidate chosen = selectedExits[i];
            var spawner = (SubterraneanTunnelSpawner)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_SubterraneanTunnelSpawner);
            spawner.waveId = waveId;
            spawner.exitIndex = i;
            spawner.SetCustomEmergeTick(emergeTick);
            GenSpawn.Spawn(spawner, chosen.Cell, map, WipeMode.Vanish);

            var exitRecord = new SubterraneanExitRecord
            {
                exitIndex = i,
                plannedCell = chosen.Cell,
                actualCell = IntVec3.Invalid,
                selectionCategory = chosen.CategoryLabel,
                spawnerRef = spawner,
                plannedPawnKinds = rosters[i],
                allocatedPoints = exitBudgets[i],
                spentPoints = exitSpents[i],
                emerged = false,
                cancelledOrMerged = false,
                mergedIntoExitIndex = -1
            };
            wave.exits.Add(exitRecord);
            warningLookTargets.Add(new GlobalTargetInfo(spawner));
        }

        if (spawnFlares && !wave.flaresSpawned)
        {
            GameComponent_KingdomCounterBattery.SpawnKingdomWaveFlares(map);
            wave.flaresSpawned = true;
        }

        waves.Add(wave);
        TrimCompletedWavesHistory();
        createdWave = wave;

        SendWarningLetter(wave, warningLookTargets, delayTicks);
        Find.TickManager?.slower?.SignalForceNormalSpeedShort();

        Log.Message(
            $"[Last Autumn][Subterranean] Wave #{wave.waveId} warning spawned: raw={rawPoints:F1}, waveMult={waveMultiplier:F2}, " +
            $"powerShift={powerShiftMultiplier:F2}, final={finalPoints}, drillBudget={allocatedDrillBudget}, " +
            $"spent={totalSpent}/{allocatedDrillBudget}, exits={wave.exits.Count}, troopers={wave.TotalPlannedTroopers}, " +
            $"emergeTick={emergeTick} (+{delayTicks} ticks).");
        return true;
    }

    // --- Batch emergence, revalidation, merge fallback, and independent Lord creation ---

    private void ExecuteWaveEmergence(SubterraneanAssaultWave wave)
    {
        if (wave == null || wave.emerged)
            return;

        wave.emerged = true;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            CleanupWaveSpawners(wave);
            return;
        }

        // 1. Clean up any remaining warning spawners (and their audio sustainers) before placing tunnels.
        CleanupWaveSpawners(wave);

        // 2. Batch-revalidate every exit point. If a planned cell became blocked, try nearby safe cells first.
        var reservedTunnelCells = new HashSet<IntVec3>();
        var pendingRosterByExit = new List<List<PawnKindDef>>(wave.exits.Count);
        var failedExitIndices = new List<int>();
        var validExitIndices = new List<int>();

        for (int i = 0; i < wave.exits.Count; i++)
        {
            SubterraneanExitRecord exit = wave.exits[i];
            pendingRosterByExit.Add(new List<PawnKindDef>(exit.plannedPawnKinds));

            if (exit.emerged)
                continue;

            IntVec3 resolved = ResolveRevalidatedExitCell(exit.plannedCell, reservedTunnelCells);
            if (resolved.IsValid)
            {
                exit.actualCell = resolved;
                reservedTunnelCells.Add(resolved);
                validExitIndices.Add(i);
            }
            else
            {
                exit.actualCell = IntVec3.Invalid;
                failedExitIndices.Add(i);
            }
        }

        // 3. Merge any blocked exit's squad into another valid already-warned exit with capacity;
        //    if no safe exit exists at all, cancel unplaceable units without throwing or overwriting buildings.
        int mergedUnits = 0;
        int cancelledUnits = 0;
        for (int f = 0; f < failedExitIndices.Count; f++)
        {
            int failedIdx = failedExitIndices[f];
            SubterraneanExitRecord failedExit = wave.exits[failedIdx];
            failedExit.cancelledOrMerged = true;
            failedExit.emerged = true;

            int targetIdx = PickBestMergeTargetExit(wave, validExitIndices, pendingRosterByExit);
            if (targetIdx >= 0)
            {
                failedExit.mergedIntoExitIndex = wave.exits[targetIdx].exitIndex;
                pendingRosterByExit[targetIdx].AddRange(pendingRosterByExit[failedIdx]);
                mergedUnits += pendingRosterByExit[failedIdx].Count;
                pendingRosterByExit[failedIdx].Clear();
            }
            else
            {
                cancelledUnits += pendingRosterByExit[failedIdx].Count;
                pendingRosterByExit[failedIdx].Clear();
            }
        }

        // 4. Spawn tunnels, squads, TravelWarmth (§2.3), and an independent assault Lord per valid exit.
        var emergedTargets = new List<GlobalTargetInfo>(validExitIndices.Count);
        int totalSpawned = 0;

        for (int v = 0; v < validExitIndices.Count; v++)
        {
            int idx = validExitIndices[v];
            SubterraneanExitRecord exit = wave.exits[idx];
            List<PawnKindDef> finalRoster = pendingRosterByExit[idx];

            NewRatkin.Building_GuerrillaTunnel tunnel = LastAutumnTunnelSpawner.SpawnSilentGuerrillaTunnel(
                map, exit.actualCell, kingdom);
            exit.spawnedTunnel = tunnel;
            exit.emerged = true;

            if (tunnel != null)
                emergedTargets.Add(new GlobalTargetInfo(tunnel));
            else
                emergedTargets.Add(new GlobalTargetInfo(exit.actualCell, map));

            var exitPawns = new List<Pawn>(finalRoster.Count);
            for (int p = 0; p < finalRoster.Count; p++)
            {
                PawnKindDef kind = finalRoster[p];
                if (SubterraneanAssaultTuning.IsExcludedKind(kind))
                    continue;

                if (!TryFindPawnSpawnCellNear(exit.actualCell, out IntVec3 spawnCell))
                {
                    cancelledUnits++;
                    continue;
                }

                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    kind,
                    kingdom,
                    PawnGenerationContext.NonPlayer,
                    tile: map.Tile,
                    mustBeCapableOfViolence: true,
                    allowDowned: false,
                    forceGenerateNewPawn: true,
                    developmentalStages: DevelopmentalStage.Adult));
                if (pawn == null)
                    continue;

                GenSpawn.Spawn(pawn, spawnCell, map, Rot4.Random);
                RefillCombatNeeds(pawn);
                exitPawns.Add(pawn);
                exit.spawnedPawns.Add(pawn);
            }

            if (exitPawns.Count > 0)
            {
                SoundDefOf.CryptosleepCasket_Eject.PlayOneShot(new TargetInfo(exit.actualCell, map));

                // Apply §2.3 TravelWarmth (12h default) uniformly to every burrowing squad.
                TravelWarmth.Equip(map, exitPawns, caravan: false);

                // Independent Lord per exit: immediate local assault, no bomb-planting, no follow-up raid, no commissar lock.
                var lordJob = new LordJob_AssaultColony(
                    kingdom,
                    canKidnap: false,
                    canTimeoutOrFlee: true,
                    sappers: false,
                    useAvoidGridSmart: true,
                    canSteal: false);
                LordMaker.MakeNewLord(kingdom, lordJob, map, exitPawns);
                totalSpawned += exitPawns.Count;
            }
        }

        if (emergedTargets.Count > 0 && totalSpawned > 0)
        {
            Messages.Message(
                "LastAutumn_SubterraneanEmergedMessage".Translate(emergedTargets.Count, totalSpawned),
                new LookTargets(emergedTargets),
                MessageTypeDefOf.ThreatBig);
        }

        Log.Message(
            $"[Last Autumn][Subterranean] Wave #{wave.waveId} emerged: validExits={validExitIndices.Count}/{wave.exits.Count}, " +
            $"spawnedTroopers={totalSpawned}, mergedUnits={mergedUnits}, cancelledUnits={cancelledUnits}.");
    }

    private static void CleanupWaveSpawners(SubterraneanAssaultWave wave)
    {
        for (int i = 0; i < wave.exits.Count; i++)
        {
            SubterraneanTunnelSpawner spawner = wave.exits[i].spawnerRef;
            if (spawner != null && !spawner.Destroyed)
                spawner.EndSustainerAndVanish();
            wave.exits[i].spawnerRef = null;
        }
    }

    private IntVec3 ResolveRevalidatedExitCell(IntVec3 plannedCell, HashSet<IntVec3> reservedCells)
    {
        List<CellRect> towerRects = CollectEnergyTowerRects();
        if (plannedCell.IsValid &&
            !reservedCells.Contains(plannedCell) &&
            IsCellSafeForTunnelSpawn(plannedCell, towerRects, allowThickRoof: true))
        {
            return plannedCell;
        }

        for (int r = 1; r <= SubterraneanAssaultTuning.RevalidationSearchRadius; r++)
        {
            var ring = new List<IntVec3>();
            foreach (IntVec3 c in GenRadial.RadialCellsAround(plannedCell, r, useCenter: false))
            {
                if (!c.InBounds(map) || reservedCells.Contains(c))
                    continue;
                if (IsCellSafeForTunnelSpawn(c, towerRects, allowThickRoof: true))
                    ring.Add(c);
            }

            if (ring.Count > 0)
                return ring.RandomElement();
        }

        return IntVec3.Invalid;
    }

    private int PickBestMergeTargetExit(
        SubterraneanAssaultWave wave,
        List<int> validExitIndices,
        List<List<PawnKindDef>> pendingRosters)
    {
        int bestIdx = -1;
        int bestScore = int.MinValue;

        for (int i = 0; i < validExitIndices.Count; i++)
        {
            int idx = validExitIndices[i];
            IntVec3 cell = wave.exits[idx].actualCell;
            int capacity = CountWalkableSpawnCellsAround(cell, SubterraneanAssaultTuning.PawnSpawnRadius + 1);
            if (capacity <= 0)
                continue;

            // Prefer exits with more free nearby spawn cells relative to already queued troopers.
            int score = capacity * 4 - pendingRosters[idx].Count * 3;
            if (score > bestScore)
            {
                bestScore = score;
                bestIdx = idx;
            }
        }

        return bestIdx;
    }

    private bool TryFindPawnSpawnCellNear(IntVec3 tunnelCell, out IntVec3 result)
    {
        List<CellRect> towerRects = CollectEnergyTowerRects();

        for (int radius = 1; radius <= SubterraneanAssaultTuning.PawnSpawnRadius + 2; radius++)
        {
            if (CellFinder.TryFindRandomCellNear(
                    tunnelCell,
                    map,
                    radius,
                    c => c.InBounds(map) &&
                         c.Standable(map) &&
                         !c.Fogged(map) &&
                         !IsInsideAnyTowerBody(c, towerRects) &&
                         map.reachability.CanReach(tunnelCell, c, Verse.AI.PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly),
                    out result))
            {
                return true;
            }
        }

        if (tunnelCell.InBounds(map) && tunnelCell.Standable(map) && !IsInsideAnyTowerBody(tunnelCell, towerRects))
        {
            result = tunnelCell;
            return true;
        }

        result = IntVec3.Invalid;
        return false;
    }

    private static void RefillCombatNeeds(Pawn pawn)
    {
        Need rest = pawn.needs?.TryGetNeed(NeedDefOf.Rest);
        if (rest != null)
            rest.CurLevel = rest.MaxLevel;

        Need food = pawn.needs?.TryGetNeed(NeedDefOf.Food);
        if (food != null)
            food.CurLevel = food.MaxLevel;
    }

    // --- Multi-point site selection (12..32 ring, 3 thematic buckets, EC-07 fallback, >=15 spacing) ---

    internal readonly struct SelectedExitCandidate(IntVec3 cell, int categoryId, string categoryLabel, Room room, float angleDeg)
    {
        public readonly IntVec3 Cell = cell;
        public readonly int CategoryId = categoryId;
        public readonly string CategoryLabel = categoryLabel;
        public readonly Room Room = room;
        public readonly float AngleDeg = angleDeg;
    }

    internal List<SelectedExitCandidate> SelectExitCells(int desiredCount)
    {
        var chosen = new List<SelectedExitCandidate>(desiredCount);
        if (desiredCount <= 0 || map == null)
            return chosen;

        List<CellRect> towerRects = CollectEnergyTowerRects();
        IntVec3 anchor = ResolveAnchorCell(towerRects);
        Room towerIndoorRoom = ResolveTowerIndoorRoom(anchor, towerRects);

        // Tier 1A: Preferred 12..32 ring around Energy Tower — thematic buckets (Power / Heating / Inner Defense).
        var thematicPool = BuildPreferredThematicCandidates(anchor, towerRects, towerIndoorRoom);
        PickDispersedFromPool(thematicPool, chosen, desiredCount, anchor);
        if (chosen.Count >= desiredCount)
            return chosen;

        // Tier 1B (EC-07 Step 1): Preferred 12..32 & inner 8..32 open ground / non-tower rooms (no thick rock roof).
        var innerOpenPool = BuildRingOpenAndRoomCandidates(
            anchor,
            SubterraneanAssaultTuning.InnerFallbackMinDistFromTower,
            SubterraneanAssaultTuning.PreferredMaxDistFromTower,
            towerRects,
            towerIndoorRoom,
            requireIndoor: false,
            allowThickRoof: false,
            categoryId: 4,
            categoryLabel: "InnerRing");
        PickDispersedFromPool(innerOpenPool, chosen, desiredCount, anchor);
        if (chosen.Count >= desiredCount)
            return chosen;

        // Tier 2 (EC-07 Step 2): Indoor non-tower rooms anywhere on the map (no thick rock roof).
        var indoorFallbackPool = BuildMapWideCandidates(
            anchor, towerRects, towerIndoorRoom, requireIndoor: true, allowThickRoof: false,
            categoryId: 5, categoryLabel: "IndoorFallback");
        PickDispersedFromPool(indoorFallbackPool, chosen, desiredCount, anchor);
        if (chosen.Count >= desiredCount)
            return chosen;

        // Tier 3 (EC-07 Step 3): Outer any standable cell anywhere on the map (no thick rock roof).
        var outerFallbackPool = BuildMapWideCandidates(
            anchor, towerRects, towerIndoorRoom, requireIndoor: false, allowThickRoof: false,
            categoryId: 6, categoryLabel: "OuterFallback");
        PickDispersedFromPool(outerFallbackPool, chosen, desiredCount, anchor);
        if (chosen.Count >= desiredCount)
            return chosen;

        // Tier 4 (EC-07 Emergency): Any safe standable cell outside tower + 5-cell exclusion, permitting thick roof.
        var mountainFallbackPool = BuildMapWideCandidates(
            anchor, towerRects, towerIndoorRoom, requireIndoor: false, allowThickRoof: true,
            categoryId: 7, categoryLabel: "MountainFallback");
        PickDispersedFromPool(mountainFallbackPool, chosen, desiredCount, anchor);

        return chosen;
    }

    private List<SelectedExitCandidate> BuildPreferredThematicCandidates(
        IntVec3 anchor,
        List<CellRect> towerRects,
        Room towerIndoorRoom)
    {
        var candidates = new List<SelectedExitCandidate>();
        var seen = new HashSet<IntVec3>();
        int minSq = SubterraneanAssaultTuning.PreferredMinDistFromTower * SubterraneanAssaultTuning.PreferredMinDistFromTower;
        int maxSq = SubterraneanAssaultTuning.PreferredMaxDistFromTower * SubterraneanAssaultTuning.PreferredMaxDistFromTower;

        void TryAddNearby(IntVec3 origin, int radius, int categoryId, string categoryLabel)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(origin, radius, useCenter: false))
            {
                if (!c.InBounds(map) || !seen.Add(c))
                    continue;

                int distSq = c.DistanceToSquared(anchor);
                if (distSq < minSq || distSq > maxSq)
                    continue;

                if (towerIndoorRoom != null && c.GetRoom(map) == towerIndoorRoom)
                    continue;

                if (!IsCellSafeForTunnelSpawn(c, towerRects, allowThickRoof: false))
                    continue;

                candidates.Add(CreateCandidate(c, anchor, categoryId, categoryLabel));
            }
        }

        // Bucket 1: Near power grid facilities (power plants, batteries, powered buildings — excluding bare conduits).
        if (map.powerNetManager?.AllNetsListForReading != null)
        {
            List<PowerNet> nets = map.powerNetManager.AllNetsListForReading;
            for (int i = 0; i < nets.Count; i++)
            {
                PowerNet net = nets[i];
                if (net == null)
                    continue;

                if (net.powerComps != null)
                {
                    for (int j = 0; j < net.powerComps.Count; j++)
                    {
                        ThingWithComps parent = net.powerComps[j]?.parent;
                        if (parent == null || !parent.Spawned || parent.Faction != Faction.OfPlayer)
                            continue;

                        TryAddNearby(parent.Position, SubterraneanAssaultTuning.PowerFacilityCandidateRadius, 1, "PowerGrid");
                    }
                }

                if (net.batteryComps != null)
                {
                    for (int j = 0; j < net.batteryComps.Count; j++)
                    {
                        ThingWithComps parent = net.batteryComps[j]?.parent;
                        if (parent == null || !parent.Spawned || parent.Faction != Faction.OfPlayer)
                            continue;

                        TryAddNearby(parent.Position, SubterraneanAssaultTuning.PowerFacilityCandidateRadius, 1, "PowerGrid");
                    }
                }
            }
        }

        // Bucket 2 & 3: Near heating facilities & inner defense structures.
        List<Building> playerBuildings = map.listerBuildings?.allBuildingsColonist;
        if (playerBuildings != null)
        {
            for (int i = 0; i < playerBuildings.Count; i++)
            {
                Building b = playerBuildings[i];
                if (b == null || !b.Spawned || b is Building_EnergyTower)
                    continue;

                if (IsHeatingFacility(b))
                {
                    TryAddNearby(b.Position, SubterraneanAssaultTuning.HeatingFacilityCandidateRadius, 2, "HeatingFacility");
                }
                else if (IsInnerDefenseBuilding(b))
                {
                    TryAddNearby(b.Position, SubterraneanAssaultTuning.DefenseFacilityCandidateRadius, 3, "InnerDefense");
                }
            }
        }

        return candidates;
    }

    private List<SelectedExitCandidate> BuildRingOpenAndRoomCandidates(
        IntVec3 anchor,
        int minDist,
        int maxDist,
        List<CellRect> towerRects,
        Room towerIndoorRoom,
        bool requireIndoor,
        bool allowThickRoof,
        int categoryId,
        string categoryLabel)
    {
        var results = new List<SelectedExitCandidate>();
        int minSq = minDist * minDist;
        int maxSq = maxDist * maxDist;

        int minX = Math.Max(SubterraneanAssaultTuning.MapEdgeMargin, anchor.x - maxDist);
        int maxX = Math.Min(map.Size.x - 1 - SubterraneanAssaultTuning.MapEdgeMargin, anchor.x + maxDist);
        int minZ = Math.Max(SubterraneanAssaultTuning.MapEdgeMargin, anchor.z - maxDist);
        int maxZ = Math.Min(map.Size.z - 1 - SubterraneanAssaultTuning.MapEdgeMargin, anchor.z + maxDist);

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                var c = new IntVec3(x, 0, z);
                int distSq = c.DistanceToSquared(anchor);
                if (distSq < minSq || distSq > maxSq)
                    continue;

                Room room = c.GetRoom(map);
                if (towerIndoorRoom != null && room == towerIndoorRoom)
                    continue;

                if (requireIndoor && c.UsesOutdoorTemperature(map))
                    continue;

                if (!IsCellSafeForTunnelSpawn(c, towerRects, allowThickRoof))
                    continue;

                results.Add(CreateCandidate(c, anchor, categoryId, categoryLabel));
            }
        }

        return results;
    }

    private List<SelectedExitCandidate> BuildMapWideCandidates(
        IntVec3 anchor,
        List<CellRect> towerRects,
        Room towerIndoorRoom,
        bool requireIndoor,
        bool allowThickRoof,
        int categoryId,
        string categoryLabel)
    {
        var results = new List<SelectedExitCandidate>();
        int margin = SubterraneanAssaultTuning.MapEdgeMargin;
        // Stride 2 on very large maps if needed, but full scan for indoor rooms guarantees we don't miss small rooms.
        int step = requireIndoor ? 1 : 2;

        for (int x = margin; x < map.Size.x - margin; x += step)
        {
            for (int z = margin; z < map.Size.z - margin; z += step)
            {
                var c = new IntVec3(x, 0, z);
                Room room = c.GetRoom(map);
                if (towerIndoorRoom != null && room == towerIndoorRoom)
                    continue;

                if (requireIndoor && c.UsesOutdoorTemperature(map))
                    continue;

                if (!IsCellSafeForTunnelSpawn(c, towerRects, allowThickRoof))
                    continue;

                results.Add(CreateCandidate(c, anchor, categoryId, categoryLabel));
            }
        }

        // If stride 2 yielded nothing in outer fallback, perform an exhaustive stride-1 pass.
        if (results.Count == 0 && step > 1)
        {
            for (int x = margin; x < map.Size.x - margin; x++)
            {
                for (int z = margin; z < map.Size.z - margin; z++)
                {
                    var c = new IntVec3(x, 0, z);
                    if (towerIndoorRoom != null && c.GetRoom(map) == towerIndoorRoom)
                        continue;

                    if (!IsCellSafeForTunnelSpawn(c, towerRects, allowThickRoof))
                        continue;

                    results.Add(CreateCandidate(c, anchor, categoryId, categoryLabel));
                }
            }
        }

        return results;
    }

    private SelectedExitCandidate CreateCandidate(IntVec3 cell, IntVec3 anchor, int categoryId, string categoryLabel)
    {
        Room room = cell.GetRoom(map);
        float angle = Mathf.Atan2(cell.z - anchor.z, cell.x - anchor.x) * Mathf.Rad2Deg;
        return new SelectedExitCandidate(cell, categoryId, categoryLabel, room, angle);
    }

    private void PickDispersedFromPool(
        List<SelectedExitCandidate> pool,
        List<SelectedExitCandidate> chosen,
        int desiredCount,
        IntVec3 anchor)
    {
        if (pool == null || pool.Count == 0 || chosen.Count >= desiredCount)
            return;

        // Subsample very dense pools while preserving category & angular coverage for fast selection.
        List<SelectedExitCandidate> working = pool;
        if (pool.Count > 600)
        {
            pool.Shuffle();
            working = pool.GetRange(0, 600);
        }

        while (chosen.Count < desiredCount)
        {
            SelectedExitCandidate best = default;
            float bestScore = float.NegativeInfinity;
            bool found = false;

            for (int i = 0; i < working.Count; i++)
            {
                SelectedExitCandidate cand = working[i];
                if (!SatisfiesMinSpacing(cand.Cell, chosen))
                    continue;

                float score = ScoreCandidate(cand, chosen, anchor);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = cand;
                    found = true;
                }
            }

            if (!found)
                break;

            chosen.Add(best);
        }
    }

    private static bool SatisfiesMinSpacing(IntVec3 cell, List<SelectedExitCandidate> chosen)
    {
        for (int i = 0; i < chosen.Count; i++)
        {
            if (cell.DistanceToSquared(chosen[i].Cell) < SubterraneanAssaultTuning.MinExitSpacingSq)
                return false;
        }
        return true;
    }

    private float ScoreCandidate(SelectedExitCandidate cand, List<SelectedExitCandidate> chosen, IntVec3 anchor)
    {
        float score = Rand.Range(0f, 18f);

        // Mild preference for the ideal 12..32 combat ring around the Energy Tower.
        float dist = cand.Cell.DistanceTo(anchor);
        if (dist >= SubterraneanAssaultTuning.PreferredMinDistFromTower &&
            dist <= SubterraneanAssaultTuning.PreferredMaxDistFromTower)
        {
            score += 22f;
        }

        // Mild bonus for non-tower warm indoor rooms & thematic categories.
        if (cand.CategoryId is 1 or 2 or 3)
            score += 15f;

        bool candIndoor = cand.Room != null && !cand.Room.PsychologicallyOutdoors;
        if (candIndoor)
            score += 8f;

        if (chosen.Count == 0)
            return score;

        // Strongly prefer different rooms, different thematic categories, and opposite/spread angular directions.
        float minAngleDiff = 180f;
        bool sameRoom = false;
        bool sameCategory = false;

        for (int i = 0; i < chosen.Count; i++)
        {
            SelectedExitCandidate existing = chosen[i];
            float diff = Mathf.Abs(Mathf.DeltaAngle(cand.AngleDeg, existing.AngleDeg));
            if (diff < minAngleDiff)
                minAngleDiff = diff;

            if (candIndoor && existing.Room != null && existing.Room == cand.Room)
                sameRoom = true;

            if (cand.CategoryId == existing.CategoryId && cand.CategoryId is 1 or 2 or 3)
                sameCategory = true;
        }

        // Up to +60 pts for wide angular separation (180 deg for 2 exits, 120 deg for 3 exits).
        score += (minAngleDiff / 180f) * 60f;
        if (!sameRoom)
            score += 35f;
        else
            score -= 25f;

        if (!sameCategory && cand.CategoryId is 1 or 2 or 3)
            score += 20f;

        return score;
    }

    private bool IsCellSafeForTunnelSpawn(IntVec3 cell, List<CellRect> towerRects, bool allowThickRoof)
    {
        if (!cell.InBounds(map) ||
            cell.DistanceToEdge(map) < SubterraneanAssaultTuning.MapEdgeMargin ||
            cell.Fogged(map) ||
            !cell.Standable(map))
        {
            return false;
        }

        TerrainDef terrain = cell.GetTerrain(map);
        if (terrain == null || terrain.passability == Traversability.Impassable || terrain.IsWater)
            return false;

        if (!allowThickRoof)
        {
            RoofDef roof = cell.GetRoof(map);
            if (roof != null && roof.isThickRoof)
                return false;
        }

        // Hard exclusion: Energy Tower body and 5-cell radius around it.
        if (IsInsideAnyTowerExclusion(cell, towerRects))
            return false;

        // Must never overwrite player buildings, edifices, or construction frames/blueprints.
        if (cell.GetEdifice(map) != null)
            return false;

        ThingDef tunnelDef = NewRatkin.RatkinBuildingDefOf.RK_GuerrillaTunnel;
        List<Thing> things = cell.GetThingList(map);
        for (int i = 0; i < things.Count; i++)
        {
            Thing t = things[i];
            if (t == null)
                continue;

            if (t is Building_EnergyTower || t is NewRatkin.Building_GuerrillaTunnel || t is NewRatkin.GuerrillaTunnelSpawner)
                return false;

            if (t is Blueprint || t is Frame)
                return false;

            if (tunnelDef != null && GenSpawn.SpawningWipes(tunnelDef, t.def))
                return false;

            if (t is Building b && b.Faction == Faction.OfPlayer && b.def.altitudeLayer >= AltitudeLayer.Building)
                return false;
        }

        // Require enough walkable nearby cells so squads never emerge trapped inside a 1x1 sealed pocket.
        int walkableNeighbors = CountWalkableSpawnCellsAround(cell, SubterraneanAssaultTuning.PawnSpawnRadius);
        return walkableNeighbors >= SubterraneanAssaultTuning.MinWalkableNeighbors;
    }

    private int CountWalkableSpawnCellsAround(IntVec3 center, int radius)
    {
        int count = 0;
        Region centerRegion = center.GetRegion(map, RegionType.Set_Passable);
        foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, useCenter: false))
        {
            if (!c.InBounds(map) || !c.Standable(map) || c.Fogged(map))
                continue;

            if (centerRegion != null)
            {
                if (map.reachability.CanReach(center, c, Verse.AI.PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly))
                    count++;
            }
            else
            {
                count++;
            }
        }
        return count;
    }

    private List<CellRect> CollectEnergyTowerRects()
    {
        var rects = new List<CellRect>(1);
        Building_EnergyTower campaignTower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (campaignTower != null && campaignTower.Spawned && campaignTower.Map == map)
            rects.Add(campaignTower.OccupiedRect());

        List<Building> allBuildings = map.listerBuildings?.allBuildingsColonist;
        if (allBuildings != null)
        {
            for (int i = 0; i < allBuildings.Count; i++)
            {
                if (allBuildings[i] is Building_EnergyTower tower && tower != campaignTower && tower.Spawned)
                    rects.Add(tower.OccupiedRect());
            }
        }

        return rects;
    }

    private IntVec3 ResolveAnchorCell(List<CellRect> towerRects)
    {
        if (towerRects.Count > 0)
            return towerRects[0].CenterCell;

        return map.Center;
    }

    private Room ResolveTowerIndoorRoom(IntVec3 anchor, List<CellRect> towerRects)
    {
        if (towerRects.Count == 0)
            return null;

        Room room = anchor.GetRoom(map);
        return room != null && !room.PsychologicallyOutdoors ? room : null;
    }

    private static bool IsInsideAnyTowerExclusion(IntVec3 cell, List<CellRect> towerRects)
    {
        for (int i = 0; i < towerRects.Count; i++)
        {
            CellRect rect = towerRects[i];
            if (rect.Contains(cell))
                return true;

            if (rect.ClosestDistSquaredTo(cell) <= SubterraneanAssaultTuning.TowerExclusionRadiusSq)
                return true;
        }
        return false;
    }

    private static bool IsInsideAnyTowerBody(IntVec3 cell, List<CellRect> towerRects)
    {
        for (int i = 0; i < towerRects.Count; i++)
        {
            if (towerRects[i].Contains(cell))
                return true;
        }
        return false;
    }

    private static bool IsHeatingFacility(Building b)
    {
        return b is Building_SteamHub
            || b is Building_OverloadedSteamHub
            || b is Building_Radiator
            || b is Building_WaterTank
            || b.TryGetComp<CompTempControl>() != null;
    }

    private static bool IsInnerDefenseBuilding(Building b)
    {
        if (b is Building_Turret || b is Building_Trap)
            return true;

        ThingDef def = b.def;
        if (def == null)
            return false;

        if (def.building != null && def.building.isTrap)
            return true;

        if (def == ThingDefOf.Sandbags || def == ThingDefOf.Barricade)
            return true;

        if (string.Equals(def.designationCategory?.defName, "Security", StringComparison.Ordinal) &&
            def.fillPercent >= 0.35f &&
            def.passability == Traversability.PassThroughOnly)
        {
            return true;
        }

        return false;
    }

    private void SendWarningLetter(SubterraneanAssaultWave wave, List<GlobalTargetInfo> spawnerTargets, int delayTicks)
    {
        int seconds = Mathf.Max(1, Mathf.RoundToInt(delayTicks / (float)GenTicks.TicksPerRealSecond));
        var exitLines = new StringBuilder();
        for (int i = 0; i < wave.exits.Count; i++)
        {
            SubterraneanExitRecord exit = wave.exits[i];
            if (i > 0)
                exitLines.AppendLine();
            exitLines.Append("LastAutumn_SubterraneanWarningExitLine".Translate(
                exit.exitIndex + 1,
                exit.plannedPawnKinds.Count));
        }

        string title = "LastAutumn_SubterraneanWarningLabel".Translate(wave.exits.Count);
        string body = "LastAutumn_SubterraneanWarningText".Translate(
            wave.exits.Count,
            seconds,
            exitLines.ToString());
        Find.LetterStack?.ReceiveLetter(
            title,
            body,
            LetterDefOf.ThreatBig,
            new LookTargets(spawnerTargets),
            relatedFaction: LastAutumnCampaign.GetOrCreateKingdom());
    }

    private void TrimCompletedWavesHistory()
    {
        int completedCount = 0;
        for (int i = waves.Count - 1; i >= 0; i--)
        {
            if (waves[i].emerged)
            {
                completedCount++;
                if (completedCount > MaxStoredCompletedWaves)
                    waves.RemoveAt(i);
            }
        }
    }

    // --- Debug helpers ---

    internal bool DebugFastForwardPendingWave(out string message)
    {
        SubterraneanAssaultWave pending = null;
        for (int i = waves.Count - 1; i >= 0; i--)
        {
            if (waves[i] != null && waves[i].IsPendingEmergence)
            {
                pending = waves[i];
                break;
            }
        }

        if (pending == null)
        {
            message = "LastAutumn_DevSubterraneanNoPendingWave".Translate();
            return false;
        }

        int targetTick = Find.TickManager.TicksGame + 120; // 2 real seconds at 1x
        pending.emergeTick = targetTick;
        for (int i = 0; i < pending.exits.Count; i++)
        {
            SubterraneanTunnelSpawner spawner = pending.exits[i].spawnerRef;
            if (spawner != null && spawner.Spawned)
                spawner.SetCustomEmergeTick(targetTick);
        }

        message = "LastAutumn_DevSubterraneanFastForwarded".Translate(pending.waveId);
        return true;
    }

    internal string BuildDebugSummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Map: {map?.Index ?? -1}, RecordedWaves: {waves.Count}");

        for (int i = 0; i < waves.Count; i++)
        {
            SubterraneanAssaultWave w = waves[i];
            string state = w.emerged
                ? $"Emerged (spawned={w.TotalSpawnedTroopers})"
                : $"Warning ({w.TicksUntilEmerge} ticks left, emergeTick={w.emergeTick})";
            sb.AppendLine($"--- Wave #{w.waveId}: {state} ---");
            sb.AppendLine(
                $"  Points: raw={w.rawThreatPoints:F1}, waveMult={w.waveMultiplier:F2}, powerShift={w.powerShiftMultiplier:F2}, " +
                $"final={w.finalPoints}, drillBudget={w.allocatedBudget}, spent={w.totalPlannedSpent}/{w.allocatedBudget}, flares={w.flaresSpawned}");
            for (int j = 0; j < w.exits.Count; j++)
            {
                SubterraneanExitRecord e = w.exits[j];
                string rosterSummary = FormatRosterCounts(e.plannedPawnKinds);
                string mergeNote = e.cancelledOrMerged
                    ? (e.mergedIntoExitIndex >= 0 ? $" [MERGED -> Exit #{e.mergedIntoExitIndex + 1}]" : " [CANCELLED]")
                    : string.Empty;
                sb.AppendLine(
                    $"  Exit #{e.exitIndex + 1} ({e.selectionCategory}): planned={e.plannedCell}, actual={e.actualCell}, " +
                    $"budget={e.spentPoints}/{e.allocatedPoints}, roster=[{rosterSummary}], spawned={e.spawnedPawns.Count}{mergeNote}");
            }
        }

        return sb.ToString();
    }

    private static string FormatRosterCounts(List<PawnKindDef> kinds)
    {
        if (kinds == null || kinds.Count == 0)
            return "empty";

        var counts = new Dictionary<string, int>();
        for (int i = 0; i < kinds.Count; i++)
        {
            string name = kinds[i]?.defName ?? "null";
            counts[name] = counts.TryGetValue(name, out int cur) ? cur + 1 : 1;
        }

        var parts = new List<string>(counts.Count);
        foreach (KeyValuePair<string, int> kv in counts)
            parts.Add($"{kv.Key}x{kv.Value}");
        return string.Join(", ", parts);
    }
}
