using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class BlizzardSniperPatches
{
    static BlizzardSniperPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(BlizzardSniperPatches)).Patch();
    }

    // Only the world-space label. The inspection pane and other GUI overlays stay available.
    [HarmonyPrefix, HarmonyPatch(typeof(GenMapUI), nameof(GenMapUI.DrawPawnLabel),
        new[] { typeof(Pawn), typeof(Vector2), typeof(float), typeof(float), typeof(Dictionary<string, string>),
            typeof(GameFont), typeof(bool), typeof(bool) })]
    private static bool DrawName(Pawn pawn) => !BlizzardSniperAssault.IsMember(pawn);

    // PathGrid is shared. Limit the snow discount to the moving pawn's actual step.
    [ThreadStatic] internal static float SnowDiscount;

    [HarmonyPrefix, HarmonyPatch(typeof(Pawn_PathFollower), "CostToMoveIntoCell", new[] { typeof(Pawn), typeof(IntVec3) })]
    private static void BeginStep(Pawn pawn, out float __state)
    {
        __state = SnowDiscount;
        SnowDiscount = BlizzardSniperAssault.IsMember(pawn) ? 0.70f :
            LordJob_RebelAssassination.WearingCoat(pawn) ? 0.60f : 0f;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(Pawn_PathFollower), "CostToMoveIntoCell", new[] { typeof(Pawn), typeof(IntVec3) })]
    private static void EndStep(float __state) => SnowDiscount = __state;

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
    private static void Downed(Pawn ___pawn, DamageInfo? dinfo) => Credit(___pawn, dinfo);

    [HarmonyPostfix, HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void Killed(Pawn __instance, DamageInfo? dinfo)
    {
        if (__instance.Dead)
            Credit(__instance, dinfo);
    }

    private static void Credit(Pawn target, DamageInfo? damage)
    {
        if (damage?.Instigator is Pawn shooter && shooter.GetLord()?.LordJob is LordJob_BlizzardSniperHarass job)
            job.RecordVictim(target);
    }
}

internal static class BlizzardSniperAssault
{
    internal const int Duration = 48 * GenDate.TicksPerHour;

    internal static int CountForPoints(int points) => points switch
    {
        <= 0 => 0,
        < 3000 => 1,
        < 7000 => 2,
        < 12000 => 3,
        < 18000 => 4,
        _ => 5
    };

    internal static bool IsMember(Pawn pawn) =>
        pawn?.kindDef == LastAutumnDefs.LastAutumn_BlizzardSniper && pawn is { Spawned: true } &&
        pawn.GetLord()?.LordJob is LordJob_BlizzardSniperHarass;

    internal static List<LordJob_BlizzardSniperHarass> Squads(Map map)
    {
        var squads = new List<LordJob_BlizzardSniperHarass>();
        if (map != null)
            foreach (Lord lord in map.lordManager.lords)
                if (lord.LordJob is LordJob_BlizzardSniperHarass job)
                    squads.Add(job);
        return squads;
    }

