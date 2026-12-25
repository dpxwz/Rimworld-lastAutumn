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

namespace LastAutumn;

// ============================================================================
// Chapter 5 · K-E2: Kingdom Commissar-Driven Push (督军督战推进)
// ============================================================================

internal static class KingdomCommissarPushTuning
{
    // Locked K-E0 / K-E2 / TBD-3.8 point costs, thresholds & ratios.
    internal const int CommissarPointCost = 135;
    internal const int RegularSoldierPointCost = 90;
    internal const int MinCommissarPushBudget = 990; // 2 commissars (270) + 8 regular soldiers (720)
    internal const int MinRegularFrontlineBudget = 90;
    internal const int MinCommissars = 2;
    internal const int MaxCommissars = 6;
    internal const float TargetCommissarShareMin = 0.15f;
    internal const float TargetCommissarShareMax = 0.20f;
    internal const float TargetCommissarShareMid = 0.175f;
    internal const int CommissarCapHeadcountThreshold = 40;

    // Placeholder tuning constants per spec §5.1 K-E2 & §2.3.
    internal const float FleeCasualtyThreshold = 0.45f;
    internal const int WarmthDurationTicks = 12 * GenDate.TicksPerHour;
    internal const int HeavyArmorEnableEscortBudget = 1000;
    internal const int KnightCommanderEnableEscortBudget = 1800;
    internal const float HeavyArmorBudgetShare = 0.28f;
    internal const int TimeoutMinTicks = 30000;
    internal const int TimeoutMaxTicks = 40000;

    // Whiteout HowlingWind Moving capacity compensation (§2.3 placeholders).
    internal const float RegularRaiderHowlingWindMovingFactor = 0.55f;
    internal const float EliteCommissarHowlingWindMovingFactor = 0.70f;

    internal static int GetUnitPointCost(PawnKindDef kind)
    {
        if (kind == null)
            return RegularSoldierPointCost;
        if (kind == LastAutumnDefs.LastAutumn_KingdomEliteCommissar)
            return CommissarPointCost;
        int power = Mathf.RoundToInt(kind.combatPower);
        return power > 0 ? power : RegularSoldierPointCost;
    }

