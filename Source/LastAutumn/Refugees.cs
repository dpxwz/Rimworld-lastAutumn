using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class IncidentWorker_Refugees : IncidentWorker, IDebugForceExecutableIncident
{
    protected override bool CanFireNowSub(IncidentParms parms) =>
        parms.target is Map map && map.IsPlayerHome && map.CanEverExit &&
        Current.Game.GetComponent<LastAutumnCampaign>().HasRandomIncident(def) &&
        !map.lordManager.lords.Exists(l => l.LordJob is LordJob_Refugees);

    protected override bool TryExecuteWorker(IncidentParms parms) =>
        CanFireNowSub(parms) && ForceExecuteForDebug(parms);

    public bool ForceExecuteForDebug(IncidentParms parms)
    {
        if (parms.target is not Map map || !RCellFinder.TryFindRandomPawnEntryCell(out var entry, map, 0.5f))
            return false;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("entry", entry);
        slate.Set("points", parms.points);
        return QuestUtility.GenerateQuestAndMakeAvailable(LastAutumnDefs.LastAutumn_Refugees, slate) != null;
    }
}

public sealed class QuestNode_Refugees : QuestNode
{
    protected override bool TestRunInt(Slate slate) => LastAutumnDefs.RatkinRefugeeCivilian != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        int count = Math.Max(2, QuestNode_Root_Beggars.LodgerCountFromPopulation(slate, map));
        int children = Rand.RangeInclusive((3 * count + 9) / 10, count / 2);
        var arrival = QuestGen.quest.AddPart<QuestPart_RefugeesArrive>();
        arrival.mapParent = map.Parent;
        arrival.spawnNear = slate.Get("entry", IntVec3.Invalid);
        arrival.inSignal = slate.Get<string>("inSignal");
        for (int i = 0; i < count; i++)
        {
            bool child = i >= count - children;
            var request = new PawnGenerationRequest(LastAutumnDefs.RatkinRefugeeCivilian, faction: null,
                tile: map.Tile, forceGenerateNewPawn: true, allowPregnant: false,
                fixedBiologicalAge: child ? Rand.RangeInclusive(7, 12) : null,
                validatorPostGear: p => (p.ageTracker.AgeBiologicalYears < 13) == child,
                developmentalStages: child ? DevelopmentalStage.Child | DevelopmentalStage.Adult : DevelopmentalStage.Adult);
            arrival.pawns.Add(RefugeeApparel.FinishGeneration(QuestGen.quest.GeneratePawn(request)));
        }
        string name = "LastAutumn_RefugeesName".Translate();
        string description = "LastAutumn_RefugeesDescription".Translate(
            arrival.pawns[0].Name.ToStringFull, map.Parent.LabelCap);
        slate.Set("resolvedQuestName", name);
        slate.Set("resolvedQuestDescription", description);
        arrival.customLetterLabel = name;
        arrival.customLetterText = description + "\n\n" + "LastAutumn_RefugeesTalkHint".Translate();
        arrival.customLetterDef = LetterDefOf.NeutralEvent;
    }
}

public sealed class QuestPart_RefugeesArrive : QuestPart_PawnsArrive
{
    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag != inSignal || quest.State != QuestState.Ongoing)
            return;

        base.Notify_QuestSignalReceived(signal);
        if (pawns.Count == 0 || !pawns[0].Spawned)
        {
            quest.End(QuestEndOutcome.Fail);
            return;
        }
        Pawn leader = pawns[0];
        if (!RCellFinder.TryFindRandomSpotJustOutsideColony(leader, out var spot))
            spot = leader.Position;
        LordMaker.MakeNewLord(null, new LordJob_Refugees(quest, leader, spot), leader.Map, pawns);
    }
}

public sealed class LordJob_Refugees : LordJob_InteractiveVisitors
{
    private enum Shelter { None, Workers, Children, All }
    private Quest quest;
    private Pawn leader;

    public LordJob_Refugees() { }
    public LordJob_Refugees(Quest quest, Pawn leader, IntVec3 spot) : base(spot)
    {
        this.quest = quest;
        this.leader = leader;
    }

    internal override bool CanTalkTo(Pawn target) =>
        target == leader && target.Spawned && !target.Downed && !target.InMentalState &&
        quest?.State == QuestState.Ongoing &&
        (lord.CurLordToil == lord.Graph.StartingToil || lord.CurLordToil is LordToil_DefendPoint);

    internal override void OpenDialogue(Pawn colonist)
    {
        var node = new DiaNode(quest.description);
        foreach (Shelter choice in Enum.GetValues(typeof(Shelter)))
        {
            node.options.Add(new DiaOption(("LastAutumn_Shelter" + choice).Translate())
            {
                action = () => Resolve(colonist, choice),
                resolveTree = true
            });
        }
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: quest.name) { closeOnCancel = true });
    }

    private void Resolve(Pawn colonist, Shelter choice)
    {
        if (!CanTalk(colonist) || !CanTalkTo(leader) || colonist.Map != Map)
            return;

        var refugees = new List<Pawn>(lord.ownedPawns);
        quest.End(choice == Shelter.None ? QuestEndOutcome.Fail : QuestEndOutcome.Success, sendLetter: false);
        lord.ReceiveMemo(LeaveMemo);
        foreach (Pawn refugee in refugees)
        {
            bool child = refugee.ageTracker.AgeBiologicalYears < 13;
            if (choice == Shelter.All || (choice == Shelter.Workers && !child) || (choice == Shelter.Children && child))
            {
                refugee.SetFaction(Faction.OfPlayer);
                // Recruitment normally replaces the visitor's kind with the player's basic member kind.
                refugee.ChangeKind(LastAutumnDefs.RatkinRefugeeCivilian);
            }
        }
        if (ModsConfig.IdeologyActive)
        {
            string eventName = choice == Shelter.All ? "CharityFulfilled_HospitalityRefugees" : "CharityRefused_HospitalityRefugees";
            var charity = DefDatabase<HistoryEventDef>.GetNamed(eventName);
            Find.HistoryEventsManager.RecordEvent(new HistoryEvent(charity, colonist.Named(HistoryEventArgsNames.Doer)));
        }
        if (choice == Shelter.All)
            return;

        ThoughtDef thought = choice == Shelter.Children ? LastAutumnDefs.LastAutumn_OnlyShelteredChildren :
            LastAutumnDefs.LastAutumn_RefusedRefugees;
        foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
            pawn.needs?.mood?.thoughts.memories.TryGainMemory(thought);

    }

    public override void Notify_PawnLost(Pawn pawn, PawnLostCondition condition)
    {
        if (pawn == leader && quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref quest, "quest");
        Scribe_References.Look(ref leader, "leader");
    }
}