    // Independent R-E3 entry point. Only explicit debug invocations bypass the normal gates.
    internal static bool TryTrigger(Map home, out string failure, float multiplier = 1f,
        bool debug = false, int preset = 0, Chapter5Director director = null)
    {
        failure = null;
        home = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(home);
        if (home == null)
        {
            failure = "LastAutumn_SuicideAssaultFailNoHomeMap".Translate();
            return false;
        }
        if (!debug && Squads(home).Any(s => s.Active))
        {
            failure = "LastAutumn_SnipersActive".Translate();
            return false;
        }

        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        float shift = LastAutumnThreatPoints.GetPowerShiftMultiplier(
            campaign?.Project144RebelPowerShift ?? FactionPowerShift.Normal);
        float raw = 0;
        int points = multiplier > 0 ? Mathf.FloorToInt(LastAutumnThreatPoints.EvaluateChapter5WavePoints(
            home, multiplier, shift, out raw)) : 0;
        int count = CountForPoints(points);
        if (debug)
            count = preset > 0 ? Mathf.Clamp(preset, 1, 5) : Math.Max(1, count);
        if (count == 0)
        {
            failure = "LastAutumn_SnipersZero".Translate();
            return false;
        }

        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        if (rebels == null || (!debug && !rebels.HostileTo(Faction.OfPlayer)))
        {
            failure = "LastAutumn_SnipersNoEnemy".Translate();
            return false;
        }

        var entries = new List<IntVec3>();
        for (int i = 0; i < count; i++)
        {
            bool Clear(IntVec3 c) => c.GetFirstPawn(home) == null && !entries.Any(e => e.DistanceToSquared(c) < 40 * 40);
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 cell, home, 0f, extraValidator: Clear) &&
                !RCellFinder.TryFindRandomPawnEntryCell(out cell, home, 0f,
                    extraValidator: c => !entries.Contains(c) && c.GetFirstPawn(home) == null))
                break;
            entries.Add(cell);
        }
        if (entries.Count == 0)
        {
            failure = "LastAutumn_SuicideAssaultFailNoEntryCell".Translate();
            return false;
        }

        var team = new List<Pawn>();
        for (int i = 0; i < entries.Count; i++)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                LastAutumnDefs.LastAutumn_BlizzardSniper, faction: rebels, tile: home.Tile,
                forceGenerateNewPawn: true, allowDowned: false, mustBeCapableOfViolence: true,
                validatorPreGear: p => !LordJob_BlizzardSniperHarass.Injured(p),
                developmentalStages: DevelopmentalStage.Adult));
            if (pawn == null)
                continue;
            foreach (ThingDef apparel in pawn.kindDef.apparelRequired)
                if (!pawn.apparel.WornApparel.Any(a => a.def == apparel))
                    pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(apparel, GenStuff.DefaultStuffFor(apparel)), false);
            if (pawn.equipment.Primary?.def != LastAutumnDefs.LastAutumn_RebelEliteSniperRifle)
            {
                if (pawn.equipment.Primary != null)
                    pawn.equipment.DestroyEquipment(pawn.equipment.Primary);
                pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_RebelEliteSniperRifle));
            }
            team.Add(pawn);
        }
        if (team.Count == 0)
        {
            failure = "LastAutumn_SnipersNoSpawn".Translate();
            return false;
        }
        if (debug && !rebels.HostileTo(Faction.OfPlayer))
            rebels.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, canSendHostilityLetter: false);

        for (int i = 0; i < team.Count; i++)
        {
            Pawn pawn = team[i];
            GenSpawn.Spawn(pawn, entries[i], home, Rot4.FromAngleFlat((home.Center - entries[i]).AngleFlat));
            if (pawn.needs.food != null)
                pawn.needs.food.CurLevelPercentage = 1f;
            if (pawn.needs.rest != null)
                pawn.needs.rest.CurLevelPercentage = 1f;
            pawn.health.AddHediff(LastAutumnDefs.LastAutumn_SniperSupplies);
        }
        TravelWarmth.Equip(home, team, false, Duration, maintainInsulation: true);
        Lord squad = LordMaker.MakeNewLord(rebels, new LordJob_BlizzardSniperHarass(team, points), home, team);
        director?.Track(team);
        Find.LetterStack.ReceiveLetter("LastAutumn_SnipersLabel".Translate(),
            "LastAutumn_SnipersLetter".Translate(), LetterDefOf.ThreatBig);
        Log.Message($"[Last Autumn] Blizzard snipers #{squad.loadID} raw={raw:F1} multiplier={multiplier} " +
            $"shift={shift} points={points} spawned={team.Count}/{count}");
        return true;
    }
}

public sealed class LordJob_BlizzardSniperHarass : LordJob
{
    private int started, deadline, points, initialCount;
    private List<int> casualties = new();
    private List<int> victims = new();
    private List<int> retiring = new();
    private Dictionary<int, int> shotsLeft = new();
    private bool withdrawing;
    private bool expired;
    private const string WithdrawMemo = "SnipersWithdraw";