    internal static bool IsEligibleFrontlineEscortKind(PawnKindDef kind)
    {
        if (kind == null)
            return false;
        if (kind == LastAutumnDefs.LastAutumn_KingdomEliteCommissar ||
            kind == LastAutumnDefs.LastAutumn_KingdomCommissar ||
            QuestOnlyPawnKind.IsExcluded(kind))
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Builds an exact K-E2 / K-E0 frontline assault composition strictly within <paramref name="frontBudget"/>.
    /// Guarantees:
    /// - TotalCost &lt;= frontBudget (never inflates or double-pads budget)
    /// - When allowCommissars &amp;&amp; frontBudget &gt;= 990: 2..6 elite commissars targeting 15%..20% headcount share,
    ///   with max 6 taking priority when total headcount exceeds 40.
    /// - When !allowCommissars || frontBudget &lt; 990 (and &gt;= 90): regular frontal infantry fallback (0 commissars).
    /// - Escort pool strictly excludes elite/oversight commissars.
    /// </summary>
    internal static bool TryBuildPlan(int frontBudget, bool allowCommissars, out CommissarPushPlan plan)
    {
        plan = default;
        if (frontBudget < MinRegularFrontlineBudget)
            return false;

        PawnKindDef eliteCommissar = LastAutumnDefs.LastAutumn_KingdomEliteCommissar;
        bool useCommissarPush = allowCommissars && eliteCommissar != null && frontBudget >= MinCommissarPushBudget;

        if (!useCommissarPush)
        {
            List<PawnKindDef> fallbackEscorts = DraftFrontlineEscorts(
                frontBudget,
                allowHeavyArmor: frontBudget >= HeavyArmorEnableEscortBudget,
                out int fallbackCost);
            if (fallbackEscorts.Count == 0)
                return false;

            plan = new CommissarPushPlan(
                budget: frontBudget,
                usesCommissarPush: false,
                commissarCount: 0,
                escortKinds: fallbackEscorts,
                totalCost: fallbackCost);
            return true;
        }

        // Evaluate commissar counts 2..6 with mixed regular + heavy armor escorts first.
        if (TrySelectCommissarPlan(frontBudget, allowHeavyArmor: true, out CommissarPushPlan mixedBest, out bool mixedIdeal))
        {
            if (mixedIdeal)
            {
                plan = mixedBest;
                return true;
            }

            // If heavy armor unit prices pushed a borderline budget (e.g. 990..1150) slightly outside 15%..20%,
            // compare against pure regular infantry so 990 always achieves 2/10 = 20.0%.
            if (TrySelectCommissarPlan(frontBudget, allowHeavyArmor: false, out CommissarPushPlan regularBest, out bool regularIdeal))
            {
                if (regularIdeal || ComparePlanQuality(regularBest, mixedBest) < 0)
                {
                    plan = regularBest;
                    return true;
                }
            }

            plan = mixedBest;
            return true;
        }

        if (TrySelectCommissarPlan(frontBudget, allowHeavyArmor: false, out CommissarPushPlan pureRegular, out _))
        {
            plan = pureRegular;
            return true;
        }

        return false;
    }

    private static bool TrySelectCommissarPlan(
        int frontBudget,
        bool allowHeavyArmor,
        out CommissarPushPlan bestPlan,
        out bool meetsTargetBandOrCap)
    {
        bestPlan = default;
        meetsTargetBandOrCap = false;
        bool hasAny = false;

        for (int c = MinCommissars; c <= MaxCommissars; c++)
        {
            int commissarCost = c * CommissarPointCost;
            int escortBudget = frontBudget - commissarCost;
            if (escortBudget < MinRegularFrontlineBudget)
                continue;

            List<PawnKindDef> escorts = DraftFrontlineEscorts(escortBudget, allowHeavyArmor, out int escortCost);
            if (escorts.Count == 0)
                continue;

            int totalCost = commissarCost + escortCost;
            if (totalCost > frontBudget)
                continue;

            var candidate = new CommissarPushPlan(
                budget: frontBudget,
                usesCommissarPush: true,
                commissarCount: c,
                escortKinds: escorts,
                totalCost: totalCost);

            bool isIdeal = IsIdealCommissarRatio(candidate);
            if (!hasAny)
            {
                bestPlan = candidate;
                meetsTargetBandOrCap = isIdeal;
                hasAny = true;
                continue;
            }

            if (isIdeal && !meetsTargetBandOrCap)
            {
                bestPlan = candidate;
                meetsTargetBandOrCap = true;
            }
            else if (isIdeal == meetsTargetBandOrCap && ComparePlanQuality(candidate, bestPlan) < 0)
            {
                bestPlan = candidate;
            }
        }

        return hasAny;
    }

    private static bool IsIdealCommissarRatio(CommissarPushPlan candidate)
    {
        float share = candidate.CommissarShare;
        if (share >= TargetCommissarShareMin - 0.0001f && share <= TargetCommissarShareMax + 0.0001f)
            return true;

        // Per TBD-3.8: max 6 cap overrides the 15% floor once headcount exceeds 40 (or whenever 6 is < 15%).
        return candidate.CommissarCount == MaxCommissars &&
               (candidate.TotalPawns > CommissarCapHeadcountThreshold || share < TargetCommissarShareMin);
    }

    private static int ComparePlanQuality(CommissarPushPlan a, CommissarPushPlan b)
    {
        // High headcount forces max 6 commissars.
        bool aCapPriority = a.CommissarCount == MaxCommissars && a.TotalPawns > CommissarCapHeadcountThreshold;
        bool bCapPriority = b.CommissarCount == MaxCommissars && b.TotalPawns > CommissarCapHeadcountThreshold;
        if (aCapPriority != bCapPriority)
            return aCapPriority ? -1 : 1;

        float distA = DistanceToTargetBand(a.CommissarShare);
        float distB = DistanceToTargetBand(b.CommissarShare);
        if (Mathf.Abs(distA - distB) > 0.0001f)
            return distA < distB ? -1 : 1;

        float midA = Mathf.Abs(a.CommissarShare - TargetCommissarShareMid);
        float midB = Mathf.Abs(b.CommissarShare - TargetCommissarShareMid);
        if (Mathf.Abs(midA - midB) > 0.0001f)
            return midA < midB ? -1 : 1;

        if (a.TotalCost != b.TotalCost)
            return a.TotalCost > b.TotalCost ? -1 : 1;

        return b.CommissarCount.CompareTo(a.CommissarCount);
    }

    private static float DistanceToTargetBand(float share)
    {
        if (share < TargetCommissarShareMin)
            return TargetCommissarShareMin - share;
        if (share > TargetCommissarShareMax)
            return share - TargetCommissarShareMax;
        return 0f;
    }

    private static List<PawnKindDef> DraftFrontlineEscorts(int escortBudget, bool allowHeavyArmor, out int spent)
    {
        var list = new List<PawnKindDef>();
        spent = 0;
        if (escortBudget < MinRegularFrontlineBudget)
            return list;

        PawnKindDef soldier = ResolveEscortKind("RatkinSoldier", LastAutumnDefs.RatkinSoldier);
        PawnKindDef eliteSoldier = ResolveEscortKind("RatkinEliteSoldier");
        PawnKindDef defender = ResolveEscortKind("RatkinDefender");
        PawnKindDef knight = ResolveEscortKind("RatkinKnight");
        PawnKindDef eliteDefender = ResolveEscortKind("RatkinEliteDefender");
        PawnKindDef knightCommander = ResolveEscortKind("RatkinKnightCommander");

        if (soldier == null)
            soldier = LastAutumnDefs.RatkinColonist;
        if (soldier == null)
            return list;

        int remaining = escortBudget;

        if (!allowHeavyArmor || escortBudget < HeavyArmorEnableEscortBudget)
        {
            int soldierCost = GetUnitPointCost(soldier);
            while (remaining >= soldierCost)
            {
                list.Add(soldier);
                remaining -= soldierCost;
                spent += soldierCost;
            }
            return list;
        }

        // 1. Allocate heavy armor sub-budget (~28% of escort budget) to plate-armored Kingdom units.
        int heavyTarget = Mathf.FloorToInt(escortBudget * HeavyArmorBudgetShare);
        int heavyRemaining = Math.Min(heavyTarget, remaining);
        bool commanderAdded = false;

        if (knightCommander != null && escortBudget >= KnightCommanderEnableEscortBudget)
        {
            int cmdCost = GetUnitPointCost(knightCommander);
            if (heavyRemaining >= cmdCost && remaining >= cmdCost && Rand.Chance(0.65f))
            {
                list.Add(knightCommander);
                heavyRemaining -= cmdCost;
                remaining -= cmdCost;
                spent += cmdCost;
                commanderAdded = true;
            }
        }

        var heavyOptions = new List<(PawnKindDef kind, int cost, float weight)>(3);
        if (eliteDefender != null)
            heavyOptions.Add((eliteDefender, GetUnitPointCost(eliteDefender), 0.45f));
        if (knight != null)
            heavyOptions.Add((knight, GetUnitPointCost(knight), 0.55f));
        if (knightCommander != null && !commanderAdded && escortBudget >= KnightCommanderEnableEscortBudget)
            heavyOptions.Add((knightCommander, GetUnitPointCost(knightCommander), 0.10f));

        int safety = 0;
        while (heavyOptions.Count > 0 && safety++ < 256)
        {
            var affordable = heavyOptions.FindAll(o =>
                o.cost <= heavyRemaining &&
                o.cost <= remaining &&
                !(o.kind == knightCommander && commanderAdded));
            if (affordable.Count == 0)
                break;

            var pick = affordable.RandomElementByWeight(o => o.weight);
            list.Add(pick.kind);
            heavyRemaining -= pick.cost;
            remaining -= pick.cost;
            spent += pick.cost;
            if (pick.kind == knightCommander)
                commanderAdded = true;
        }

        // 2. Spend remaining escort budget on regular Kingdom infantry (soldiers, elite soldiers, shield defenders).
        var regularOptions = new List<(PawnKindDef kind, int cost, float weight)>(3)
        {
            (soldier, GetUnitPointCost(soldier), 0.72f)
        };
        if (eliteSoldier != null)
            regularOptions.Add((eliteSoldier, GetUnitPointCost(eliteSoldier), 0.18f));
        if (defender != null)
            regularOptions.Add((defender, GetUnitPointCost(defender), 0.10f));

        safety = 0;
        while (safety++ < 512)
        {
            var affordable = regularOptions.FindAll(o => o.cost <= remaining);
            if (affordable.Count == 0)
                break;

            var pick = affordable.RandomElementByWeight(o => o.weight);
            list.Add(pick.kind);
            remaining -= pick.cost;
            spent += pick.cost;
        }

        return list;
    }

    private static PawnKindDef ResolveEscortKind(string defName, PawnKindDef preferred = null)
    {
        PawnKindDef kind = preferred ?? DefDatabase<PawnKindDef>.GetNamedSilentFail(defName);
        return IsEligibleFrontlineEscortKind(kind) ? kind : null;
    }
}

public readonly struct CommissarPushPlan
{
    public readonly int Budget;
    public readonly bool UsesCommissarPush;
    public readonly int CommissarCount;
    public readonly List<PawnKindDef> EscortKinds;
    public readonly int TotalCost;

    public CommissarPushPlan(
        int budget,
        bool usesCommissarPush,
        int commissarCount,
        List<PawnKindDef> escortKinds,
        int totalCost)
    {
        Budget = budget;
        UsesCommissarPush = usesCommissarPush;
        CommissarCount = commissarCount;
        EscortKinds = escortKinds ?? new List<PawnKindDef>();
        TotalCost = totalCost;
    }

    public int EscortCount => EscortKinds?.Count ?? 0;
    public int TotalPawns => CommissarCount + EscortCount;
    public float CommissarShare => TotalPawns > 0 ? (float)CommissarCount / TotalPawns : 0f;
}

public sealed class CommissarPushResult
{
    public int waveId;
    public Map targetMap;
    public float rawThreatPoints;
    public float waveMultiplier;
    public float powerShiftMultiplier;
    public int finalPoints;
    public int frontBudget;
    public int spentPoints;
    public bool usesCommissarPush;
    public int commissarCount;
    public int escortCount;
    public Lord createdLord;
    public List<Pawn> spawnedPawns = new();

