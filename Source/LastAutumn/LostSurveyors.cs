using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class IncidentWorker_LostSurveyors : IncidentWorker, IDebugForceExecutableIncident
{
    protected override bool CanFireNowSub(IncidentParms parms) =>
        parms.target is Map map && map.IsPlayerHome && map.CanEverExit &&
        LastAutumnDefs.RatkinMerchant != null && Current.Game.GetComponent<LastAutumnCampaign>().HasRandomIncident(def) &&
        !map.lordManager.lords.Exists(lord => lord.LordJob is LordJob_LostSurveyors && lord.ownedPawns.Count > 0);

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (!CanFireNowSub(parms))
            return false;

        return SpawnSurveyors(parms, allowFallbackEntry: false);
    }

    public bool ForceExecuteForDebug(IncidentParms parms) =>
        SpawnSurveyors(parms, allowFallbackEntry: true);

    private bool SpawnSurveyors(IncidentParms parms, bool allowFallbackEntry)
    {
        if (parms?.target is not Map map || LastAutumnDefs.RatkinMerchant == null)
            return false;

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f) &&
            (!allowFallbackEntry || !CellFinder.TryFindRandomEdgeCellWith(
                cell => cell.Standable(map) && !cell.Fogged(map), map, CellFinder.EdgeRoadChance_Neutral, out entry)))
        {
            return false;
        }

        District entryDistrict = entry.GetDistrict(map);
        if (!CellFinder.TryFindRandomCellNear(entry, map, 4,
                cell => cell != entry && cell.OnEdge(map) && cell.Standable(map) && !cell.Fogged(map) &&
                    cell.GetDistrict(map) == entryDistrict,
                out IntVec3 companionEntry))
        {
            companionEntry = entry;
        }

        var request = new PawnGenerationRequest(LastAutumnDefs.RatkinMerchant, faction: null, tile: map.Tile,
            forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult);
        Pawn speaker = PawnGenerator.GeneratePawn(request);
        Pawn companion = PawnGenerator.GeneratePawn(request);
        GenSpawn.Spawn(speaker, entry, map);
        GenSpawn.Spawn(companion, companionEntry, map);

        if (!RCellFinder.TryFindRandomSpotJustOutsideColony(speaker, out IntVec3 meetingSpot))
            meetingSpot = entry;

        var surveyors = new List<Pawn> { speaker, companion };
        LordMaker.MakeNewLord(null, new LordJob_LostSurveyors(speaker, meetingSpot), map, surveyors);
        SendStandardLetter(parms, speaker);
        return true;
    }
}

public abstract class LordJob_InteractiveVisitors : LordJob_VisitColony
{
    protected const string LeaveMemo = "LastAutumn_SurveyorsLeave";

    protected LordJob_InteractiveVisitors() { }

    protected LordJob_InteractiveVisitors(IntVec3 meetingSpot)
        : base(null, meetingSpot, Rand.Range(8000, 22000)) { }

    internal abstract bool CanTalkTo(Pawn target);
    internal abstract void OpenDialogue(Pawn colonist);

    internal static bool CanTalk(Pawn colonist) =>
        colonist.Spawned && colonist.IsFreeColonist && !colonist.Downed && !colonist.InMentalState &&
        colonist.health.capacities.CapableOf(PawnCapacityDefOf.Talking);

    public override StateGraph CreateGraph()
    {
        StateGraph graph = base.CreateGraph();
        foreach (Transition transition in graph.transitions)
            transition.preActions.RemoveAll(action => action is TransitionAction_CheckGiveGift);

        var leave = new Transition(graph.StartingToil, exitSubgraph.StartingToil);
        leave.AddSources(graph.lordToils.FindAll(toil => toil is LordToil_DefendPoint));
        leave.AddTrigger(new Trigger_Memo(LeaveMemo));
        leave.AddPreAction(new TransitionAction_EnsureHaveExitDestination());
        leave.AddPostAction(new TransitionAction_WakeAll());
        leave.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(leave);
        return graph;
    }

}

public sealed class LordJob_LostSurveyors : LordJob_InteractiveVisitors
{
    private const int BribeCost = 1000;

    private Pawn speaker;
    private bool concealmentLossApplied;

    public LordJob_LostSurveyors()
    {
    }

