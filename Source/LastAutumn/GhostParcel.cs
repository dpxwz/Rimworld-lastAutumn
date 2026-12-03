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

public enum GhostParcelOutcome
{
    None = 0,
    Intact = 1,
    Opened = 2,
    Incomplete = 3
}

public sealed class QuestNode_GhostParcel : QuestNode
{
    internal const int CrateCount = 3;
    internal const int FailGoodwillPenalty = 20;
    internal const int SearchersDelayTicks = GenDate.TicksPerDay;
    internal const int CourierDelayTicks = 3 * GenDate.TicksPerDay;
    internal const int MinSearchDurationTicks = 6 * GenDate.TicksPerHour;
    internal const int MaxSearchDurationTicks = 10 * GenDate.TicksPerHour;
    internal const int MinSearcherCount = 2;
    internal const int MaxSearcherCount = 3;

    internal static PawnKindDef ResolveCourierPawnKind() =>
        LastAutumnDefs.RatkinRebel
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebel");

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.LastAutumn_RatkinArmsCrate != null &&
        LastAutumnDefs.Rakinia != null &&
        ResolveCourierPawnKind() != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();

        slate.Set("resolvedQuestName", "LastAutumn_GhostParcelName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_GhostParcelDescription".Translate(CrateCount).RawText);

        var part = quest.AddPart<QuestPart_GhostParcel>();
        part.inSignalEnable = quest.InitiateSignal;
        part.mapParent = map?.Parent;
        part.kingdom = kingdom;
        part.rebels = rebels;
        part.raidPoints = slate.Get("points", 0f);
        part.searcherCount = Rand.RangeInclusive(MinSearcherCount, MaxSearcherCount);
        part.searchDurationTicks = Rand.RangeInclusive(MinSearchDurationTicks, MaxSearchDurationTicks);
    }
}

