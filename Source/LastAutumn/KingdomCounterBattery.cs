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

// Prefab extension defining ordered gun pits, dedicated gunner spawns, volatile ammo crate slots, and guard positions.
public sealed class ArtilleryBatteryPrefabExtension : DefModExtension
{
    public List<IntVec3> gunPositions = new();
    public List<IntVec3> gunnerSpawns = new();
    public List<IntVec3> ammoCratePositions = new();
    public List<IntVec3> guardSpawns = new();
}

public readonly struct CounterBatteryPlan
{
    public readonly int Budget;
    public readonly int SiteCount;
    public readonly int TotalGuns;
    public readonly int TotalGuards;
    public readonly int TotalShells;
    public readonly int[] SiteGuns;
    public readonly int[] SiteGuards;
    public readonly int[] SiteShells;

    public CounterBatteryPlan(
        int budget,
        int siteCount,
        int totalGuns,
        int totalGuards,
        int totalShells,
        int[] siteGuns,
        int[] siteGuards,
        int[] siteShells)
    {
        Budget = budget;
        SiteCount = siteCount;
        TotalGuns = totalGuns;
        TotalGuards = totalGuards;
        TotalShells = totalShells;
        SiteGuns = siteGuns;
        SiteGuards = siteGuards;
        SiteShells = siteShells;
    }

    public int TotalCost =>
        TotalGuns * CounterBatteryTuning.ArtilleryCrewPointCost +
        TotalGuards * CounterBatteryTuning.ArtilleryGuardPointCost +
        TotalShells * CounterBatteryTuning.ArtilleryShellPointCost;
}

internal static class CounterBatteryTuning
{
    // Locked K-E1 point costs & budget thresholds (TBD-3.7).
    internal const int MinArtilleryBudget = 805;
    internal const int Tier3GunsBudgetThreshold = 3000;
    internal const int Tier4GunsBudgetThreshold = 6000;
    internal const int ArtilleryCrewPointCost = 90;
    internal const int ArtilleryGuardPointCost = 90;
    internal const int ArtilleryShellPointCost = 100;
    internal const int BaseShellsPerGun = 2;
    internal const int RemainderGuardPercent = 20;
    internal const int RemainderShellPercent = 80;

    // Locked K-E1 neutralization & targeting constants (TBD-3.3, TBD-3.4).
    internal const float GunDisableHpFraction = 0.25f;
    internal const int TargetClusterRadius = 6;
    internal const int TargetClusterRadiusSq = TargetClusterRadius * TargetClusterRadius;
    internal const int MultiSiteMinSeparationSq = 12 * 12;
    internal const int MultiSiteFallbackSeparationSq = 6 * 6;
    internal const int MinClusteredDefensePieces = 3;
    internal const float ShellScatterRadius = 5.9f;
    internal const float HighExplosiveShellChance = 0.65f;

    // Locked K-E1 countdown cadence (TBD-3.5): 6h -> 4h -> 3h -> 2h (floor 2h), telegraph 0.5h before fire.
    internal const int InitialRoundDelayTicks = 6 * GenDate.TicksPerHour;
    internal const int SecondRoundIntervalTicks = 4 * GenDate.TicksPerHour;
    internal const int ThirdRoundIntervalTicks = 3 * GenDate.TicksPerHour;
    internal const int MinRoundIntervalTicks = 2 * GenDate.TicksPerHour;
    internal const int TelegraphLeadTicks = GenDate.TicksPerHour / 2; // 0.5h = 1250 ticks

    // Whiteout overland travel evaluation & warmth duration (TBD-3.5, §2.3).
    internal const int ReferenceCaravanTicksPerMove = 3300;
    internal const int PreferredMaxMarchTicks = 4 * GenDate.TicksPerHour;
    internal const int FallbackMaxMarchTicks = 8 * GenDate.TicksPerHour;
    internal const int BatteryCrewWarmthDurationTicks = 24 * GenDate.TicksPerHour;

    // Atmosphere illumination flares per Kingdom wave (K-E4).
    internal const int FlareMinCount = 2;
    internal const int FlareMaxCount = 4;

    internal static int GetNextRoundIntervalTicks(int nextRoundNumber) => nextRoundNumber switch
    {
        <= 1 => InitialRoundDelayTicks,
        2 => SecondRoundIntervalTicks,
        3 => ThirdRoundIntervalTicks,
        _ => MinRoundIntervalTicks
    };

    internal static int DesiredGunsForBudget(int budget)
    {
        if (budget >= Tier4GunsBudgetThreshold)
            return 4;
        if (budget >= Tier3GunsBudgetThreshold)
            return 3;
        return 2;
    }

    internal static int DesiredSitesForBudget(int budget, bool isFirstCounterBattery) =>
        !isFirstCounterBattery && budget >= Tier4GunsBudgetThreshold ? 2 : 1;

    /// <summary>
    /// Exact TBD-3.7 budget conversion using integer floor arithmetic.
    /// Guarantees 90*G + 90*H + 100*M &lt;= budget.
    /// </summary>
    internal static bool TryBuildPlan(int budget, bool isFirstCounterBattery, int availableSiteCount, out CounterBatteryPlan plan)
    {
        plan = default;
        if (budget < MinArtilleryBudget || availableSiteCount <= 0)
            return false;

        int guns = DesiredGunsForBudget(budget);
        int desiredSites = DesiredSitesForBudget(budget, isFirstCounterBattery);
        int siteCount = Math.Min(desiredSites, availableSiteCount);
        siteCount = Math.Max(1, Math.Min(siteCount, guns));

        int baseCost = (ArtilleryCrewPointCost + BaseShellsPerGun * ArtilleryShellPointCost) * guns
                       + ArtilleryGuardPointCost * siteCount;
        int remainder = Math.Max(0, budget - baseCost);

        // Integer math avoids floating-point drift on boundary budgets (e.g. 5999 / 6000 / 8800).
        int extraGuards = (remainder * RemainderGuardPercent) / (100 * ArtilleryGuardPointCost);
        int extraShells = (remainder * RemainderShellPercent) / (100 * ArtilleryShellPointCost);

        int totalGuards = siteCount + extraGuards;
        int totalShells = BaseShellsPerGun * guns + extraShells;

        int[] siteGuns = new int[siteCount];
        int[] siteGuards = new int[siteCount];
        int[] siteShells = new int[siteCount];

        if (siteCount == 1)
        {
            siteGuns[0] = guns;
            siteGuards[0] = totalGuards;
            siteShells[0] = totalShells;
        }
        else
        {
            // Two sites: 2 guns each; odd guard goes to Site A (0), odd shell goes to Site B (1).
            siteGuns[0] = guns / 2;
            siteGuns[1] = guns - siteGuns[0];
            siteGuards[0] = (totalGuards + 1) / 2;
            siteGuards[1] = totalGuards / 2;
            siteShells[0] = totalShells / 2;
            siteShells[1] = (totalShells + 1) / 2;
        }

        plan = new CounterBatteryPlan(
            budget,
            siteCount,
            guns,
            totalGuards,
            totalShells,
            siteGuns,
            siteGuards,
            siteShells);
        return true;
    }
}

public sealed class ArtilleryGunSlotState : IExposable
{
    public int slotIndex;
    public Building_KingdomHeavyMortar gunRef;
    public bool destroyedOrLost;
    public bool permanentlyDisabled;
    public int savedHitPoints = -1;

    public bool IsOperational => !destroyedOrLost && !permanentlyDisabled;

    public void ExposeData()
    {
        Scribe_Values.Look(ref slotIndex, "slotIndex", 0);
        Scribe_References.Look(ref gunRef, "gunRef");
        Scribe_Values.Look(ref destroyedOrLost, "destroyedOrLost", false);
        Scribe_Values.Look(ref permanentlyDisabled, "permanentlyDisabled", false);
        Scribe_Values.Look(ref savedHitPoints, "savedHitPoints", -1);
    }
}

public sealed class ArtilleryAmmoCrateState : IExposable
{
    public int slotIndex;
    public Building crateRef;
    public bool destroyed;
    public int savedHitPoints = -1;

    public void ExposeData()
    {
        Scribe_Values.Look(ref slotIndex, "slotIndex", 0);
        Scribe_References.Look(ref crateRef, "crateRef");
        Scribe_Values.Look(ref destroyed, "destroyed", false);
        Scribe_Values.Look(ref savedHitPoints, "savedHitPoints", -1);
    }
}

public sealed class CounterBatterySiteRecord : IExposable
{
    public int siteIndex;
    public string siteCode;
    public Site_KingdomArtilleryBattery worldSite;
    public int initialGuns;
    public int initialGunners;
    public int initialGuards;
    public int initialShells;
    public int remainingShells;
    public bool mapGeneratedOnce;
    public bool permanentlyNeutralized;
    public bool depletedAndWithdrawn;
    public IntVec3 lockedTargetCell = IntVec3.Invalid;
    public bool lockedTargetIsBlindFire;
    public bool roundFired;
    public List<ArtilleryGunSlotState> gunSlots = new();
    public List<Pawn> registeredGunners = new();
    public List<Pawn> registeredGuards = new();
    public List<ArtilleryAmmoCrateState> ammoCrateSlots = new();

    public bool CanParticipateInBarrage =>
        !permanentlyNeutralized &&
        !depletedAndWithdrawn &&
        remainingShells > 0 &&
        worldSite != null &&
        !worldSite.Destroyed;

    public int CountOperationalGuns()
    {
        if (permanentlyNeutralized)
            return 0;

        if (!mapGeneratedOnce || gunSlots.Count == 0)
            return initialGuns;

        int count = 0;
        for (int i = 0; i < gunSlots.Count; i++)
        {
            if (gunSlots[i].IsOperational)
                count++;
        }
        return count;
    }

    public int CountQualifiedGunners(Faction kingdom)
    {
        if (permanentlyNeutralized)
            return 0;

        if (!mapGeneratedOnce)
            return initialGunners;

        bool mapLoaded = worldSite != null && worldSite.HasMap;
        Map siteMap = mapLoaded ? worldSite.Map : null;
        int count = 0;
        for (int i = 0; i < registeredGunners.Count; i++)
        {
            Pawn p = registeredGunners[i];
            if (IsGunnerQualified(p, kingdom, mapLoaded ? siteMap : null, requireSpawnedOnMap: mapLoaded))
                count++;
        }
        return count;
    }

    public int GetOperationalFirepower(Faction kingdom)
    {
        if (!CanParticipateInBarrage)
            return 0;

        int guns = CountOperationalGuns();
        int gunners = CountQualifiedGunners(kingdom);
        return Math.Min(guns, gunners);
    }

    internal static bool IsGunnerQualified(Pawn pawn, Faction kingdom, Map siteMap, bool requireSpawnedOnMap)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.Downed || pawn.IsPrisoner || pawn.IsPrisonerOfColony)
            return false;

        if (kingdom != null && pawn.Faction != kingdom)
            return false;

        if (requireSpawnedOnMap)
        {
            if (!pawn.Spawned || pawn.Map != siteMap)
                return false;
        }
        else
        {
            if (pawn.GetCaravan() != null && pawn.GetCaravan().IsPlayerControlled)
                return false;
        }

        PawnCapacitiesHandler capacities = pawn.health?.capacities;
        if (capacities != null &&
            (!capacities.CapableOf(PawnCapacityDefOf.Manipulation) ||
             !capacities.CapableOf(PawnCapacityDefOf.Consciousness)))
        {
            return false;
        }

        return true;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref siteIndex, "siteIndex", 0);
        Scribe_Values.Look(ref siteCode, "siteCode");
        Scribe_References.Look(ref worldSite, "worldSite");
        Scribe_Values.Look(ref initialGuns, "initialGuns", 0);
        Scribe_Values.Look(ref initialGunners, "initialGunners", 0);
        Scribe_Values.Look(ref initialGuards, "initialGuards", 0);
        Scribe_Values.Look(ref initialShells, "initialShells", 0);
        Scribe_Values.Look(ref remainingShells, "remainingShells", 0);
        Scribe_Values.Look(ref mapGeneratedOnce, "mapGeneratedOnce", false);
        Scribe_Values.Look(ref permanentlyNeutralized, "permanentlyNeutralized", false);
        Scribe_Values.Look(ref depletedAndWithdrawn, "depletedAndWithdrawn", false);
        Scribe_Values.Look(ref lockedTargetCell, "lockedTargetCell", IntVec3.Invalid);
        Scribe_Values.Look(ref lockedTargetIsBlindFire, "lockedTargetIsBlindFire", false);
        Scribe_Values.Look(ref roundFired, "roundFired", false);
        Scribe_Collections.Look(ref gunSlots, "gunSlots", LookMode.Deep);
        Scribe_Collections.Look(ref registeredGunners, "registeredGunners", LookMode.Reference);
        Scribe_Collections.Look(ref registeredGuards, "registeredGuards", LookMode.Reference);
        Scribe_Collections.Look(ref ammoCrateSlots, "ammoCrateSlots", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            gunSlots ??= new List<ArtilleryGunSlotState>();
            registeredGunners ??= new List<Pawn>();
            registeredGuards ??= new List<Pawn>();
            ammoCrateSlots ??= new List<ArtilleryAmmoCrateState>();
            registeredGunners.RemoveAll(p => p == null);
            registeredGuards.RemoveAll(p => p == null);
        }
    }
}

public sealed class CounterBatteryWave : IExposable
{
    public int waveId;
    public Map targetMap;
    public float rawThreatPoints;
    public float waveMultiplier = 1f;
    public float powerShiftMultiplier = 1f;
    public int finalPoints;
    public int allocatedBudget;
    public bool isFirstCounterBattery;
    public int currentRound = 1;
    public int nextFireTick;
    public bool telegraphTriggeredForCurrentRound;
    public bool flaresSpawned;
    public bool waveFinished;
    public List<CounterBatterySiteRecord> sites = new();

    public bool IsActive => !waveFinished && targetMap != null && Find.Maps.Contains(targetMap);

    public int TicksUntilNextFire => Math.Max(0, nextFireTick - Find.TickManager.TicksGame);

    public bool IsInTelegraphWindow =>
        IsActive &&
        telegraphTriggeredForCurrentRound &&
        Find.TickManager.TicksGame < nextFireTick &&
        HasAnyTelegraphedTarget();

    public bool HasAnyTelegraphedTarget()
    {
        for (int i = 0; i < sites.Count; i++)
        {
            CounterBatterySiteRecord site = sites[i];
            if (site.CanParticipateInBarrage && site.lockedTargetCell.IsValid)
                return true;
        }
        return false;
    }