    public int TotalPawns => commissarCount + escortCount;
    public float CommissarShare => TotalPawns > 0 ? (float)commissarCount / TotalPawns : 0f;
}

// ============================================================================
// GameComponent Orchestrator for K-E2 (ready for both Debug & future K-E0)
// ============================================================================

public sealed class GameComponent_KingdomCommissarPush : GameComponent
{
    private int nextWaveId = 1;

    public GameComponent_KingdomCommissarPush(Game game)
    {
    }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref nextWaveId, "nextWaveId", 1);
    }

    /// <summary>
    /// Standalone / Debug entry point: evaluates Chapter 5 §2.2 threat points once on the home map
    /// and launches a Kingdom Commissar-Driven Push.
    /// </summary>
    internal bool TryTriggerCommissarPush(
        Map homeMapOverride,
        float waveMultiplier,
        bool spawnFlares,
        out CommissarPushResult result,
        out string failReason)
    {
        result = null;
        failReason = null;

        Map homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(homeMapOverride);
        if (homeMap == null)
        {
            failReason = "LastAutumn_CommissarPushFailNoHomeMap".Translate();
            return false;
        }

        if ((Find.Storyteller?.difficulty?.threatScale ?? 1f) <= 0f)
        {
            failReason = "LastAutumn_CommissarPushFailZeroThreatScale".Translate();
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
            rawPoints: rawPoints,
            waveMultiplier: waveMultiplier,
            powerShiftMultiplier: powerShiftMult,
            finalPoints: finalPoints,
            frontBudget: finalPoints,
            allowCommissars: true,
            spawnFlares: spawnFlares,
            sendLetter: true,
            ensureHostile: true,
            out result,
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
        int frontBudget,
        bool allowCommissars,
        bool spawnFlares,
        bool sendLetter,
        bool ensureHostile,
        out CommissarPushResult result,
        out string failReason,
        IntVec3? plannedEntry = null)
    {
        result = null;
        failReason = null;

        homeMap = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(homeMap);
        if (homeMap == null)
        {
            failReason = "LastAutumn_CommissarPushFailNoHomeMap".Translate();
            return false;
        }

        if (frontBudget < KingdomCommissarPushTuning.MinRegularFrontlineBudget)
        {
            failReason = "LastAutumn_CommissarPushFailLowBudget".Translate(
                frontBudget, KingdomCommissarPushTuning.MinRegularFrontlineBudget);
            return false;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            failReason = "LastAutumn_CommissarPushFailNoFaction".Translate();
            return false;
        }

        if (!KingdomCommissarPushTuning.TryBuildPlan(frontBudget, allowCommissars, out CommissarPushPlan plan))
        {
            failReason = "LastAutumn_CommissarPushFailLowBudget".Translate(
                frontBudget, KingdomCommissarPushTuning.MinRegularFrontlineBudget);
            return false;
        }

        IntVec3 entryCell = plannedEntry ?? IntVec3.Invalid;
        if (!entryCell.IsValid && !TryFindAssaultEntryCell(homeMap, out entryCell))
        {
            failReason = "LastAutumn_CommissarPushFailNoEntryCell".Translate();
            return false;
        }

        if (ensureHostile && !kingdom.HostileTo(Faction.OfPlayer))
            kingdom.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, canSendHostilityLetter: false);

        var spawnedPawns = new List<Pawn>(plan.TotalPawns);
        var spawnedCommissars = new List<Pawn>(plan.CommissarCount);
        Rot4 entryRot = Rot4.FromAngleFlat((homeMap.Center - entryCell).AngleFlat);

        if (plan.UsesCommissarPush && LastAutumnDefs.LastAutumn_KingdomEliteCommissar != null)
        {
            for (int i = 0; i < plan.CommissarCount; i++)
            {
                Pawn commissar = GenerateAssaultPawn(LastAutumnDefs.LastAutumn_KingdomEliteCommissar, kingdom, homeMap.Tile, isCommissar: true);
                if (commissar == null)
                    continue;

                IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(entryCell, homeMap, 8);
                GenSpawn.Spawn(commissar, spawnCell, homeMap, entryRot);
                spawnedPawns.Add(commissar);
                spawnedCommissars.Add(commissar);
            }
        }

        for (int i = 0; i < plan.EscortKinds.Count; i++)
        {
            Pawn soldier = GenerateAssaultPawn(plan.EscortKinds[i], kingdom, homeMap.Tile, isCommissar: false);
            if (soldier == null)
                continue;

            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(entryCell, homeMap, 8);
            GenSpawn.Spawn(soldier, spawnCell, homeMap, entryRot);
            spawnedPawns.Add(soldier);
        }

        if (spawnedPawns.Count == 0)
        {
            failReason = "LastAutumn_CommissarPushFailNoPawns".Translate();
            return false;
        }

        // §2.3: Reuse TravelWarmth uniformly for all Ch5 custom spawners (12h default for regular raiders).
        TravelWarmth.Equip(homeMap, spawnedPawns, caravan: false, durationTicksOverride: KingdomCommissarPushTuning.WarmthDurationTicks);

        int waveId = nextWaveId++;
        bool activeCommissarPush = plan.UsesCommissarPush && spawnedCommissars.Count > 0;
        LordJob lordJob = activeCommissarPush
            ? new LordJob_KingdomCommissarPush(
                kingdom,
                waveId,
                spawnedCommissars.Count,
                KingdomCommissarPushTuning.FleeCasualtyThreshold)
            : new LordJob_AssaultColony(
                kingdom,
                canKidnap: false,
                canTimeoutOrFlee: true,
                sappers: false,
                useAvoidGridSmart: true,
                canSteal: false);

        Lord lord = LordMaker.MakeNewLord(kingdom, lordJob, homeMap, spawnedPawns);

        if (spawnFlares)
            GameComponent_KingdomCounterBattery.SpawnKingdomWaveFlares(homeMap);

        int escortCount = spawnedPawns.Count - spawnedCommissars.Count;
        result = new CommissarPushResult
        {
            waveId = waveId,
            targetMap = homeMap,
            rawThreatPoints = rawPoints,
            waveMultiplier = waveMultiplier,
            powerShiftMultiplier = powerShiftMultiplier,
            finalPoints = finalPoints,
            frontBudget = frontBudget,
            spentPoints = plan.TotalCost,
            usesCommissarPush = activeCommissarPush,
            commissarCount = spawnedCommissars.Count,
            escortCount = escortCount,
            createdLord = lord,
            spawnedPawns = spawnedPawns
        };

        if (sendLetter)
            SendAssaultLetter(result, spawnedCommissars);

        Log.Message(
            $"[Last Autumn][Commissar Push] Wave #{result.waveId} triggered: raw={rawPoints:F1}, " +
            $"waveMult={waveMultiplier:F2}, powerShift={powerShiftMultiplier:F2}, final={finalPoints}, " +
            $"frontBudget={frontBudget}, spent={plan.TotalCost}/{frontBudget}, pushMode={activeCommissarPush}, " +
            $"commissars={spawnedCommissars.Count}, escorts={escortCount}, share={result.CommissarShare:P1}.");
        return true;
    }

    internal static List<LordJob_KingdomCommissarPush> CollectActivePushJobs()
    {
        var results = new List<LordJob_KingdomCommissarPush>();
        List<Map> maps = Find.Maps;
        if (maps == null)
            return results;

        for (int m = 0; m < maps.Count; m++)
        {
            List<Lord> lords = maps[m]?.lordManager?.lords;
            if (lords == null)
                continue;

            for (int i = 0; i < lords.Count; i++)
            {
                if (lords[i]?.LordJob is LordJob_KingdomCommissarPush job && lords[i].ownedPawns.Count > 0)
                    results.Add(job);
            }
        }
        return results;
    }

    internal static int DebugDownAllStandingCommissars()
    {
        int downed = 0;
        List<LordJob_KingdomCommissarPush> jobs = CollectActivePushJobs();
        for (int i = 0; i < jobs.Count; i++)
        {
            Lord lord = jobs[i].lord;
            if (lord?.ownedPawns == null)
                continue;

            // Snapshot list because MakeDowned removes pawns from lord.ownedPawns.
            var snapshot = new List<Pawn>(lord.ownedPawns);
            for (int p = 0; p < snapshot.Count; p++)
            {
                Pawn pawn = snapshot[p];
                if (!LordJob_KingdomCommissarPush.IsLivingStandingCommissar(pawn, lord.faction))
                    continue;

                HealthUtility.DamageUntilDowned(pawn, allowBleedingWounds: false);
                if (!pawn.Downed && !pawn.Dead)
                    pawn.health?.AddHediff(HediffDefOf.Anesthetic);
                downed++;
            }
        }
        return downed;
    }

    internal static string BuildDebugSummary()
    {
        List<LordJob_KingdomCommissarPush> jobs = CollectActivePushJobs();
        if (jobs.Count == 0)
            return "No active Kingdom Commissar-Driven Push squads on any map.";

        var sb = new StringBuilder();
        for (int i = 0; i < jobs.Count; i++)
        {
            LordJob_KingdomCommissarPush job = jobs[i];
            Lord lord = job.lord;
            int standingCommissars = LordJob_KingdomCommissarPush.CountLivingStandingCommissars(lord);
            float casualtyPct = LordJob_KingdomCommissarPush.GetCasualtyFraction(lord);
            string toilName = lord.CurLordToil?.GetType().Name ?? "None";
            sb.AppendLine(
                $"Push #{job.WaveId} | Map={lord.Map?.Index} | Toil={toilName} | " +
                $"Commissars={standingCommissars}/{job.InitialCommissarCount} | " +
                $"Owned={lord.ownedPawns.Count} | EverGained={lord.numPawnsEverGained} | " +
                $"LostViolently={lord.numPawnsLostViolently} ({casualtyPct:P1} / rout {job.FleeCasualtyThreshold:P0}) | " +
                $"FleeLocked={LordJob_KingdomCommissarPush.HasLivingStandingCommissar(lord)}");
        }
        return sb.ToString().TrimEnd();
    }

    internal static bool TryFindAssaultEntryCell(Map map, out IntVec3 entryCell)
    {
        if (RCellFinder.TryFindRandomPawnEntryCell(out entryCell, map, CellFinder.EdgeRoadChance_Hostile))
            return true;

        return CellFinder.TryFindRandomEdgeCellWith(
            c => c.InBounds(map) && c.Walkable(map) && !c.Fogged(map) &&
                 (map.TileInfo.AllowRoofedEdgeWalkIn || !map.roofGrid.Roofed(c)),
            map,
            CellFinder.EdgeRoadChance_Hostile,
            out entryCell);
    }

    private static Pawn GenerateAssaultPawn(PawnKindDef kind, Faction kingdom, PlanetTile tile, bool isCommissar)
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
        if (pawn == null)
            return null;

        if (pawn.equipment != null && pawn.equipment.Primary == null)
        {
            ThingDef fallbackWeapon = isCommissar
                ? (DefDatabase<ThingDef>.GetNamedSilentFail("RK_Rifle")
                   ?? DefDatabase<ThingDef>.GetNamedSilentFail("RK_Weapon_Bolter")
                   ?? DefDatabase<ThingDef>.GetNamedSilentFail("Gun_AssaultRifle"))
                : (DefDatabase<ThingDef>.GetNamedSilentFail("RK_Rifle")
                   ?? DefDatabase<ThingDef>.GetNamedSilentFail("Gun_BoltActionRifle"));

            if (fallbackWeapon != null &&
                ThingMaker.MakeThing(fallbackWeapon, fallbackWeapon.MadeFromStuff ? ThingDefOf.Steel : null) is ThingWithComps eq)
            {
                pawn.equipment.AddEquipment(eq);
            }
        }

        return pawn;
    }

    private static void SendAssaultLetter(CommissarPushResult result, List<Pawn> commissars)
    {
        LookTargets lookTargets = commissars != null && commissars.Count > 0
            ? new LookTargets(commissars)
            : new LookTargets(result.spawnedPawns);

        if (result.usesCommissarPush)
        {
            Find.LetterStack.ReceiveLetter(
                "LastAutumn_CommissarPushLetterLabel".Translate(),
                "LastAutumn_CommissarPushLetterText".Translate(
                    result.commissarCount,
                    result.escortCount,
                    result.TotalPawns),
                LetterDefOf.ThreatBig,
                lookTargets);
        }
        else
        {
            Find.LetterStack.ReceiveLetter(
                "LastAutumn_CommissarPushFallbackLetterLabel".Translate(),
                "LastAutumn_CommissarPushFallbackLetterText".Translate(result.TotalPawns),
                LetterDefOf.ThreatBig,
                lookTargets);
        }
    }
}

