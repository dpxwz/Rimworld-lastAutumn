using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class IncidentWorker_RebelSilentAssassination : IncidentWorker, IDebugForceExecutableIncident
{
    // Only the campaign and the explicit debug command may start this independent event.
    protected override bool CanFireNowSub(IncidentParms parms) => parms.forced;
    protected override bool TryExecuteWorker(IncidentParms parms) =>
        parms.forced && TryTrigger(parms.target as Map);
    public bool ForceExecuteForDebug(IncidentParms parms) => TryTrigger(parms.target as Map, debug: true);

    internal const int ThirdAssassinPoints = 4000;
    internal const int FourthAssassinPoints = 10000;
    internal const int FifthAssassinPoints = 18000;
    internal static int CountForPoints(float points) => points switch
    {
        <= 0 => 0,
        < ThirdAssassinPoints => 2,
        < FourthAssassinPoints => 3,
        < FifthAssassinPoints => 4,
        _ => 5
    };

    // Pass the royal party only after its arrival on the KingdomAlly route.
    internal bool TryTrigger(Map home, float multiplier = 1f, int minCount = 2, int maxCount = 5,
        IEnumerable<Pawn> royalParty = null, bool debug = false, Chapter5Director director = null)
    {
        home = GameComponent_KingdomCounterBattery.ResolveHomeTargetMap(home);
        if (home == null || !home.IsPlayerHome || multiplier <= 0f)
            return false;
        Faction attackers = LastAutumnCampaign.FindRebelFaction();
        if (debug && attackers?.HostileTo(Faction.OfPlayer) != true)
            attackers = Faction.OfAncientsHostile;
        if (attackers?.HostileTo(Faction.OfPlayer) != true)
            return false;

        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        float shift = LastAutumnThreatPoints.GetPowerShiftMultiplier(campaign.Project144RebelPowerShift);
        int count = CountForPoints(LastAutumnThreatPoints.EvaluateChapter5WavePoints(home, multiplier, shift, out _));
        if (count == 0 && !debug)
            return false;
        minCount = Mathf.Clamp(minCount, 2, 5);
        count = Mathf.Clamp(count, minCount, Mathf.Clamp(maxCount, minCount, 5));

        var mission = new LordJob_RebelAssassination();
        if (!mission.Plan(home, royalParty))
            return false;
        var cells = EntryCells(home, mission.Target, count);
        if (cells.Count < count)
            return false;

        var team = new List<Pawn>();
        for (int i = 0; i < count; i++)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(LastAutumnDefs.LastAutumn_RebelAssassin,
                faction: attackers, tile: home.Tile, forceGenerateNewPawn: true, allowDowned: false,
                mustBeCapableOfViolence: true, developmentalStages: DevelopmentalStage.Adult));
            if (p == null)
            {
                foreach (Pawn generated in team)
                    generated.Destroy(DestroyMode.Vanish);
                return false;
            }
            foreach (ThingDef def in p.kindDef.apparelRequired)
                if (!p.apparel.WornApparel.Any(a => a.def == def))
                    p.apparel.Wear((Apparel)ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def)), false);
            if (p.equipment.Primary != null)
                p.equipment.DestroyEquipment(p.equipment.Primary);
            var blade = (ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("MeleeWeapon_LongSword"), ThingDefOf.Plasteel);
            blade.TryGetComp<CompQuality>()?.SetQuality(p.kindDef.itemQuality, ArtGenerationContext.Outsider);
            p.equipment.AddEquipment(blade);
            team.Add(p);
        }
        for (int i = 0; i < team.Count; i++)
            GenSpawn.Spawn(team[i], cells[i], home, Rot4.FromAngleFlat((mission.Target.Position - cells[i]).AngleFlat));
        TravelWarmth.Equip(home, team, caravan: false);
        LordMaker.MakeNewLord(attackers, mission, home, team);
        director?.Track(team);
        if (debug)
            Log.Message($"[Last Autumn] Assassins: {count}, entry {cells[0]}, target {mission.Target.LabelShort}.");
        return true;
    }

    private static List<IntVec3> EntryCells(Map map, Pawn target, int count)
    {
        var cells = new List<IntVec3>();
        var throughDoors = TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly);
        bool Valid(IntVec3 c) => c.GetFirstPawn(map) == null &&
            map.reachability.CanReach(c, target, PathEndMode.Touch, throughDoors);
        float best = float.MaxValue;
        for (int i = 0; i < 8; i++)
        {
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 c, map, 0f, extraValidator: Valid))
                break;
            float score = c.DistanceTo(target.Position) + 30f * map.glowGrid.GroundGlowAt(c);
            if (score >= best) continue;
            var group = new List<IntVec3>(count);
            foreach (IntVec3 near in GenRadial.RadialCellsAround(c, 12f, true))
            {
                if (!near.InBounds(map) || !near.OnEdge(map) || !near.Standable(map) || near.Fogged(map) ||
                    (!map.TileInfo.AllowRoofedEdgeWalkIn && near.Roofed(map)) || !Valid(near)) continue;
                group.Add(near);
                if (group.Count == count) break;
            }
            if (group.Count < count) continue;
            cells = group;
            best = score;
        }
        return cells;
    }
}

