using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class QuestNode_Deserter : QuestNode
{
    internal const int MinFollowUpDelayTicks = 4 * GenDate.TicksPerHour;
    internal const int MaxFollowUpDelayTicks = 8 * GenDate.TicksPerHour;
    internal const int MinSearchDurationTicks = 6 * GenDate.TicksPerHour;
    internal const int MaxSearchDurationTicks = 10 * GenDate.TicksPerHour;
    internal const int MinSearcherCount = 2;
    internal const int MaxSearcherCount = 3;

    internal static PawnKindDef ResolveJoinerPawnKind() =>
        LastAutumnDefs.RatkinColonist
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinColonist");

    internal static PawnKindDef ResolveSearcherPawnKind() =>
        LastAutumnDefs.RatkinSoldier
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinSoldier")
        ?? LastAutumnDefs.RatkinMerchant
        ?? ResolveJoinerPawnKind();

    internal static void EnsureHasPrefabricatedMaterialTechprint(Pawn joiner)
    {
        if (joiner == null)
            return;

        ThingDef techprintDef = LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef();
        if (techprintDef == null)
            return;

        joiner.inventory ??= new Pawn_InventoryTracker(joiner);
        if (!joiner.inventory.innerContainer.Contains(techprintDef))
            joiner.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(techprintDef));
    }

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        ResolveJoinerPawnKind() != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        PawnKindDef joinerKind = ResolveJoinerPawnKind();

        Pawn joiner = quest.GeneratePawn_NewTemp(joinerKind, faction: null, tile: map.Tile,
            mustBeCapableOfViolence: false, forceGenerateNewPawn: true);
        EnsureHasPrefabricatedMaterialTechprint(joiner);

        string joinerName = joiner.Name?.ToStringShort ?? joiner.LabelShort ?? "joiner";
        string objectivePronoun = (joiner.gender == Gender.Female
            ? "LastAutumn_Deserter_ObjectiveFemale"
            : "LastAutumn_Deserter_ObjectiveMale").Translate().RawText;

        slate.Set("resolvedQuestName", "LastAutumn_DeserterName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_DeserterDescription".Translate(
            joinerName, objectivePronoun).RawText);

        string joinedSignal = QuestGenUtility.HardcodedSignalWithQuestID("JoinerArrived");
        var arrival = quest.AddPart<QuestPart_DeserterJoinerArrive>();
        arrival.inSignal = slate.Get<string>("inSignal");
        arrival.mapParent = map.Parent;
        arrival.kingdom = kingdom;
        arrival.joinPlayer = true;
        arrival.arrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        arrival.pawns.Add(joiner);
        arrival.joinedSignal = joinedSignal;

        var followUp = quest.AddPart<QuestPart_DeserterFollowUp>();
        followUp.inSignalEnable = joinedSignal;
        followUp.mapParent = map.Parent;
        followUp.kingdom = kingdom;
        followUp.joiner = joiner;
        followUp.joinerName = joinerName;
        followUp.joinerGender = joiner.gender;
        followUp.raidPoints = slate.Get("points", 0f);
        followUp.delayTicks = Rand.RangeInclusive(MinFollowUpDelayTicks, MaxFollowUpDelayTicks);
        followUp.searcherCount = Rand.RangeInclusive(MinSearcherCount, MaxSearcherCount);
        followUp.searchDurationTicks = Rand.RangeInclusive(MinSearchDurationTicks, MaxSearchDurationTicks);

        var choicePart = new QuestPart_Choice
        {
            inSignalChoiceUsed = arrival.inSignal
        };
        var choice = new QuestPart_Choice.Choice();
        choice.questParts.Add(arrival);
        choice.rewards.Add(new Reward_Pawn
        {
            pawn = joiner,
            arrivalMode = Reward_Pawn.ArrivalMode.WalkIn,
            detailsHidden = true
        });
        choicePart.choices.Add(choice);
        quest.AddPart(choicePart);
    }
}