public sealed class QuestPart_GhostParcel : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal Faction rebels;
    internal float raidPoints;
    internal int searcherCount = QuestNode_GhostParcel.MinSearcherCount;
    internal int searchDurationTicks = QuestNode_GhostParcel.MinSearchDurationTicks;

    private List<Building_RatkinArmsCrate> crates = new();
    private bool cratesDropped;
    private int dropTick = -1;
    private bool searchersTriggered;
    private bool courierTriggered;
    private Pawn courier;
    private bool resolved;
    private bool failGoodwillPenaltyApplied;
    private GhostParcelOutcome outcome;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
            if (rebels != null)
                yield return rebels;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (courier?.Spawned == true)
                yield return courier;

            for (int i = 0; i < crates.Count; i++)
            {
                Building_RatkinArmsCrate crate = crates[i];
                if (crate == null || crate.Destroyed)
                    continue;

                if (crate.Spawned)
                    yield return crate;
                else if (crate.ParentHolder is MinifiedThing minified && minified.Spawned)
                    yield return minified;
            }
        }
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TryDropCrates();
    }

    public override void QuestPartTick()
    {
        if (resolved)
            return;

        if (!cratesDropped)
        {
            if ((Find.TickManager.TicksGame - EnableTick) % GenDate.TicksPerHour == 0)
                TryDropCrates();
            return;
        }

        int elapsed = Find.TickManager.TicksGame - dropTick;
        if (!searchersTriggered && elapsed >= QuestNode_GhostParcel.SearchersDelayTicks)
        {
            searchersTriggered = true;
            TriggerCommissariatInspection();
        }

        if (!courierTriggered && elapsed >= QuestNode_GhostParcel.CourierDelayTicks)
        {
            courierTriggered = true;
            TriggerRebelCourier();
        }

        if (courierTriggered && !resolved && (Find.TickManager.TicksGame - dropTick) % 60 == 0)
        {
            if (courier == null || courier.Dead || !courier.Spawned)
                ResolveQuest(GhostParcelOutcome.Incomplete, courier);
        }
    }

    private Map ResolveHomeMap() =>
        mapParent?.Map
        ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map
        ?? Find.AnyPlayerHomeMap;

    private void TryDropCrates()
    {
        if (cratesDropped)
            return;

        Map map = ResolveHomeMap();
        ThingDef crateDef = LastAutumnDefs.LastAutumn_RatkinArmsCrate;
        if (map == null || crateDef == null)
            return;

        IntVec3 anchor = DropCellFinder.TradeDropSpot(map);
        if (!anchor.IsValid)
            anchor = DropCellFinder.RandomDropSpot(map);
        if (!anchor.IsValid)
            return;

        List<IntVec3> dropCells = FindCrateDropCells(map, anchor, crateDef, QuestNode_GhostParcel.CrateCount);
        if (dropCells.Count == 0)
            return;

        crates.Clear();
        for (int i = 0; i < QuestNode_GhostParcel.CrateCount; i++)
        {
            IntVec3 cell = dropCells[i % dropCells.Count];
            var crate = (Building_RatkinArmsCrate)ThingMaker.MakeThing(crateDef);
            crate.SetFactionDirect(Faction.OfPlayer);
            crate.SetLinkedQuestId(quest.id);
            crates.Add(crate);

            var pod = new ActiveTransporterInfo
            {
                openDelay = 110,
                leaveSlag = false,
                despawnPodBeforeSpawningThing = true,
                moveItemsAsideBeforeSpawning = true
            };
            pod.innerContainer.TryAdd(crate, canMergeWithExistingStacks: false);
            DropPodUtility.MakeDropPodAt(cell, map, pod);
        }

        cratesDropped = true;
        dropTick = Find.TickManager.TicksGame;
        Messages.Message(
            "LastAutumn_GhostParcelCratesDropped".Translate(QuestNode_GhostParcel.CrateCount),
            new TargetInfo(dropCells[0], map),
            MessageTypeDefOf.NeutralEvent);
    }

    private static List<IntVec3> FindCrateDropCells(Map map, IntVec3 anchor, ThingDef crateDef, int count)
    {
        var cells = new List<IntVec3>(count);
        for (int i = 0; i < count; i++)
        {
            if (TryFindSingleDropCell(map, anchor, crateDef, cells, allowRoofed: false, out IntVec3 openCell))
            {
                cells.Add(openCell);
                continue;
            }

            if (TryFindSingleDropCell(map, anchor, crateDef, cells, allowRoofed: true, out IntVec3 fallbackCell))
                cells.Add(fallbackCell);
        }

        if (cells.Count == 0 && anchor.InBounds(map))
            cells.Add(anchor);

        return cells;
    }

    private static bool TryFindSingleDropCell(
        Map map,
        IntVec3 anchor,
        ThingDef crateDef,
        List<IntVec3> existing,
        bool allowRoofed,
        out IntVec3 result)
    {
        return CellFinder.TryFindRandomCellNear(
            anchor,
            map,
            10,
            cell =>
                cell.InBounds(map) &&
                !cell.Fogged(map) &&
                cell.Standable(map) &&
                !existing.Contains(cell) &&
                cell.GetFirstBuilding(map) == null &&
                GenConstruct.CanBuildOnTerrain(crateDef, cell, map, Rot4.North) &&
                (allowRoofed
                    ? !cell.Roofed(map) || !cell.GetRoof(map).isThickRoof
                    : !cell.Roofed(map)),
            out result);
    }

    private void TriggerCommissariatInspection()
    {
        Map map = ResolveHomeMap();
        if (map == null)
            return;

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (resolvedKingdom?.HostileTo(Faction.OfPlayer) == true)
        {
            TriggerHostileRaid(map, resolvedKingdom);
            return;
        }

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f))
            entry = map.Center;

        District entryDistrict = entry.InBounds(map) && map.regionGrid != null ? entry.GetDistrict(map) : null;
        PawnKindDef kind = QuestNode_Deserter.ResolveSearcherPawnKind();
        int count = Mathf.Clamp(searcherCount, QuestNode_GhostParcel.MinSearcherCount, QuestNode_GhostParcel.MaxSearcherCount);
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

            var request = new PawnGenerationRequest(kind, faction: resolvedKingdom, tile: map.Tile,
                forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult);
            Pawn searcher = PawnGenerator.GeneratePawn(request);
            GenSpawn.Spawn(searcher, spawnCell, map);
            searchers.Add(searcher);
        }

        if (searchers.Count == 0)
            return;

        int duration = searchDurationTicks > 0 ? searchDurationTicks : QuestNode_GhostParcel.MinSearchDurationTicks;
        var lordJob = new LordJob_GhostParcelSearch(resolvedKingdom, searchers[0], quest, duration);
        LordMaker.MakeNewLord(resolvedKingdom, lordJob, map, searchers);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_GhostParcelSearchersLetterLabel".Translate(),
            "LastAutumn_GhostParcelSearchersLetterText".Translate(),
            LetterDefOf.ThreatSmall,
            new LookTargets(searchers),
            relatedFaction: resolvedKingdom,
            quest: quest);
    }

    private void TriggerHostileRaid(Map map, Faction raidFaction)
    {
        float points = raidPoints > 0f ? raidPoints : StorytellerUtility.DefaultThreatPointsNow(map);
        float minPoints = raidFaction?.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 100f;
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
            customLetterLabel = "LastAutumn_GhostParcelRaidLetterLabel".Translate(factionName),
            customLetterText = "LastAutumn_GhostParcelRaidLetterText".Translate(factionName)
        };

        IncidentDefOf.RaidEnemy?.Worker?.TryExecute(parms);
    }

    private void TriggerRebelCourier()
    {
        Map map = ResolveHomeMap();
        PawnKindDef courierKind = QuestNode_GhostParcel.ResolveCourierPawnKind();
        if (map == null || courierKind == null)
        {
            ResolveQuest(GhostParcelOutcome.Incomplete, null);
            return;
        }

        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f) &&
            !CellFinder.TryFindRandomEdgeCellWith(
                cell => cell.Standable(map) && !cell.Fogged(map), map, CellFinder.EdgeRoadChance_Neutral, out entry))
        {
            entry = map.Center;
        }

        var request = new PawnGenerationRequest(
            courierKind,
            faction: resolvedRebels,
            tile: map.Tile,
            forceGenerateNewPawn: true,
            developmentalStages: DevelopmentalStage.Adult);
        courier = PawnGenerator.GeneratePawn(request);
        GenSpawn.Spawn(courier, entry, map);

        if (!RCellFinder.TryFindRandomSpotJustOutsideColony(courier, out IntVec3 meetingSpot))
            meetingSpot = entry;

        var lordJob = new LordJob_GhostParcelCourier(resolvedRebels, courier, meetingSpot, quest);
        LordMaker.MakeNewLord(resolvedRebels, lordJob, map, new List<Pawn> { courier });

        string courierName = courier.Name?.ToStringShort ?? courier.LabelShort ?? "";
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_GhostParcelCourierLetterLabel".Translate(),
            "LastAutumn_GhostParcelCourierLetterText".Translate(courierName),
            LetterDefOf.NeutralEvent,
            new LookTargets(courier),
            relatedFaction: resolvedRebels,
            quest: quest);
    }

    internal bool IsTrackedCrate(Building_RatkinArmsCrate crate)
    {
        if (crate == null || crate.Destroyed)
            return false;

        return crates.Contains(crate) || (quest != null && crate.LinkedQuestId == quest.id);
    }

    internal List<Building_RatkinArmsCrate> CollectQuestCratesOnMap(Map map)
    {
        var result = new List<Building_RatkinArmsCrate>(QuestNode_GhostParcel.CrateCount);
        if (map == null)
            return result;

        for (int i = 0; i < crates.Count; i++)
        {
            Building_RatkinArmsCrate crate = crates[i];
            if (crate != null && !crate.Destroyed && !result.Contains(crate))
                result.Add(crate);
        }

        if (quest != null && map.listerThings != null)
        {
            ThingDef buildingDef = LastAutumnDefs.LastAutumn_RatkinArmsCrate;
            if (buildingDef != null)
            {
                List<Thing> buildings = map.listerThings.ThingsOfDef(buildingDef);
                for (int i = 0; i < buildings.Count; i++)
                {
                    if (buildings[i] is Building_RatkinArmsCrate crate && !crate.Destroyed &&
                        crate.LinkedQuestId == quest.id && !result.Contains(crate))
                    {
                        result.Add(crate);
                    }
                }
            }

            ThingDef minifiedDef = LastAutumnDefs.LastAutumn_MinifiedRatkinArmsCrate;
            if (minifiedDef != null)
            {
                List<Thing> minifieds = map.listerThings.ThingsOfDef(minifiedDef);
                for (int i = 0; i < minifieds.Count; i++)
                {
                    if (minifieds[i] is MinifiedThing minified &&
                        minified.InnerThing is Building_RatkinArmsCrate crate && !crate.Destroyed &&
                        crate.LinkedQuestId == quest.id && !result.Contains(crate))
                    {
                        result.Add(crate);
                    }
                }
            }
        }

        return result;
    }

    internal static bool TryGetWorldThingOnMap(
        Building_RatkinArmsCrate crate,
        Map map,
        out Thing worldThing,
        out IntVec3 position)
    {
        worldThing = null;
        position = IntVec3.Invalid;
        if (crate == null || crate.Destroyed || map == null)
            return false;

        if (crate.Spawned && crate.Map == map)
        {
            worldThing = crate;
            position = crate.Position;
            return true;
        }

        if (crate.ParentHolder is MinifiedThing minified && !minified.Destroyed && minified.Spawned && minified.Map == map)
        {
            worldThing = minified;
            position = minified.Position;
            return true;
        }

        return false;
    }

    internal void GatherHandoverCrates(
        Map map,
        out List<Thing> worldThingsToRemove,
        out int intactCount,
        out int openedCount)
    {
        worldThingsToRemove = new List<Thing>();
        intactCount = 0;
        openedCount = 0;
        if (map == null)
            return;

        var accounted = new HashSet<Building_RatkinArmsCrate>();
        List<Building_RatkinArmsCrate> candidates = CollectQuestCratesOnMap(map);

        for (int i = 0; i < candidates.Count; i++)
        {
            Building_RatkinArmsCrate crate = candidates[i];
            if (crate == null || crate.Destroyed || accounted.Contains(crate))
                continue;

            if (TryGetWorldThingOnMap(crate, map, out Thing worldThing, out IntVec3 pos) && !pos.Fogged(map))
            {
                accounted.Add(crate);
                worldThingsToRemove.Add(worldThing);
                if (crate.IsOpened)
                    openedCount++;
                else
                    intactCount++;
                continue;
            }

            // Also count minified crates currently carried or held in inventory by player pawns on this map.
            if (crate.ParentHolder is MinifiedThing minified && !minified.Destroyed &&
                TryFindPlayerHolderOnMap(minified, map, out Thing heldThing))
            {
                accounted.Add(crate);
                worldThingsToRemove.Add(heldThing);
                if (crate.IsOpened)
                    openedCount++;
                else
                    intactCount++;
            }
        }
    }

    private static bool TryFindPlayerHolderOnMap(MinifiedThing minified, Map map, out Thing heldThing)
    {
        heldThing = null;
        if (minified.ParentHolder is Pawn_CarryTracker carry &&
            carry.pawn?.Spawned == true && carry.pawn.Map == map && carry.pawn.Faction == Faction.OfPlayer)
        {
            heldThing = minified;
            return true;
        }

        if (minified.ParentHolder is Pawn_InventoryTracker inv &&
            inv.pawn?.Spawned == true && inv.pawn.Map == map && inv.pawn.Faction == Faction.OfPlayer)
        {
            heldThing = minified;
            return true;
        }

        return false;
    }

    internal void ResolveQuest(GhostParcelOutcome resolvedOutcome, Pawn lookTargetPawn)
    {
        if (resolved)
            return;

        resolved = true;
        outcome = resolvedOutcome;

        if (resolvedOutcome == GhostParcelOutcome.Incomplete)
            ApplyFailureGoodwillPenaltyOnce(lookTargetPawn);

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyGhostParcelCompleted(quest, resolvedOutcome);

        string msgKey = resolvedOutcome switch
        {
            GhostParcelOutcome.Intact => "LastAutumn_GhostParcelResolvedIntact",
            GhostParcelOutcome.Opened => "LastAutumn_GhostParcelResolvedOpened",
            _ => "LastAutumn_GhostParcelResolvedIncomplete"
        };
        MessageTypeDef msgType = resolvedOutcome == GhostParcelOutcome.Incomplete
            ? MessageTypeDefOf.NegativeEvent
            : MessageTypeDefOf.PositiveEvent;
        LookTargets look = lookTargetPawn?.Spawned == true ? new LookTargets(lookTargetPawn) : LookTargets.Invalid;
        Messages.Message(msgKey.Translate(), look, msgType);

        if (quest?.State == QuestState.Ongoing)
        {
            QuestEndOutcome endOutcome = resolvedOutcome == GhostParcelOutcome.Incomplete
                ? QuestEndOutcome.Fail
                : QuestEndOutcome.Success;
            quest.End(endOutcome, sendLetter: false);
        }

        Disable();
    }

    private void ApplyFailureGoodwillPenaltyOnce(Pawn lookTargetPawn = null)
    {
        if (failGoodwillPenaltyApplied)
            return;

        failGoodwillPenaltyApplied = true;
        HistoryEventDef reason = LastAutumnDefs.LastAutumn_GhostParcelFailed
            ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_GhostParcelFailed");
        GlobalTargetInfo? look = lookTargetPawn?.Spawned == true
            ? (GlobalTargetInfo?)new GlobalTargetInfo(lookTargetPawn)
            : null;
        LastAutumnCampaign.TryAffectRebelGoodwill(
            -QuestNode_GhostParcel.FailGoodwillPenalty,
            reason,
            look,
            rebels);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (quest != null && quest.State == QuestState.EndedFailed)
            ApplyFailureGoodwillPenaltyOnce(courier);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_Values.Look(ref raidPoints, "raidPoints");
        Scribe_Values.Look(ref searcherCount, "searcherCount", QuestNode_GhostParcel.MinSearcherCount);
        Scribe_Values.Look(ref searchDurationTicks, "searchDurationTicks", QuestNode_GhostParcel.MinSearchDurationTicks);
        Scribe_Collections.Look(ref crates, "crates", LookMode.Reference);
        Scribe_Values.Look(ref cratesDropped, "cratesDropped");
        Scribe_Values.Look(ref dropTick, "dropTick", -1);
        Scribe_Values.Look(ref searchersTriggered, "searchersTriggered");
        Scribe_Values.Look(ref courierTriggered, "courierTriggered");
        Scribe_References.Look(ref courier, "courier");
        Scribe_Values.Look(ref resolved, "resolved");
        Scribe_Values.Look(ref failGoodwillPenaltyApplied, "failGoodwillPenaltyApplied");
        Scribe_Values.Look(ref outcome, "outcome", GhostParcelOutcome.None);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            crates ??= new List<Building_RatkinArmsCrate>();
    }
}