public sealed class LordJob_RebelAssassination : LordJob
{
    private enum Phase { Approach, Strike, Withdraw }
    private Phase phase;
    private Pawn target;
    private List<int> royals = new();
    private List<int> retiring = new();
    private bool exposed;
    internal Pawn Target => target;
    internal bool Concealed => !exposed;
    internal bool Approaching => phase == Phase.Approach;
    internal bool Leaving(Pawn p) => phase == Phase.Withdraw || retiring.Contains(p.thingIDNumber);
    public override bool CanAutoAddPawns => false;
    public override bool AddFleeToil => false;
    public override bool GuiltyOnDowned => true;

    internal static bool WearingCoat(Pawn pawn) =>
        pawn?.kindDef == LastAutumnDefs.LastAutumn_RebelAssassin && pawn is { Spawned: true } &&
        pawn.GetLord()?.LordJob is LordJob_RebelAssassination &&
        pawn.apparel.WornApparel.Any(a => a.def == LastAutumnDefs.LastAutumn_RatkinGuerrillaStealthCoat);

    public override StateGraph CreateGraph() => new() { StartingToil = new MissionToil { useAvoidGrid = true } };

    private sealed class MissionToil : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;
        public override bool AllowSelfTend => false;
        public override void UpdateAllDuties()
        {
            foreach (Pawn p in lord.ownedPawns)
                p.mindState.duty = new PawnDuty(LastAutumnDefs.LastAutumn_RebelAssassination);
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            if (dinfo.Instigator?.Faction == Faction.OfPlayer)
                ((LordJob_RebelAssassination)lord.LordJob).Engage();
        }
    }

    internal bool Plan(Map map, IEnumerable<Pawn> royalParty)
    {
        if (royalParty != null)
            foreach (Pawn p in royalParty)
                if (p != null) royals.Add(p.thingIDNumber);
        target = SelectTarget(map, null);
        return target != null;
    }

    internal static bool Eligible(Pawn p, Map map) =>
        p is { Spawned: true, Dead: false, Downed: false } && p.Map == map &&
        p.IsFreeNonSlaveColonist && !p.IsPrisoner && !p.IsPsychologicallyInvisible();

    private static float Weight(Pawn p)
    {
        if (!p.Position.Roofed(p.Map) || p.Position.CloseToEdge(p.Map, 20)) return 2f;
        if (p.skills != null)
            foreach (SkillRecord skill in p.skills.skills)
                if (!skill.TotallyDisabled && skill.Level >= 12) return 1.5f;
        return 1f;
    }

    private Pawn SelectTarget(Map map, Pawn scout)
    {
        var core = new List<Pawn>();
        var fallback = new List<Pawn>();
        var vip = new List<Pawn>();
        foreach (Pawn p in map.mapPawns.FreeColonistsSpawned)
        {
            if (!Eligible(p, map)) continue;
            if (scout == null ? !map.reachability.CanReachMapEdge(p.Position, TraverseParms.For(TraverseMode.PassDoors))
                : !CanPursue(scout, p)) continue;
            if (royals.Contains(p.thingIDNumber)) vip.Add(p);
            else if (p.kindDef == LastAutumnDefs.RatkinRefugeeCivilian || p.kindDef == LastAutumnDefs.RatkinRefugeeNoble)
                fallback.Add(p);
            else core.Add(p);
        }
        if (vip.Count > 0 && (core.Count == 0 || Rand.Chance(0.40f)))
            return vip.RandomElementByWeight(Weight);
        return (core.Count == 0 ? fallback : core).TryRandomElementByWeight(Weight, out Pawn pick) ? pick : null;
    }

    internal static bool CanPursue(Pawn p, Pawn victim) => p.HostileTo(victim) &&
        p.CanReach(victim, PathEndMode.Touch, Danger.Deadly, canBashDoors: true);

    private static void Interrupt(Pawn p)
    {
        if (!p.Spawned || p.Downed || p.Dead || p.InMentalState || p.CurJob == null) return;
        p.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
    }

    private void Engage()
    {
        exposed = true;
        if (phase == Phase.Approach)
            phase = Phase.Strike;
    }

    private void CheckLastHit(Pawn p)
    {
        // One melee hit can remove the victim between two lord updates. Check the
        // verb's recorded target before deciding whether EC-05 permits retargeting.
        if ((Approaching || !exposed) && target != null && p.mindState?.lastAttackedTarget.Thing == target)
            Engage();
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition) => CheckLastHit(p);

    private void Withdraw()
    {
        phase = Phase.Withdraw;
        target = null;
        foreach (Pawn p in lord.ownedPawns)
            if (!retiring.Contains(p.thingIDNumber)) Interrupt(p);
    }

    public override void LordJobTick()
    {
        if (lord.ticksInToil % 10 != 0) return;
        Pawn scout = null;
        bool valid = Eligible(target, Map);
        bool reachable = false;
        foreach (Pawn p in lord.ownedPawns)
        {
            CheckLastHit(p);
            if (!p.Spawned || p.Downed || p.Dead || p.InMentalState) continue;
            if (p.health.summaryHealth.SummaryHealthPercent < 0.60f && !retiring.Contains(p.thingIDNumber))
            {
                retiring.Add(p.thingIDNumber);
                Interrupt(p);
                TryEscape(p);
            }
            if (!exposed && lord.ticksInToil % 30 == 0 && Spotted(p))
                exposed = true;
            if (Leaving(p)) continue;
            scout ??= p;
            if (!valid) continue;
            if (Approaching && p.CanReachImmediate(target, PathEndMode.Touch))
                phase = Phase.Strike;
            if (!reachable && CanPursue(p, target)) reachable = true;
        }
        if (phase == Phase.Withdraw) return;
        if (scout == null || !lord.faction.HostileTo(Faction.OfPlayer))
        {
            Withdraw();
            return;
        }
        if (reachable)
        {
            if (!Approaching)
                foreach (Pawn p in lord.ownedPawns)
                    if (!Leaving(p) && p.CurJobDef == JobDefOf.Goto && p.CurJob.locomotionUrgency == LocomotionUrgency.Sprint)
                        Interrupt(p);
            return;
        }
        // EC-05 only permits replacing a lost target before combat.
        if (Approaching && (target = SelectTarget(Map, scout)) != null)
        {
            foreach (Pawn p in lord.ownedPawns)
                if (!Leaving(p)) Interrupt(p);
        }
        else Withdraw();
    }

    private static bool Spotted(Pawn p)
    {
        if (p.IsPsychologicallyInvisible()) return false;
        foreach (Pawn watcher in p.Map.mapPawns.FreeColonistsSpawned)
            if (!watcher.Downed && watcher.Position.InHorDistOf(p.Position, 12f) && watcher.Awake() &&
                watcher.health.capacities.CapableOf(PawnCapacityDefOf.Sight) &&
                GenSight.LineOfSight(watcher.Position, p.Position, p.Map))
                return true;
        return false;
    }

    private static void TryEscape(Pawn p)
    {
        Ability shell = p.abilities?.GetAbility(LastAutumnDefs.LastAutumn_CicadaShell, includeTemporary: true);
        if (shell == null || !shell.CanCast || !RCellFinder.TryFindBestExitSpot(p, out IntVec3 exit)) return;
        IntVec3 best = IntVec3.Invalid;
        float score = float.MaxValue;
        foreach (IntVec3 c in GenRadial.RadialCellsAround(p.Position, shell.def.verbProperties.range, false))
        {
            if (!c.InBounds(p.Map) || c.Fogged(p.Map) || !c.Standable(p.Map) || c.GetFirstPawn(p.Map) != null)
                continue;
            float cost = c.DistanceTo(exit) - 0.5f * c.DistanceTo(p.Position);
            if (cost >= score || !GenSight.LineOfSight(p.Position, c, p.Map, skipFirstCell: true) ||
                !shell.CanApplyOn(c) || !p.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) continue;
            best = c;
            score = cost;
        }
        if (best.IsValid)
            shell.Activate(best, LocalTargetInfo.Invalid);
    }

    public override void ExposeData()
    {
        Scribe_References.Look(ref target, "assassinationTarget");
        Scribe_Values.Look(ref phase, "phase");
        Scribe_Values.Look(ref exposed, "exposed");
        Scribe_Collections.Look(ref royals, "royals", LookMode.Value);
        Scribe_Collections.Look(ref retiring, "retiring", LookMode.Value);
    }
}