public sealed class QuestPart_DeserterJoinerArrive : QuestPart_PawnsArrive
{
    internal Faction kingdom;
    internal string joinedSignal;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag != inSignal || quest.State != QuestState.Ongoing)
            return;

        foreach (Pawn pawn in pawns)
            QuestNode_Deserter.EnsureHasPrefabricatedMaterialTechprint(pawn);

        base.Notify_QuestSignalReceived(signal);

        foreach (Pawn pawn in pawns)
            QuestNode_Deserter.EnsureHasPrefabricatedMaterialTechprint(pawn);

        if (pawns.Count == 0 || !pawns.TrueForAll(pawn => pawn.SpawnedOrAnyParentSpawned && pawn.Faction == Faction.OfPlayer))
        {
            quest.End(QuestEndOutcome.Fail);
            return;
        }

        if (!string.IsNullOrEmpty(joinedSignal))
            Find.SignalManager.SendSignal(new Signal(joinedSignal));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref joinedSignal, "joinedSignal");
    }
}

public sealed class QuestPart_DeserterFollowUp : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal Pawn joiner;
    internal string joinerName;
    internal Gender joinerGender = Gender.Female;
    internal float raidPoints;
    internal int delayTicks = QuestNode_Deserter.MinFollowUpDelayTicks;
    internal int searcherCount = QuestNode_Deserter.MinSearcherCount;
    internal int searchDurationTicks = QuestNode_Deserter.MinSearchDurationTicks;
    private bool triggered;
    private bool expiredCommsQueued;

    private string ResolvedJoinerName =>
        !string.IsNullOrEmpty(joinerName) ? joinerName : (joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "");

    private Gender ResolvedJoinerGender => joiner?.gender ?? joinerGender;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override void QuestPartTick()
    {
        if (triggered || Find.TickManager.TicksGame - EnableTick < delayTicks)
            return;

        triggered = true;
        Disable();
        ExecuteFollowUp();
    }

    internal void ExecuteFollowUp()
    {
        Map map = mapParent?.Map ?? joiner?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null)
        {
            if (quest?.State == QuestState.Ongoing)
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            return;
        }

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (resolvedKingdom?.HostileTo(Faction.OfPlayer) == true)
        {
            TriggerHostileRaid(map, resolvedKingdom);
        }
        else
        {
            TriggerSearchers(map, resolvedKingdom);
        }
    }

    private void TriggerHostileRaid(Map map, Faction raidFaction)
    {
        float points = raidPoints > 0f ? raidPoints : StorytellerUtility.DefaultThreatPointsNow(map);
        float minPoints = raidFaction?.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 100f;
        string joinerName = joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "";
        string factionName = raidFaction?.Name ?? "";

        var parms = new IncidentParms
        {
            target = map,
            forced = true,
            faction = raidFaction,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
            points = Mathf.Max(points, minPoints),
            quest = quest,
            customLetterLabel = "LastAutumn_DeserterRaidLetterLabel".Translate(factionName, joinerName),
            customLetterText = "LastAutumn_DeserterRaidLetterText".Translate(factionName, joinerName)
        };

        IncidentDefOf.RaidEnemy?.Worker?.TryExecute(parms);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    private void TriggerSearchers(Map map, Faction searchFaction)
    {
        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f))
            entry = map.Center;

        District entryDistrict = entry.InBounds(map) && map.regionGrid != null ? entry.GetDistrict(map) : null;
        PawnKindDef kind = QuestNode_Deserter.ResolveSearcherPawnKind();
        int count = Mathf.Clamp(searcherCount, QuestNode_Deserter.MinSearcherCount, QuestNode_Deserter.MaxSearcherCount);
        var searchers = new List<Pawn>(count);

        for (int i = 0; i < count; i++)
        {
            IntVec3 spawnCell = entry;
            if (i > 0 && entry.InBounds(map) && map.regionGrid != null &&
                CellFinder.TryFindRandomCellNear(entry, map, 4,
                    cell => cell != entry && cell.OnEdge(map) && cell.Standable(map) && !cell.Fogged(map) &&
                        cell.GetDistrict(map) == entryDistrict,
                    out IntVec3 nearCell))
            {
                spawnCell = nearCell;
            }

            var request = new PawnGenerationRequest(kind, faction: searchFaction, tile: map.Tile,
                forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult);
            Pawn searcher = PawnGenerator.GeneratePawn(request);
            GenSpawn.Spawn(searcher, spawnCell, map);
            searchers.Add(searcher);
        }

        if (searchers.Count == 0)
        {
            if (quest?.State == QuestState.Ongoing)
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            return;
        }

        int duration = searchDurationTicks > 0 ? searchDurationTicks : QuestNode_Deserter.MinSearchDurationTicks;
        var lordJob = new LordJob_DeserterSearch(searchFaction, searchers[0], joiner, duration, quest,
            ResolvedJoinerName, ResolvedJoinerGender);
        LordMaker.MakeNewLord(searchFaction, lordJob, map, searchers);

        string resolvedName = ResolvedJoinerName;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_DeserterSearchersLetterLabel".Translate(),
            "LastAutumn_DeserterSearchersLetterText".Translate(resolvedName),
            LetterDefOf.ThreatSmall,
            new LookTargets(searchers),
            relatedFaction: searchFaction,
            quest: quest);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (!expiredCommsQueued && quest?.State == QuestState.EndedOfferExpired && !quest.EverAccepted)
        {
            expiredCommsQueued = true;
            Current.Game?.GetComponent<LastAutumnCampaign>()?.EnqueueSpecialComms(
                KingdomSpecialCommsKind.DeserterExpired, ResolvedJoinerName, ResolvedJoinerGender);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref joiner, "joiner");
        Scribe_Values.Look(ref joinerName, "joinerName");
        Scribe_Values.Look(ref joinerGender, "joinerGender", Gender.Female);
        Scribe_Values.Look(ref raidPoints, "raidPoints");
        Scribe_Values.Look(ref delayTicks, "delayTicks", QuestNode_Deserter.MinFollowUpDelayTicks);
        Scribe_Values.Look(ref searcherCount, "searcherCount", QuestNode_Deserter.MinSearcherCount);
        Scribe_Values.Look(ref searchDurationTicks, "searchDurationTicks", QuestNode_Deserter.MinSearchDurationTicks);
        Scribe_Values.Look(ref triggered, "triggered");
        Scribe_Values.Look(ref expiredCommsQueued, "expiredCommsQueued");
    }
}