public sealed class LordJob_GhostParcelSearch : LordJob, ISearchVisionProvider
{
    internal const int BribeCost = 1000;
    internal const float SpotRadius = 12f;
    internal const string LeaveMemo = "LastAutumn_GhostParcelSearchLeave";

    private Faction faction;
    private Pawn speaker;
    private Quest quest;
    private int searchDurationTicks = QuestNode_GhostParcel.MinSearchDurationTicks;
    private bool bribed;
    private List<Building_RatkinArmsCrate> spottedCrates = new();
    private int confiscatedCount;

    public LordJob_GhostParcelSearch()
    {
    }

    public LordJob_GhostParcelSearch(Faction faction, Pawn speaker, Quest quest, int searchDurationTicks)
    {
        this.faction = faction;
        this.speaker = speaker;
        this.quest = quest;
        this.searchDurationTicks = searchDurationTicks > 0 ? searchDurationTicks : QuestNode_GhostParcel.MinSearchDurationTicks;
    }

    internal QuestPart_GhostParcel QuestPart => quest?.GetFirstPartOfType<QuestPart_GhostParcel>();
    internal bool Bribed => bribed;
    internal bool AnyCrateSpotted => spottedCrates.Count > 0;
    internal IReadOnlyList<Building_RatkinArmsCrate> SpottedCrates => spottedCrates;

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
        var searchToil = new LordToil_SearchForContraband();
        graph.StartingToil = searchToil;

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
        graph.AddToil(exitToil);