// ============================================================================
// Core AI: LordJob_KingdomCommissarPush + Guarded Flee Transitions (K-E2 / EC-06)
// ============================================================================

public sealed class LordJob_KingdomCommissarPush : LordJob, ILordAvoidTraps
{
    internal const string CommissarsEliminatedMemo = "LastAutumn_CommissarsEliminated";
    private const int PeriodicReconcileIntervalTicks = 15;

    private Faction assaulterFaction;
    private int waveId;
    private float fleeCasualtyThreshold = KingdomCommissarPushTuning.FleeCasualtyThreshold;
    private int initialCommissarCount;
    private int lastKnownActiveCommissars;
    private bool moraleBrokenAnnounced;
    private bool trackingInitialized;

    public int WaveId => waveId;
    public int InitialCommissarCount => initialCommissarCount;
    public float FleeCasualtyThreshold => fleeCasualtyThreshold;

    public override bool GuiltyOnDowned => true;

    // Disable vanilla Lord.SetJob unguarded auto-flee so commissars strictly block ALL rout transitions.
    public override bool AddFleeToil => false;

    public float AvoidTrapRatio => 0.3f;

    public LordJob_KingdomCommissarPush()
    {
    }

    public LordJob_KingdomCommissarPush(
        Faction assaulterFaction,
        int waveId,
        int initialCommissarCount,
        float fleeCasualtyThreshold = KingdomCommissarPushTuning.FleeCasualtyThreshold)
    {
        this.assaulterFaction = assaulterFaction;
        this.waveId = waveId;
        this.initialCommissarCount = Math.Max(0, initialCommissarCount);
        this.lastKnownActiveCommissars = this.initialCommissarCount;
        this.fleeCasualtyThreshold = Mathf.Clamp(fleeCasualtyThreshold, 0.05f, 0.95f);
        this.trackingInitialized = this.initialCommissarCount > 0;
    }