    public CounterBatterySiteRecord FindSite(int siteIndex)
    {
        for (int i = 0; i < sites.Count; i++)
        {
            if (sites[i].siteIndex == siteIndex)
                return sites[i];
        }
        return null;
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref waveId, "waveId", 0);
        Scribe_References.Look(ref targetMap, "targetMap");
        Scribe_Values.Look(ref rawThreatPoints, "rawThreatPoints", 0f);
        Scribe_Values.Look(ref waveMultiplier, "waveMultiplier", 1f);
        Scribe_Values.Look(ref powerShiftMultiplier, "powerShiftMultiplier", 1f);
        Scribe_Values.Look(ref finalPoints, "finalPoints", 0);
        Scribe_Values.Look(ref allocatedBudget, "allocatedBudget", 0);
        Scribe_Values.Look(ref isFirstCounterBattery, "isFirstCounterBattery", false);
        Scribe_Values.Look(ref currentRound, "currentRound", 1);
        Scribe_Values.Look(ref nextFireTick, "nextFireTick", 0);
        Scribe_Values.Look(ref telegraphTriggeredForCurrentRound, "telegraphTriggeredForCurrentRound", false);
        Scribe_Values.Look(ref flaresSpawned, "flaresSpawned", false);
        Scribe_Values.Look(ref waveFinished, "waveFinished", false);
        Scribe_Collections.Look(ref sites, "sites", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            sites ??= new List<CounterBatterySiteRecord>();
    }
}

public sealed class GameComponent_KingdomCounterBattery : GameComponent
{
    private const int ReconcileIntervalTicks = 30;

    private bool hasTriggeredCounterBatteryOnce;
    private int nextWaveId = 1;
    private List<CounterBatteryWave> activeWaves = new();
    private bool isSnapshottingForMapUnload;

    public GameComponent_KingdomCounterBattery(Game game)
    {
    }

    internal bool HasTriggeredCounterBatteryOnce => hasTriggeredCounterBatteryOnce;
    internal IReadOnlyList<CounterBatteryWave> ActiveWaves => activeWaves;