        var assaultToil = new LordToil_AssaultColony(attackDownedIfStarving: false);
        graph.AddToil(assaultToil);

        var leave = new Transition(searchToil, exitToil);
        leave.AddTrigger(new Trigger_Memo(LeaveMemo));
        leave.AddPostAction(new TransitionAction_WakeAll());
        leave.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(leave);

        var timeout = new Transition(searchToil, exitToil);
        timeout.AddTrigger(new Trigger_TicksPassed(searchDurationTicks > 0
            ? searchDurationTicks
            : QuestNode_GhostParcel.MinSearchDurationTicks));
        timeout.AddPreAction(new TransitionAction_Custom(NotifySearchTimedOut));
        timeout.AddPostAction(new TransitionAction_WakeAll());
        timeout.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(timeout);

        var dangerousTemp = new Transition(searchToil, exitToil);
        dangerousTemp.AddTrigger(new Trigger_PawnExperiencingDangerousTemperatures());
        dangerousTemp.AddPostAction(new TransitionAction_WakeAll());
        dangerousTemp.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(dangerousTemp);

        var anomalousWeather = new Transition(searchToil, exitToil);
        anomalousWeather.AddTrigger(new Trigger_PawnExperiencingAnomalousWeather());
        anomalousWeather.AddPostAction(new TransitionAction_WakeAll());
        anomalousWeather.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(anomalousWeather);