    /// <summary>
    /// Locked K-E2 / EC-06 guard predicate: returns true while any elite commissar in the Lord
    /// remains alive, standing, spawned, sane, uncaptured, and loyal to the Lord's faction.
    /// </summary>
    public static bool HasLivingStandingCommissar(Lord lord) =>
        CountLivingStandingCommissars(lord) > 0;

    public static int CountLivingStandingCommissars(Lord lord)
    {
        if (lord?.ownedPawns == null || LastAutumnDefs.LastAutumn_KingdomEliteCommissar == null)
            return 0;

        int count = 0;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            if (IsLivingStandingCommissar(lord.ownedPawns[i], lord.faction))
                count++;
        }
        return count;
    }

    internal static bool IsLivingStandingCommissar(Pawn pawn, Faction lordFaction)
    {
        return pawn != null &&
               pawn.kindDef == LastAutumnDefs.LastAutumn_KingdomEliteCommissar &&
               !pawn.Dead &&
               !pawn.Downed &&
               !pawn.Destroyed &&
               pawn.Spawned &&
               pawn.Faction == lordFaction &&
               !pawn.IsPrisoner &&
               !pawn.IsPrisonerOfColony &&
               !pawn.InMentalState;
    }

    internal static float GetCasualtyFraction(Lord lord)
    {
        if (lord == null || lord.numPawnsEverGained <= 0)
            return 0f;

        return (float)lord.numPawnsLostViolently / lord.numPawnsEverGained;
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();

        var assaultToil = new LordToil_AssaultColony(
            attackDownedIfStarving: false,
            canPickUpOpportunisticWeapons: false)
        {
            useAvoidGrid = true
        };
        graph.StartingToil = assaultToil;

        var panicFleeToil = new LordToil_PanicFlee
        {
            useAvoidGrid = true
        };
        graph.AddToil(panicFleeToil);

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: false, interruptCurrentJob: true)
        {
            useAvoidGrid = true
        };
        graph.AddToil(exitToil);

        string factionName = assaulterFaction?.Name ?? LastAutumnDefs.Rakinia?.LabelCap.ToString() ?? "Kingdom";

        // Guarded morale rout transition: strictly blocked while HasLivingStandingCommissar(lord) is true.
        var fleeTransition = new Transition(assaultToil, panicFleeToil);
        fleeTransition.AddTrigger(new Trigger_CommissarPushMoraleBreak(fleeCasualtyThreshold));
        fleeTransition.AddPreAction(new TransitionAction_Message(
            "LastAutumn_CommissarPushFleeing".Translate(factionName),
            MessageTypeDefOf.PositiveEvent));
        fleeTransition.AddPostAction(new TransitionAction_Custom(() =>
        {
            if (lord != null)
                QuestUtility.SendQuestTargetSignals(lord.questTags, "Fleeing", lord.Named("SUBJECT"));
        }));
        graph.AddTransition(fleeTransition, highPriority: true);

        // Guarded long-duration give-up fallback: also blocked while any elite commissar stands.
        var timeoutTransition = new Transition(assaultToil, exitToil);
        int timeoutTicks = Rand.RangeInclusive(
            KingdomCommissarPushTuning.TimeoutMinTicks,
            KingdomCommissarPushTuning.TimeoutMaxTicks);
        timeoutTransition.AddTrigger(new Trigger_CommissarPushTimeout(timeoutTicks));
        timeoutTransition.AddPreAction(new TransitionAction_Message(
            "LastAutumn_CommissarPushGiveUp".Translate(factionName),
            MessageTypeDefOf.NeutralEvent));
        graph.AddTransition(timeoutTransition);

        return graph;
    }

    public override void Notify_PawnAdded(Pawn p)
    {
        base.Notify_PawnAdded(p);
        if (!trackingInitialized && IsLivingStandingCommissar(p, lord?.faction ?? assaulterFaction))
        {
            initialCommissarCount++;
            lastKnownActiveCommissars = Math.Max(lastKnownActiveCommissars, initialCommissarCount);
        }
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        ReconcileCommissarStatus(p);
    }

    public override void Notify_PawnDowned(Pawn p)
    {
        base.Notify_PawnDowned(p);
        ReconcileCommissarStatus(p);
    }

    public override void Notify_InMentalState(Pawn pawn, MentalStateDef stateDef)
    {
        base.Notify_InMentalState(pawn, stateDef);
        ReconcileCommissarStatus(pawn);
    }

    public override void LordJobTick()
    {
        base.LordJobTick();
        if (lord == null)
            return;

        if (!trackingInitialized && lord.ownedPawns.Count > 0)
        {
            int active = CountLivingStandingCommissars(lord);
            initialCommissarCount = Math.Max(initialCommissarCount, active);
            lastKnownActiveCommissars = active;
            trackingInitialized = true;
        }

        if (Find.TickManager.TicksGame % PeriodicReconcileIntervalTicks == 0)
            ReconcileCommissarStatus(triggerPawn: null);
    }

    internal void ReconcileCommissarStatus(Pawn triggerPawn)
    {
        if (lord == null)
            return;

        if (lord.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap)
            return;

        if (!trackingInitialized && lord.ownedPawns.Count > 0)
        {
            int initialActive = CountLivingStandingCommissars(lord);
            initialCommissarCount = Math.Max(initialCommissarCount, initialActive);
            lastKnownActiveCommissars = Math.Max(lastKnownActiveCommissars, initialActive);
            trackingInitialized = true;
        }

        int activeNow = CountLivingStandingCommissars(lord);
        if (activeNow >= lastKnownActiveCommissars)
            return;

        lastKnownActiveCommissars = activeNow;
        LookTargets target = ResolveFeedbackLookTarget(triggerPawn);

        if (activeNow > 0)
        {
            Messages.Message(
                "LastAutumn_CommissarPushCommissarDown".Translate(activeNow),
                target,
                MessageTypeDefOf.NeutralEvent);
            return;
        }

        if (!moraleBrokenAnnounced)
        {
            moraleBrokenAnnounced = true;
            if (lord.ownedPawns.Count > 0)
            {
                Messages.Message(
                    "LastAutumn_CommissarPushAllCommissarsDown".Translate(),
                    target,
                    MessageTypeDefOf.PositiveEvent);

                // Immediately re-evaluate casualty ratio and panic-flee if >= fleeCasualtyThreshold.
                lord.ReceiveMemo(CommissarsEliminatedMemo);
            }
        }
    }

    private LookTargets ResolveFeedbackLookTarget(Pawn triggerPawn)
    {
        if (triggerPawn != null)
        {
            if (triggerPawn.Spawned)
                return new LookTargets(triggerPawn);
            if (triggerPawn.Dead && triggerPawn.Corpse != null && triggerPawn.Corpse.Spawned)
                return new LookTargets(triggerPawn.Corpse);
        }

        if (lord?.ownedPawns != null)
        {
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn p = lord.ownedPawns[i];
                if (IsLivingStandingCommissar(p, lord.faction))
                    return new LookTargets(p);
            }

            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn p = lord.ownedPawns[i];
                if (p != null && p.Spawned)
                    return new LookTargets(p);
            }
        }

        return LookTargets.Invalid;
    }

    internal static void NotifyPotentialCommissarStateChange(Pawn pawn)
    {
        if (pawn == null || pawn.kindDef != LastAutumnDefs.LastAutumn_KingdomEliteCommissar)
            return;

        Lord directLord = pawn.GetLord();
        if (directLord?.LordJob is LordJob_KingdomCommissarPush directJob)
        {
            directJob.ReconcileCommissarStatus(pawn);
            return;
        }

        // Fallback scan in case the pawn was already detached from its Lord by Kill/MakeDowned/SetFaction/DeSpawn.
        List<LordJob_KingdomCommissarPush> activeJobs = GameComponent_KingdomCommissarPush.CollectActivePushJobs();
        for (int i = 0; i < activeJobs.Count; i++)
            activeJobs[i].ReconcileCommissarStatus(pawn);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref assaulterFaction, "assaulterFaction");
        Scribe_Values.Look(ref waveId, "waveId", 0);
        Scribe_Values.Look(ref fleeCasualtyThreshold, "fleeCasualtyThreshold", KingdomCommissarPushTuning.FleeCasualtyThreshold);
        Scribe_Values.Look(ref initialCommissarCount, "initialCommissarCount", 0);
        Scribe_Values.Look(ref lastKnownActiveCommissars, "lastKnownActiveCommissars", 0);
        Scribe_Values.Look(ref moraleBrokenAnnounced, "moraleBrokenAnnounced", false);
        Scribe_Values.Look(ref trackingInitialized, "trackingInitialized", false);
    }
}