    internal bool HasAnyActiveWave
    {
        get
        {
            for (int i = 0; i < activeWaves.Count; i++)
            {
                if (activeWaves[i].IsActive)
                    return true;
            }
            return false;
        }
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref hasTriggeredCounterBatteryOnce, "hasTriggeredCounterBatteryOnce", false);
        Scribe_Values.Look(ref nextWaveId, "nextWaveId", 1);
        Scribe_Collections.Look(ref activeWaves, "activeWaves", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            activeWaves ??= new List<CounterBatteryWave>();
            activeWaves.RemoveAll(w => w == null);
        }
    }

    public override void GameComponentTick()
    {
        if (activeWaves.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        bool periodicCheck = now % ReconcileIntervalTicks == 0;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        for (int i = activeWaves.Count - 1; i >= 0; i--)
        {
            CounterBatteryWave wave = activeWaves[i];
            if (wave == null || wave.waveFinished)
            {
                activeWaves.RemoveAt(i);
                continue;
            }

            if (wave.targetMap == null || !Find.Maps.Contains(wave.targetMap))
            {
                wave.waveFinished = true;
                activeWaves.RemoveAt(i);
                continue;
            }

            if (periodicCheck || now >= wave.nextFireTick - CounterBatteryTuning.TelegraphLeadTicks)
            {
                ReconcileWaveState(wave, kingdom, notifyChanges: true);
                if (wave.waveFinished)
                {
                    activeWaves.RemoveAt(i);
                    continue;
                }
            }

            if (!wave.telegraphTriggeredForCurrentRound &&
                now >= wave.nextFireTick - CounterBatteryTuning.TelegraphLeadTicks &&
                now < wave.nextFireTick)
            {
                TriggerRoundTelegraph(wave, kingdom);
            }

            if (now >= wave.nextFireTick)
            {
                ExecuteBarrageRound(wave, kingdom);
                if (wave.waveFinished)
                    activeWaves.RemoveAt(i);
            }
        }
    }

    internal static Map ResolveHomeTargetMap(Map fallbackMap = null)
    {
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower?.Map != null && Find.Maps.Contains(tower.Map))
            return tower.Map;

        if (fallbackMap != null && fallbackMap.IsPlayerHome && Find.Maps.Contains(fallbackMap))
            return fallbackMap;

        return Find.AnyPlayerHomeMap ?? fallbackMap;
    }

    /// <summary>
    /// Standalone / Debug entry point: evaluates Chapter 5 §2.2 points once and launches Counter-Battery Ops.
    /// </summary>
    internal bool TryTriggerCounterBatteryOps(
        Map homeMapOverride,
        float waveMultiplier,
        bool spawnFlares,
        out CounterBatteryWave createdWave,
        out string failReason)
    {
        createdWave = null;
        failReason = null;

        Map homeMap = ResolveHomeTargetMap(homeMapOverride);
        if (homeMap == null)
        {
            failReason = "LastAutumn_CounterBatteryFailNoHomeMap".Translate();
            return false;
        }

        if ((Find.Storyteller?.difficulty?.threatScale ?? 1f) <= 0f)
        {
            failReason = "LastAutumn_CounterBatteryFailZeroThreatScale".Translate();
            return false;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        FactionPowerShift kingdomShift = campaign?.Project144KingdomPowerShift ?? FactionPowerShift.Normal;
        float powerShiftMult = LastAutumnThreatPoints.GetPowerShiftMultiplier(kingdomShift);

        float finalPointsFloat = LastAutumnThreatPoints.EvaluateChapter5WavePoints(
            homeMap, waveMultiplier, powerShiftMult, out float rawPoints);
        int finalPoints = Mathf.FloorToInt(finalPointsFloat);

        return TryTriggerWithBudget(
            homeMap,
            rawPoints,
            waveMultiplier,
            powerShiftMult,
            finalPoints,
            allocatedBudget: finalPoints,
            forceFirstOverride: null,
            spawnFlares: spawnFlares,
            out createdWave,
            out failReason);
    }

    /// <summary>
    /// Budgeted entry point shared with future K-E0 combined-raid orchestrator and debug presets.
    /// </summary>
    internal bool TryTriggerWithBudget(
        Map homeMap,
        float rawPoints,
        float waveMultiplier,
        float powerShiftMultiplier,
        int finalPoints,
        int allocatedBudget,
        bool? forceFirstOverride,
        bool spawnFlares,
        out CounterBatteryWave createdWave,
        out string failReason,
        List<PlanetTile> plannedSites = null)
    {
        createdWave = null;
        failReason = null;

        homeMap = ResolveHomeTargetMap(homeMap);
        if (homeMap == null)
        {
            failReason = "LastAutumn_CounterBatteryFailNoHomeMap".Translate();
            return false;
        }

        if (allocatedBudget < CounterBatteryTuning.MinArtilleryBudget)
        {
            failReason = "LastAutumn_CounterBatteryFailLowBudget".Translate(
                allocatedBudget, CounterBatteryTuning.MinArtilleryBudget);
            return false;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            failReason = "LastAutumn_CounterBatteryFailNoFaction".Translate();
            return false;
        }

        bool isFirst = forceFirstOverride ?? !hasTriggeredCounterBatteryOnce;
        int desiredSites = CounterBatteryTuning.DesiredSitesForBudget(allocatedBudget, isFirst);
        List<PlanetTile> siteTiles = plannedSites ?? FindArtillerySiteTiles(homeMap.Tile, desiredSites);
        if (siteTiles.Count == 0)
        {
            failReason = "LastAutumn_CounterBatteryFailNoWorldTile".Translate();
            return false;
        }

        if (!CounterBatteryTuning.TryBuildPlan(allocatedBudget, isFirst, siteTiles.Count, out CounterBatteryPlan plan))
        {
            failReason = "LastAutumn_CounterBatteryFailLowBudget".Translate(
                allocatedBudget, CounterBatteryTuning.MinArtilleryBudget);
            return false;
        }

        int waveId = nextWaveId++;
        var wave = new CounterBatteryWave
        {
            waveId = waveId,
            targetMap = homeMap,
            rawThreatPoints = rawPoints,
            waveMultiplier = waveMultiplier,
            powerShiftMultiplier = powerShiftMultiplier,
            finalPoints = finalPoints,
            allocatedBudget = allocatedBudget,
            isFirstCounterBattery = isFirst,
            currentRound = 1,
            nextFireTick = Find.TickManager.TicksGame + CounterBatteryTuning.InitialRoundDelayTicks,
            telegraphTriggeredForCurrentRound = false,
            flaresSpawned = false,
            waveFinished = false
        };

        var siteLookTargets = new List<GlobalTargetInfo>(plan.SiteCount);
        for (int i = 0; i < plan.SiteCount; i++)
        {
            PlanetTile tile = siteTiles[i];
            string code = FormatSiteCode(i);
            Site_KingdomArtilleryBattery site = SpawnWorldSite(tile, kingdom, waveId, i, code, plan.SiteGuns[i], plan.SiteShells[i]);
            if (site == null)
                continue;

            var record = new CounterBatterySiteRecord
            {
                siteIndex = i,
                siteCode = code,
                worldSite = site,
                initialGuns = plan.SiteGuns[i],
                initialGunners = plan.SiteGuns[i],
                initialGuards = plan.SiteGuards[i],
                initialShells = plan.SiteShells[i],
                remainingShells = plan.SiteShells[i],
                mapGeneratedOnce = false,
                permanentlyNeutralized = false,
                depletedAndWithdrawn = false,
                lockedTargetCell = IntVec3.Invalid,
                roundFired = false
            };
            wave.sites.Add(record);
            siteLookTargets.Add(new GlobalTargetInfo(site));
        }

        if (wave.sites.Count == 0)
        {
            failReason = "LastAutumn_CounterBatteryFailNoWorldTile".Translate();
            return false;
        }

        if (spawnFlares && !wave.flaresSpawned)
        {
            SpawnKingdomWaveFlares(homeMap);
            wave.flaresSpawned = true;
        }

        hasTriggeredCounterBatteryOnce = true;
        activeWaves.Add(wave);
        createdWave = wave;

        SendDiscoveryLetter(wave, siteLookTargets);
        Log.Message(
            $"[Last Autumn][Counter-Battery] Wave #{wave.waveId} triggered: raw={rawPoints:F1}, waveMult={waveMultiplier:F2}, " +
            $"powerShift={powerShiftMultiplier:F2}, final={finalPoints}, budget={allocatedBudget}, " +
            $"first={isFirst}, sites={plan.SiteCount}, guns={plan.TotalGuns}, guards={plan.TotalGuards}, " +
            $"shells={plan.TotalShells}, spent={plan.TotalCost}/{allocatedBudget}.");
        return true;
    }

    internal (CounterBatteryWave wave, CounterBatterySiteRecord record) FindRecordForSite(Site_KingdomArtilleryBattery site)
    {
        if (site == null)
            return (null, null);

        for (int i = 0; i < activeWaves.Count; i++)
        {
            CounterBatteryWave wave = activeWaves[i];
            if (wave.waveId != site.waveId)
                continue;

            CounterBatterySiteRecord record = wave.FindSite(site.siteIndex);
            if (record != null)
                return (wave, record);
        }
        return (null, null);
    }

    internal (CounterBatteryWave wave, CounterBatterySiteRecord record) FindRecord(int waveId, int siteIndex)
    {
        for (int i = 0; i < activeWaves.Count; i++)
        {
            CounterBatteryWave wave = activeWaves[i];
            if (wave.waveId != waveId)
                continue;

            CounterBatterySiteRecord record = wave.FindSite(siteIndex);
            if (record != null)
                return (wave, record);
        }
        return (null, null);
    }

    internal bool IsRegisteredDedicatedGunner(Pawn pawn)
    {
        if (pawn == null || activeWaves.Count == 0)
            return false;

        for (int i = 0; i < activeWaves.Count; i++)
        {
            CounterBatteryWave wave = activeWaves[i];
            if (!wave.IsActive)
                continue;

            for (int j = 0; j < wave.sites.Count; j++)
            {
                if (wave.sites[j].registeredGunners.Contains(pawn))
                    return true;
            }
        }
        return false;
    }

    internal void NotifySiteCombatStateChanged(int waveId, int siteIndex)
    {
        if (isSnapshottingForMapUnload)
            return;

        (CounterBatteryWave wave, CounterBatterySiteRecord record) = FindRecord(waveId, siteIndex);
        if (wave == null || record == null || wave.waveFinished)
            return;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        ReconcileSiteState(wave, record, kingdom, notifyChanges: true);
        CheckWaveCompletion(wave, kingdom, notifyCompletion: true);
    }

    internal void NotifyPawnStateChanged(Pawn pawn)
    {
        if (isSnapshottingForMapUnload || pawn == null || activeWaves.Count == 0)
            return;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        for (int i = activeWaves.Count - 1; i >= 0; i--)
        {
            CounterBatteryWave wave = activeWaves[i];
            if (wave == null || wave.waveFinished)
                continue;

            for (int j = 0; j < wave.sites.Count; j++)
            {
                CounterBatterySiteRecord record = wave.sites[j];
                if (record.registeredGunners.Contains(pawn))
                {
                    ReconcileSiteState(wave, record, kingdom, notifyChanges: true);
                    CheckWaveCompletion(wave, kingdom, notifyCompletion: true);
                    return;
                }
            }
        }
    }

    internal void NotifyWorldSiteRemoved(Site_KingdomArtilleryBattery site)
    {
        (CounterBatteryWave wave, CounterBatterySiteRecord record) = FindRecordForSite(site);
        if (wave == null || record == null || wave.waveFinished)
            return;

        if (!record.permanentlyNeutralized && !record.depletedAndWithdrawn)
        {
            record.permanentlyNeutralized = true;
            record.lockedTargetCell = IntVec3.Invalid;
        }

        CheckWaveCompletion(wave, LastAutumnCampaign.GetOrCreateKingdom(), notifyCompletion: true);
    }

    internal void SnapshotSiteBeforeMapUnload(Site_KingdomArtilleryBattery site)
    {
        (CounterBatteryWave wave, CounterBatterySiteRecord record) = FindRecordForSite(site);
        if (wave == null || record == null || !site.HasMap)
            return;

        Map map = site.Map;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        ReconcileSiteState(wave, record, kingdom, notifyChanges: true);

        bool prevSnapshotting = isSnapshottingForMapUnload;
        isSnapshottingForMapUnload = true;
        try
        {
            // Snapshot gun slots & prevent DeSpawn from falsely flagging surviving guns as destroyed.
            for (int i = 0; i < record.gunSlots.Count; i++)
            {
                ArtilleryGunSlotState slot = record.gunSlots[i];
                Building_KingdomHeavyMortar gun = slot.gunRef;
                if (gun != null && !gun.Destroyed && gun.Spawned && gun.Map == map &&
                    (kingdom == null || gun.Faction == kingdom))
                {
                    slot.savedHitPoints = gun.HitPoints;
                    if (gun.PermanentlyDisabled)
                        slot.permanentlyDisabled = true;
                    gun.suppressDeSpawnLossForMapUnload = true;
                    slot.gunRef = null;
                }
                else
                {
                    slot.destroyedOrLost = true;
                    slot.permanentlyDisabled = true;
                    slot.gunRef = null;
                }
            }

            // Snapshot volatile ammo crates so destroyed crates never respawn on re-entry.
            for (int i = 0; i < record.ammoCrateSlots.Count; i++)
            {
                ArtilleryAmmoCrateState crateSlot = record.ammoCrateSlots[i];
                Building crate = crateSlot.crateRef;
                if (crate != null && !crate.Destroyed && crate.Spawned && crate.Map == map)
                {
                    crateSlot.savedHitPoints = crate.HitPoints;
                    crateSlot.crateRef = null;
                }
                else
                {
                    crateSlot.destroyed = true;
                    crateSlot.crateRef = null;
                }
            }

            // Preserve surviving uncaptured Kingdom gunners & guards in WorldPawns for repeat entry;
            // prune any who died, were captured, changed faction, or already left the site map.
            PreserveSurvivingPawnsForReentry(record.registeredGunners, map, kingdom);
            PreserveSurvivingPawnsForReentry(record.registeredGuards, map, kingdom);
        }
        finally
        {
            isSnapshottingForMapUnload = prevSnapshotting;
        }
    }

    internal static void PreserveSurvivingPawnsForReentry(List<Pawn> pawns, Map map, Faction kingdom)
    {
        for (int i = pawns.Count - 1; i >= 0; i--)
        {
            Pawn pawn = pawns[i];
            bool stillOnSite = pawn != null &&
                               !pawn.Dead &&
                               !pawn.Destroyed &&
                               !pawn.IsPrisoner &&
                               !pawn.IsPrisonerOfColony &&
                               (kingdom == null || pawn.Faction == kingdom) &&
                               pawn.Spawned &&
                               pawn.Map == map;
            if (!stillOnSite)
            {
                pawns.RemoveAt(i);
                continue;
            }

            pawn.DeSpawn(DestroyMode.Vanish);
            if (!Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
        }
    }

    private void ReconcileWaveState(CounterBatteryWave wave, Faction kingdom, bool notifyChanges)
    {
        for (int i = 0; i < wave.sites.Count; i++)
            ReconcileSiteState(wave, wave.sites[i], kingdom, notifyChanges);

        CheckWaveCompletion(wave, kingdom, notifyChanges);
    }

    private void ReconcileSiteState(CounterBatteryWave wave, CounterBatterySiteRecord record, Faction kingdom, bool notifyChanges)
    {
        if (record == null || record.permanentlyNeutralized || record.depletedAndWithdrawn)
            return;

        if (record.worldSite == null || record.worldSite.Destroyed)
        {
            MarkSiteNeutralized(wave, record, notifyChanges);
            return;
        }

        if (record.remainingShells <= 0)
        {
            HandleSiteDepleted(wave, record, notifyChanges);
            return;
        }

        if (record.mapGeneratedOnce && record.worldSite.HasMap)
        {
            Map map = record.worldSite.Map;
            for (int i = 0; i < record.gunSlots.Count; i++)
            {
                ArtilleryGunSlotState slot = record.gunSlots[i];
                if (slot.destroyedOrLost)
                    continue;

                Building_KingdomHeavyMortar gun = slot.gunRef;
                if (gun == null || gun.Destroyed || !gun.Spawned || gun.Map != map ||
                    (kingdom != null && gun.Faction != kingdom))
                {
                    slot.destroyedOrLost = true;
                    slot.permanentlyDisabled = true;
                    slot.gunRef = null;
                }
                else
                {
                    gun.CheckAndUpdateDisabledState(notifyManager: false);
                    slot.savedHitPoints = gun.HitPoints;
                    if (gun.PermanentlyDisabled)
                        slot.permanentlyDisabled = true;
                }
            }
        }

        int firepower = record.GetOperationalFirepower(kingdom);
        if (firepower <= 0)
            MarkSiteNeutralized(wave, record, notifyChanges);
    }

    private void MarkSiteNeutralized(CounterBatteryWave wave, CounterBatterySiteRecord record, bool notify)
    {
        if (record.permanentlyNeutralized)
            return;

        record.permanentlyNeutralized = true;
        record.lockedTargetCell = IntVec3.Invalid;
        record.lockedTargetIsBlindFire = false;

        if (notify)
        {
            LookTargets target = record.worldSite != null && !record.worldSite.Destroyed
                ? new LookTargets(record.worldSite)
                : LookTargets.Invalid;
            Messages.Message(
                "LastAutumn_CounterBatterySiteNeutralized".Translate(GetSiteDisplayName(record)),
                target,
                MessageTypeDefOf.PositiveEvent);
        }
    }

    private void HandleSiteDepleted(CounterBatteryWave wave, CounterBatterySiteRecord record, bool notify)
    {
        if (record.depletedAndWithdrawn)
            return;

        record.depletedAndWithdrawn = true;
        record.remainingShells = 0;
        record.lockedTargetCell = IntVec3.Invalid;
        record.lockedTargetIsBlindFire = false;

        if (notify)
        {
            LookTargets target = record.worldSite != null && !record.worldSite.Destroyed
                ? new LookTargets(record.worldSite)
                : LookTargets.Invalid;
            Messages.Message(
                "LastAutumn_CounterBatterySiteOutOfAmmo".Translate(GetSiteDisplayName(record)),
                target,
                MessageTypeDefOf.PositiveEvent);
        }

        if (record.worldSite != null && !record.worldSite.Destroyed)
        {
            if (record.worldSite.HasMap)
            {
                OrderBatteryPersonnelToWithdraw(record.worldSite.Map);
            }
            else
            {
                record.worldSite.Destroy();
            }
        }
    }

    private static void OrderBatteryPersonnelToWithdraw(Map siteMap)
    {
        if (siteMap?.lordManager?.lords == null)
            return;

        List<Lord> lords = siteMap.lordManager.lords;
        for (int i = 0; i < lords.Count; i++)
        {
            if (lords[i]?.LordJob is LordJob_ArtilleryBatteryDefense)
                lords[i].ReceiveMemo(LordJob_ArtilleryBatteryDefense.WithdrawMemo);
        }
    }

    private void CheckWaveCompletion(CounterBatteryWave wave, Faction kingdom, bool notifyCompletion)
    {
        if (wave.waveFinished)
            return;

        for (int i = 0; i < wave.sites.Count; i++)
        {
            CounterBatterySiteRecord site = wave.sites[i];
            if (site.CanParticipateInBarrage && site.GetOperationalFirepower(kingdom) > 0)
                return;
        }

        wave.waveFinished = true;
        if (notifyCompletion)
        {
            Messages.Message(
                "LastAutumn_CounterBatteryAllCleared".Translate(),
                wave.targetMap != null ? new LookTargets(wave.targetMap.Center, wave.targetMap) : LookTargets.Invalid,
                MessageTypeDefOf.PositiveEvent);
        }
    }

    private void TriggerRoundTelegraph(CounterBatteryWave wave, Faction kingdom)
    {
        wave.telegraphTriggeredForCurrentRound = true;
        if (wave.targetMap == null || !Find.Maps.Contains(wave.targetMap))
            return;

        var selectedCenters = new List<IntVec3>(wave.sites.Count);
        var telegraphTargets = new List<GlobalTargetInfo>(wave.sites.Count);
        int blindSites = 0;

        for (int i = 0; i < wave.sites.Count; i++)
        {
            CounterBatterySiteRecord record = wave.sites[i];
            record.roundFired = false;
            if (!record.CanParticipateInBarrage || record.GetOperationalFirepower(kingdom) <= 0)
            {
                record.lockedTargetCell = IntVec3.Invalid;
                record.lockedTargetIsBlindFire = false;
                continue;
            }

            IntVec3 cell = SelectTargetCellForSite(wave.targetMap, selectedCenters);
            bool blind = false;
            if (!cell.IsValid)
            {
                cell = SelectBlindFireEmptyCell(wave.targetMap, selectedCenters);
                blind = true;
                blindSites++;
            }

            record.lockedTargetCell = cell;
            record.lockedTargetIsBlindFire = blind;
            if (cell.IsValid)
            {
                selectedCenters.Add(cell);
                telegraphTargets.Add(new GlobalTargetInfo(cell, wave.targetMap));
            }
        }

        Log.Message(
            $"[Last Autumn][Counter-Battery] Wave #{wave.waveId} Round {wave.currentRound} telegraph locked: " +
            $"targets={telegraphTargets.Count}, blindSites={blindSites}, fireInTicks={wave.TicksUntilNextFire}.");

        if (telegraphTargets.Count > 0)
        {
            string msg = blindSites == telegraphTargets.Count
                ? "LastAutumn_CounterBatteryTelegraphBlindMessage".Translate(
                    telegraphTargets.Count,
                    CounterBatteryTuning.TelegraphLeadTicks.ToStringTicksToPeriod())
                : "LastAutumn_CounterBatteryTelegraphMessage".Translate(
                    telegraphTargets.Count,
                    CounterBatteryTuning.TelegraphLeadTicks.ToStringTicksToPeriod());
            Messages.Message(msg, new LookTargets(telegraphTargets), MessageTypeDefOf.ThreatBig);
        }
    }

    private void ExecuteBarrageRound(CounterBatteryWave wave, Faction kingdom)
    {
        ReconcileWaveState(wave, kingdom, notifyChanges: true);
        if (wave.waveFinished)
            return;

        // If a fast-forward skipped the 0.5h telegraph tick, lock targets now before firing.
        if (!wave.telegraphTriggeredForCurrentRound)
            TriggerRoundTelegraph(wave, kingdom);

        Map homeMap = wave.targetMap;
        MapComponent_CounterBatteryVisuals visuals = homeMap?.GetComponent<MapComponent_CounterBatteryVisuals>();
        if (homeMap != null && visuals == null)
        {
            visuals = new MapComponent_CounterBatteryVisuals(homeMap);
            homeMap.components.Add(visuals);
        }

        int totalShotsFired = 0;
        int blindShotsFired = 0;
        var impactLookTargets = new List<GlobalTargetInfo>();

        for (int i = 0; i < wave.sites.Count; i++)
        {
            CounterBatterySiteRecord record = wave.sites[i];
            if (record.roundFired || !record.CanParticipateInBarrage)
                continue;

            int firepower = record.GetOperationalFirepower(kingdom);
            if (firepower <= 0)
            {
                MarkSiteNeutralized(wave, record, notify: true);
                continue;
            }

            int shots = Math.Min(firepower, record.remainingShells);
            if (shots <= 0)
            {
                HandleSiteDepleted(wave, record, notify: true);
                continue;
            }

            record.remainingShells -= shots;
            record.roundFired = true;

            if (!record.lockedTargetCell.IsValid && homeMap != null)
            {
                record.lockedTargetCell = SelectBlindFireEmptyCell(homeMap, null);
                record.lockedTargetIsBlindFire = true;
            }

            if (record.lockedTargetCell.IsValid && homeMap != null && visuals != null)
            {
                totalShotsFired += shots;
                if (record.lockedTargetIsBlindFire)
                    blindShotsFired += shots;
                impactLookTargets.Add(new GlobalTargetInfo(record.lockedTargetCell, homeMap));
                PlanetTile siteTile = record.worldSite != null ? record.worldSite.Tile : PlanetTile.Invalid;
                visuals.QueueArtillerySalvo(record.lockedTargetCell, shots, siteTile, record.siteIndex);
            }

            record.lockedTargetCell = IntVec3.Invalid;
            record.lockedTargetIsBlindFire = false;

            if (record.remainingShells <= 0)
                HandleSiteDepleted(wave, record, notify: true);
        }

        Log.Message(
            $"[Last Autumn][Counter-Battery] Wave #{wave.waveId} Round {wave.currentRound} fired: " +
            $"shots={totalShotsFired} (blind={blindShotsFired}), targets={impactLookTargets.Count}.");

        if (totalShotsFired > 0)
        {
            string msg = blindShotsFired == totalShotsFired
                ? "LastAutumn_CounterBatteryBarrageBlindFired".Translate(wave.currentRound, totalShotsFired)
                : "LastAutumn_CounterBatteryBarrageFired".Translate(wave.currentRound, totalShotsFired);
            Messages.Message(
                msg,
                impactLookTargets.Count > 0 ? new LookTargets(impactLookTargets) : LookTargets.Invalid,
                MessageTypeDefOf.ThreatBig);
        }

        // Reset per-round flags and schedule the next round if any battery remains active.
        for (int i = 0; i < wave.sites.Count; i++)
        {
            wave.sites[i].roundFired = false;
            wave.sites[i].lockedTargetCell = IntVec3.Invalid;
            wave.sites[i].lockedTargetIsBlindFire = false;
        }

        CheckWaveCompletion(wave, kingdom, notifyCompletion: true);
        if (!wave.waveFinished)
        {
            wave.currentRound++;
            wave.telegraphTriggeredForCurrentRound = false;
            int interval = CounterBatteryTuning.GetNextRoundIntervalTicks(wave.currentRound);
            wave.nextFireTick = Find.TickManager.TicksGame + interval;
        }
    }

    // --- Target selection (TBD-3.4) ---

    private readonly struct TargetCandidate(Building building, IntVec3 aimCell)
    {
        public readonly Building Building = building;
        public readonly IntVec3 AimCell = aimCell;
    }

    internal static IntVec3 SelectTargetCellForSite(Map homeMap, List<IntVec3> alreadySelectedCenters)
    {
        if (homeMap?.listerBuildings?.allBuildingsColonist == null)
            return IntVec3.Invalid;

        var tier1 = new List<TargetCandidate>();
        var tier2Turrets = new List<TargetCandidate>();
        var tier2Barriers = new List<TargetCandidate>();
        var tier3 = new List<TargetCandidate>();

        List<Building> buildings = homeMap.listerBuildings.allBuildingsColonist;
        for (int i = 0; i < buildings.Count; i++)
        {
            Building b = buildings[i];
            if (!IsEligibleTargetBuilding(b, homeMap, out IntVec3 aimCell))
                continue;

            if (IsTier1HeatingOrCoalOrSteamPower(b))
            {
                tier1.Add(new TargetCandidate(b, aimCell));
            }
            else if (b is Building_Turret)
            {
                tier2Turrets.Add(new TargetCandidate(b, aimCell));
            }
            else if (IsDefenseBarrier(b))
            {
                tier2Barriers.Add(new TargetCandidate(b, aimCell));
            }
            else if (IsTier3OtherFacility(b))
            {
                tier3.Add(new TargetCandidate(b, aimCell));
            }
        }

        if (tier1.Count > 0)
            return PickDensestTargetCell(tier1, alreadySelectedCenters);

        // Tier 2: turrets/mortars + clustered sandbags/barricades (>= 3 within radius 6).
        var tier2 = new List<TargetCandidate>(tier2Turrets.Count + tier2Barriers.Count);
        tier2.AddRange(tier2Turrets);
        for (int i = 0; i < tier2Barriers.Count; i++)
        {
            IntVec3 cell = tier2Barriers[i].AimCell;
            int nearbyBarriers = 0;
            for (int j = 0; j < tier2Barriers.Count; j++)
            {
                if (cell.DistanceToSquared(tier2Barriers[j].AimCell) <= CounterBatteryTuning.TargetClusterRadiusSq)
                    nearbyBarriers++;
            }
            if (nearbyBarriers >= CounterBatteryTuning.MinClusteredDefensePieces)
                tier2.Add(tier2Barriers[i]);
        }

        if (tier2.Count > 0)
            return PickDensestTargetCell(tier2, alreadySelectedCenters);

        if (tier3.Count > 0)
            return PickDensestTargetCell(tier3, alreadySelectedCenters);

        return IntVec3.Invalid;
    }

    /// <summary>
    /// Selects a safe empty snowfield cell for blind-fire rounds when no eligible Tier 1/2/3 facilities exist,
    /// staying well away from colonists, residential beds, and player buildings per TBD-3.4.
    /// </summary>
    internal static IntVec3 SelectBlindFireEmptyCell(Map homeMap, List<IntVec3> alreadySelectedCenters)
    {
        if (homeMap == null)
            return IntVec3.Invalid;

        List<Pawn> colonists = homeMap.mapPawns?.FreeColonistsSpawned ?? new List<Pawn>();
        List<Building> buildings = homeMap.listerBuildings?.allBuildingsColonist ?? new List<Building>();

        bool TrySample(int minClearanceFromColonySq, int minSeparationSq, out IntVec3 result)
        {
            for (int attempt = 0; attempt < 160; attempt++)
            {
                IntVec3 c = CellFinder.RandomCell(homeMap);
                if (c.x < 10 || c.x >= homeMap.Size.x - 10 || c.z < 10 || c.z >= homeMap.Size.z - 10)
                    continue;
                if (!c.Standable(homeMap) || !IsCellOpenToArtillery(c, homeMap) || c.GetEdifice(homeMap) != null)
                    continue;

                bool blocked = false;
                if (alreadySelectedCenters != null)
                {
                    for (int i = 0; i < alreadySelectedCenters.Count; i++)
                    {
                        if (c.DistanceToSquared(alreadySelectedCenters[i]) < minSeparationSq)
                        {
                            blocked = true;
                            break;
                        }
                    }
                }
                if (blocked)
                    continue;

                for (int i = 0; i < colonists.Count; i++)
                {
                    if (c.DistanceToSquared(colonists[i].Position) < minClearanceFromColonySq)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                    continue;

                for (int i = 0; i < buildings.Count; i++)
                {
                    if (c.DistanceToSquared(buildings[i].Position) < minClearanceFromColonySq)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                    continue;

                result = c;
                return true;
            }

            result = IntVec3.Invalid;
            return false;
        }

        if (TrySample(14 * 14, CounterBatteryTuning.MultiSiteMinSeparationSq, out IntVec3 safeCell))
            return safeCell;
        if (TrySample(8 * 8, CounterBatteryTuning.MultiSiteFallbackSeparationSq, out IntVec3 fallbackCell))
            return fallbackCell;

        return CellFinder.TryFindRandomCellNear(homeMap.Center, homeMap, 30,
            c => c.InBounds(homeMap) && c.Standable(homeMap) && IsCellOpenToArtillery(c, homeMap),
            out IntVec3 anyOpen)
            ? anyOpen
            : IntVec3.Invalid;
    }

    private static bool IsEligibleTargetBuilding(Building building, Map map, out IntVec3 aimCell)
    {
        aimCell = IntVec3.Invalid;
        if (building == null || building.Destroyed || !building.Spawned || building.Faction != Faction.OfPlayer)
            return false;

        // Explicitly exclude indestructible Energy Tower, beds/medical/residential, and non-damageable structures.
        if (building is Building_EnergyTower || building is Building_Bed)
            return false;

        if (!building.def.useHitPoints || !building.def.destroyable)
            return false;

        // Exclude targets under thick rock roof; normal constructed roofs do NOT grant immunity.
        if (IsCellOpenToArtillery(building.Position, map))
        {
            aimCell = building.Position;
            return true;
        }

        foreach (IntVec3 occupied in building.OccupiedRect())
        {
            if (IsCellOpenToArtillery(occupied, map))
            {
                aimCell = occupied;
                return true;
            }
        }

        return false;
    }

    private static bool IsCellOpenToArtillery(IntVec3 cell, Map map)
    {
        if (!cell.InBounds(map))
            return false;
        RoofDef roof = cell.GetRoof(map);
        return roof == null || !roof.isThickRoof;
    }

    private static bool IsTier1HeatingOrCoalOrSteamPower(Building building) =>
        building is Building_SteamHub ||
        building is Building_SteamGenerator ||
        building.TryGetComp<CompCoalDrill>() != null;

    private static bool IsDefenseBarrier(Building building)
    {
        ThingDef def = building.def;
        return def == ThingDefOf.Sandbags ||
               def == ThingDefOf.Barricade ||
               def.defName == "Sandbags" ||
               def.defName == "Barricade";
    }

    private static bool IsTier3OtherFacility(Building building)
    {
        ThingDef def = building.def;
        if (!def.IsEdifice())
            return false;

        if (building is Building_WorkTable || building.TryGetComp<CompPowerPlant>() != null)
            return true;

        DesignationCategoryDef cat = def.designationCategory;
        if (cat == null)
            return false;

        return cat == DesignationCategoryDefOf.Production ||
               string.Equals(cat.defName, "Power", StringComparison.Ordinal);
    }

    private static IntVec3 PickDensestTargetCell(List<TargetCandidate> candidates, List<IntVec3> alreadySelectedCenters)
    {
        List<TargetCandidate> pool = FilterDispersedCandidates(candidates, alreadySelectedCenters, CounterBatteryTuning.MultiSiteMinSeparationSq);
        if (pool.Count == 0)
            pool = FilterDispersedCandidates(candidates, alreadySelectedCenters, CounterBatteryTuning.MultiSiteFallbackSeparationSq);
        if (pool.Count == 0)
            pool = candidates;

        int bestCount = -1;
        var bestCells = new List<IntVec3>();
        for (int i = 0; i < pool.Count; i++)
        {
            IntVec3 center = pool[i].AimCell;
            int count = 0;
            for (int j = 0; j < candidates.Count; j++)
            {
                if (center.DistanceToSquared(candidates[j].AimCell) <= CounterBatteryTuning.TargetClusterRadiusSq)
                    count++;
            }

            if (count > bestCount)
            {
                bestCount = count;
                bestCells.Clear();
                bestCells.Add(center);
            }
            else if (count == bestCount)
            {
                bestCells.Add(center);
            }
        }

        return bestCells.Count > 0 ? bestCells.RandomElement() : IntVec3.Invalid;
    }

    private static List<TargetCandidate> FilterDispersedCandidates(
        List<TargetCandidate> candidates,
        List<IntVec3> alreadySelectedCenters,
        int minDistSq)
    {
        if (alreadySelectedCenters == null || alreadySelectedCenters.Count == 0)
            return candidates;

        var filtered = new List<TargetCandidate>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            IntVec3 cell = candidates[i].AimCell;
            bool tooClose = false;
            for (int j = 0; j < alreadySelectedCenters.Count; j++)
            {
                if (cell.DistanceToSquared(alreadySelectedCenters[j]) < minDistSq)
                {
                    tooClose = true;
                    break;
                }
            }
            if (!tooClose)
                filtered.Add(candidates[i]);
        }
        return filtered;
    }

    // --- World tile selection accounting for Whiteout overland march time (TBD-3.5) ---

    internal static List<PlanetTile> FindArtillerySiteTiles(PlanetTile homeTile, int desiredCount)
    {
        var chosen = new List<PlanetTile>(desiredCount);
        if (!homeTile.Valid || desiredCount <= 0)
            return chosen;

        // Collect reachable nearby candidate tiles via BFS up to 5 tiles away, sorted by overland march time.
        var candidates = CollectOverlandCandidates(homeTile, maxTileDistance: 5);
        if (candidates.Count == 0)
        {
            // Fallback to vanilla TileFinder if home tile is in an unusual isolated cluster.
            for (int i = 0; i < desiredCount; i++)
            {
                if (TileFinder.TryFindNewSiteTile(out PlanetTile fallback, homeTile, 1, 8,
                        selectLandmarkChance: 0f,
                        validator: t => !chosen.Contains(t) &&
                                        !Find.WorldObjects.AnyWorldObjectAt(t) &&
                                        Find.WorldReachability.CanReach(homeTile, t)))
                {
                    chosen.Add(fallback);
                }
            }
            return chosen;
        }

        // Prefer tiles whose overland march time fits inside the initial 6h prep & assault window.
        var preferred = candidates.FindAll(c => c.marchTicks <= CounterBatteryTuning.PreferredMaxMarchTicks);
        var secondary = candidates.FindAll(c =>
            c.marchTicks > CounterBatteryTuning.PreferredMaxMarchTicks &&
            c.marchTicks <= CounterBatteryTuning.FallbackMaxMarchTicks);
        var workingPool = preferred.Count >= desiredCount
            ? preferred
            : preferred.Count + secondary.Count >= desiredCount
                ? CombineLists(preferred, secondary)
                : candidates;

        workingPool.Shuffle();
        workingPool.Sort((a, b) => a.marchTicks.CompareTo(b.marchTicks));

        // Pick from the best band with slight variety while preferring separated sites when choosing 2.
        int topBand = Math.Min(workingPool.Count, Math.Max(desiredCount * 4, 8));
        var band = workingPool.GetRange(0, topBand);
        band.Shuffle();

        for (int pick = 0; pick < desiredCount && band.Count > 0; pick++)
        {
            int bestIdx = 0;
            if (chosen.Count > 0)
            {
                int bestDist = -1;
                for (int i = 0; i < band.Count; i++)
                {
                    int dist = Find.WorldGrid.TraversalDistanceBetween(chosen[0], band[i].tile, passImpassable: true, maxDist: 10);
                    if (dist > bestDist)
                    {
                        bestDist = dist;
                        bestIdx = i;
                    }
                }
            }

            chosen.Add(band[bestIdx].tile);
            band.RemoveAt(bestIdx);
        }

        return chosen;
    }

    private readonly struct OverlandTileCandidate(PlanetTile tile, int marchTicks)
    {
        public readonly PlanetTile tile = tile;
        public readonly int marchTicks = marchTicks;
    }

    private static List<OverlandTileCandidate> CollectOverlandCandidates(PlanetTile homeTile, int maxTileDistance)
    {
        var results = new List<OverlandTileCandidate>();
        var visited = new HashSet<PlanetTile> { homeTile };
        var queue = new Queue<(PlanetTile tile, int depth)>();
        queue.Enqueue((homeTile, 0));

        var neighbors = new List<PlanetTile>(8);
        int curTicksAbs = Find.TickManager.TicksAbs;

        while (queue.Count > 0)
        {
            (PlanetTile current, int depth) = queue.Dequeue();
            if (depth >= maxTileDistance)
                continue;

            neighbors.Clear();
            current.Layer.GetTileNeighbors(current, neighbors);
            for (int i = 0; i < neighbors.Count; i++)
            {
                PlanetTile next = neighbors[i];
                if (!next.Valid || !visited.Add(next))
                    continue;
                if (Find.World.Impassable(next) || Find.WorldGrid[next].WaterCovered)
                    continue;

                int nextDepth = depth + 1;
                queue.Enqueue((next, nextDepth));

                if (Find.WorldObjects.AnyWorldObjectAt(next) ||
                    !Find.WorldReachability.CanReach(homeTile, next))
                {
                    continue;
                }

                int marchTicks = EstimateOverlandMarchTicks(homeTile, next, curTicksAbs);
                if (marchTicks > 0)
                    results.Add(new OverlandTileCandidate(next, marchTicks));
            }
        }

        return results;
    }

    internal static int EstimateOverlandMarchTicks(PlanetTile from, PlanetTile to, int curTicksAbs)
    {
        using WorldPath path = from.Layer.Pather.FindPath(from, to, null);
        if (!path.Found)
            return -1;

        // Sum pure overland tile movement cost without night-rest padding so night triggers still find valid nearby tiles.
        int totalTicks = 0;
        PlanetTile prev = from;
        for (int i = 0; i < path.NodesLeftCount; i++)
        {
            PlanetTile next = path.Peek(i);
            if (next == prev)
                continue;

            totalTicks += Caravan_PathFollower.CostToMove(
                CounterBatteryTuning.ReferenceCaravanTicksPerMove,
                prev,
                next,
                curTicksAbs + totalTicks);
            prev = next;
        }
        return totalTicks;
    }

    private static List<T> CombineLists<T>(List<T> a, List<T> b)
    {
        var list = new List<T>(a.Count + b.Count);
        list.AddRange(a);
        list.AddRange(b);
        return list;
    }

    private static Site_KingdomArtilleryBattery SpawnWorldSite(
        PlanetTile tile,
        Faction kingdom,
        int waveId,
        int siteIndex,
        string siteCode,
        int guns,
        int shells)
    {
        if (LastAutumnDefs.LastAutumn_KingdomArtilleryPart == null ||
            LastAutumnDefs.LastAutumn_KingdomArtillerySite == null)
        {
            Log.Error("[Last Autumn] Missing Kingdom Counter-Battery Site/WorldObject defs.");
            return null;
        }

        var site = (Site_KingdomArtilleryBattery)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_KingdomArtilleryPart,
            tile,
            faction: kingdom,
            ifHostileThenMustRemainHostile: false,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_KingdomArtillerySite);
        site.waveId = waveId;
        site.siteIndex = siteIndex;
        site.siteCode = siteCode;
        site.customLabel = "LastAutumn_CounterBatterySiteName".Translate(siteCode);
        Find.WorldObjects.Add(site);
        return site;
    }

    // --- K-E4 atmosphere illumination flares (2..4 per Kingdom wave, once only) ---

    internal static void SpawnKingdomWaveFlares(Map homeMap)
    {
        if (homeMap == null || LastAutumnDefs.LastAutumn_IlluminationFlare == null)
            return;

        int count = Rand.RangeInclusive(CounterBatteryTuning.FlareMinCount, CounterBatteryTuning.FlareMaxCount);
        IntVec3 anchor = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Position ?? homeMap.Center;
        var used = new List<IntVec3>(count);

        for (int i = 0; i < count; i++)
        {
            if (CellFinder.TryFindRandomCellNear(
                    anchor,
                    homeMap,
                    34,
                    c => c.InBounds(homeMap) &&
                         c.DistanceToSquared(anchor) >= 12 * 12 &&
                         !used.Any(u => u.DistanceToSquared(c) < 10 * 10),
                    out IntVec3 flareCell))
            {
                used.Add(flareCell);
                IlluminationFlare.SpawnAt(homeMap, flareCell);
            }
        }
    }

    private static void SendDiscoveryLetter(CounterBatteryWave wave, List<GlobalTargetInfo> siteTargets)
    {
        var siteLines = new StringBuilder();
        for (int i = 0; i < wave.sites.Count; i++)
        {
            CounterBatterySiteRecord site = wave.sites[i];
            if (i > 0)
                siteLines.AppendLine();
            siteLines.Append("LastAutumn_CounterBatteryDiscoverySiteLine".Translate(
                GetSiteDisplayName(site),
                site.initialGuns,
                site.initialShells));
        }

        string title = "LastAutumn_CounterBatteryDiscoveryLabel".Translate();
        string body = "LastAutumn_CounterBatteryDiscoveryText".Translate(
            wave.sites.Count,
            wave.TicksUntilNextFire.ToStringTicksToPeriod(),
            siteLines.ToString());
        Find.LetterStack?.ReceiveLetter(title, body, LetterDefOf.ThreatBig, new LookTargets(siteTargets));
    }

    internal static string FormatSiteCode(int index) => index switch
    {
        0 => "LastAutumn_CounterBatterySiteCodeA".Translate().RawText,
        1 => "LastAutumn_CounterBatterySiteCodeB".Translate().RawText,
        _ => (index + 1).ToString()
    };

    internal static string GetSiteDisplayName(CounterBatterySiteRecord record) =>
        "LastAutumn_CounterBatterySiteName".Translate(record?.siteCode ?? FormatSiteCode(record?.siteIndex ?? 0));

    // --- Debug helpers ---

    internal bool DebugFastForwardToTelegraph(out string message)
    {
        CounterBatteryWave wave = GetFirstActiveWave();
        if (wave == null)
        {
            message = "LastAutumn_DevCounterBatteryNoActiveWave".Translate();
            return false;
        }

        int now = Find.TickManager.TicksGame;
        wave.telegraphTriggeredForCurrentRound = false;
        wave.nextFireTick = now + CounterBatteryTuning.TelegraphLeadTicks;
        TriggerRoundTelegraph(wave, LastAutumnCampaign.GetOrCreateKingdom());
        message = "LastAutumn_DevCounterBatteryFastForwardedTelegraph".Translate(
            wave.waveId, CounterBatteryTuning.TelegraphLeadTicks.ToStringTicksToPeriod());
        return true;
    }

    internal bool DebugFastForwardToImmediateFire(out string message)
    {
        CounterBatteryWave wave = GetFirstActiveWave();
        if (wave == null)
        {
            message = "LastAutumn_DevCounterBatteryNoActiveWave".Translate();
            return false;
        }

        int now = Find.TickManager.TicksGame;
        if (!wave.telegraphTriggeredForCurrentRound)
            TriggerRoundTelegraph(wave, LastAutumnCampaign.GetOrCreateKingdom());

        wave.nextFireTick = now + 180; // 3 real seconds at 1x
        message = "LastAutumn_DevCounterBatteryFastForwardedFire".Translate(wave.waveId);
        return true;
    }

    internal string BuildDebugSummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"HasTriggeredCounterBatteryOnce: {hasTriggeredCounterBatteryOnce}");
        sb.AppendLine($"ActiveWaves: {activeWaves.Count}");

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        for (int i = 0; i < activeWaves.Count; i++)
        {
            CounterBatteryWave w = activeWaves[i];
            sb.AppendLine(
                $"--- Wave #{w.waveId} (Round {w.currentRound}, NextFire in {w.TicksUntilNextFire.ToStringTicksToPeriod()}) ---");
            sb.AppendLine(
                $"  Points: raw={w.rawThreatPoints:F1}, waveMult={w.waveMultiplier:F2}, powerShift={w.powerShiftMultiplier:F2}, " +
                $"final={w.finalPoints}, budget={w.allocatedBudget}, first={w.isFirstCounterBattery}");
            for (int j = 0; j < w.sites.Count; j++)
            {
                CounterBatterySiteRecord s = w.sites[j];
                sb.AppendLine(
                    $"  Site {s.siteCode}: tile={s.worldSite?.Tile}, hasMap={s.worldSite?.HasMap ?? false}, " +
                    $"guns={s.CountOperationalGuns()}/{s.initialGuns}, gunners={s.CountQualifiedGunners(kingdom)}/{s.initialGunners}, " +
                    $"guardsInit={s.initialGuards}, shells={s.remainingShells}/{s.initialShells}, " +
                    $"firepower={s.GetOperationalFirepower(kingdom)}, neutralized={s.permanentlyNeutralized}, " +
                    $"depleted={s.depletedAndWithdrawn}, lockedTarget={s.lockedTargetCell}");
            }
        }
        return sb.ToString();
    }

    private CounterBatteryWave GetFirstActiveWave()
    {
        for (int i = 0; i < activeWaves.Count; i++)
        {
            if (activeWaves[i].IsActive)
                return activeWaves[i];
        }
        return null;
    }
}