        var becameHostile = new Transition(searchToil, assaultToil);
        becameHostile.AddSource(exitToil);
        becameHostile.AddTrigger(new Trigger_BecamePlayerEnemy());
        becameHostile.AddPostAction(new TransitionAction_WakeAll());
        becameHostile.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(becameHostile);

        return graph;
    }

    internal bool IsTrackedCrate(Building_RatkinArmsCrate crate)
    {
        if (crate == null || crate.Destroyed)
            return false;

        QuestPart_GhostParcel part = QuestPart;
        if (part != null)
            return part.IsTrackedCrate(crate);

        return quest != null && crate.LinkedQuestId == quest.id;
    }

    internal bool IsCarryingTrackedCrate(Pawn pawn)
    {
        Building_RatkinArmsCrate carried = Building_RatkinArmsCrate.Unwrap(pawn?.carryTracker?.CarriedThing);
        return carried != null && IsTrackedCrate(carried);
    }

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (bribed || lord?.CurLordToil is not LordToil_SearchForContraband)
            return;

        SearchVisionOverlayUtility.CollectLordPawns(lord, map, SpotRadius, results);
    }

    internal bool TrySpotNewCrates()
    {
        if (bribed || lord?.ownedPawns == null || Map == null)
            return false;

        QuestPart_GhostParcel part = QuestPart;
        List<Building_RatkinArmsCrate> candidates = part != null
            ? part.CollectQuestCratesOnMap(Map)
            : new List<Building_RatkinArmsCrate>();
        if (candidates.Count == 0)
            return false;

        bool spottedAnyNew = false;
        for (int c = 0; c < candidates.Count; c++)
        {
            Building_RatkinArmsCrate crate = candidates[c];
            if (crate == null || crate.Destroyed || spottedCrates.Contains(crate))
                continue;

            if (!QuestPart_GhostParcel.TryGetWorldThingOnMap(crate, Map, out Thing worldThing, out IntVec3 pos) ||
                pos.Fogged(Map))
            {
                continue;
            }

            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn searcher = lord.ownedPawns[i];
                if (SearchVisionOverlayUtility.CanPawnSeeCell(searcher, Map, pos, SpotRadius))
                {
                    spottedCrates.Add(crate);
                    spottedAnyNew = true;

                    string spotterName = searcher.Name?.ToStringShort ?? searcher.LabelShort ?? "";
                    Messages.Message(
                        "LastAutumn_GhostParcelCrateSpotted".Translate(spotterName),
                        new LookTargets(searcher, worldThing),
                        MessageTypeDefOf.ThreatSmall);
                    break;
                }
            }
        }

        if (spottedAnyNew)
        {
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn searcher = lord.ownedPawns[i];
                if (searcher == null || !searcher.Spawned || searcher.Downed || searcher.Dead ||
                    IsCarryingTrackedCrate(searcher) ||
                    searcher.CurJobDef == LastAutumnDefs.LastAutumn_ConfiscateContrabandCrate)
                {
                    continue;
                }

                searcher.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        return spottedAnyNew;
    }

    private void NotifySearchTimedOut()
    {
        if (confiscatedCount > 0 || spottedCrates.Count > 0)
            Messages.Message("LastAutumn_GhostParcelSearchersLeavingAfterFind".Translate(), MessageTypeDefOf.NegativeEvent);
        else
            Messages.Message("LastAutumn_GhostParcelSearchersLeavingClean".Translate(), MessageTypeDefOf.PositiveEvent);
    }

    internal bool CanTalkTo(Pawn target) =>
        target != null && target == Speaker && target.Spawned && !target.Downed && !target.InMentalState &&
        !bribed && !AnyCrateSpotted && (faction == null || !faction.HostileTo(Faction.OfPlayer)) &&
        lord?.CurLordToil is LordToil_SearchForContraband;

    internal void OpenDialogue(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (activeSpeaker == null)
            return;

        string speakerName = activeSpeaker.Name?.ToStringShort ?? activeSpeaker.LabelShort ?? "";
        var node = new DiaNode("LastAutumn_GhostParcelSearcherDialogue".Translate(speakerName));
        var bribeOption = new DiaOption("LastAutumn_DeserterSearcherBribe".Translate(BribeCost))
        {
            action = () => TryPayBribe(colonist),
            resolveTree = true
        };
        if (!LordJob_DeserterSearch.TryFindBribeSilver(colonist, out _))
            bribeOption.Disable("LastAutumn_DeserterSearcherInsufficientSilver".Translate());
        node.options.Add(bribeOption);
        node.options.Add(new DiaOption("LastAutumn_DeserterSearcherCancel".Translate())
        {
            resolveTree = true
        });
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_GhostParcelSearchersLetterLabel".Translate())
        {
            closeOnCancel = true
        });
    }

    internal bool TryPayBribe(Pawn colonist)
    {
        Pawn activeSpeaker = Speaker;
        if (!LordJob_DeserterSearch.CanTalk(colonist) || !CanTalkTo(activeSpeaker) || colonist.Map != Map)
            return false;

        if (!LordJob_DeserterSearch.TryFindBribeSilver(colonist, out List<Thing> silver))
        {
            Messages.Message("LastAutumn_DeserterSearcherInsufficientSilver".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }

        OrbitalQuestDelivery.TransferCargo(silver, BribeCost);
        bribed = true;
        Messages.Message("LastAutumn_DeserterSearcherBribed".Translate(), activeSpeaker, MessageTypeDefOf.PositiveEvent);
        lord?.ReceiveMemo(LeaveMemo);
        return true;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        if (condition == PawnLostCondition.ExitedMap && p?.carryTracker?.CarriedThing is Thing carried)
        {
            Building_RatkinArmsCrate crate = Building_RatkinArmsCrate.Unwrap(carried);
            if (crate != null && IsTrackedCrate(crate))
            {
                confiscatedCount++;
                p.carryTracker.DestroyCarriedThing();
                Messages.Message("LastAutumn_GhostParcelCrateConfiscated".Translate(), MessageTypeDefOf.NegativeEvent);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref speaker, "speaker");
        Scribe_References.Look(ref quest, "quest");
        Scribe_Values.Look(ref searchDurationTicks, "searchDurationTicks", QuestNode_GhostParcel.MinSearchDurationTicks);
        Scribe_Values.Look(ref bribed, "bribed");
        Scribe_Collections.Look(ref spottedCrates, "spottedCrates", LookMode.Reference);
        Scribe_Values.Look(ref confiscatedCount, "confiscatedCount");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            spottedCrates ??= new List<Building_RatkinArmsCrate>();
            spottedCrates.RemoveAll(c => c == null);
        }
    }
}