    public LordJob_LostSurveyors(Pawn speaker, IntVec3 meetingSpot)
        : base(meetingSpot)
    {
        this.speaker = speaker;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref speaker, "speaker");
        Scribe_Values.Look(ref concealmentLossApplied, "concealmentLossApplied");
    }

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        if (condition == PawnLostCondition.ExitedMap && !concealmentLossApplied)
            ApplyConcealmentLoss(0.20f, "LastAutumn_SurveyorDeparted", pawn);
    }

    internal override bool CanTalkTo(Pawn target) =>
        target == speaker && target?.Spawned == true && !target.Downed && !target.InMentalState &&
        !concealmentLossApplied && (lord.CurLordToil == lord.Graph.StartingToil || lord.CurLordToil is LordToil_DefendPoint);

    internal override void OpenDialogue(Pawn colonist)
    {
        var node = new DiaNode("LastAutumn_SurveyorDialogue".Translate(speaker.LabelShort));
        var bribe = new DiaOption("LastAutumn_SurveyorBribe".Translate(BribeCost))
        {
            action = () => ResolveDialogue(colonist, payBribe: true),
            resolveTree = true
        };
        if (!TryFindBribeSilver(colonist, out _))
            bribe.Disable("LastAutumn_SurveyorInsufficientSilver".Translate());
        node.options.Add(bribe);
        node.options.Add(new DiaOption("LastAutumn_SurveyorThreaten".Translate())
        {
            action = () => ResolveDialogue(colonist, payBribe: false),
            resolveTree = true
        });
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: LastAutumnDefs.LastAutumn_LostSurveyors.letterLabel)
        {
            closeOnCancel = true
        });
    }

    private static bool TryFindBribeSilver(Pawn colonist, out List<Thing> silver)
    {
        Map map = colonist.Map;
        silver = new List<Thing>();
        int total = 0;
        foreach (Thing stack in map.listerThings.ThingsOfDef(ThingDefOf.Silver))
        {
            if (stack.Fogged() || stack.IsForbidden(colonist) || !colonist.CanReach(stack, PathEndMode.Touch, Danger.Deadly))
                continue;

            silver.Add(stack);
            total += stack.stackCount;
            if (total >= BribeCost)
                return true;
        }

        return false;
    }

    private void ResolveDialogue(Pawn colonist, bool payBribe)
    {
        if (!CanTalk(colonist) || !CanTalkTo(speaker) || colonist.Map != Map)
            return;

        if (payBribe)
        {
            if (!TryFindBribeSilver(colonist, out List<Thing> silver))
            {
                Messages.Message("LastAutumn_SurveyorInsufficientSilver".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            OrbitalQuestDelivery.TransferCargo(silver, BribeCost);
            ApplyConcealmentLoss(0.05f, "LastAutumn_SurveyorBribed", speaker);
        }
        else
        {
            int social = Math.Clamp(colonist.skills.GetSkill(SkillDefOf.Social).Level, 0, SkillRecord.MaxLevel);
            float loss = 0.10f * (SkillRecord.MaxLevel - social) / SkillRecord.MaxLevel;
            ApplyConcealmentLoss(loss, "LastAutumn_SurveyorThreatened", speaker);
        }

        lord.ReceiveMemo(LeaveMemo);
    }

    private void ApplyConcealmentLoss(float loss, string messageKey, Pawn target)
    {
        concealmentLossApplied = true;
        float change = Current.Game.GetComponent<LastAutumnCampaign>().ChangeConcealment(-loss);
        Messages.Message(messageKey.Translate((-change).ToStringPercent("F1")), target, MessageTypeDefOf.NegativeEvent);
    }

    internal void TurnHostile()
    {
        Faction faction = Faction.OfAncientsHostile;
        var surveyors = new List<Pawn>(lord.ownedPawns);
        foreach (Pawn surveyor in surveyors)
            surveyor.SetFaction(faction);

        LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction, canKidnap: false, canSteal: false), Map, surveyors);
        Messages.Message("LastAutumn_SurveyorHostile".Translate(), surveyors[0], MessageTypeDefOf.ThreatSmall);
    }
}

public sealed class FloatMenuOptionProvider_TalkToSurveyor : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_InteractiveVisitors visit || !visit.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_SurveyorTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_InteractiveVisitors.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_SurveyorCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_SurveyorCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_TalkToSurveyor, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToSurveyor : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_InteractiveVisitors.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_InteractiveVisitors visit || !visit.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_InteractiveVisitors visit && visit.CanTalkTo(target))
                visit.OpenDialogue(pawn);
        });
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class LostSurveyorsPatches
{
    static LostSurveyorsPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(LostSurveyorsPatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttack(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_LostSurveyors)
            __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Lord), nameof(Lord.Notify_PawnDamaged))]
    private static void Retaliate(Lord __instance, DamageInfo dinfo)
    {
        if (__instance.LordJob is LordJob_LostSurveyors visit && dinfo.Instigator?.Faction?.IsPlayer == true &&
            !dinfo.Def.consideredHelpful)
        {
            visit.TurnHostile();
        }
    }
}