public sealed class Trigger_CommissarPushMoraleBreak : Trigger
{
    private readonly float casualtyThreshold;

    public Trigger_CommissarPushMoraleBreak(float casualtyThreshold)
    {
        this.casualtyThreshold = casualtyThreshold;
    }

    public override bool ActivateOn(Lord lord, TriggerSignal signal)
    {
        if (lord == null || lord.Map == null || !lord.Map.CanEverExit)
            return false;

        bool relevantSignal = signal.type == TriggerSignalType.PawnLost ||
                              (signal.type == TriggerSignalType.Memo &&
                               signal.memo == LordJob_KingdomCommissarPush.CommissarsEliminatedMemo) ||
                              (signal.type == TriggerSignalType.Tick && Find.TickManager.TicksGame % 30 == 0);
        if (!relevantSignal)
            return false;

        // Hard guard: block ALL fleeing transitions while any elite commissar remains standing.
        if (LordJob_KingdomCommissarPush.HasLivingStandingCommissar(lord))
            return false;

        return LordJob_KingdomCommissarPush.GetCasualtyFraction(lord) >= casualtyThreshold;
    }
}

public sealed class Trigger_CommissarPushTimeout : Trigger
{
    private readonly int timeoutTicks;

    public Trigger_CommissarPushTimeout(int timeoutTicks)
    {
        this.timeoutTicks = timeoutTicks;
    }