public sealed class LordToil_SearchForContraband : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_SearchForContraband
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_SearchForContraband")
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

        if (lord.LordJob is LordJob_GhostParcelSearch search)
            search.TrySpotNewCrates();
    }
}

public sealed class JobGiver_ConfiscateContraband : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null || pawn.GetLord()?.LordJob is not LordJob_GhostParcelSearch search || search.Bribed)
            return null;

        if (search.IsCarryingTrackedCrate(pawn))
        {
            if (RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exitSpot))
            {
                Job exitJob = JobMaker.MakeJob(JobDefOf.Goto, exitSpot);
                exitJob.exitMapOnArrival = true;
                exitJob.locomotionUrgency = LocomotionUrgency.Jog;
                return exitJob;
            }
            return null;
        }

        IReadOnlyList<Building_RatkinArmsCrate> spotted = search.SpottedCrates;
        if (spotted == null || spotted.Count == 0)
            return null;

        Thing bestTarget = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < spotted.Count; i++)
        {
            Building_RatkinArmsCrate crate = spotted[i];
            if (!QuestPart_GhostParcel.TryGetWorldThingOnMap(crate, map, out Thing worldThing, out IntVec3 pos))
                continue;

            if (!pawn.CanReserveAndReach(worldThing, PathEndMode.Touch, Danger.Deadly))
                continue;

            float distSq = pawn.Position.DistanceToSquared(pos);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestTarget = worldThing;
            }
        }

        if (bestTarget == null)
            return null;

        JobDef confiscateDef = LastAutumnDefs.LastAutumn_ConfiscateContrabandCrate
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_ConfiscateContrabandCrate");
        if (confiscateDef == null)
            return null;

        Job job = JobMaker.MakeJob(confiscateDef, bestTarget);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        return job;
    }
}