    public override bool AddFleeToil => false;
    public override bool CanAutoAddPawns => false;
    public override bool GuiltyOnDowned => true;
    private int Remaining => deadline - Find.TickManager.TicksGame;
    internal bool Active => !expired || lord.ownedPawns.Any(p => !p.Downed);
    private bool MustLeave => withdrawing || Remaining <= 0 || casualties.Count * 2 >= initialCount || victims.Count >= 3;
    internal bool Leaving(Pawn pawn) => MustLeave || retiring.Contains(pawn.thingIDNumber);

    public LordJob_BlizzardSniperHarass() { }

    internal LordJob_BlizzardSniperHarass(List<Pawn> team, int points)
    {
        started = Find.TickManager.TicksGame;
        deadline = started + BlizzardSniperAssault.Duration;
        this.points = points;
        initialCount = team.Count;
        foreach (Pawn pawn in team)
            ResetShots(pawn);
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph { StartingToil = new HarassToil() };
        var exit = new ExitToil();
        graph.AddToil(exit);
        var transition = new Transition(graph.StartingToil, exit);
        transition.AddTrigger(new Trigger_Memo(WithdrawMemo));
        graph.AddTransition(transition);
        return graph;
    }

    private sealed class HarassToil : LordToil
    {
        public override bool ForceHighStoryDanger => true;
        public override bool AllowSatisfyLongNeeds => false;
        public override bool AllowSelfTend => false;
        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
                pawn.mindState.duty = new PawnDuty(LastAutumnDefs.LastAutumn_BlizzardSniperHarass);
        }
    }

    // The same duty handles individual retreats and retries blocked exits without assaulting the colony.
    private sealed class ExitToil : LordToil_ExitMap
    {
        public override DutyDef ExitDuty => LastAutumnDefs.LastAutumn_BlizzardSniperHarass;
    }

    private void ResetShots(Pawn p) => shotsLeft[p.thingIDNumber] = Rand.RangeInclusive(1, 2);
    internal void ShotFired(Pawn p) => shotsLeft[p.thingIDNumber]--;
    internal bool NeedsMove(Pawn p) => shotsLeft[p.thingIDNumber] <= 0;

    public override void Notify_PawnJobDone(Pawn p, JobCondition condition)
    {
        if (condition == JobCondition.Succeeded && p.CurJobDef == JobDefOf.Goto && !Leaving(p))
            ResetShots(p);
    }

    internal void RecordVictim(Pawn target)
    {
        if (target.Faction == Faction.OfPlayer && !target.RaceProps.Animal && !victims.Contains(target.thingIDNumber))
            victims.Add(target.thingIDNumber);
    }

    private void MarkCasualty(Pawn pawn)
    {
        if (!casualties.Contains(pawn.thingIDNumber))
            casualties.Add(pawn.thingIDNumber);
    }

    public override bool ShouldRemovePawn(Pawn p, PawnLostCondition reason)
    {
        if (reason != PawnLostCondition.Incapped || expired)
            return true;
        // Keep the deadline and supplies while downed, including if the sniper later gets up.
        MarkCasualty(p);
        Retire(p);
        return false;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        if (condition == PawnLostCondition.Killed)
            MarkCasualty(p);
        ClearSupplies(p);
    }

    public override void Cleanup()
    {
        foreach (Pawn pawn in lord.ownedPawns)
            ClearSupplies(pawn);
    }

    private static void ClearSupplies(Pawn pawn)
    {
        var set = pawn.health.hediffSet;
        if (set.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_SniperSupplies) is not Hediff supplies)
            return;
        pawn.health.RemoveHediff(supplies);
        if (set.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_TravelWarmth) is Hediff warmth)
            pawn.health.RemoveHediff(warmth);
    }

    private static void Interrupt(Pawn pawn)
    {
        if (!pawn.Spawned || pawn.Dead || pawn.Downed)
            return;
        pawn.stances.CancelBusyStanceSoft();
        if (pawn.CurJob != null && !pawn.CurJob.exitMapOnArrival)
            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
    }

    private void Retire(Pawn pawn)
    {
        if (!retiring.Contains(pawn.thingIDNumber))
        {
            retiring.Add(pawn.thingIDNumber);
            Interrupt(pawn);
        }
    }

    internal void Withdraw(bool expire = false)
    {
        if (expire)
            deadline = Math.Min(deadline, Find.TickManager.TicksGame);
        if (!expired && Remaining <= 0)
        {
            expired = true;
            foreach (Pawn pawn in lord.ownedPawns)
                ClearSupplies(pawn);
        }
        if (withdrawing)
            return;
        withdrawing = true;
        lord.ReceiveMemo(WithdrawMemo);
        foreach (Pawn pawn in lord.ownedPawns)
            Interrupt(pawn);
    }

    internal static bool Injured(Pawn pawn)
    {
        if (pawn.health.summaryHealth.SummaryHealthPercent < 0.75f || pawn.health.hediffSet.BleedRateTotal > 0.25f)
            return true;
        foreach (Hediff h in pawn.health.hediffSet.hediffs)
            if (h is Hediff_MissingPart || (h is Hediff_Injury && !h.IsPermanent()))
                for (BodyPartRecord part = h.Part; part != null; part = part.parent)
                    if (part.def == BodyPartDefOf.Leg)
                        return true;
        return false;
    }

    public override void LordJobTick()
    {
        if (expired)
            return;
        if (Remaining <= 0 || (!withdrawing && MustLeave))
            Withdraw();
        if (expired)
            return;
        if (lord.ticksInToil % 250 == 0)
            TravelWarmth.Equip(Map, lord.ownedPawns, false, Remaining, maintainInsulation: true);
        if (withdrawing || lord.ticksInToil % 15 != 0)
            return;

        foreach (Pawn p in lord.ownedPawns)
        {
            if (!p.Spawned || p.Downed || Leaving(p))
                continue;
            if (lord.ticksInToil % 30 == 0 && (Injured(p) || p.equipment.Primary?.def != LastAutumnDefs.LastAutumn_RebelEliteSniperRifle))
            {
                Retire(p);
                continue;
            }
            if (Remaining <= 12 * GenDate.TicksPerHour && lord.ticksInToil % 300 == 0 &&
                Remaining <= JobGiver_BlizzardSniperKite.ExitTime(p))
            {
                Retire(p);
                continue;
            }
            if (JobGiver_BlizzardSniperKite.ShouldInterrupt(p))
                Interrupt(p);
        }
        if (lord.ownedPawns.TrueForAll(Leaving))
            Withdraw();
    }

    internal string Summary() => $"#{lord.loadID}  P={points}  start={started}  deadline={deadline}  " +
        $"remaining={Math.Max(0, Remaining)}  members={lord.ownedPawns.Count}/{initialCount}  " +
        $"casualties={casualties.Count}  hits (downed/killed)={victims.Count}  retreating={retiring.Count}  exit={withdrawing}";

    public override void ExposeData()
    {
        Scribe_Values.Look(ref started, "started");
        Scribe_Values.Look(ref deadline, "deadline");
        Scribe_Values.Look(ref initialCount, "initialCount");
        Scribe_Values.Look(ref points, "points");
        Scribe_Values.Look(ref withdrawing, "withdrawing");
        Scribe_Values.Look(ref expired, "expired");
        Scribe_Collections.Look(ref casualties, "casualties", LookMode.Value);
        Scribe_Collections.Look(ref victims, "victims", LookMode.Value);
        Scribe_Collections.Look(ref retiring, "retiring", LookMode.Value);
        Scribe_Collections.Look(ref shotsLeft, "shotsLeft", LookMode.Value, LookMode.Value);
    }
}