public sealed class LordJob_DeserterSearch : LordJob, ISearchVisionProvider
{
    internal const int BribeCost = 1000;
    internal const float SpotRadius = 12f;
    internal const string SpottedMemo = "LastAutumn_DeserterSpotted";
    internal const string LeaveMemo = "LastAutumn_DeserterSearchLeave";

    private Faction faction;
    private Pawn speaker;
    private Pawn joiner;
    private string joinerName;
    private Gender joinerGender = Gender.Female;
    private int searchDurationTicks = QuestNode_Deserter.MinSearchDurationTicks;
    private Quest quest;
    private bool bribed;
    private bool joinerSpotted;
    private bool joinerKidnapped;
    private bool anySearcherExitedMap;
    private bool specialCommsQueued;

    public LordJob_DeserterSearch()
    {
    }

    public LordJob_DeserterSearch(Faction faction, Pawn speaker, Pawn joiner, int searchDurationTicks,
        Quest quest = null, string joinerName = null, Gender joinerGender = Gender.Female)
    {
        this.faction = faction;
        this.speaker = speaker;
        this.joiner = joiner;
        this.joinerName = !string.IsNullOrEmpty(joinerName)
            ? joinerName
            : (joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "");
        this.joinerGender = joiner?.gender ?? joinerGender;
        this.searchDurationTicks = searchDurationTicks > 0 ? searchDurationTicks : QuestNode_Deserter.MinSearchDurationTicks;
        this.quest = quest;
    }

    private string ResolvedJoinerName =>
        !string.IsNullOrEmpty(joinerName) ? joinerName : (joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "");

    private Gender ResolvedJoinerGender => joiner?.gender ?? joinerGender;

    internal Pawn Joiner => joiner;
    internal bool Bribed => bribed;
    internal bool JoinerSpotted => joinerSpotted;
    internal bool JoinerKidnapped => joinerKidnapped;