public sealed class JobDriver_ConfiscateContrabandCrate : JobDriver
{
    private const int PackBuildingTicks = 90;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() =>
            pawn.GetLord()?.LordJob is not LordJob_GhostParcelSearch search ||
            search.Bribed ||
            Building_RatkinArmsCrate.Unwrap(job.targetA.Thing) == null);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        if (job.targetA.Thing is Building_RatkinArmsCrate)
        {
            Toil packWait = Toils_General.Wait(PackBuildingTicks, TargetIndex.A);
            packWait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            packWait.WithProgressBarToilDelay(TargetIndex.A);
            yield return packWait;
        }

        yield return Toils_General.Do(() =>
        {
            Thing target = job.targetA.Thing;
            if (target == null || !target.Spawned)
                return;

            if (pawn.carryTracker.CarriedThing != null)
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);

            if (target is Building_RatkinArmsCrate building)
            {
                MinifiedThing toCarry = building.Uninstall();
                if (toCarry != null && toCarry.Spawned)
                    pawn.carryTracker.TryStartCarry(toCarry, 1);
            }
            else if (target is MinifiedThing minified && minified.InnerThing is Building_RatkinArmsCrate)
            {
                pawn.carryTracker.TryStartCarry(minified, 1);
            }
        });
    }
}

public sealed class FloatMenuOptionProvider_TalkToGhostParcelSearcher : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_GhostParcelSearch search || !search.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_DeserterSearcherTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_DeserterSearch.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToGhostParcelSearcher
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToGhostParcelSearcher");
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToGhostParcelSearcher : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_DeserterSearch.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_GhostParcelSearch search || !search.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_GhostParcelSearch search && search.CanTalkTo(target))
                search.OpenDialogue(pawn);
        });
    }
}

public sealed class LordJob_GhostParcelCourier : LordJob_VisitColony
{
    private const string LeaveMemo = "LastAutumn_GhostParcelCourierLeave";
    private const int CourierStayTicks = GenDate.TicksPerDay;

    private Pawn courier;
    private Quest quest;
    private bool resolved;

    public LordJob_GhostParcelCourier()
    {
    }

    public LordJob_GhostParcelCourier(Faction faction, Pawn courier, IntVec3 meetingSpot, Quest quest)
        : base(faction, meetingSpot, CourierStayTicks)
    {
        this.courier = courier;
        this.quest = quest;
    }

    private QuestPart_GhostParcel QuestPart => quest?.GetFirstPartOfType<QuestPart_GhostParcel>();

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