// --- Placeholder Kingdom Heavy Mortar Building (uses vanilla TurretMortar_Base + TurretMortar_Top textures) ---

[StaticConstructorOnStartup]
public sealed class Building_KingdomHeavyMortar : Building
{
    private static readonly Graphic MortarBarrelGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Building/Security/TurretMortar_Top",
            ShaderDatabase.Cutout,
            new Vector2(2.4f, 2.4f),
            Color.white);

    private static readonly Graphic MortarBarrelDisabledGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Building/Security/TurretMortar_Top",
            ShaderDatabase.Cutout,
            new Vector2(2.4f, 2.4f),
            new Color(0.45f, 0.45f, 0.45f, 1f));

    internal int waveId = -1;
    internal int siteIndex = -1;
    internal int slotIndex = -1;
    internal bool suppressDeSpawnLossForMapUnload;

    private bool permanentlyDisabled;
    private bool disableNotified;
    private float barrelAngle = 35f;

    public bool PermanentlyDisabled => permanentlyDisabled;

    internal void BindToBatterySlot(int linkedWaveId, int linkedSiteIndex, int linkedSlotIndex, bool disabledOnSpawn)
    {
        waveId = linkedWaveId;
        siteIndex = linkedSiteIndex;
        slotIndex = linkedSlotIndex;
        permanentlyDisabled = disabledOnSpawn;
        disableNotified = disabledOnSpawn;
        barrelAngle = 20f + (linkedSlotIndex % 4) * 18f;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref waveId, "waveId", -1);
        Scribe_Values.Look(ref siteIndex, "siteIndex", -1);
        Scribe_Values.Look(ref slotIndex, "slotIndex", -1);
        Scribe_Values.Look(ref permanentlyDisabled, "permanentlyDisabled", false);
        Scribe_Values.Look(ref disableNotified, "disableNotified", false);
        Scribe_Values.Look(ref barrelAngle, "barrelAngle", 35f);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        Vector3 topPos = drawLoc;
        topPos.y += 0.04f;
        float angle = permanentlyDisabled ? barrelAngle + 55f : barrelAngle;
        Graphic barrel = permanentlyDisabled ? MortarBarrelDisabledGraphic : MortarBarrelGraphic;
        barrel?.Draw(topPos, Rot4.North, this, angle);
    }

    protected override void Tick()
    {
        base.Tick();
        if (permanentlyDisabled && Spawned && Map != null && this.IsHashIntervalTick(50))
            FleckMaker.ThrowSmoke(DrawPos, Map, 0.9f);
    }

    public override void PostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
    {
        base.PostApplyDamage(dinfo, totalDamageDealt);
        CheckAndUpdateDisabledState(notifyManager: true);
    }

    public override void SetFaction(Faction newFaction, Pawn recruiter = null)
    {
        base.SetFaction(newFaction, recruiter);
        CheckAndUpdateDisabledState(notifyManager: true);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        if (!suppressDeSpawnLossForMapUnload)
        {
            permanentlyDisabled = true;
            NotifyManager();
        }
        base.DeSpawn(mode);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (!suppressDeSpawnLossForMapUnload)
        {
            permanentlyDisabled = true;
            NotifyManager();
        }
        base.Destroy(mode);
    }

    internal void CheckAndUpdateDisabledState(bool notifyManager)
    {
        if (permanentlyDisabled)
            return;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        float thresholdHp = MaxHitPoints * CounterBatteryTuning.GunDisableHpFraction;
        bool lostControl = Destroyed || !Spawned || (kingdom != null && Faction != kingdom);
        bool belowThreshold = HitPoints <= thresholdHp;

        if (!lostControl && !belowThreshold)
            return;

        permanentlyDisabled = true;
        if (!disableNotified && Spawned && Map != null)
        {
            disableNotified = true;
            FleckMaker.ThrowSmoke(DrawPos, Map, 2.2f);
            FleckMaker.ThrowMicroSparks(DrawPos, Map);
            MoteMaker.ThrowText(DrawPos, Map, "LastAutumn_ArtilleryGunDisabledMote".Translate(), Color.yellow, 4.5f);
            Messages.Message(
                "LastAutumn_ArtilleryGunDisabledMessage".Translate(),
                new LookTargets(this),
                MessageTypeDefOf.PositiveEvent);
        }

        if (notifyManager)
            NotifyManager();
    }

    private void NotifyManager()
    {
        if (waveId >= 0 && siteIndex >= 0)
            Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>()?.NotifySiteCombatStateChanged(waveId, siteIndex);
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        int disableHp = Mathf.FloorToInt(MaxHitPoints * CounterBatteryTuning.GunDisableHpFraction);
        string status = permanentlyDisabled
            ? "LastAutumn_ArtilleryGunInspectDisabled".Translate().RawText
            : "LastAutumn_ArtilleryGunInspectOperational".Translate(HitPoints, MaxHitPoints, disableHp).RawText;

        return baseText.NullOrEmpty() ? status : baseText + "\n" + status;
    }
}