    internal Pawn Speaker
    {
        get
        {
            if (speaker?.Spawned == true && !speaker.Downed && !speaker.Dead && !speaker.InMentalState)
                return speaker;
            if (lord?.ownedPawns != null)
            {
                for (int i = 0; i < lord.ownedPawns.Count; i++)
                {
                    Pawn candidate = lord.ownedPawns[i];
                    if (candidate?.Spawned == true && !candidate.Downed && !candidate.Dead && !candidate.InMentalState)
                        return candidate;
                }
            }
            return speaker;
        }
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var searchToil = new LordToil_SearchForDeserter();
        graph.StartingToil = searchToil;

        var captureToil = new LordToil_CaptureDeserter();
        graph.AddToil(captureToil);

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
        graph.AddToil(exitToil);

        var assaultToil = new LordToil_AssaultColony(attackDownedIfStarving: false);
        graph.AddToil(assaultToil);

        var spotted = new Transition(searchToil, captureToil);
        spotted.AddTrigger(new Trigger_Memo(SpottedMemo));
        spotted.AddPostAction(new TransitionAction_WakeAll());
        spotted.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(spotted);

        var leave = new Transition(searchToil, exitToil);
        leave.AddSource(captureToil);
        leave.AddTrigger(new Trigger_Memo(LeaveMemo));
        leave.AddPostAction(new TransitionAction_WakeAll());
        leave.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(leave);

        var timeout = new Transition(searchToil, exitToil);
        timeout.AddTrigger(new Trigger_TicksPassed(searchDurationTicks > 0 ? searchDurationTicks : QuestNode_Deserter.MinSearchDurationTicks));
        timeout.AddPreAction(new TransitionAction_Custom(NotifySearchTimedOut));
        timeout.AddPostAction(new TransitionAction_WakeAll());
        timeout.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(timeout);

        var dangerousTemp = new Transition(searchToil, exitToil);
        dangerousTemp.AddSource(captureToil);
        dangerousTemp.AddTrigger(new Trigger_PawnExperiencingDangerousTemperatures());
        dangerousTemp.AddPostAction(new TransitionAction_WakeAll());
        dangerousTemp.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(dangerousTemp);

        var anomalousWeather = new Transition(searchToil, exitToil);
        anomalousWeather.AddSource(captureToil);
        anomalousWeather.AddTrigger(new Trigger_PawnExperiencingAnomalousWeather());
        anomalousWeather.AddPostAction(new TransitionAction_WakeAll());
        anomalousWeather.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(anomalousWeather);

        var becameHostile = new Transition(searchToil, assaultToil);
        becameHostile.AddSource(captureToil);
        becameHostile.AddSource(exitToil);
        becameHostile.AddTrigger(new Trigger_BecamePlayerEnemy());
        becameHostile.AddPostAction(new TransitionAction_WakeAll());
        becameHostile.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(becameHostile);

        return graph;
    }

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (bribed || joinerSpotted || joiner == null || joiner.Dead ||
            lord?.CurLordToil is not LordToil_SearchForDeserter)
        {
            return;
        }