    internal bool CanTalkTo(Pawn target) =>
        !resolved &&
        target != null &&
        target == courier &&
        target.Spawned &&
        !target.Downed &&
        !target.Dead &&
        !target.InMentalState &&
        (lord?.CurLordToil == lord?.Graph?.StartingToil || lord?.CurLordToil is LordToil_DefendPoint);

    internal void OpenDialogue(Pawn colonist)
    {
        if (!CanTalkTo(courier) || Map == null)
            return;

        QuestPart_GhostParcel part = QuestPart;
        if (part == null)
            return;

        part.GatherHandoverCrates(Map, out List<Thing> worldThings, out int intactCount, out int openedCount);
        int totalFound = intactCount + openedCount;
        string courierName = courier.Name?.ToStringShort ?? courier.LabelShort ?? "";

        TaggedString body;
        if (totalFound >= QuestNode_GhostParcel.CrateCount && openedCount == 0)
        {
            body = "LastAutumn_GhostParcelCourierDialogueIntact".Translate(courierName, totalFound, QuestNode_GhostParcel.CrateCount);
        }
        else if (totalFound >= QuestNode_GhostParcel.CrateCount && openedCount > 0)
        {
            body = "LastAutumn_GhostParcelCourierDialogueOpened".Translate(courierName, totalFound, QuestNode_GhostParcel.CrateCount, openedCount);
        }
        else if (totalFound > 0)
        {
            body = "LastAutumn_GhostParcelCourierDialoguePartial".Translate(courierName, totalFound, QuestNode_GhostParcel.CrateCount);
        }
        else
        {
            body = "LastAutumn_GhostParcelCourierDialogueNone".Translate(courierName, QuestNode_GhostParcel.CrateCount);
        }

        var node = new DiaNode(body);

        TaggedString deliverLabel = totalFound > 0
            ? "LastAutumn_GhostParcelCourierDeliver".Translate(totalFound, QuestNode_GhostParcel.CrateCount)
            : "LastAutumn_GhostParcelCourierReportLost".Translate();
        node.options.Add(new DiaOption(deliverLabel)
        {
            action = () => ExecuteHandover(colonist),
            resolveTree = true
        });
        node.options.Add(new DiaOption("LastAutumn_GhostParcelCourierWait".Translate())
        {
            resolveTree = true
        });

        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_GhostParcelCourierDialogueTitle".Translate())
        {
            closeOnCancel = true
        });
    }

    private void ExecuteHandover(Pawn colonist)
    {
        if (resolved || !CanTalkTo(courier) || Map == null)
            return;

        QuestPart_GhostParcel part = QuestPart;
        if (part == null)
            return;

        part.GatherHandoverCrates(Map, out List<Thing> worldThings, out int intactCount, out int openedCount);
        int totalFound = intactCount + openedCount;

        for (int i = 0; i < worldThings.Count; i++)
        {
            Thing thing = worldThings[i];
            if (thing != null && !thing.Destroyed)
                thing.Destroy(DestroyMode.Vanish);
        }

        GhostParcelOutcome outcome;
        if (totalFound >= QuestNode_GhostParcel.CrateCount && openedCount == 0)
            outcome = GhostParcelOutcome.Intact;
        else if (totalFound >= QuestNode_GhostParcel.CrateCount && openedCount > 0)
            outcome = GhostParcelOutcome.Opened;
        else
            outcome = GhostParcelOutcome.Incomplete;

        resolved = true;
        part.ResolveQuest(outcome, courier);
        lord?.ReceiveMemo(LeaveMemo);
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        if (p == courier && !resolved &&
            (condition == PawnLostCondition.ExitedMap ||
             condition == PawnLostCondition.Vanished ||
             condition == PawnLostCondition.Killed ||
             condition == PawnLostCondition.MadePrisoner ||
             p.Dead))
        {
            resolved = true;
            QuestPart?.ResolveQuest(GhostParcelOutcome.Incomplete, courier);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref courier, "courier");
        Scribe_References.Look(ref quest, "quest");
        Scribe_Values.Look(ref resolved, "resolved");
    }
}

public sealed class FloatMenuOptionProvider_TalkToGhostParcelCourier : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_GhostParcelCourier visit || !visit.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_GhostParcelCourierTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_DeserterSearch.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToGhostParcelCourier
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToGhostParcelCourier");
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToGhostParcelCourier : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_DeserterSearch.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_GhostParcelCourier visit || !visit.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_GhostParcelCourier visit && visit.CanTalkTo(target))
                visit.OpenDialogue(pawn);
        });
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class GhostParcelPatches
{
    static GhostParcelPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(GhostParcelPatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttack(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_GhostParcelSearch)
            __result = true;
    }
}