    public override bool ActivateOn(Lord lord, TriggerSignal signal)
    {
        if (signal.type != TriggerSignalType.Tick || lord == null || lord.Map == null || !lord.Map.CanEverExit)
            return false;

        if (lord.ticksInToil < timeoutTicks)
            return false;

        // Commissars never allow the push to give up prematurely.
        return !LordJob_KingdomCommissarPush.HasLivingStandingCommissar(lord);
    }
}

// ============================================================================
// Map Overlay & Critical Alert for Active Elite Commissars
// ============================================================================

public sealed class MapComponent_KingdomCommissarPushVisuals : MapComponent
{
    private static readonly Color CommissarLabelColor = new(1f, 0.38f, 0.30f);

    public MapComponent_KingdomCommissarPushVisuals(Map map) : base(map)
    {
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;

        List<Lord> lords = map.lordManager?.lords;
        if (lords == null || lords.Count == 0)
            return;

        for (int i = 0; i < lords.Count; i++)
        {
            Lord lord = lords[i];
            if (lord?.LordJob is not LordJob_KingdomCommissarPush ||
                lord.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap)
            {
                continue;
            }

            for (int p = 0; p < lord.ownedPawns.Count; p++)
            {
                Pawn pawn = lord.ownedPawns[p];
                if (!LordJob_KingdomCommissarPush.IsLivingStandingCommissar(pawn, lord.faction))
                    continue;

                Vector3 pos = pawn.DrawPos;
                pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
                GenDraw.DrawCircleOutline(pos, 0.72f, SimpleColor.Red);
            }
        }
    }

    public override void MapComponentOnGUI()
    {
        if (Find.CurrentMap != map || WorldRendererUtility.WorldSelected)
            return;

        List<Lord> lords = map.lordManager?.lords;
        if (lords == null || lords.Count == 0)
            return;

        for (int i = 0; i < lords.Count; i++)
        {
            Lord lord = lords[i];
            if (lord?.LordJob is not LordJob_KingdomCommissarPush ||
                lord.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap)
            {
                continue;
            }

            for (int p = 0; p < lord.ownedPawns.Count; p++)
            {
                Pawn pawn = lord.ownedPawns[p];
                if (!LordJob_KingdomCommissarPush.IsLivingStandingCommissar(pawn, lord.faction))
                    continue;

                Vector2 screenPos = GenMapUI.LabelDrawPosFor(pawn, -0.65f);
                GenMapUI.DrawThingLabel(screenPos, "LastAutumn_CommissarOverlayTag".Translate(), CommissarLabelColor);
            }
        }
    }
}

public sealed class Alert_KingdomCommissarPush : Alert_Critical
{
    public Alert_KingdomCommissarPush()
    {
        defaultPriority = AlertPriority.High;
    }

    private static List<Pawn> CollectStandingCommissars(out List<LordJob_KingdomCommissarPush> activeJobs)
    {
        activeJobs = new List<LordJob_KingdomCommissarPush>();
        var commissars = new List<Pawn>();
        List<LordJob_KingdomCommissarPush> allJobs = GameComponent_KingdomCommissarPush.CollectActivePushJobs();

        for (int i = 0; i < allJobs.Count; i++)
        {
            LordJob_KingdomCommissarPush job = allJobs[i];
            Lord lord = job.lord;
            if (lord == null || lord.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap)
                continue;

            bool foundInLord = false;
            for (int p = 0; p < lord.ownedPawns.Count; p++)
            {
                Pawn pawn = lord.ownedPawns[p];
                if (LordJob_KingdomCommissarPush.IsLivingStandingCommissar(pawn, lord.faction))
                {
                    commissars.Add(pawn);
                    foundInLord = true;
                }
            }

            if (foundInLord)
                activeJobs.Add(job);
        }

        return commissars;
    }

    public override string GetLabel()
    {
        List<Pawn> commissars = CollectStandingCommissars(out _);
        if (commissars.Count == 0)
            return string.Empty;

        return "LastAutumn_CommissarAlertLabel".Translate(commissars.Count);
    }

    public override TaggedString GetExplanation()
    {
        List<Pawn> commissars = CollectStandingCommissars(out List<LordJob_KingdomCommissarPush> activeJobs);
        if (commissars.Count == 0)
            return TaggedString.Empty;

        var sb = new StringBuilder();
        for (int i = 0; i < activeJobs.Count; i++)
        {
            LordJob_KingdomCommissarPush job = activeJobs[i];
            Lord lord = job.lord;
            int standing = LordJob_KingdomCommissarPush.CountLivingStandingCommissars(lord);
            float casualties = LordJob_KingdomCommissarPush.GetCasualtyFraction(lord);
            sb.AppendLine("LastAutumn_CommissarAlertWaveLine".Translate(
                job.WaveId,
                standing,
                job.InitialCommissarCount,
                lord.ownedPawns.Count,
                casualties.ToStringPercent("F0"),
                job.FleeCasualtyThreshold.ToStringPercent("F0")));
        }

        sb.AppendLine();
        sb.Append("LastAutumn_CommissarAlertHint".Translate());
        return sb.ToString();
    }