// --- World Site for Kingdom Artillery Battery ---

public sealed class Site_KingdomArtilleryBattery : Site
{
    internal int waveId = -1;
    internal int siteIndex = -1;
    internal string siteCode;

    public override AcceptanceReport CanBeSettled => false;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref waveId, "waveId", -1);
        Scribe_Values.Look(ref siteIndex, "siteIndex", -1);
        Scribe_Values.Look(ref siteCode, "siteCode");
    }

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        if (!HasMap)
            return false;

        if (Map.mapPawns.AnyPawnBlockingMapRemoval ||
            Map.AnyBuildingBlockingMapRemoval ||
            TransporterUtility.IncomingTransporterPreventingMapRemoval(Map))
        {
            return false;
        }

        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        manager?.SnapshotSiteBeforeMapUnload(this);

        (_, CounterBatterySiteRecord record) = manager != null
            ? manager.FindRecordForSite(this)
            : (null, null);

        alsoRemoveWorldObject = record == null || record.permanentlyNeutralized || record.depletedAndWithdrawn;
        return true;
    }

    public override void PostRemove()
    {
        base.PostRemove();
        Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>()?.NotifyWorldSiteRemoved(this);
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return baseText;

        (CounterBatteryWave wave, CounterBatterySiteRecord record) = manager.FindRecordForSite(this);
        if (wave == null || record == null)
            return baseText;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        string extra;
        if (record.permanentlyNeutralized)
        {
            extra = "LastAutumn_CounterBatterySiteInspectNeutralized".Translate();
        }
        else if (record.depletedAndWithdrawn || record.remainingShells <= 0)
        {
            extra = "LastAutumn_CounterBatterySiteInspectDepleted".Translate();
        }
        else
        {
            extra = "LastAutumn_CounterBatterySiteInspectActive".Translate(
                record.CountOperationalGuns(),
                record.initialGuns,
                record.CountQualifiedGunners(kingdom),
                record.initialGunners,
                record.remainingShells,
                record.GetOperationalFirepower(kingdom),
                wave.TicksUntilNextFire.ToStringTicksToPeriod());
        }

        return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
    }
}

// --- Map Generator Step for Placeholder Artillery Battery ---

public sealed class GenStep_KingdomArtilleryBattery : GenStep
{
    public override int SeedPart => 14351;