public sealed class JobGiver_RebelAssassination : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn.Downed || pawn.GetLord()?.LordJob is not LordJob_RebelAssassination mission)
            return null;
        if (mission.Leaving(pawn))
        {
            if (!RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit) &&
                !RCellFinder.TryFindRandomExitSpot(pawn, out exit))
                return JobMaker.MakeJob(JobDefOf.Wait, 120);
            return Move(exit, leaving: true);
        }

        Pawn victim = mission.Target;
        if (!LordJob_RebelAssassination.Eligible(victim, pawn.Map) || !LordJob_RebelAssassination.CanPursue(pawn, victim))
            return JobMaker.MakeJob(JobDefOf.Wait, 30);
        if (mission.Approaching && !pawn.Position.InHorDistOf(victim.Position, 14f))
        {
            IntVec3 waypoint = ShadowWaypoint(pawn, victim.Position);
            if (waypoint.IsValid) return Move(waypoint, leaving: false);
        }
        Job attack = JobMaker.MakeJob(JobDefOf.AttackMelee, victim);
        attack.canBashDoors = true;
        attack.attackDoorIfTargetLost = true;
        attack.locomotionUrgency = LocomotionUrgency.Sprint;
        return attack;
    }

    private static Job Move(IntVec3 cell, bool leaving)
    {
        Job move = JobMaker.MakeJob(JobDefOf.Goto, cell);
        move.canBashDoors = true;
        move.exitMapOnArrival = leaving;
        move.locomotionUrgency = LocomotionUrgency.Sprint;
        return move;
    }

    // Take short, dark approaches only while they advance toward the mark.
    // At obstacles, let the pawn's normal door-bashing path go around or through.
    private static IntVec3 ShadowWaypoint(Pawn p, IntVec3 target)
    {
        Map map = p.Map;
        IntVec3 origin = p.Position;
        float distance = origin.DistanceTo(target);
        float bestScore = float.MaxValue;
        IntVec3 best = IntVec3.Invalid;
        var avoid = map.avoidGrid.Grid;
        for (int i = 0; i < 24; i++)
        {
            float angle = i * 15f * Mathf.Deg2Rad;
            IntVec3 c = origin + new IntVec3(Mathf.RoundToInt(12 * Mathf.Cos(angle)), 0,
                Mathf.RoundToInt(12 * Mathf.Sin(angle)));
            if (!c.InBounds(map) || !c.Standable(map) || c.GetFirstPawn(map) != null) continue;
            float remaining = c.DistanceTo(target);
            if (remaining > distance - 6f || !GenSight.LineOfSight(origin, c, map)) continue;
            IntVec3 mid = new((c.x + origin.x) / 2, 0, (c.z + origin.z) / 2);
            float score = remaining + 5f * (map.glowGrid.GroundGlowAt(c) + map.glowGrid.GroundGlowAt(mid))
                + avoid[map.cellIndices.CellToIndex(c)] + avoid[map.cellIndices.CellToIndex(mid)];
            if (score >= bestScore || !p.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) continue;
            best = c;
            bestScore = score;
        }
        return best;
    }
}

// DangerWatcher otherwise switches to combat music at 400 points even with no raid letter.
// Leave hostility, turret target scans and player attack orders intact.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(DangerWatcher), "AffectsStoryDanger")]
internal static class SilentAssassinationDanger
{
    static SilentAssassinationDanger() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(SilentAssassinationDanger)).Patch();

    private static void Postfix(IAttackTarget t, ref bool __result)
    {
        if (__result && t is Pawn p && p.GetLord()?.LordJob is LordJob_RebelAssassination { Concealed: true })
            __result = false;
    }
}