        SearchVisionOverlayUtility.CollectLordPawns(lord, map, SpotRadius, results);
    }

    internal bool TrySpotJoiner(out Pawn spotter)
    {
        spotter = null;
        if (bribed || joinerSpotted || joiner == null || !joiner.Spawned || joiner.Dead ||
            lord?.ownedPawns == null || Map == null || joiner.Map != Map)
        {
            return false;
        }

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn searcher = lord.ownedPawns[i];
            if (searcher == null || !searcher.Spawned || searcher.Downed || searcher.Dead ||
                searcher.InMentalState || !searcher.Awake())
            {
                continue;
            }

            if (searcher.Position.InHorDistOf(joiner.Position, SpotRadius) &&
                GenSight.LineOfSight(searcher.Position, joiner.Position, Map, skipFirstCell: true))
            {
                spotter = searcher;
                return true;
            }
        }

        return false;
    }

    internal void NotifyJoinerSpotted(Pawn spotter)
    {
        if (joinerSpotted || bribed)
            return;

        joinerSpotted = true;
        string spotterName = spotter?.Name?.ToStringShort ?? spotter?.LabelShort ?? "";
        string joinerName = joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "";
        Messages.Message("LastAutumn_DeserterSpotted".Translate(spotterName, joinerName),
            new LookTargets(spotter, joiner), MessageTypeDefOf.ThreatSmall);
        lord?.ReceiveMemo(SpottedMemo);
    }

    internal void NotifyJoinerKidnapped()
    {
        if (joinerKidnapped)
            return;

        joinerKidnapped = true;
        string resolvedName = ResolvedJoinerName;
        Messages.Message("LastAutumn_DeserterKidnapped".Translate(resolvedName), MessageTypeDefOf.NegativeEvent);
        lord?.ReceiveMemo(LeaveMemo);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        QueueSpecialCommsOnce(KingdomSpecialCommsKind.DeserterFailed);
    }

    private void QueueSpecialCommsOnce(KingdomSpecialCommsKind kind)
    {
        if (specialCommsQueued)
            return;

        specialCommsQueued = true;
        Current.Game?.GetComponent<LastAutumnCampaign>()?.EnqueueSpecialComms(
            kind, ResolvedJoinerName, ResolvedJoinerGender);
    }

    private void NotifySearchTimedOut()
    {
        string joinerName = joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "";
        Messages.Message("LastAutumn_DeserterSearchersLeaving".Translate(joinerName), MessageTypeDefOf.PositiveEvent);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal bool IsCarriedBySearcher(Pawn target)
    {
        if (target?.ParentHolder is not Pawn_CarryTracker tracker || tracker.pawn == null)
            return false;

        return lord?.ownedPawns?.Contains(tracker.pawn) == true;
    }

    internal bool CanTalkTo(Pawn target) =>
        target != null && target == Speaker && target.Spawned && !target.Downed && !target.InMentalState &&
        !bribed && !joinerSpotted && (faction == null || !faction.HostileTo(Faction.OfPlayer)) &&
        lord?.CurLordToil is LordToil_SearchForDeserter;

    internal static bool CanTalk(Pawn colonist) =>
        colonist != null && colonist.Spawned && colonist.IsFreeColonist && !colonist.Downed &&
        !colonist.InMentalState && colonist.health?.capacities?.CapableOf(PawnCapacityDefOf.Talking) == true;

    internal void OpenDialogue(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (activeSpeaker == null)
            return;

        string speakerName = activeSpeaker.Name?.ToStringShort ?? activeSpeaker.LabelShort ?? "";
        string joinerName = joiner?.Name?.ToStringShort ?? joiner?.LabelShort ?? "";
        var node = new DiaNode("LastAutumn_DeserterSearcherDialogue".Translate(speakerName, joinerName));
        var bribeOption = new DiaOption("LastAutumn_DeserterSearcherBribe".Translate(BribeCost))
        {
            action = () => TryPayBribe(colonist),
            resolveTree = true
        };
        if (!TryFindBribeSilver(colonist, out _))
            bribeOption.Disable("LastAutumn_DeserterSearcherInsufficientSilver".Translate());
        node.options.Add(bribeOption);
        node.options.Add(new DiaOption("LastAutumn_DeserterSearcherCancel".Translate())
        {
            resolveTree = true
        });
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_DeserterSearchersLetterLabel".Translate())
        {
            closeOnCancel = true
        });
    }

    internal static bool TryFindBribeSilver(Pawn colonist, out List<Thing> silver)
    {
        silver = new List<Thing>();
        Map map = colonist?.Map;
        if (map?.listerThings == null)
            return false;

        int total = 0;
        foreach (Thing stack in map.listerThings.ThingsOfDef(ThingDefOf.Silver))
        {
            if (stack.Fogged() || stack.IsForbidden(colonist) ||
                !colonist.CanReach(stack, PathEndMode.Touch, Danger.Deadly))
            {
                continue;
            }

            silver.Add(stack);
            total += stack.stackCount;
            if (total >= BribeCost)
                return true;
        }

        return false;
    }

    internal bool TryPayBribe(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (!CanTalk(colonist) || !CanTalkTo(activeSpeaker) || colonist.Map != Map)
            return false;

        if (!TryFindBribeSilver(colonist, out List<Thing> silver))
        {
            Messages.Message("LastAutumn_DeserterSearcherInsufficientSilver".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }

        OrbitalQuestDelivery.TransferCargo(silver, BribeCost);
        bribed = true;
        Messages.Message("LastAutumn_DeserterSearcherBribed".Translate(), activeSpeaker, MessageTypeDefOf.PositiveEvent);
        lord?.ReceiveMemo(LeaveMemo);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        return true;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        if (condition == PawnLostCondition.ExitedMap)
        {
            anySearcherExitedMap = true;
            if (joiner != null && p?.carryTracker?.CarriedThing == joiner)
                NotifyJoinerKidnapped();
        }

        if (lord?.ownedPawns != null && !lord.ownedPawns.Exists(member => member != p && member.Spawned && !member.Dead))
        {
            if (quest?.State == QuestState.Ongoing)
                quest.End(joinerKidnapped ? QuestEndOutcome.Fail : QuestEndOutcome.Success, sendLetter: false);
            if (!joinerKidnapped && !joinerSpotted && anySearcherExitedMap)
                QueueSpecialCommsOnce(KingdomSpecialCommsKind.DeserterCompleted);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref speaker, "speaker");
        Scribe_References.Look(ref joiner, "joiner");
        Scribe_Values.Look(ref joinerName, "joinerName");
        Scribe_Values.Look(ref joinerGender, "joinerGender", Gender.Female);
        Scribe_Values.Look(ref searchDurationTicks, "searchDurationTicks", QuestNode_Deserter.MinSearchDurationTicks);
        Scribe_References.Look(ref quest, "quest");
        Scribe_Values.Look(ref bribed, "bribed");
        Scribe_Values.Look(ref joinerSpotted, "joinerSpotted");
        Scribe_Values.Look(ref joinerKidnapped, "joinerKidnapped");
        Scribe_Values.Look(ref anySearcherExitedMap, "anySearcherExitedMap");
        Scribe_Values.Look(ref specialCommsQueued, "specialCommsQueued");
    }
}