    public override void Generate(Map map, GenStepParams parms)
    {
        PrefabDef prefab = LastAutumnDefs.LastAutumn_KingdomArtilleryBatteryPrefab;
        if (prefab == null)
        {
            Log.Error("[Last Autumn] Missing LastAutumn_KingdomArtilleryBatteryPrefab.");
            return;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        var site = map.Parent as Site_KingdomArtilleryBattery;
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        (CounterBatteryWave wave, CounterBatterySiteRecord record) = manager != null
            ? manager.FindRecordForSite(site)
            : (null, null);

        IntVec3 center = map.Center;
        IntVec3 root = PrefabUtility.GetRoot(prefab, center, Rot4.North);
        ArtilleryBatteryPrefabExtension layout = prefab.GetModExtension<ArtilleryBatteryPrefabExtension>();

        CellRect footprint = FixedPrefabUtility.SpawnFixedPrefab(
            map,
            prefab,
            center,
            Rot4.North,
            faction: kingdom,
            autoRoofEnclosedRooms: false,
            clearMargin: 3,
            usedRectMargin: 4,
            onSpawned: thing =>
            {
                if (thing is Building_SteamHub || thing.def == ThingDefOf.Campfire)
                {
                    CompRefuelable refuelable = thing.TryGetComp<CompRefuelable>();
                    refuelable?.Refuel(refuelable.Props.fuelCapacity);
                }
            });

        IntVec3 startSpot = footprint.IsEmpty
            ? center + new IntVec3(0, 0, -16)
            : new IntVec3(center.x, 0, footprint.minZ - 3);
        if (startSpot.InBounds(map) && startSpot.Standable(map))
            MapGenerator.PlayerStartSpot = startSpot;

        if (record == null)
            return;

        if (!record.mapGeneratedOnce)
        {
            SpawnInitialBatteryContents(map, root, center, layout, kingdom, wave, record);
            record.mapGeneratedOnce = true;
        }
        else
        {
            RestoreBatteryContentsOnReentry(map, root, center, layout, kingdom, wave, record);
        }
    }

    private static void SpawnInitialBatteryContents(
        Map map,
        IntVec3 root,
        IntVec3 center,
        ArtilleryBatteryPrefabExtension layout,
        Faction kingdom,
        CounterBatteryWave wave,
        CounterBatterySiteRecord record)
    {
        record.gunSlots.Clear();
        record.ammoCrateSlots.Clear();
        record.registeredGunners.Clear();
        record.registeredGuards.Clear();

        List<IntVec3> gunLocals = layout?.gunPositions ?? new List<IntVec3>();
        List<IntVec3> gunnerLocals = layout?.gunnerSpawns ?? new List<IntVec3>();
        List<IntVec3> crateLocals = layout?.ammoCratePositions ?? new List<IntVec3>();
        List<IntVec3> guardLocals = layout?.guardSpawns ?? new List<IntVec3>();

        // 1. Spawn only the allocated initialGuns heavy mortars.
        var gunWorldCells = new List<IntVec3>(record.initialGuns);
        for (int i = 0; i < record.initialGuns; i++)
        {
            IntVec3 cell = i < gunLocals.Count ? root + gunLocals[i] : FindFallbackCell(center, map, 8);
            Building_KingdomHeavyMortar gun = SpawnHeavyMortar(map, cell, kingdom, wave.waveId, record.siteIndex, i, disabled: false, hitPoints: -1);
            gunWorldCells.Add(cell);
            record.gunSlots.Add(new ArtilleryGunSlotState
            {
                slotIndex = i,
                gunRef = gun,
                destroyedOrLost = gun == null,
                permanentlyDisabled = gun == null,
                savedHitPoints = gun?.HitPoints ?? 0
            });
        }

        // 2. Spawn volatile ammo crates (2 stacks).
        for (int i = 0; i < crateLocals.Count; i++)
        {
            IntVec3 cell = root + crateLocals[i];
            Building crate = SpawnAmmoCrate(map, cell, kingdom, hitPoints: -1);
            record.ammoCrateSlots.Add(new ArtilleryAmmoCrateState
            {
                slotIndex = i,
                crateRef = crate,
                destroyed = crate == null,
                savedHitPoints = crate?.HitPoints ?? 0
            });
        }

        // 3. Spawn dedicated gunners (never Elite Commissars!) paired with gun pits.
        var allPawns = new List<Pawn>(record.initialGunners + record.initialGuards);
        var gunnerAnchors = new Dictionary<Pawn, IntVec3>();
        PawnKindDef gunnerKind = ResolveArtilleryPersonnelKind(isGuard: false);

        for (int i = 0; i < record.initialGunners; i++)
        {
            IntVec3 desired = i < gunnerLocals.Count ? root + gunnerLocals[i] : FindFallbackCell(center, map, 10);
            IntVec3 spawnCell = EnsureStandableCell(desired, center, map, 6);
            Pawn gunner = GenerateArtilleryPawn(gunnerKind, kingdom, map.Tile);
            if (gunner == null)
                continue;

            GenSpawn.Spawn(gunner, spawnCell, map);
            record.registeredGunners.Add(gunner);
            allPawns.Add(gunner);
            gunnerAnchors[gunner] = i < gunWorldCells.Count ? gunWorldCells[i] : spawnCell;
        }

        // 4. Spawn guards (placeholder Ratkin soldiers; strictly excludes Elite Commissars).
        for (int i = 0; i < record.initialGuards; i++)
        {
            IntVec3 desired = guardLocals.Count > 0
                ? root + guardLocals[i % guardLocals.Count]
                : FindFallbackCell(center, map, 14);
            IntVec3 spawnCell = EnsureStandableCell(desired, center, map, 8);
            PawnKindDef guardKind = ResolveArtilleryPersonnelKind(isGuard: true);
            Pawn guard = GenerateArtilleryPawn(guardKind, kingdom, map.Tile);
            if (guard == null)
                continue;

            GenSpawn.Spawn(guard, spawnCell, map);
            record.registeredGuards.Add(guard);
            allPawns.Add(guard);
        }

        // Apply TravelWarmth (24h per §2.3) so battery crew survive Whiteout temperatures.
        TravelWarmth.Equip(map, allPawns, caravan: false, durationTicksOverride: CounterBatteryTuning.BatteryCrewWarmthDurationTicks);

        CreateBatteryLord(map, kingdom, center, allPawns, gunnerAnchors, record.depletedAndWithdrawn);
    }

    private static void RestoreBatteryContentsOnReentry(
        Map map,
        IntVec3 root,
        IntVec3 center,
        ArtilleryBatteryPrefabExtension layout,
        Faction kingdom,
        CounterBatteryWave wave,
        CounterBatterySiteRecord record)
    {
        List<IntVec3> gunLocals = layout?.gunPositions ?? new List<IntVec3>();
        List<IntVec3> gunnerLocals = layout?.gunnerSpawns ?? new List<IntVec3>();
        List<IntVec3> crateLocals = layout?.ammoCratePositions ?? new List<IntVec3>();
        List<IntVec3> guardLocals = layout?.guardSpawns ?? new List<IntVec3>();

        // 1. Restore ONLY non-destroyed guns with exact saved HP and permanentlyDisabled flags.
        var gunWorldCells = new List<IntVec3>(record.gunSlots.Count);
        for (int i = 0; i < record.gunSlots.Count; i++)
        {
            ArtilleryGunSlotState slot = record.gunSlots[i];
            IntVec3 cell = slot.slotIndex < gunLocals.Count ? root + gunLocals[slot.slotIndex] : FindFallbackCell(center, map, 8);
            gunWorldCells.Add(cell);
            if (slot.destroyedOrLost)
            {
                slot.gunRef = null;
                continue;
            }

            Building_KingdomHeavyMortar gun = SpawnHeavyMortar(
                map, cell, kingdom, wave.waveId, record.siteIndex, slot.slotIndex,
                disabled: slot.permanentlyDisabled, hitPoints: slot.savedHitPoints);
            slot.gunRef = gun;
        }

        // 2. Restore ONLY non-destroyed ammo crates with saved HP.
        for (int i = 0; i < record.ammoCrateSlots.Count; i++)
        {
            ArtilleryAmmoCrateState crateSlot = record.ammoCrateSlots[i];
            if (crateSlot.destroyed)
            {
                crateSlot.crateRef = null;
                continue;
            }

            IntVec3 cell = crateSlot.slotIndex < crateLocals.Count ? root + crateLocals[crateSlot.slotIndex] : FindFallbackCell(center, map, 10);
            crateSlot.crateRef = SpawnAmmoCrate(map, cell, kingdom, crateSlot.savedHitPoints);
        }

        // 3. Re-spawn ONLY surviving uncaptured registered gunners & guards (strictly zero replacements!).
        var allPawns = new List<Pawn>();
        var gunnerAnchors = new Dictionary<Pawn, IntVec3>();

        for (int i = 0; i < record.registeredGunners.Count; i++)
        {
            Pawn gunner = record.registeredGunners[i];
            if (!CanRespawnPreservedPawn(gunner, kingdom))
                continue;

            IntVec3 desired = i < gunnerLocals.Count ? root + gunnerLocals[i] : FindFallbackCell(center, map, 10);
            IntVec3 spawnCell = EnsureStandableCell(desired, center, map, 6);
            RespawnPreservedPawn(gunner, spawnCell, map);
            allPawns.Add(gunner);
            gunnerAnchors[gunner] = i < gunWorldCells.Count ? gunWorldCells[i] : spawnCell;
        }

        for (int i = 0; i < record.registeredGuards.Count; i++)
        {
            Pawn guard = record.registeredGuards[i];
            if (!CanRespawnPreservedPawn(guard, kingdom))
                continue;

            IntVec3 desired = guardLocals.Count > 0
                ? root + guardLocals[i % guardLocals.Count]
                : FindFallbackCell(center, map, 14);
            IntVec3 spawnCell = EnsureStandableCell(desired, center, map, 8);
            RespawnPreservedPawn(guard, spawnCell, map);
            allPawns.Add(guard);
        }

        if (allPawns.Count > 0)
        {
            TravelWarmth.Equip(map, allPawns, caravan: false, durationTicksOverride: CounterBatteryTuning.BatteryCrewWarmthDurationTicks);
            CreateBatteryLord(map, kingdom, center, allPawns, gunnerAnchors, record.depletedAndWithdrawn);
        }
    }

    internal static bool CanRespawnPreservedPawn(Pawn pawn, Faction kingdom) =>
        pawn != null &&
        !pawn.Dead &&
        !pawn.Destroyed &&
        !pawn.Spawned &&
        !pawn.IsPrisoner &&
        !pawn.IsPrisonerOfColony &&
        (kingdom == null || pawn.Faction == kingdom) &&
        pawn.GetCaravan() == null;

    internal static void RespawnPreservedPawn(Pawn pawn, IntVec3 cell, Map map)
    {
        if (Find.WorldPawns.Contains(pawn))
            Find.WorldPawns.RemovePawn(pawn);
        GenSpawn.Spawn(pawn, cell, map);
    }

    private static Building_KingdomHeavyMortar SpawnHeavyMortar(
        Map map,
        IntVec3 cell,
        Faction kingdom,
        int waveId,
        int siteIndex,
        int slotIndex,
        bool disabled,
        int hitPoints)
    {
        ThingDef gunDef = LastAutumnDefs.LastAutumn_KingdomHeavyMortar;
        if (gunDef == null || !cell.InBounds(map))
            return null;

        if (ThingMaker.MakeThing(gunDef) is not Building_KingdomHeavyMortar gun)
            return null;

        if (kingdom != null)
            gun.SetFactionDirect(kingdom);

        gun.BindToBatterySlot(waveId, siteIndex, slotIndex, disabled);
        if (hitPoints > 0)
            gun.HitPoints = Mathf.Clamp(hitPoints, 1, gun.MaxHitPoints);

        GenSpawn.Spawn(gun, cell, map, Rot4.North);
        return gun;
    }

    private static Building SpawnAmmoCrate(Map map, IntVec3 cell, Faction kingdom, int hitPoints)
    {
        ThingDef crateDef = LastAutumnDefs.LastAutumn_ArtilleryAmmoCrate;
        if (crateDef == null || !cell.InBounds(map))
            return null;

        if (ThingMaker.MakeThing(crateDef) is not Building crate)
            return null;

        if (kingdom != null && crateDef.CanHaveFaction)
            crate.SetFactionDirect(kingdom);

        if (hitPoints > 0)
            crate.HitPoints = Mathf.Clamp(hitPoints, 1, crate.MaxHitPoints);

        GenSpawn.Spawn(crate, cell, map, Rot4.North);
        return crate;
    }

    private static PawnKindDef ResolveArtilleryPersonnelKind(bool isGuard)
    {
        // Strictly excludes LastAutumn_KingdomEliteCommissar per K-E0 #5.
        if (isGuard && Rand.Chance(0.3f))
        {
            PawnKindDef defender = DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinDefender");
            if (defender != null)
                return defender;
        }

        return LastAutumnDefs.RatkinSoldier
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinSoldier")
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinCombatant")
            ?? LastAutumnDefs.RatkinColonist;
    }

    internal static Pawn GenerateArtilleryPawn(PawnKindDef kind, Faction kingdom, PlanetTile tile)
    {
        if (kind == null || kingdom == null)
            return null;

        var request = new PawnGenerationRequest(
            kind,
            faction: kingdom,
            tile: tile,
            mustBeCapableOfViolence: true,
            allowDowned: false,
            forceGenerateNewPawn: true,
            developmentalStages: DevelopmentalStage.Adult);
        Pawn pawn = PawnGenerator.GeneratePawn(request);
        if (pawn?.equipment != null && pawn.equipment.Primary == null)
        {
            ThingDef rifle = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle")
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_LongSword");
            if (rifle != null && ThingMaker.MakeThing(rifle, rifle.MadeFromStuff ? ThingDefOf.Steel : null) is ThingWithComps weapon)
                pawn.equipment.AddEquipment(weapon);
        }
        return pawn;
    }

    private static IntVec3 EnsureStandableCell(IntVec3 desired, IntVec3 fallbackCenter, Map map, int radius)
    {
        if (desired.InBounds(map) && desired.Standable(map) && desired.GetFirstPawn(map) == null)
            return desired;

        if (CellFinder.TryFindRandomCellNear(desired, map, radius,
                c => c.InBounds(map) && c.Standable(map) && c.GetFirstPawn(map) == null, out IntVec3 near))
            return near;

        return FindFallbackCell(fallbackCenter, map, radius + 6);
    }

    private static IntVec3 FindFallbackCell(IntVec3 center, Map map, int radius)
    {
        if (CellFinder.TryFindRandomCellNear(center, map, radius,
                c => c.InBounds(map) && c.Standable(map), out IntVec3 found))
            return found;

        return center;
    }

    private static void CreateBatteryLord(
        Map map,
        Faction kingdom,
        IntVec3 center,
        List<Pawn> pawns,
        Dictionary<Pawn, IntVec3> gunnerAnchors,
        bool startWithdrawing)
    {
        if (pawns == null || pawns.Count == 0 || kingdom == null)
            return;

        var lordJob = new LordJob_ArtilleryBatteryDefense(center, gunnerAnchors);
        Lord lord = LordMaker.MakeNewLord(kingdom, lordJob, map, pawns);
        if (startWithdrawing)
            lord.ReceiveMemo(LordJob_ArtilleryBatteryDefense.WithdrawMemo);
    }
}

// --- Battery Defense Lord (gunners stay near guns, guards defend perimeter, withdraw when out of ammo per EC-08) ---

public sealed class LordJob_ArtilleryBatteryDefense : LordJob
{
    internal const string WithdrawMemo = "LastAutumn_ArtilleryWithdraw";

    private IntVec3 batteryCenter;
    private List<Pawn> gunnerKeys = new();
    private List<IntVec3> gunnerAnchorValues = new();

    public LordJob_ArtilleryBatteryDefense()
    {
    }

    public LordJob_ArtilleryBatteryDefense(IntVec3 batteryCenter, Dictionary<Pawn, IntVec3> gunnerAnchors)
    {
        this.batteryCenter = batteryCenter;
        if (gunnerAnchors != null)
        {
            foreach (KeyValuePair<Pawn, IntVec3> kv in gunnerAnchors)
            {
                gunnerKeys.Add(kv.Key);
                gunnerAnchorValues.Add(kv.Value);
            }
        }
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var defendToil = new LordToil_ArtilleryBatteryDefend(batteryCenter, BuildAnchorLookup());
        graph.StartingToil = defendToil;

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: false, interruptCurrentJob: true);
        graph.AddToil(exitToil);

        var withdrawTransition = new Transition(defendToil, exitToil);
        withdrawTransition.AddTrigger(new Trigger_Memo(WithdrawMemo));
        graph.AddTransition(withdrawTransition);

        return graph;
    }