    public override AlertReport GetReport()
    {
        List<Pawn> commissars = CollectStandingCommissars(out _);
        if (commissars.Count == 0)
            return false;

        return AlertReport.CulpritsAre(commissars);
    }
}

// ============================================================================
// Chapter 5 §2.3 Whiteout Mobility Compensation (HowlingWind Moving Factor)
// ============================================================================

internal static class Chapter5WhiteoutMobilityMod
{
    private static List<PawnCapacityModifier> cachedRegularRaiderMods;
    private static List<PawnCapacityModifier> cachedEliteCommissarMods;
    private static List<PawnCapacityModifier> cachedSuicideBomberMods;
    private static List<PawnCapacityModifier> cachedSniperMods;
    private static List<PawnCapacityModifier> cachedHoodedSniperMods;
    private static List<PawnCapacityModifier> cachedAssassinMods;

    internal static List<PawnCapacityModifier> AdjustHowlingWindCapMods(Pawn pawn, List<PawnCapacityModifier> baseMods)
    {
        if (pawn == null || baseMods == null || pawn.Faction == Faction.OfPlayer)
            return baseMods;

        if (LordJob_RebelAssassination.WearingCoat(pawn))
            return cachedAssassinMods ??= CloneWithMovingFactor(baseMods, 0.75f);

        if (BlizzardSniperAssault.IsMember(pawn))
        {
            if (pawn.apparel.WornApparel.Any(a => a.def == LastAutumnDefs.LastAutumn_BlizzardSniperHood))
                return cachedHoodedSniperMods ??= CloneWithMovingFactor(baseMods, 0.80f, protectSight: true);
            return cachedSniperMods ??= CloneWithMovingFactor(baseMods, 0.80f);
        }

        if (pawn.kindDef == LastAutumnDefs.LastAutumn_RebelSuicideBomber)
        {
            return cachedSuicideBomberMods ??= CloneWithMovingFactor(
                baseMods, RebelSuicideBomberTuning.SuicideBomberHowlingWindMovingFactor);
        }

        if (pawn.kindDef == LastAutumnDefs.LastAutumn_KingdomEliteCommissar)
        {
            return cachedEliteCommissarMods ??= CloneWithMovingFactor(
                baseMods, KingdomCommissarPushTuning.EliteCommissarHowlingWindMovingFactor);
        }

        FactionDef factionDef = pawn.Faction?.def;
        if ((factionDef == LastAutumnDefs.Rakinia || factionDef == LastAutumnDefs.LastAutumn_RatkinRebelArmy) &&
            pawn.HostileTo(Faction.OfPlayer))
        {
            return cachedRegularRaiderMods ??= CloneWithMovingFactor(
                baseMods, KingdomCommissarPushTuning.RegularRaiderHowlingWindMovingFactor);
        }

        return baseMods;
    }

    private static List<PawnCapacityModifier> CloneWithMovingFactor(
        List<PawnCapacityModifier> source,
        float movingPostFactor, bool protectSight = false)
    {
        var clone = new List<PawnCapacityModifier>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            PawnCapacityModifier src = source[i];
            if (protectSight && src.capacity == PawnCapacityDefOf.Sight)
                continue;
            clone.Add(new PawnCapacityModifier
            {
                capacity = src.capacity,
                offset = src.offset,
                setMax = src.setMax,
                setMaxCurveOverride = src.setMaxCurveOverride,
                setMaxCurveEvaluateStat = src.setMaxCurveEvaluateStat,
                postFactor = src.capacity == PawnCapacityDefOf.Moving ? movingPostFactor : src.postFactor,
                statFactorMod = src.statFactorMod
            });
        }
        return clone;
    }
}

// ============================================================================
// Harmony Patches: EC-06 Immediate State Hooks, Inspect Lines & Wind Mobility
// ============================================================================

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class KingdomCommissarPushPatches
{
    static KingdomCommissarPushPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(KingdomCommissarPushPatches)).Patch();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Hediff), nameof(Hediff.CapMods), MethodType.Getter)]
    private static void AdjustHowlingWindCapMods(Hediff __instance, ref List<PawnCapacityModifier> __result)
    {
        if (__result == null || __instance?.def != LastAutumnDefs.LastAutumn_HowlingWind || __instance.pawn == null)
            return;

        __result = Chapter5WhiteoutMobilityMod.AdjustHowlingWindCapMods(__instance.pawn, __result);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
    private static void OnPawnDowned(Pawn ___pawn)
    {
        LordJob_KingdomCommissarPush.NotifyPotentialCommissarStateChange(___pawn);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void OnPawnKilled(Pawn __instance)
    {
        LordJob_KingdomCommissarPush.NotifyPotentialCommissarStateChange(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.DeSpawn))]
    private static void OnPawnDeSpawned(Pawn __instance)
    {
        LordJob_KingdomCommissarPush.NotifyPotentialCommissarStateChange(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus))]
    private static void OnPawnGuestStatusChanged(Pawn ___pawn)
    {
        LordJob_KingdomCommissarPush.NotifyPotentialCommissarStateChange(___pawn);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.SetFaction))]
    private static void OnPawnFactionChanged(Pawn __instance)
    {
        LordJob_KingdomCommissarPush.NotifyPotentialCommissarStateChange(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    private static void AppendCommissarPushInspectString(Pawn __instance, ref string __result)
    {
        if (__instance == null)
            return;

        Lord lord = __instance.GetLord();
        if (lord?.LordJob is not LordJob_KingdomCommissarPush job ||
            lord.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap)
        {
            return;
        }

        int standingCommissars = LordJob_KingdomCommissarPush.CountLivingStandingCommissars(lord);
        string line;
        if (LordJob_KingdomCommissarPush.IsLivingStandingCommissar(__instance, lord.faction))
        {
            line = "LastAutumn_CommissarInspectSelf".Translate(standingCommissars);
        }
        else if (standingCommissars > 0)
        {
            line = "LastAutumn_CommissarInspectEnforced".Translate(standingCommissars);
        }
        else
        {
            float casualties = LordJob_KingdomCommissarPush.GetCasualtyFraction(lord);
            line = "LastAutumn_CommissarInspectMoraleBroken".Translate(
                casualties.ToStringPercent("F0"),
                job.FleeCasualtyThreshold.ToStringPercent("F0"));
        }

        __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
    }
}