public sealed class LordToil_SearchForDeserter : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_SearchForDeserter
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_SearchForDeserter")
            ?? DutyDefOf.WanderClose;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 15 != 0)
            return;

        if (lord.LordJob is LordJob_DeserterSearch search && search.TrySpotJoiner(out Pawn spotter))
            search.NotifyJoinerSpotted(spotter);
    }
}

public sealed class LordToil_CaptureDeserter : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_CaptureDeserter
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_CaptureDeserter")
            ?? DutyDefOf.ExitMapBest;
        Pawn target = (lord.LordJob as LordJob_DeserterSearch)?.Joiner;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = target != null ? new PawnDuty(dutyDef, target) : new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 30 != 0 || lord.LordJob is not LordJob_DeserterSearch search)
            return;

        Pawn joiner = search.Joiner;
        if (joiner == null || joiner.Dead || (!joiner.Spawned && !search.IsCarriedBySearcher(joiner)))
            lord.ReceiveMemo(LordJob_DeserterSearch.LeaveMemo);
    }
}

public sealed class JobGiver_SearchForDeserter : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null)
            return null;

        IntVec3 target = FindInspectionSpot(pawn, map);
        if (!target.IsValid)
            return null;

        Job job = JobMaker.MakeJob(JobDefOf.GotoWander, target);
        job.locomotionUrgency = LocomotionUrgency.Walk;
        job.expiryInterval = Rand.RangeInclusive(240, 480);
        return job;
    }

    internal static IntVec3 FindInspectionSpot(Pawn pawn, Map map)
    {
        List<Building> buildings = map.listerBuildings?.allBuildingsColonist;
        if (buildings != null && buildings.Count > 0)
        {
            for (int i = 0; i < 12; i++)
            {
                Building building = buildings.RandomElement();
                if (building == null || !building.Spawned)
                    continue;

                if (CellFinder.TryFindRandomCellNear(building.Position, map, 5,
                        cell => cell.InBounds(map) && cell.Standable(map) && !cell.IsForbidden(pawn) &&
                            pawn.CanReach(cell, PathEndMode.OnCell, Danger.Some),
                        out IntVec3 spot))
                {
                    return spot;
                }
            }
        }

        List<Pawn> colonists = map.mapPawns?.FreeColonistsSpawned;
        if (colonists != null && colonists.Count > 0)
        {
            Pawn colonist = colonists.RandomElement();
            if (colonist != null && CellFinder.TryFindRandomCellNear(colonist.Position, map, 8,
                    cell => cell.InBounds(map) && cell.Standable(map) && !cell.IsForbidden(pawn) &&
                        pawn.CanReach(cell, PathEndMode.OnCell, Danger.Some),
                    out IntVec3 spot))
            {
                return spot;
            }
        }

        if (CellFinder.TryFindRandomCellNear(map.Center, map, 25,
                cell => cell.InBounds(map) && cell.Standable(map) &&
                    pawn.CanReach(cell, PathEndMode.OnCell, Danger.Some),
                out IntVec3 fallback))
        {
            return fallback;
        }

        return pawn.Position;
    }
}