    private Dictionary<Pawn, IntVec3> BuildAnchorLookup()
    {
        var map = new Dictionary<Pawn, IntVec3>();
        int count = Math.Min(gunnerKeys.Count, gunnerAnchorValues.Count);
        for (int i = 0; i < count; i++)
        {
            if (gunnerKeys[i] != null)
                map[gunnerKeys[i]] = gunnerAnchorValues[i];
        }
        return map;
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref batteryCenter, "batteryCenter", IntVec3.Invalid);
        Scribe_Collections.Look(ref gunnerKeys, "gunnerKeys", LookMode.Reference);
        Scribe_Collections.Look(ref gunnerAnchorValues, "gunnerAnchorValues", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            gunnerKeys ??= new List<Pawn>();
            gunnerAnchorValues ??= new List<IntVec3>();
        }
    }
}

public sealed class LordToil_ArtilleryBatteryDefend : LordToil
{
    private readonly IntVec3 center;
    private readonly Dictionary<Pawn, IntVec3> gunnerAnchors;

    public LordToil_ArtilleryBatteryDefend(IntVec3 center, Dictionary<Pawn, IntVec3> gunnerAnchors)
    {
        this.center = center;
        this.gunnerAnchors = gunnerAnchors ?? new Dictionary<Pawn, IntVec3>();
    }

    public override void UpdateAllDuties()
    {
        DutyDef gunnerDuty = LastAutumnDefs.LastAutumn_ArtilleryGunnerDefend ?? DutyDefOf.Defend;
        DutyDef guardDuty = LastAutumnDefs.LastAutumn_ArtilleryGuardDefend ?? DutyDefOf.Defend;

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn p = lord.ownedPawns[i];
            if (p?.mindState == null)
                continue;

            if (gunnerAnchors.TryGetValue(p, out IntVec3 anchor) && anchor.IsValid)
                p.mindState.duty = new PawnDuty(gunnerDuty, anchor);
            else
                p.mindState.duty = new PawnDuty(guardDuty, center);
        }
    }
}

// --- High-Altitude Plunging Artillery Shell with Dense Smoke Trail ---

[StaticConstructorOnStartup]
public class IncomingArtilleryShell : Thing
{
    internal const float DefaultStartHeight = 165f;
    internal const float ViewportClearanceCells = 36f;
    internal const float MapEdgeClearanceCells = 32f;
    internal const float TargetPlungeSpeedCellsPerTick = 2.65f;
    internal const int MinDescentTicks = 52;
    internal const int MaxDescentTicks = 135;
    private const float DescentExponent = 1.30f;

    private static readonly Graphic HeShellGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Projectile/ShellHighExplosive",
            ShaderDatabase.TransparentPostLight,
            new Vector2(1.7f, 1.7f),
            Color.white);

    private static readonly Graphic IncendiaryShellGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Projectile/ShellIncendiary",
            ShaderDatabase.TransparentPostLight,
            new Vector2(1.7f, 1.7f),
            Color.white);

    private static readonly Graphic TailGlowHeGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Mote/ExplosionFlash",
            ShaderDatabase.MoteGlow,
            new Vector2(2.8f, 2.8f),
            new Color(1f, 0.72f, 0.32f, 0.90f));

    private static readonly Graphic TailGlowIncendiaryGraphic =
        GraphicDatabase.Get<Graphic_Single>(
            "Things/Mote/ExplosionFlash",
            ShaderDatabase.MoteGlow,
            new Vector2(3.4f, 3.4f),
            new Color(1f, 0.45f, 0.14f, 0.95f));

    protected int age;
    protected int descentTicks = 50;
    protected float startHeight = DefaultStartHeight;
    protected float lateralOffsetX;
    private bool isIncendiary;
    private ThingDef projectileDef;
    private bool whistlePlayed;

    public static IncomingArtilleryShell SpawnAt(
        Map map,
        IntVec3 impactCell,
        ThingDef shellProjectileDef,
        bool incendiary,
        float lateralSlopeX)
    {
        if (map == null || !impactCell.InBounds(map) || LastAutumnDefs.LastAutumn_IncomingArtilleryShell == null)
            return null;

        // Guarantee entry well above both the northern map border and the player's current fully-zoomed-out viewport.
        float minAboveMapEdge = (map.Size.z - impactCell.z) + MapEdgeClearanceCells;
        float minAboveCamera = 0f;
        if (Find.CurrentMap == map && Find.CameraDriver != null)
            minAboveCamera = (Find.CameraDriver.CurrentViewRect.maxZ - impactCell.z) + ViewportClearanceCells;

        float startHeight = Mathf.Max(DefaultStartHeight, Mathf.Max(minAboveMapEdge, minAboveCamera)) + Rand.Range(0f, 18f);
        int descentTicks = Mathf.Clamp(
            Mathf.RoundToInt(startHeight / TargetPlungeSpeedCellsPerTick) + Rand.RangeInclusive(-4, 5),
            MinDescentTicks,
            MaxDescentTicks);

        var shell = (IncomingArtilleryShell)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_IncomingArtilleryShell);
        shell.age = 0;
        shell.descentTicks = descentTicks;
        shell.startHeight = startHeight;
        shell.lateralOffsetX = lateralSlopeX * startHeight;
        shell.isIncendiary = incendiary;
        shell.projectileDef = shellProjectileDef;
        shell.whistlePlayed = false;
        GenSpawn.Spawn(shell, impactCell, map);
        return shell;
    }

    public override Vector3 DrawPos => ComputeWorldPos(age);

    private Vector3 ComputeWorldPos(float tickAge)
    {
        float t = Mathf.Clamp01(tickAge / Mathf.Max(1f, descentTicks));
        float remaining = 1f - Mathf.Pow(t, DescentExponent);
        Vector3 ground = base.DrawPos;
        return new Vector3(
            ground.x + lateralOffsetX * remaining,
            AltitudeLayer.MoteOverhead.AltitudeFor(),
            ground.z + startHeight * remaining);
    }

    private float ComputeFallAngle()
    {
        Vector3 dir = new Vector3(-lateralOffsetX, 0f, -startHeight);
        return dir.sqrMagnitude > 0.001f ? dir.AngleFlat() : 180f;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref age, "age", 0);
        Scribe_Values.Look(ref descentTicks, "descentTicks", 50);
        Scribe_Values.Look(ref startHeight, "startHeight", DefaultStartHeight);
        Scribe_Values.Look(ref lateralOffsetX, "lateralOffsetX", 0f);
        Scribe_Values.Look(ref isIncendiary, "isIncendiary", false);
        Scribe_Defs.Look(ref projectileDef, "projectileDef");
        Scribe_Values.Look(ref whistlePlayed, "whistlePlayed", false);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        float angle = ComputeFallAngle();
        Vector3 tailDir = new Vector3(lateralOffsetX, 0f, startHeight).normalized;
        Vector3 tailPos = drawLoc + tailDir * 0.65f;
        tailPos.y = drawLoc.y - 0.01f;

        Graphic glow = isIncendiary ? TailGlowIncendiaryGraphic : TailGlowHeGraphic;
        glow?.Draw(tailPos, Rot4.North, this, angle);

        Graphic shellGraphic = isIncendiary ? IncendiaryShellGraphic : HeShellGraphic;
        shellGraphic?.Draw(drawLoc, Rot4.North, this, angle);
    }

    protected override void Tick()
    {
        base.Tick();
        if (Map == null)
        {
            Destroy();
            return;
        }

        if (!whistlePlayed)
        {
            whistlePlayed = true;
            SoundDef preImpact = projectileDef?.projectile?.soundImpactAnticipate
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("MortarRound_PreImpact");
            preImpact?.PlayOneShot(new TargetInfo(Position, Map));
        }

        Vector3 prevPos = ComputeWorldPos(age);
        age++;
        Vector3 curPos = ComputeWorldPos(age);

        EmitSmokeTrail(prevPos, curPos);

        if (age >= descentTicks)
            ImpactAndDestroy();
    }

    private void EmitSmokeTrail(Vector3 fromPos, Vector3 toPos)
    {
        FleckDef smokeDef = LastAutumnDefs.LastAutumn_ArtilleryShellSmoke ?? LastAutumnDefs.LastAutumn_FlareSmoke;
        if (smokeDef == null)
            return;

        float progress = Mathf.Clamp01(age / (float)Math.Max(1, descentTicks));
        float stepDist = Vector3.Distance(fromPos, toPos);
        int substeps = Mathf.Clamp(Mathf.CeilToInt(stepDist * 2.4f), 4, 12);
        for (int s = 0; s < substeps; s++)
        {
            float frac = (s + 0.5f) / substeps;
            Vector3 pos = Vector3.Lerp(fromPos, toPos, frac);
            pos.x += Rand.Range(-0.18f, 0.18f);
            pos.z += Rand.Range(-0.18f, 0.18f);
            if (!pos.ToIntVec3().InBounds(Map))
                continue;

            // High-contrast dark charcoal gunsmoke outer plume so the trail pops vividly over white snow.
            float outerScale = Rand.Range(1.0f, 1.65f) * Mathf.Lerp(0.85f, 1.20f, progress);
            var darkSmoke = FleckMaker.GetDataStatic(pos, Map, smokeDef, outerScale);
            darkSmoke.instanceColor = isIncendiary
                ? new Color(0.22f, 0.18f, 0.16f, 0.86f)
                : new Color(0.24f, 0.25f, 0.28f, 0.85f);
            darkSmoke.velocityAngle = Rand.Range(0f, 360f);
            darkSmoke.velocitySpeed = Rand.Range(0.12f, 0.38f);
            darkSmoke.rotation = Rand.Range(0f, 360f);
            darkSmoke.rotationRate = Rand.Range(-45f, 45f);
            Map.flecks.CreateFleck(darkSmoke);

            // Brighter inner exhaust core every other substep for depth & hot contrail feel.
            if (s % 2 == 0)
            {
                var coreSmoke = FleckMaker.GetDataStatic(pos, Map, smokeDef, outerScale * 0.58f);
                coreSmoke.instanceColor = isIncendiary
                    ? new Color(0.95f, 0.56f, 0.24f, 0.62f)
                    : new Color(0.76f, 0.78f, 0.82f, 0.58f);
                coreSmoke.velocityAngle = Rand.Range(0f, 360f);
                coreSmoke.velocitySpeed = Rand.Range(0.06f, 0.20f);
                coreSmoke.rotation = Rand.Range(0f, 360f);
                coreSmoke.rotationRate = Rand.Range(-30f, 30f);
                Map.flecks.CreateFleck(coreSmoke);
            }
        }

        // Occasional hot spark / fire glow trailing behind the plunging shell.
        if (age % 2 == 0 && toPos.ToIntVec3().InBounds(Map))
            FleckMaker.ThrowFireGlow(toPos, Map, isIncendiary ? 1.1f : 0.7f);
    }

    protected virtual void ImpactAndDestroy()
    {
        Map map = Map;
        IntVec3 pos = Position;
        ThingDef projDef = projectileDef
            ?? DefDatabase<ThingDef>.GetNamedSilentFail(isIncendiary ? "Bullet_Shell_Incendiary" : "Bullet_Shell_HighExplosive");

        Destroy();
        if (map == null || !pos.InBounds(map))
            return;

        // Thick rock roof blocks overhead artillery shells just like vanilla mortars.
        RoofDef roof = pos.GetRoof(map);
        if (roof != null && roof.isThickRoof)
        {
            SoundDef hitThick = projDef?.projectile?.soundHitThickRoof
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("Artillery_HitThickRoof");
            hitThick?.PlayOneShot(new TargetInfo(pos, map));
            FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.2f, new Color(0.65f, 0.65f, 0.68f, 0.85f));
            return;
        }

        ProjectileProperties props = projDef?.projectile;
        DamageDef damageDef = props?.damageDef ?? (isIncendiary ? DamageDefOf.Flame : DamageDefOf.Bomb);
        float radius = props != null && props.explosionRadius > 0f ? props.explosionRadius : 2.9f;
        int damageAmount = props != null ? props.GetDamageAmount((Thing)null) : -1;
        float armorPen = props != null ? props.GetArmorPenetration(null) : -1f;
        SoundDef soundExplode = props?.soundExplode;
        ThingDef preSpawn = props?.preExplosionSpawnThingDef;
        float preSpawnChance = props?.preExplosionSpawnChance ?? 0f;
        int preSpawnCount = props?.preExplosionSpawnThingCount ?? 1;
        ThingDef preSpawnSingle = props?.preExplosionSpawnSingleThingDef;
        ThingDef postSpawn = props?.postExplosionSpawnThingDef;
        float postSpawnChance = props?.postExplosionSpawnChance ?? 0f;
        int postSpawnCount = props?.postExplosionSpawnThingCount ?? 1;
        ThingDef postSpawnSingle = props?.postExplosionSpawnSingleThingDef;
        float fireChance = props?.explosionChanceToStartFire ?? (isIncendiary ? 0.5f : 0f);
        bool falloff = props?.explosionDamageFalloff ?? false;
        float screenShake = props?.screenShakeFactor ?? 1f;

        GenExplosion.DoExplosion(
            center: pos,
            map: map,
            radius: radius,
            damType: damageDef,
            instigator: null,
            damAmount: damageAmount,
            armorPenetration: armorPen,
            explosionSound: soundExplode,
            weapon: null,
            projectile: projDef,
            intendedTarget: null,
            postExplosionSpawnThingDef: postSpawn,
            postExplosionSpawnChance: postSpawnChance,
            postExplosionSpawnThingCount: postSpawnCount,
            applyDamageToExplosionCellsNeighbors: props?.applyDamageToExplosionCellsNeighbors ?? false,
            preExplosionSpawnThingDef: preSpawn,
            preExplosionSpawnChance: preSpawnChance,
            preExplosionSpawnThingCount: preSpawnCount,
            chanceToStartFire: fireChance,
            damageFalloff: falloff,
            screenShakeFactor: screenShake,
            postExplosionSpawnSingleThingDef: postSpawnSingle,
            preExplosionSpawnSingleThingDef: preSpawnSingle);

        // Impact smoke & dust cloud burst
        FleckMaker.ThrowDustPuffThick(pos.ToVector3Shifted(), map, 2.6f, new Color(0.35f, 0.35f, 0.38f, 0.85f));
    }
}

// --- Incoming Salvo Scheduler + Telegraph & Battlefield Tactical Overlays ---

public sealed class PendingIncomingArtilleryShell : IExposable
{
    public IntVec3 targetCell;
    public float lateralSlantX;
    public bool isIncendiary;
    public ThingDef projectileDef;
    public int launchTick;

    public void ExposeData()
    {
        Scribe_Values.Look(ref targetCell, "targetCell", IntVec3.Invalid);
        Scribe_Values.Look(ref lateralSlantX, "lateralSlantX", 0f);
        Scribe_Values.Look(ref isIncendiary, "isIncendiary", false);
        Scribe_Defs.Look(ref projectileDef, "projectileDef");
        Scribe_Values.Look(ref launchTick, "launchTick", 0);
    }
}

public sealed class MapComponent_CounterBatteryVisuals : MapComponent
{
    private List<PendingIncomingArtilleryShell> pendingShells = new();

    public MapComponent_CounterBatteryVisuals(Map map) : base(map)
    {
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref pendingShells, "pendingArtilleryShells", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            pendingShells ??= new List<PendingIncomingArtilleryShell>();
    }

    internal void QueueArtillerySalvo(IntVec3 targetCenter, int shellCount, PlanetTile siteTile, int siteIndex)
    {
        if (!targetCenter.IsValid || shellCount <= 0)
            return;

        ThingDef heDef = DefDatabase<ThingDef>.GetNamedSilentFail("Bullet_Shell_HighExplosive");
        ThingDef incendiaryDef = DefDatabase<ThingDef>.GetNamedSilentFail("Bullet_Shell_Incendiary") ?? heDef;
        if (heDef == null)
            return;

        int now = Find.TickManager.TicksGame;
        float baseSlopeX = ComputeBatteryLateralSlope(map, siteTile, siteIndex);

        for (int i = 0; i < shellCount; i++)
        {
            IntVec3 scattered = PickScatteredCell(map, targetCenter, CounterBatteryTuning.ShellScatterRadius);
            bool incendiary = !Rand.Chance(CounterBatteryTuning.HighExplosiveShellChance);
            ThingDef projDef = incendiary ? incendiaryDef : heDef;
            float slope = Mathf.Clamp(baseSlopeX + Rand.Range(-0.04f, 0.04f), -0.18f, 0.18f);

            pendingShells.Add(new PendingIncomingArtilleryShell
            {
                targetCell = scattered,
                lateralSlantX = slope,
                isIncendiary = incendiary,
                projectileDef = projDef,
                launchTick = now + i * Rand.RangeInclusive(14, 28)
            });
        }
    }

    public override void MapComponentTick()
    {
        if (pendingShells.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        for (int i = pendingShells.Count - 1; i >= 0; i--)
        {
            PendingIncomingArtilleryShell shell = pendingShells[i];
            if (shell == null || shell.projectileDef == null || !shell.targetCell.InBounds(map))
            {
                pendingShells.RemoveAt(i);
                continue;
            }

            if (now < shell.launchTick)
                continue;

            IncomingArtilleryShell.SpawnAt(
                map,
                shell.targetCell,
                shell.projectileDef,
                shell.isIncendiary,
                shell.lateralSlantX);

            pendingShells.RemoveAt(i);
        }
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map)
            return;

        GameComponent_KingdomRailwayGunBoss.Instance?.DrawWarnings(map);
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null || !manager.HasAnyActiveWave)
            return;

        // 1. Draw red danger impact zone rings on the Home Map during the 0.5h telegraph window.
        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.realtimeSinceStartup * 5f);
        Color ringColor = new Color(1f, 0.22f, 0.16f, pulse);

        IReadOnlyList<CounterBatteryWave> waves = manager.ActiveWaves;
        for (int i = 0; i < waves.Count; i++)
        {
            CounterBatteryWave wave = waves[i];
            if (!wave.IsActive || wave.targetMap != map)
                continue;

            for (int j = 0; j < wave.sites.Count; j++)
            {
                CounterBatterySiteRecord site = wave.sites[j];
                if (!site.CanParticipateInBarrage || !site.lockedTargetCell.IsValid)
                    continue;

                IntVec3 center = site.lockedTargetCell;
                GenDraw.DrawRadiusRing(center, CounterBatteryTuning.ShellScatterRadius, ringColor);
                Vector3 drawCenter = center.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays);
                GenDraw.DrawCircleOutline(drawCenter, 1.35f, SimpleColor.Red);
                GenDraw.DrawCircleOutline(drawCenter, 2.75f, SimpleColor.Red);
            }
        }

        // 2. Draw battlefield markers on active Artillery Battery site maps (operational main guns & dedicated gunners).
        if (map.Parent is Site_KingdomArtilleryBattery batterySite)
        {
            (_, CounterBatterySiteRecord record) = manager.FindRecordForSite(batterySite);
            if (record != null)
            {
                Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
                for (int i = 0; i < record.gunSlots.Count; i++)
                {
                    Building_KingdomHeavyMortar gun = record.gunSlots[i].gunRef;
                    if (gun != null && gun.Spawned && gun.Map == map && !gun.PermanentlyDisabled)
                    {
                        Vector3 pos = gun.DrawPos;
                        pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
                        GenDraw.DrawCircleOutline(pos, 1.65f, SimpleColor.Red);
                    }
                }

                for (int i = 0; i < record.registeredGunners.Count; i++)
                {
                    Pawn gunner = record.registeredGunners[i];
                    if (CounterBatterySiteRecord.IsGunnerQualified(gunner, kingdom, map, requireSpawnedOnMap: true))
                    {
                        Vector3 pos = gunner.DrawPos;
                        pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
                        GenDraw.DrawCircleOutline(pos, 0.72f, SimpleColor.Yellow);
                    }
                }
            }
        }
    }

    public override void MapComponentOnGUI()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;

        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null || !manager.HasAnyActiveWave)
            return;

        // Home map telegraph screen-space labels
        IReadOnlyList<CounterBatteryWave> waves = manager.ActiveWaves;
        for (int i = 0; i < waves.Count; i++)
        {
            CounterBatteryWave wave = waves[i];
            if (!wave.IsActive || wave.targetMap != map)
                continue;

            string timeLeft = wave.TicksUntilNextFire.ToStringTicksToPeriod();
            for (int j = 0; j < wave.sites.Count; j++)
            {
                CounterBatterySiteRecord site = wave.sites[j];
                if (!site.CanParticipateInBarrage || !site.lockedTargetCell.IsValid)
                    continue;

                Vector2 screenPos = GenMapUI.LabelDrawPosFor(site.lockedTargetCell);
                string key = site.lockedTargetIsBlindFire
                    ? "LastAutumn_CounterBatteryBlindZoneLabel"
                    : "LastAutumn_CounterBatteryImpactZoneLabel";
                string label = key.Translate(
                    GameComponent_KingdomCounterBattery.GetSiteDisplayName(site),
                    timeLeft);
                GenMapUI.DrawThingLabel(screenPos, label,
                    site.lockedTargetIsBlindFire ? new Color(1f, 0.72f, 0.28f) : new Color(1f, 0.35f, 0.25f));
            }
        }

        // Artillery site map labels for main guns and dedicated gunners
        if (map.Parent is Site_KingdomArtilleryBattery batterySite)
        {
            (_, CounterBatterySiteRecord record) = manager.FindRecordForSite(batterySite);
            if (record == null)
                return;

            Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
            for (int i = 0; i < record.gunSlots.Count; i++)
            {
                Building_KingdomHeavyMortar gun = record.gunSlots[i].gunRef;
                if (gun == null || !gun.Spawned || gun.Map != map)
                    continue;

                Vector2 screenPos = GenMapUI.LabelDrawPosFor(gun, -0.4f);
                if (gun.PermanentlyDisabled)
                {
                    GenMapUI.DrawThingLabel(screenPos, "LastAutumn_ArtilleryGunOverlayDisabled".Translate(), Color.gray);
                }
                else
                {
                    GenMapUI.DrawThingLabel(screenPos, "LastAutumn_ArtilleryGunOverlayActive".Translate(), new Color(1f, 0.45f, 0.25f));
                }
            }

            for (int i = 0; i < record.registeredGunners.Count; i++)
            {
                Pawn gunner = record.registeredGunners[i];
                if (CounterBatterySiteRecord.IsGunnerQualified(gunner, kingdom, map, requireSpawnedOnMap: true))
                {
                    Vector2 screenPos = GenMapUI.LabelDrawPosFor(gunner, -0.65f);
                    GenMapUI.DrawThingLabel(screenPos, "LastAutumn_ArtilleryGunnerOverlayTag".Translate(), new Color(1f, 0.88f, 0.3f));
                }
            }
        }
    }

    internal static IntVec3 PickScatteredCell(Map map, IntVec3 center, float radius)
    {
        var cells = new List<IntVec3>();
        foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, useCenter: true))
        {
            if (c.InBounds(map))
                cells.Add(c);
        }
        return cells.Count > 0 ? cells.RandomElement() : center;
    }

    private static float ComputeBatteryLateralSlope(Map map, PlanetTile siteTile, int siteIndex)
    {
        if (siteTile.Valid && map.Tile.Valid && siteTile != map.Tile)
        {
            Vector3 fromHome = Find.WorldGrid.GetTileCenter(siteTile) - Find.WorldGrid.GetTileCenter(map.Tile);
            float xSlope = Mathf.Clamp(fromHome.x * 0.16f, -0.14f, 0.14f);
            if (Mathf.Abs(xSlope) >= 0.03f)
                return xSlope;
        }

        return siteIndex % 2 == 0 ? 0.10f : -0.10f;
    }
}

// --- Critical Red Alert for Active Counter-Battery Ops ---

public sealed class Alert_KingdomCounterBattery : Alert_Critical
{
    public Alert_KingdomCounterBattery()
    {
        defaultPriority = AlertPriority.Critical;
    }

    private static CounterBatteryWave FindUrgentWave()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return null;

        CounterBatteryWave best = null;
        IReadOnlyList<CounterBatteryWave> waves = manager.ActiveWaves;
        for (int i = 0; i < waves.Count; i++)
        {
            CounterBatteryWave wave = waves[i];
            if (!wave.IsActive)
                continue;

            if (best == null || wave.nextFireTick < best.nextFireTick)
                best = wave;
        }
        return best;
    }

    public override string GetLabel()
    {
        CounterBatteryWave wave = FindUrgentWave();
        if (wave == null)
            return string.Empty;

        string timeText = wave.TicksUntilNextFire.ToStringTicksToPeriod();
        return wave.IsInTelegraphWindow
            ? "LastAutumn_CounterBatteryAlertImminent".Translate(timeText)
            : "LastAutumn_CounterBatteryAlertLabel".Translate(timeText);
    }

    public override TaggedString GetExplanation()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null)
            return TaggedString.Empty;

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        var sb = new StringBuilder();
        IReadOnlyList<CounterBatteryWave> waves = manager.ActiveWaves;
        for (int i = 0; i < waves.Count; i++)
        {
            CounterBatteryWave wave = waves[i];
            if (!wave.IsActive)
                continue;

            if (sb.Length > 0)
                sb.AppendLine().AppendLine();

            sb.AppendLine("LastAutumn_CounterBatteryAlertWaveHeader".Translate(
                wave.currentRound,
                wave.TicksUntilNextFire.ToStringTicksToPeriod()));

            for (int j = 0; j < wave.sites.Count; j++)
            {
                CounterBatterySiteRecord site = wave.sites[j];
                string siteName = GameComponent_KingdomCounterBattery.GetSiteDisplayName(site);
                if (site.permanentlyNeutralized)
                {
                    sb.AppendLine("LastAutumn_CounterBatteryAlertSiteNeutralized".Translate(siteName));
                }
                else if (site.depletedAndWithdrawn || site.remainingShells <= 0)
                {
                    sb.AppendLine("LastAutumn_CounterBatteryAlertSiteDepleted".Translate(siteName));
                }
                else
                {
                    int guns = site.CountOperationalGuns();
                    int gunners = site.CountQualifiedGunners(kingdom);
                    int firepower = site.GetOperationalFirepower(kingdom);
                    sb.AppendLine("LastAutumn_CounterBatteryAlertSiteStatus".Translate(
                        siteName,
                        guns,
                        site.initialGuns,
                        gunners,
                        site.initialGunners,
                        site.remainingShells,
                        firepower));
                }
            }
        }

        sb.AppendLine();
        sb.Append("LastAutumn_CounterBatteryAlertHint".Translate());
        return sb.ToString();
    }

    public override AlertReport GetReport()
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager == null || !manager.HasAnyActiveWave)
            return false;

        var culprits = new List<GlobalTargetInfo>();
        IReadOnlyList<CounterBatteryWave> waves = manager.ActiveWaves;
        for (int i = 0; i < waves.Count; i++)
        {
            CounterBatteryWave wave = waves[i];
            if (!wave.IsActive)
                continue;

            for (int j = 0; j < wave.sites.Count; j++)
            {
                CounterBatterySiteRecord site = wave.sites[j];
                if (!site.CanParticipateInBarrage)
                    continue;

                if (site.lockedTargetCell.IsValid && wave.targetMap != null)
                    culprits.Add(new GlobalTargetInfo(site.lockedTargetCell, wave.targetMap));

                if (site.worldSite != null && !site.worldSite.Destroyed)
                    culprits.Add(new GlobalTargetInfo(site.worldSite));
            }
        }

        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Active;
    }
}

// --- Immediate Gunner Loss & Inspect String Harmony Patches ---

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class CounterBatteryPawnPatches
{
    static CounterBatteryPawnPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(CounterBatteryPawnPatches)).Patch();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
    private static void OnPawnDowned(Pawn ___pawn)
    {
        NotifyIfActive(___pawn);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void OnPawnKilled(Pawn __instance)
    {
        NotifyIfActive(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
    private static void OnPawnDeSpawned(Pawn __instance)
    {
        NotifyIfActive(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus))]
    private static void OnPawnGuestStatusChanged(Pawn ___pawn)
    {
        NotifyIfActive(___pawn);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    private static void AppendGunnerInspectString(Pawn __instance, ref string __result)
    {
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (!(__instance.Map?.Parent is Site_KingdomRailwayGun site && site.Unit.gunners.Contains(__instance)) &&
            (manager == null || !manager.HasAnyActiveWave || !manager.IsRegisteredDedicatedGunner(__instance)))
            return;

        string tag = "LastAutumn_ArtilleryGunnerInspectTag".Translate();
        __result = __result.NullOrEmpty() ? tag : __result + "\n" + tag;
    }

    private static void NotifyIfActive(Pawn pawn)
    {
        if (pawn == null)
            return;

        if (Scribe.mode == LoadSaveMode.Inactive && GameComponent_KingdomRailwayGunBoss.Instance is { Active: true } boss)
        {
            if (boss.alpha.gunners.Contains(pawn)) boss.CheckDamage(boss.alpha);
            if (boss.beta.gunners.Contains(pawn)) boss.CheckDamage(boss.beta);
        }
        GameComponent_KingdomCounterBattery manager = Current.Game?.GetComponent<GameComponent_KingdomCounterBattery>();
        if (manager?.HasAnyActiveWave == true)
            manager.NotifyPawnStateChanged(pawn);
    }
}