public sealed class JobGiver_CaptureDeserter : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn?.Map == null || pawn.GetLord()?.LordJob is not LordJob_DeserterSearch search)
            return null;

        Pawn joiner = search.Joiner;
        if (joiner == null || joiner.Dead)
            return null;

        if (joiner.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn != null)
        {
            if (carrier.pawn == pawn)
            {
                if (RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 carrierExit))
                {
                    Job exitJob = JobMaker.MakeJob(JobDefOf.Goto, carrierExit);
                    exitJob.exitMapOnArrival = true;
                    exitJob.locomotionUrgency = LocomotionUrgency.Jog;
                    return exitJob;
                }
                return null;
            }

            if (carrier.pawn.Spawned && carrier.pawn.Map == pawn.Map)
            {
                Job followJob = JobMaker.MakeJob(JobDefOf.FollowClose, carrier.pawn);
                followJob.expiryInterval = 200;
                followJob.checkOverrideOnExpire = true;
                return followJob;
            }

            return null;
        }

        if (!joiner.Spawned || joiner.Map != pawn.Map)
            return null;

        if (!joiner.Downed)
        {
            if (!pawn.CanReach(joiner, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
                return null;

            Job attackJob = JobMaker.MakeJob(JobDefOf.AttackMelee, joiner);
            attackJob.maxNumMeleeAttacks = 1;
            attackJob.expiryInterval = Rand.Range(300, 600);
            attackJob.attackDoorIfTargetLost = true;
            attackJob.killIncappedTarget = false;
            return attackJob;
        }

        if (pawn.CanReserveAndReach(joiner, PathEndMode.OnCell, Danger.Deadly) &&
            RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exitSpot))
        {
            Job kidnapJob = JobMaker.MakeJob(JobDefOf.Kidnap, joiner, exitSpot);
            kidnapJob.count = 1;
            return kidnapJob;
        }

        return null;
    }
}

public sealed class FloatMenuOptionProvider_TalkToDeserterSearcher : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_DeserterSearch search || !search.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_DeserterSearcherTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_DeserterSearch.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToDeserterSearcher
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToDeserterSearcher");
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToDeserterSearcher : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_DeserterSearch.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_DeserterSearch search || !search.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_DeserterSearch search && search.CanTalkTo(target))
                search.OpenDialogue(pawn);
        });
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class DeserterPatches
{
    static DeserterPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(DeserterPatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttack(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_DeserterSearch)
            __result = true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static bool PreventLethalCapture(Pawn __instance, DamageInfo? dinfo)
    {
        if (dinfo?.Instigator is Pawn attacker &&
            attacker.GetLord()?.LordJob is LordJob_DeserterSearch search &&
            search.Joiner == __instance &&
            !__instance.Dead)
        {
            HealthUtility.AdjustSeverity(__instance, HediffDefOf.Anesthetic, 1f);
            return false;
        }
        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(JobDriver_Kidnap), nameof(JobDriver_Kidnap.GetReport))]
    private static void UseKidnapReport(JobDriver_Kidnap __instance, ref string __result)
    {
        if (__instance.pawn?.GetLord()?.LordJob is LordJob_DeserterSearch &&
            __instance.job?.targetA.Thing is Pawn victim &&
            JobDefOf.Kidnap?.reportString != null)
        {
            __result = JobUtility.GetResolvedJobReport(JobDefOf.Kidnap.reportString, victim);
        }
    }
}
