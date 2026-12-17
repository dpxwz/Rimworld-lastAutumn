using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public enum StationOfficerTaskMode
{
    None = 0,
    VerifyRadio = 1,
    UnlockBlueprintCrate = 2
}

public sealed class QuestNode_SwitchThePrince : QuestNode
{
    internal const int RosterDeliveredGoodwillReward = 20;
    internal const int RosterMissingGoodwillPenalty = 10;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_TransferStationSite != null &&
        LastAutumnDefs.LastAutumn_TransferStation != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        slate.Set("resolvedQuestName", "LastAutumn_SwitchThePrinceName".Translate().RawText);
        slate.Set("resolvedQuestDescription", QuestPart_SwitchThePrince.Describe(
            LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler).RawText);

        var part = QuestGen.quest.AddPart<QuestPart_SwitchThePrince>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        part.kingdom = kingdom;
        part.rebels = rebels;
    }
}

public sealed class QuestPart_SwitchThePrince : QuestPartActivable
{
    internal string siteTag;
    internal Faction kingdom;
    internal Faction rebels;
    internal Site_TransferStation site;

    private bool rosterSettled;

    internal static TaggedString Describe(ThingDef blueprintDef) =>
        "LastAutumn_SwitchThePrinceDescription".Translate(Faction.OfPlayer.Name, blueprintDef.label);

    internal void RefreshDescription()
    {
        ThingDef legacyDef = site?.Map?.GetComponent<MapComponent_TransferStation>()?.LegacyBlueprintDef;
        quest.description = Describe(legacyDef ?? LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler);
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site?.Spawned == true)
                yield return site;
        }
    }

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

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TrySpawnSite();
    }

    public override void QuestPartTick()
    {
        if (site == null && (Find.TickManager.TicksGame - EnableTick) % GenDate.TicksPerHour == 0)
            TrySpawnSite();
    }

    private void TrySpawnSite()
    {
        if (site != null)
            return;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 2, 10,
                selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                    Find.WorldReachability.CanReach(home.Tile, t)))
        {
            return;
        }

        site = (Site_TransferStation)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_TransferStation,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_TransferStationSite);
        site.doorsAlwaysOpenForPlayerPawns = true;
        site.linkedQuest = quest;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
        Disable();
    }

    internal void NotifyBlueprintAcquired()
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: true);
    }

    internal void NotifyAllColonistsKidnapped()
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        if (quest?.State == QuestState.Ongoing)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_SwitchThePrinceAllKidnappedLabel".Translate(),
                "LastAutumn_SwitchThePrinceAllKidnappedText".Translate(),
                LetterDefOf.NegativeEvent,
                site != null ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: kingdom,
                quest: quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }
    }

    internal void NotifyBlueprintDestroyed(ThingDef blueprintDef)
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        if (quest?.State == QuestState.Ongoing)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_SwitchThePrinceBlueprintLostLabel".Translate(),
                "LastAutumn_SwitchThePrinceBlueprintLostText".Translate(blueprintDef.label),
                LetterDefOf.NegativeEvent,
                site != null ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: kingdom,
                quest: quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }
    }

    internal void HandleFlightDeparture(TravellingTransporters flight, ActiveTransporterInfo contents)
    {
        if (!rosterSettled && MapComponent_TransferStation.TryConsumeRosterFromFlight(contents))
            SettleRosterOutcome(delivered: true, new GlobalTargetInfo(flight));
    }

    internal void HandleStationMapExited(MapComponent_TransferStation comp, bool siteClosing)
    {
        if (rosterSettled || comp == null)
            return;

        if (comp.TryConsumeExtractedRoster(out GlobalTargetInfo? lookTarget))
        {
            SettleRosterOutcome(delivered: true, lookTarget);
            return;
        }

        if (siteClosing)
            SettleRosterOutcome(delivered: false, comp.FindExitedCaravanTarget());
    }

    private void SettleRosterOutcome(bool delivered, GlobalTargetInfo? lookTarget)
    {
        if (rosterSettled)
            return;

        rosterSettled = true;
        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        int goodwillDelta = delivered
            ? QuestNode_SwitchThePrince.RosterDeliveredGoodwillReward
            : -QuestNode_SwitchThePrince.RosterMissingGoodwillPenalty;
        HistoryEventDef reason = delivered
            ? (LastAutumnDefs.LastAutumn_SwitchThePrinceRosterDelivered
                ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_SwitchThePrinceRosterDelivered"))
            : (LastAutumnDefs.LastAutumn_SwitchThePrinceRosterMissing
                ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_SwitchThePrinceRosterMissing"));

        LastAutumnCampaign.TryAffectRebelGoodwill(goodwillDelta, reason, lookTarget, resolvedRebels);

        string label = (delivered
            ? "LastAutumn_SwitchThePrinceRosterDeliveredLabel".Translate()
            : "LastAutumn_SwitchThePrinceRosterMissingLabel".Translate()).RawText;
        string text = (delivered
            ? "LastAutumn_SwitchThePrinceRosterDeliveredText".Translate(QuestNode_SwitchThePrince.RosterDeliveredGoodwillReward)
            : "LastAutumn_SwitchThePrinceRosterMissingText".Translate(QuestNode_SwitchThePrince.RosterMissingGoodwillPenalty)).RawText;
        LookTargets letterLook = lookTarget.HasValue && lookTarget.Value.IsValid
            ? new LookTargets(lookTarget.Value)
            : LookTargets.Invalid;

        Find.LetterStack?.ReceiveLetter(
            label,
            text,
            delivered ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent,
            letterLook,
            relatedFaction: resolvedRebels,
            quest: quest);
        Find.WindowStack?.Add(new Dialog_MessageBox(text, "OK".Translate(), title: label));
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (site == null)
            return;

        site.questEndedAwaitingExit = true;
        // Keep the site open while the player is still on the map; Site_TransferStation closes it after they leave.
        if (!site.HasMap)
            QuestPart_DestroyWorldObject.TryRemove(site);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref siteTag, "siteTag");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_References.Look(ref site, "site");
        Scribe_Values.Look(ref rosterSettled, "rosterSettled");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && site != null)
            site.linkedQuest = quest;
    }
}

public sealed class Site_TransferStation : Site
{
    internal Quest linkedQuest;
    internal bool questEndedAwaitingExit;

    public override AcceptanceReport CanBeSettled => false;

    internal QuestPart_SwitchThePrince FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_SwitchThePrince part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_SwitchThePrince candidate) &&
                    candidate.site == this)
                {
                    linkedQuest = quests[i];
                    return candidate;
                }
            }
        }

        return null;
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

        // Passengers despawn before the launch animation hands them to TravellingTransporters.
        foreach (Thing thing in Map.listerThings.ThingsInGroup(ThingRequestGroup.ActiveTransporter))
        {
            if (thing is FlyShipLeaving { createWorldObject: true })
                return false;
        }

        Map.GetComponent<MapComponent_TransferStation>()?.CheckAllPlayerColonistsGone();

        QuestPart_SwitchThePrince questPart = FindQuestPart();
        bool ended = questEndedAwaitingExit ||
                     questPart == null ||
                     questPart.quest == null ||
                     questPart.quest.State != QuestState.Ongoing;

        alsoRemoveWorldObject = ended;
        return true;
    }

    public override void Notify_MyMapRemoved(Map map)
    {
        base.Notify_MyMapRemoved(map);
        MapComponent_TransferStation comp = map?.GetComponent<MapComponent_TransferStation>();
        QuestPart_SwitchThePrince questPart = FindQuestPart();
        bool siteClosing = questEndedAwaitingExit ||
                           questPart == null ||
                           questPart.quest == null ||
                           questPart.quest.State != QuestState.Ongoing;
        questPart?.HandleStationMapExited(comp, siteClosing);
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        MapComponent_TransferStation comp = HasMap ? Map.GetComponent<MapComponent_TransferStation>() : null;
        string extra = comp?.GetReinforcementInspectLine();
        if (extra.NullOrEmpty())
            return baseText;

        return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
        Scribe_Values.Look(ref questEndedAwaitingExit, "questEndedAwaitingExit", false);
    }
}

public sealed class MapComponent_TransferStation : MapComponent
{
    internal const float SpotRadius = 12f;
    internal const int IllegalActionWarnIntervalTicks = 60;
    internal const int IllegalActionGoodwillPenalty = 5;
    internal const int OpenCrateGoodwillPenalty = 30;
    internal const int ForgedOrderRejectedGoodwillPenalty = 20;
    internal const int ReinforcementIntervalTicks = 6 * GenDate.TicksPerHour;
    internal const int OfficerRadioVerifyDurationTicks = 90;

    private bool isTransferStationMap;
    private Faction kingdom;
    private Building_OutpostKingdomRadio outpostRadio;
    private Building_SupplyCrate blueprintCrate;
    private Thing stationBlueprint;
    private Building_SupplyCrate rosterCrate;
    private Thing stationRoster;
    private List<Building_SupplyCrate> supplyCrates = new();
    private List<Building_SupplyCrate> authorizedCrates = new();
    private List<Building_SupplyCrate> spottedOpenCrates = new();
    private List<Pawn> guards = new();
    private Pawn officer;
    private List<IntVec3> patrolPoints = new();

    private List<IntVec3> officePoints;
    private bool trespassWarningGiven;
    private int lastTrespassTick = -1000;
    private readonly Dictionary<int, int> trespassTicks = new();
    private readonly HashSet<int> seenTrespassers = new();

    private bool reroutingOrderConsumed;
    private StationOfficerTaskMode officerTaskMode;
    private int officerVerifyTicks;
    private bool supportCalled;
    private bool radioSupportBlocked;
    private bool combatStarted;
    private int lastIllegalActionWarnTick = -1000;
    private int nextReinforcementTick = -1;
    private bool reinforcementNoticeSent;
    private bool blueprintAcquired;
    private bool blueprintDestroyedHandled;
    private bool allKidnappedHandled;
    private bool anyColonistExitedSafely;
    private List<Pawn> kidnappedColonists = new();
    private List<Pawn> exitedPlayerPawns = new();

    private readonly Dictionary<int, int> recentBuildingAttackTicks = new();

    public MapComponent_TransferStation(Map map) : base(map)
    {
    }

    internal bool IsTransferStationMap => isTransferStationMap || map?.Parent is Site_TransferStation;
    internal Faction Kingdom => kingdom ??= LastAutumnCampaign.GetOrCreateKingdom();
    internal Building_OutpostKingdomRadio OutpostRadio => outpostRadio;
    internal Building_SupplyCrate BlueprintCrate => blueprintCrate;
    internal Building_SupplyCrate RosterCrate => rosterCrate;
    internal ThingDef LegacyBlueprintDef =>
        blueprintCrate?.HasDroppedLoot(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore) == true
            ? LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore
            : null;
    internal Pawn Officer => officer;
    private static PrefabDef StationPrefab => LastAutumnDefs.LastAutumn_TransferStationPrefab;
    private IntVec3 StationRoot => PrefabUtility.GetRoot(StationPrefab, map.Center, Rot4.North);

    internal IReadOnlyList<IntVec3> PatrolPointsFor(Pawn pawn)
    {
        if (pawn != officer)
            return patrolPoints;

        return officePoints ??= StationPrefab.GetModExtension<OutpostStations>().officePatrol
            .ConvertAll(cell => StationRoot + cell);
    }
    internal IReadOnlyList<Pawn> Guards => guards;
    internal bool IsRadioIntact => outpostRadio != null && outpostRadio.IsIntact;
    internal bool IsRadioHacked => outpostRadio != null && outpostRadio.IsIntact && outpostRadio.IsHacked;
    internal bool IsRadioFunctional => outpostRadio != null && outpostRadio.IsFunctional;
    internal bool IsKingdomHostile => Kingdom != null && Kingdom.HostileTo(Faction.OfPlayer);
    internal bool SupportCalled => supportCalled;
    internal bool RadioSupportBlocked => radioSupportBlocked;
    internal bool CombatStarted => combatStarted;
    internal bool ReroutingOrderConsumed => reroutingOrderConsumed;
    internal StationOfficerTaskMode OfficerTaskMode => officerTaskMode;

    internal void InitializeStation(
        Faction stationKingdom,
        Building_OutpostKingdomRadio radio,
        Building_SupplyCrate blueprintBox,
        Building_SupplyCrate rosterBox,
        List<Building_SupplyCrate> allCrates,
        List<Pawn> stationGuards,
        Pawn stationOfficer,
        List<IntVec3> waypoints)
    {
        isTransferStationMap = true;
        kingdom = stationKingdom;
        outpostRadio = radio;
        blueprintCrate = blueprintBox;
        rosterCrate = rosterBox;
        supplyCrates = allCrates != null ? new List<Building_SupplyCrate>(allCrates) : new List<Building_SupplyCrate>();
        authorizedCrates.Clear();
        spottedOpenCrates.Clear();
        guards = stationGuards != null ? new List<Pawn>(stationGuards) : new List<Pawn>();
        officer = stationOfficer;
        patrolPoints = waypoints != null ? new List<IntVec3>(waypoints) : new List<IntVec3>();
    }

    internal bool IsStationGuard(Pawn pawn) =>
        pawn != null && IsTransferStationMap && guards.Contains(pawn);

    internal bool IsAuthorizedCrate(Building_SupplyCrate crate) =>
        crate != null && authorizedCrates.Contains(crate);

    internal LordJob_TransferStationGuard FindGuardLordJob()
    {
        if (map?.lordManager?.lords == null)
            return null;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_TransferStationGuard job)
                return job;
        }

        return null;
    }

    internal Pawn ActiveOfficer
    {
        get
        {
            if (officer != null && officer.Spawned && !officer.Dead && !officer.Downed && !officer.InMentalState)
                return officer;
            return null;
        }
    }

    internal bool CanTalkToOfficer(Pawn target) =>
        IsTransferStationMap &&
        target != null &&
        target == ActiveOfficer &&
        !reroutingOrderConsumed &&
        !combatStarted &&
        !supportCalled &&
        !IsKingdomHostile &&
        target.GetLord()?.CurLordToil is LordToil_StationPatrol;

    internal static bool HasForgedReroutingOrder(Pawn pawn)
    {
        ThingDef orderDef = LastAutumnDefs.LastAutumn_ForgedReroutingOrder;
        if (pawn == null || orderDef == null)
            return false;

        if (pawn.inventory?.innerContainer != null &&
            pawn.inventory.innerContainer.TotalStackCountOfDef(orderDef) > 0)
        {
            return true;
        }

        return pawn.carryTracker?.CarriedThing?.def == orderDef;
    }

    private static bool TryConsumeForgedReroutingOrder(Pawn pawn)
    {
        ThingDef orderDef = LastAutumnDefs.LastAutumn_ForgedReroutingOrder;
        if (pawn == null || orderDef == null)
            return false;

        if (pawn.carryTracker?.CarriedThing is Thing carried && carried.def == orderDef)
        {
            Thing split = carried.SplitOff(1);
            split.Destroy();
            return true;
        }

        if (pawn.inventory?.innerContainer != null)
        {
            for (int i = 0; i < pawn.inventory.innerContainer.Count; i++)
            {
                Thing item = pawn.inventory.innerContainer[i];
                if (item.def == orderDef)
                {
                    Thing split = item.SplitOff(1);
                    split.Destroy();
                    return true;
                }
            }
        }

        return false;
    }

    internal bool TryPresentForgedReroutingOrder(Pawn colonist)
    {
        Pawn activeOfficer = ActiveOfficer;
        if (!CanTalkToOfficer(activeOfficer) || !LordJob_DeserterSearch.CanTalk(colonist) || colonist.Map != map)
            return false;

        if (!TryConsumeForgedReroutingOrder(colonist))
        {
            Messages.Message("LastAutumn_StationOfficerMissingOrder".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        reroutingOrderConsumed = true;
        string officerName = activeOfficer.Name?.ToStringShort ?? activeOfficer.LabelShort ?? "";

        if (IsRadioIntact)
        {
            officerTaskMode = StationOfficerTaskMode.VerifyRadio;
            officerVerifyTicks = 0;
            Messages.Message("LastAutumn_StationOfficerCheckingRadio".Translate(officerName),
                new LookTargets(activeOfficer, outpostRadio), MessageTypeDefOf.NeutralEvent);
        }
        else
        {
            officerTaskMode = StationOfficerTaskMode.UnlockBlueprintCrate;
            Messages.Message("LastAutumn_StationOfficerRadioBrokenGrant".Translate(officerName),
                new LookTargets(activeOfficer, blueprintCrate), MessageTypeDefOf.PositiveEvent);
        }

        activeOfficer.jobs?.EndCurrentJob(JobCondition.InterruptForced);
        return true;
    }

    internal void TickOfficerVerification(Pawn activeOfficer, int delta)
    {
        if (officerTaskMode != StationOfficerTaskMode.VerifyRadio || activeOfficer != officer)
            return;

        string officerName = activeOfficer.Name?.ToStringShort ?? activeOfficer.LabelShort ?? "";
        if (!IsRadioIntact)
        {
            officerTaskMode = StationOfficerTaskMode.UnlockBlueprintCrate;
            officerVerifyTicks = 0;
            Messages.Message("LastAutumn_StationOfficerRadioBrokenGrant".Translate(officerName),
                new LookTargets(activeOfficer, blueprintCrate), MessageTypeDefOf.PositiveEvent);
            activeOfficer.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            return;
        }

        officerVerifyTicks += delta;
        if (officerVerifyTicks < OfficerRadioVerifyDurationTicks)
            return;

        officerVerifyTicks = 0;
        if (IsRadioHacked)
        {
            officerTaskMode = StationOfficerTaskMode.UnlockBlueprintCrate;
            Messages.Message("LastAutumn_StationOfficerRadioHackedGrant".Translate(officerName),
                new LookTargets(activeOfficer, blueprintCrate), MessageTypeDefOf.PositiveEvent);
            activeOfficer.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            return;
        }

        officerTaskMode = StationOfficerTaskMode.None;

        Faction fac = Kingdom;
        int actualDrop = 0;
        if (fac != null)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                fac,
                -ForgedOrderRejectedGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_TransferStationForgedOrderRejected,
                canSendMessage: true,
                canSendHostilityLetter: true,
                lookTarget: activeOfficer);
            actualDrop = Math.Max(0, -actualDelta);
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_StationOfficerOrderRejectedLabel".Translate(),
            "LastAutumn_StationOfficerOrderRejectedText".Translate(officerName, actualDrop),
            LetterDefOf.NegativeEvent,
            new LookTargets(activeOfficer),
            relatedFaction: fac);

        if (IsKingdomHostile)
            TransitionGuardsToCombat();

        activeOfficer.jobs?.EndCurrentJob(JobCondition.InterruptForced);
    }

    internal void CompleteOfficerUnlockBlueprintCrate(Pawn activeOfficer)
    {
        if (officerTaskMode != StationOfficerTaskMode.UnlockBlueprintCrate || activeOfficer != officer)
            return;

        officerTaskMode = StationOfficerTaskMode.None;
        if (blueprintCrate != null && blueprintCrate.Spawned)
        {
            if (!authorizedCrates.Contains(blueprintCrate))
                authorizedCrates.Add(blueprintCrate);

            blueprintCrate.UnlockAndOpenByAuthorized(activeOfficer.Position);
            string officerName = activeOfficer.Name?.ToStringShort ?? activeOfficer.LabelShort ?? "";
            Messages.Message("LastAutumn_StationOfficerOpenedBlueprintCrate".Translate(officerName),
                new LookTargets(activeOfficer, blueprintCrate), MessageTypeDefOf.PositiveEvent);
        }
    }

    internal void OnBuildingAttackedByPlayer(Pawn attacker)
    {
        if (attacker != null && IsTransferStationMap)
            recentBuildingAttackTicks[attacker.thingIDNumber] = Find.TickManager.TicksGame;
    }

    internal void OnGuardAttackedByPlayer(Pawn guard, DamageInfo dinfo)
    {
        if (!IsTransferStationMap || guard == null)
            return;

        combatStarted = true;
        officerTaskMode = StationOfficerTaskMode.None;
        LordJob_TransferStationGuard guardLord = FindGuardLordJob();
        if (guardLord == null)
            return;

        if (guardLord.IsCombatHostileToPlayer)
            return;

        if (IsRadioIntact && !radioSupportBlocked && !IsKingdomHostile && !supportCalled)
        {
            guardLord.TransitionToCallSupport();
        }
        else
        {
            guardLord.TransitionToCombat();
        }
    }

    internal void NotifyRadioSupportBlockedByHack(Pawn caller)
    {
        if (radioSupportBlocked || supportCalled)
            return;

        radioSupportBlocked = true;
        combatStarted = true;
        officerTaskMode = StationOfficerTaskMode.None;

        string callerName = caller?.Name?.ToStringShort ?? caller?.LabelShort ?? "LastAutumn_StationGuardFallbackName".Translate().RawText;
        LookTargets look = caller?.Spawned == true
            ? (outpostRadio?.Spawned == true ? new LookTargets(caller, outpostRadio) : new LookTargets(caller))
            : (outpostRadio?.Spawned == true ? new LookTargets(outpostRadio) : LookTargets.Invalid);

        Messages.Message(
            "LastAutumn_TransferStationRadioHackedBlockedSupport".Translate(callerName),
            look,
            MessageTypeDefOf.PositiveEvent);

        FindGuardLordJob()?.TransitionToCombat();
    }

    internal void TransitionGuardsToCombat()
    {
        combatStarted = true;
        officerTaskMode = StationOfficerTaskMode.None;
        FindGuardLordJob()?.TransitionToCombat();
    }

    internal void TriggerKingdomSupport(Pawn caller, bool viaRadio)
    {
        if (supportCalled)
            return;

        supportCalled = true;
        combatStarted = true;
        officerTaskMode = StationOfficerTaskMode.None;

        Faction fac = Kingdom;
        string callerName = caller?.Name?.ToStringShort ?? caller?.LabelShort ?? "LastAutumn_StationGuardFallbackName".Translate().RawText;
        HistoryEventDef reason = viaRadio
            ? LastAutumnDefs.LastAutumn_TransferStationCalledSupport
            : LastAutumnDefs.LastAutumn_TransferStationGuardEscaped;

        ForceKingdomGoodwillToMin100(fac, reason, caller);

        string labelKey = viaRadio
            ? "LastAutumn_TransferStationSupportCalledLabel"
            : "LastAutumn_TransferStationGuardEscapedLabel";
        string textKey = viaRadio
            ? "LastAutumn_TransferStationSupportCalledText"
            : "LastAutumn_TransferStationGuardEscapedText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(callerName),
            textKey.Translate(callerName),
            LetterDefOf.ThreatBig,
            caller?.Spawned == true ? new LookTargets(caller) : (outpostRadio?.Spawned == true ? new LookTargets(outpostRadio) : LookTargets.Invalid),
            relatedFaction: fac);

        FindGuardLordJob()?.TransitionToCombat();
    }

    private static void ForceKingdomGoodwillToMin100(Faction fac, HistoryEventDef reason, Pawn lookTarget)
    {
        if (fac == null || fac.IsPlayer)
            return;

        // Apply enough negative delta to overcome CalculateAdjustedGoodwillChange (0.75x) and guarantee -100.
        int current = fac.BaseGoodwillWith(Faction.OfPlayer);
        if (current > -100)
        {
            Faction.OfPlayer.TryAffectGoodwillWith(
                fac,
                -400,
                canSendMessage: true,
                canSendHostilityLetter: true,
                reason: reason,
                lookTarget: lookTarget?.Spawned == true ? (GlobalTargetInfo?)new GlobalTargetInfo(lookTarget) : null);
        }

        if (fac.BaseGoodwillWith(Faction.OfPlayer) > -100)
        {
            Faction.OfPlayer.TryAffectGoodwillWith(
                fac,
                -400,
                canSendMessage: false,
                canSendHostilityLetter: false,
                reason: reason);
        }
    }

    internal bool CanGuardSee(Pawn guard, IntVec3 targetPos) =>
        SearchVisionOverlayUtility.CanPawnSeeCell(guard, map, targetPos, SpotRadius);

    internal bool CanGuardSeePawn(Pawn guard, Pawn target) =>
        SearchVisionOverlayUtility.CanPawnSeePawn(guard, map, target, SpotRadius);

    internal bool TryFindSeeingGuard(IntVec3 targetPos, out Pawn spotter)
    {
        spotter = null;
        for (int i = 0; i < guards.Count; i++)
        {
            Pawn guard = guards[i];
            if (CanGuardSee(guard, targetPos))
            {
                spotter = guard;
                return true;
            }
        }

        return false;
    }

    internal bool TryFindSeeingGuardForPawn(Pawn target, out Pawn spotter)
    {
        spotter = null;
        for (int i = 0; i < guards.Count; i++)
        {
            Pawn guard = guards[i];
            if (CanGuardSeePawn(guard, target))
            {
                spotter = guard;
                return true;
            }
        }

        return false;
    }

    internal void CheckSightDetections()
    {
        if (!IsTransferStationMap || IsKingdomHostile || combatStarted)
            return;

        // 1. Open unauthorized supply crate -> heavy goodwill drop + kidnap trespassers (if still non-hostile).
        for (int i = 0; i < supplyCrates.Count; i++)
        {
            Building_SupplyCrate crate = supplyCrates[i];
            if (crate == null || !crate.Spawned || crate.State != SupplyCrateState.Open ||
                IsAuthorizedCrate(crate) || spottedOpenCrates.Contains(crate))
            {
                continue;
            }

            if (TryFindSeeingGuard(crate.Position, out Pawn spotter))
            {
                spottedOpenCrates.Add(crate);
                string spotterName = spotter.Name?.ToStringShort ?? spotter.LabelShort ?? "";
                Faction fac = Kingdom;

                int actualDrop = 0;
                if (fac != null)
                {
                    int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                        fac,
                        -OpenCrateGoodwillPenalty,
                        reason: LastAutumnDefs.LastAutumn_TransferStationOpenCrateSpotted,
                        canSendMessage: true,
                        canSendHostilityLetter: true,
                        lookTarget: crate);
                    actualDrop = Math.Max(0, -actualDelta);
                }

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_TransferStationOpenCrateSpottedLabel".Translate(),
                    "LastAutumn_TransferStationOpenCrateSpottedText".Translate(spotterName, actualDrop),
                    LetterDefOf.ThreatSmall,
                    new LookTargets(spotter, crate),
                    relatedFaction: fac);

                if (IsKingdomHostile)
                    TransitionGuardsToCombat();
                else
                    FindGuardLordJob()?.TransitionToKidnap();
                return;
            }
        }

        // 2. Ongoing lockpicking / unauthorized crate interaction / hacking radio / attacking buildings -> every 60 ticks.
        int ticks = Find.TickManager.TicksGame;
        if (ticks - lastIllegalActionWarnTick < IllegalActionWarnIntervalTicks)
            return;

        List<Pawn> colonists = map.mapPawns?.FreeColonistsSpawned;
        if (colonists == null)
            return;

        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn colonist = colonists[i];
            if (!IsPerformingIllegalAction(colonist, ticks))
                continue;

            if (TryFindSeeingGuardForPawn(colonist, out Pawn spotter))
            {
                lastIllegalActionWarnTick = ticks;
                lastTrespassTick = ticks;
                string spotterName = spotter.Name?.ToStringShort ?? spotter.LabelShort ?? "";
                string colonistName = colonist.Name?.ToStringShort ?? colonist.LabelShort ?? "";
                Faction fac = Kingdom;

                int actualDrop = 0;
                if (fac != null)
                {
                    int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                        fac,
                        -IllegalActionGoodwillPenalty,
                        reason: LastAutumnDefs.LastAutumn_TransferStationCaughtTampering,
                        canSendMessage: true,
                        canSendHostilityLetter: true,
                        lookTarget: colonist);
                    actualDrop = Math.Max(0, -actualDelta);
                }

                Messages.Message(
                    "LastAutumn_TransferStationCaughtTamperingMsg".Translate(spotterName, colonistName, actualDrop),
                    new LookTargets(spotter, colonist),
                    MessageTypeDefOf.ThreatSmall);

                if (IsKingdomHostile)
                    TransitionGuardsToCombat();
                return;
            }
        }

        CheckTrespassing(colonists, ticks);
    }

    private bool IsRestricted(IntVec3 position)
    {
        IntVec3 root = StationRoot;
        foreach (CellRect area in StationPrefab.GetModExtension<OutpostStations>().restrictedAreas)
        {
            if (!area.Contains(position - root))
                continue;

            // Clearance covers only the store the officer has opened for collection.
            return !IsAuthorizedCrate(blueprintCrate) || !area.Contains(blueprintCrate.Position - root);
        }
        return false;
    }

    private void CheckTrespassing(List<Pawn> colonists, int ticks)
    {
        foreach (Pawn colonist in colonists)
        {
            int id = colonist.thingIDNumber;
            if (colonist.Dead || colonist.Downed || !IsRestricted(colonist.Position) ||
                !TryFindSeeingGuardForPawn(colonist, out Pawn spotter))
            {
                seenTrespassers.Remove(id);
                continue;
            }

            bool fresh = seenTrespassers.Add(id);
            int cooldown = fresh ? MapComponent_BorderWeatherStation.FreshSightCooldownTicks
                                 : MapComponent_BorderWeatherStation.LingerRewarnTicks;
            if (ticks - lastTrespassTick < MapComponent_BorderWeatherStation.GlobalTrespassGraceTicks ||
                (trespassTicks.TryGetValue(id, out int last) && ticks - last < cooldown))
                continue;

            lastTrespassTick = trespassTicks[id] = ticks;
            var targets = new LookTargets(spotter, colonist);
            if (!trespassWarningGiven)
            {
                trespassWarningGiven = true;
                Messages.Message("LastAutumn_TransferStationFirstSight".Translate(spotter.LabelShort, colonist.LabelShort),
                    targets, MessageTypeDefOf.CautionInput);
                continue;
            }

            int delta = LastAutumnCampaign.TryAffectFactionGoodwill(
                Kingdom, -MapComponent_BorderWeatherStation.TrespassGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_TransferStationTrespass,
                canSendMessage: true, canSendHostilityLetter: true, lookTarget: colonist);
            Messages.Message("LastAutumn_TransferStationRepeatSight".Translate(
                spotter.LabelShort, colonist.LabelShort, Math.Max(0, -delta)), targets, MessageTypeDefOf.ThreatSmall);
            if (IsKingdomHostile)
            {
                TransitionGuardsToCombat();
                return;
            }
        }
    }

    private bool IsPerformingIllegalAction(Pawn colonist, int ticksNow)
    {
        if (colonist == null || !colonist.Spawned || colonist.Dead || colonist.Downed)
            return false;

        Job curJob = colonist.CurJob;
        if (curJob != null)
        {
            JobDef def = curJob.def;
            if (def == JobDefOf.Hack && curJob.targetA.Thing is Building_OutpostKingdomRadio)
                return true;

            if (def == LastAutumnDefs.LastAutumn_PickSupplyCrateLock)
                return true;

            if ((def == LastAutumnDefs.LastAutumn_OpenSupplyCrate || def == LastAutumnDefs.LastAutumn_CloseSupplyCrate) &&
                curJob.targetA.Thing is Building_SupplyCrate crate && !IsAuthorizedCrate(crate))
            {
                return true;
            }

            if ((def == JobDefOf.AttackMelee || def == JobDefOf.AttackStatic) &&
                curJob.targetA.Thing is Building)
            {
                return true;
            }
        }

        if (recentBuildingAttackTicks.TryGetValue(colonist.thingIDNumber, out int lastAttackTick) &&
            ticksNow - lastAttackTick <= 65)
        {
            return true;
        }

        return false;
    }

    internal Pawn FindNearestHostileToKingdom(Pawn searcher)
    {
        Faction fac = Kingdom;
        if (fac == null || searcher == null || !searcher.Spawned)
            return null;

        if (searcher == null)
            return null;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns == null)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn candidate = allPawns[i];
            if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed || !candidate.Spawned)
                continue;

            if (!candidate.HostileTo(fac) && !searcher.HostileTo(candidate))
                continue;

            float distSq = (candidate.Position - searcher.Position).LengthHorizontalSquared;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = candidate;
            }
        }

        return best;
    }

    internal void NotifyColonistKidnapped(Pawn victim)
    {
        if (victim == null)
            return;

        if (!kidnappedColonists.Contains(victim))
            kidnappedColonists.Add(victim);

        string victimName = victim.Name?.ToStringShort ?? victim.LabelShort ?? "";
        Messages.Message("LastAutumn_TransferStationColonistKidnapped".Translate(victimName),
            MessageTypeDefOf.NegativeEvent);

        CheckAllPlayerColonistsGone();
    }

    internal void NotifyPlayerPawnExitingMap(Pawn pawn)
    {
        if (pawn == null || !IsTransferStationMap)
            return;

        if (HasBlueprintInPossession(pawn))
            MarkBlueprintAcquired();

        if (!IsCarriedByGuard(pawn))
        {
            if (!exitedPlayerPawns.Contains(pawn))
                exitedPlayerPawns.Add(pawn);

            if (pawn.IsFreeColonist)
                anyColonistExitedSafely = true;
        }
    }

    internal bool IsCarriedByGuard(Pawn target)
    {
        if (target?.ParentHolder is not Pawn_CarryTracker tracker || tracker.pawn == null)
            return false;

        return guards.Contains(tracker.pawn);
    }

    internal void CheckAllPlayerColonistsGone()
    {
        if (!IsTransferStationMap || allKidnappedHandled)
            return;

        if (map.mapPawns.FreeColonistsSpawnedCount > 0)
            return;

        // Check if any guard is still carrying a player colonist toward the edge.
        for (int i = 0; i < guards.Count; i++)
        {
            if (guards[i]?.Spawned == true &&
                guards[i].carryTracker?.CarriedThing is Pawn carried &&
                carried.IsFreeColonist)
            {
                return;
            }
        }

        if (kidnappedColonists.Count > 0 && !anyColonistExitedSafely)
        {
            allKidnappedHandled = true;
            GetQuestPart()?.NotifyAllColonistsKidnapped();
        }
    }

    private QuestPart_SwitchThePrince GetQuestPart() =>
        (map?.Parent as Site_TransferStation)?.FindQuestPart();

    private void MarkBlueprintAcquired()
    {
        if (blueprintAcquired)
            return;

        blueprintAcquired = true;
        GetQuestPart()?.NotifyBlueprintAcquired();
    }

    internal void TrackBlueprint(Thing blueprint) => stationBlueprint = blueprint;

    internal void TrackRoster(Thing roster) => stationRoster = roster;

    internal GlobalTargetInfo? FindExitedCaravanTarget()
    {
        for (int i = 0; i < exitedPlayerPawns.Count; i++)
        {
            Caravan caravan = exitedPlayerPawns[i]?.GetCaravan();
            if (caravan != null && !caravan.Destroyed)
                return new GlobalTargetInfo(caravan);
        }

        if (map?.Parent != null && !map.Parent.Destroyed)
            return new GlobalTargetInfo(map.Parent);

        return null;
    }

    internal bool TryConsumeExtractedRoster(out GlobalTargetInfo? lookTarget)
    {
        lookTarget = null;
        ThingDef rosterDef = LastAutumnDefs.LastAutumn_PersonnelRoster;
        if (rosterDef == null)
            return false;

        // 1. Direct tracked roster item (covers caravans, drop pods, shuttles, or pawns leaving the map).
        if (stationRoster != null && !stationRoster.Destroyed &&
            IsHeldByPlayerOffStationMap(stationRoster, map, out GlobalTargetInfo? trackedTarget))
        {
            ConsumeSingleThing(stationRoster);
            lookTarget = trackedTarget;
            return true;
        }

        // 2. Exited player pawns (colonists, pack animals, mechs) and their caravans.
        var checkedCaravans = new HashSet<Caravan>();
        for (int i = 0; i < exitedPlayerPawns.Count; i++)
        {
            Pawn pawn = exitedPlayerPawns[i];
            if (pawn == null || pawn.Destroyed)
                continue;

            Caravan caravan = pawn.GetCaravan();
            if (caravan != null && !caravan.Destroyed && checkedCaravans.Add(caravan))
            {
                if (TryConsumeRosterFromCaravan(caravan, rosterDef))
                {
                    lookTarget = new GlobalTargetInfo(caravan);
                    return true;
                }
            }

            if (pawn.MapHeld != map && TryConsumeRosterFromPawn(pawn, rosterDef))
            {
                lookTarget = caravan != null && !caravan.Destroyed
                    ? (GlobalTargetInfo?)new GlobalTargetInfo(caravan)
                    : (pawn.Spawned ? (GlobalTargetInfo?)new GlobalTargetInfo(pawn) : null);
                return true;
            }
        }

        // 3. Fallback: player caravans on or adjacent to the transfer station tile.
        List<Caravan> caravans = Find.WorldObjects?.Caravans;
        if (caravans != null && map != null && Find.WorldGrid != null)
        {
            PlanetTile siteTile = map.Tile;
            for (int i = 0; i < caravans.Count; i++)
            {
                Caravan caravan = caravans[i];
                if (caravan == null || caravan.Destroyed || !caravan.IsPlayerControlled || !checkedCaravans.Add(caravan))
                    continue;

                bool nearSite = caravan.Tile == siteTile || Find.WorldGrid.IsNeighbor(siteTile, caravan.Tile);
                if (nearSite && TryConsumeRosterFromCaravan(caravan, rosterDef))
                {
                    lookTarget = new GlobalTargetInfo(caravan);
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsHeldByPlayerOffStationMap(Thing thing, Map stationMap, out GlobalTargetInfo? lookTarget)
    {
        lookTarget = null;
        if (thing == null || thing.Destroyed)
            return false;

        if (thing.MapHeld == stationMap && stationMap != null)
            return false;

        IThingHolder root = thing.ParentHolder;
        while (root?.ParentHolder != null)
            root = root.ParentHolder;
        if (root is Caravan caravan && !caravan.Destroyed && caravan.IsPlayerControlled)
        {
            lookTarget = new GlobalTargetInfo(caravan);
            return true;
        }

        if (root is TravellingTransporters transporters && !transporters.Destroyed &&
            transporters.Faction == Faction.OfPlayer)
        {
            lookTarget = new GlobalTargetInfo(transporters);
            return true;
        }

        if (root is Map otherMap && otherMap != stationMap && otherMap.IsPlayerHome)
        {
            lookTarget = thing.Spawned
                ? new GlobalTargetInfo(thing)
                : new GlobalTargetInfo(otherMap.Center, otherMap);
            return true;
        }

        if (thing.ParentHolder is Pawn_InventoryTracker inv &&
            inv.pawn != null && inv.pawn.Faction == Faction.OfPlayer &&
            inv.pawn.MapHeld != stationMap &&
            (inv.pawn.IsCaravanMember() || inv.pawn.MapHeld != null))
        {
            Caravan pawnCaravan = inv.pawn.GetCaravan();
            lookTarget = pawnCaravan != null && !pawnCaravan.Destroyed
                ? (GlobalTargetInfo?)new GlobalTargetInfo(pawnCaravan)
                : (inv.pawn.Spawned ? (GlobalTargetInfo?)new GlobalTargetInfo(inv.pawn) : null);
            return true;
        }

        if (thing.ParentHolder is Pawn_CarryTracker carry &&
            carry.pawn != null && carry.pawn.Faction == Faction.OfPlayer &&
            carry.pawn.MapHeld != stationMap)
        {
            Caravan pawnCaravan = carry.pawn.GetCaravan();
            lookTarget = pawnCaravan != null && !pawnCaravan.Destroyed
                ? (GlobalTargetInfo?)new GlobalTargetInfo(pawnCaravan)
                : (carry.pawn.Spawned ? (GlobalTargetInfo?)new GlobalTargetInfo(carry.pawn) : null);
            return true;
        }

        return false;
    }

    internal static bool TryConsumeRosterFromFlight(ActiveTransporterInfo contents)
    {
        ThingDef rosterDef = LastAutumnDefs.LastAutumn_PersonnelRoster;
        ThingOwner cargo = contents?.innerContainer;
        if (cargo == null || rosterDef == null)
            return false;

        for (int i = 0; i < cargo.Count; i++)
        {
            Thing item = cargo[i];
            if (item is Pawn pawn && TryConsumeRosterFromPawn(pawn, rosterDef))
                return true;

            if (item.def == rosterDef && !item.Destroyed)
            {
                ConsumeSingleThing(item);
                return true;
            }
        }

        return false;
    }

    private static bool TryConsumeRosterFromCaravan(Caravan caravan, ThingDef rosterDef)
    {
        if (caravan == null || caravan.Destroyed || rosterDef == null)
            return false;

        List<Thing> items = CaravanInventoryUtility.AllInventoryItems(caravan);
        for (int i = 0; i < items.Count; i++)
        {
            Thing item = items[i];
            if (item != null && !item.Destroyed && item.def == rosterDef)
            {
                ConsumeSingleThing(item);
                return true;
            }
        }

        List<Pawn> pawns = caravan.PawnsListForReading;
        for (int i = 0; i < pawns.Count; i++)
        {
            if (TryConsumeRosterFromPawn(pawns[i], rosterDef))
                return true;
        }

        return false;
    }

    private static bool TryConsumeRosterFromPawn(Pawn pawn, ThingDef rosterDef)
    {
        if (pawn == null || pawn.Destroyed || rosterDef == null)
            return false;

        Thing carried = pawn.carryTracker?.CarriedThing;
        if (carried != null && !carried.Destroyed && carried.def == rosterDef)
        {
            ConsumeSingleThing(carried);
            return true;
        }

        ThingOwner inventory = pawn.inventory?.innerContainer;
        if (inventory != null)
        {
            for (int i = 0; i < inventory.Count; i++)
            {
                Thing item = inventory[i];
                if (item != null && !item.Destroyed && item.def == rosterDef)
                {
                    ConsumeSingleThing(item);
                    return true;
                }
            }
        }

        return false;
    }

    private static void ConsumeSingleThing(Thing thing)
    {
        if (thing == null || thing.Destroyed)
            return;

        if (thing.holdingOwner != null)
        {
            Thing taken = thing.holdingOwner.Take(thing, 1);
            if (taken != null && !taken.Destroyed)
                taken.Destroy(DestroyMode.Vanish);
        }
        else
        {
            Thing split = thing.SplitOff(1);
            if (split != null && !split.Destroyed)
                split.Destroy(DestroyMode.Vanish);
        }
    }

    private bool HasBlueprintInPossession(Pawn pawn)
    {
        if (pawn == null)
            return false;

        Thing carried = pawn.carryTracker?.CarriedThing;
        ThingOwner inventory = pawn.inventory?.innerContainer;
        if (stationBlueprint != null)
            return carried == stationBlueprint || inventory?.Contains(stationBlueprint) == true;

        ThingDef legacyDef = LegacyBlueprintDef;
        return legacyDef != null &&
               (carried?.def == legacyDef || inventory?.TotalStackCountOfDef(legacyDef) > 0);
    }

    public override void MapComponentTick()
    {
        if (!IsTransferStationMap)
            return;

        int ticks = Find.TickManager.TicksGame;

        if (ticks % 30 == 0)
        {
            CheckBlueprintStatus();
            TickHostileReinforcements(ticks);
            CheckAllPlayerColonistsGone();
        }
    }

    private void CheckBlueprintStatus()
    {
        if (blueprintAcquired)
            return;

        List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
            {
                if (HasBlueprintInPossession(playerPawns[i]))
                {
                    MarkBlueprintAcquired();
                    return;
                }
            }
        }

        if (blueprintDestroyedHandled || blueprintCrate?.State != SupplyCrateState.Open)
            return;

        ThingDef legacyDef = LegacyBlueprintDef;
        bool blueprintOnMap = legacyDef != null
            ? map.listerThings.ThingsOfDef(legacyDef).Count > 0
            : stationBlueprint?.MapHeld == map;
        if (!blueprintOnMap)
        {
            blueprintDestroyedHandled = true;
            GetQuestPart()?.NotifyBlueprintDestroyed(legacyDef ?? LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler);
        }
    }

    private void TickHostileReinforcements(int ticks)
    {
        bool playerPresent = map.mapPawns != null && map.mapPawns.FreeColonistsSpawnedCount > 0;
        if (!playerPresent || !IsKingdomHostile)
        {
            if (!playerPresent)
                nextReinforcementTick = -1;
            return;
        }

        if (nextReinforcementTick < 0)
        {
            nextReinforcementTick = ticks + ReinforcementIntervalTicks;
            if (!reinforcementNoticeSent)
            {
                reinforcementNoticeSent = true;
                Messages.Message("LastAutumn_TransferStationReinforcementsInbound".Translate(),
                    map.Parent, MessageTypeDefOf.ThreatBig);
            }
            return;
        }

        if (ticks >= nextReinforcementTick)
        {
            nextReinforcementTick = ticks + ReinforcementIntervalTicks;
            SpawnKingdomReinforcementWave();
        }
    }

    private void SpawnKingdomReinforcementWave()
    {
        Faction fac = Kingdom;
        if (fac == null)
            return;

        float points = StorytellerUtility.DefaultThreatPointsNow(map);
        float minPoints = fac.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 100f;
        var parms = new IncidentParms
        {
            target = map,
            forced = true,
            faction = fac,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
            points = Mathf.Max(points, minPoints),
            customLetterLabel = "LastAutumn_TransferStationReinforcementLabel".Translate(),
            customLetterText = "LastAutumn_TransferStationReinforcementText".Translate(fac.Name)
        };

        IncidentDefOf.RaidEnemy?.Worker?.TryExecute(parms);
    }

    internal string GetReinforcementInspectLine()
    {
        if (!IsTransferStationMap || !IsKingdomHostile || nextReinforcementTick < 0)
            return null;

        int remaining = Math.Max(0, nextReinforcementTick - Find.TickManager.TicksGame);
        return "LastAutumn_TransferStationReinforcementCountdown".Translate(remaining.ToStringTicksToPeriod());
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isTransferStationMap, "isTransferStationMap", false);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref outpostRadio, "outpostRadio");
        Scribe_References.Look(ref blueprintCrate, "blueprintCrate");
        Scribe_References.Look(ref stationBlueprint, "stationBlueprint");
        Scribe_References.Look(ref rosterCrate, "rosterCrate");
        Scribe_References.Look(ref stationRoster, "stationRoster");
        Scribe_Collections.Look(ref supplyCrates, "supplyCrates", LookMode.Reference);
        Scribe_Collections.Look(ref authorizedCrates, "authorizedCrates", LookMode.Reference);
        Scribe_Collections.Look(ref spottedOpenCrates, "spottedOpenCrates", LookMode.Reference);
        Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
        Scribe_References.Look(ref officer, "officer");
        Scribe_Collections.Look(ref patrolPoints, "patrolPoints", LookMode.Value);
        Scribe_Values.Look(ref trespassWarningGiven, "trespassWarningGiven");
        Scribe_Values.Look(ref lastTrespassTick, "lastTrespassTick", -1000);
        Scribe_Values.Look(ref reroutingOrderConsumed, "reroutingOrderConsumed", false);
        Scribe_Values.Look(ref officerTaskMode, "officerTaskMode", StationOfficerTaskMode.None);
        Scribe_Values.Look(ref officerVerifyTicks, "officerVerifyTicks", 0);
        Scribe_Values.Look(ref supportCalled, "supportCalled", false);
        Scribe_Values.Look(ref radioSupportBlocked, "radioSupportBlocked", false);
        Scribe_Values.Look(ref combatStarted, "combatStarted", false);
        Scribe_Values.Look(ref lastIllegalActionWarnTick, "lastIllegalActionWarnTick", -1000);
        Scribe_Values.Look(ref nextReinforcementTick, "nextReinforcementTick", -1);
        Scribe_Values.Look(ref reinforcementNoticeSent, "reinforcementNoticeSent", false);
        Scribe_Values.Look(ref blueprintAcquired, "blueprintAcquired", false);
        Scribe_Values.Look(ref blueprintDestroyedHandled, "blueprintDestroyedHandled", false);
        Scribe_Values.Look(ref allKidnappedHandled, "allKidnappedHandled", false);
        Scribe_Values.Look(ref anyColonistExitedSafely, "anyColonistExitedSafely", false);
        Scribe_Collections.Look(ref kidnappedColonists, "kidnappedColonists", LookMode.Reference);
        Scribe_Collections.Look(ref exitedPlayerPawns, "exitedPlayerPawns", LookMode.Reference);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            supplyCrates ??= new List<Building_SupplyCrate>();
            supplyCrates.RemoveAll(c => c == null);
            authorizedCrates ??= new List<Building_SupplyCrate>();
            authorizedCrates.RemoveAll(c => c == null);
            spottedOpenCrates ??= new List<Building_SupplyCrate>();
            spottedOpenCrates.RemoveAll(c => c == null);
            guards ??= new List<Pawn>();
            guards.RemoveAll(p => p == null);
            patrolPoints ??= new List<IntVec3>();
            kidnappedColonists ??= new List<Pawn>();
            kidnappedColonists.RemoveAll(p => p == null);
            exitedPlayerPawns ??= new List<Pawn>();
            exitedPlayerPawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class LordJob_TransferStationGuard : LordJob, ISearchVisionProvider
{
    internal const string KidnapMemo = "LastAutumn_StationKidnap";
    internal const string CallSupportMemo = "LastAutumn_StationCallSupport";
    internal const string CombatMemo = "LastAutumn_StationCombat";
    internal const string PatrolMemo = "LastAutumn_StationPatrol";

    private Faction faction;
    private Pawn officer;

    public LordJob_TransferStationGuard()
    {
    }

    public LordJob_TransferStationGuard(Faction faction, Pawn officer)
    {
        this.faction = faction;
        this.officer = officer;
    }

    // Use RimWorld's standard auto-flee rules (Lord.SetJob attaches LordToil_PanicFlee automatically).
    public override bool AddFleeToil => true;

    internal bool IsCombatHostileToPlayer =>
        lord?.CurLordToil is LordToil_StationCombat;

    internal bool IsKidnappingPlayer =>
        lord?.CurLordToil is LordToil_StationKidnap;

    internal MapComponent_TransferStation StationComp =>
        Map?.GetComponent<MapComponent_TransferStation>();

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (lord?.CurLordToil is not LordToil_StationPatrol)
            return;

        MapComponent_TransferStation comp = StationComp;
        if (comp == null || !comp.IsTransferStationMap || comp.IsKingdomHostile || comp.CombatStarted)
            return;

        IReadOnlyList<Pawn> stationGuards = comp.Guards;
        if (stationGuards == null)
            return;

        for (int i = 0; i < stationGuards.Count; i++)
        {
            Pawn guard = stationGuards[i];
            if (SearchVisionOverlayUtility.CanPawnSee(guard, map))
                results.Add(new SearchSightSource(guard, MapComponent_TransferStation.SpotRadius));
        }
    }

    internal bool CanTalkTo(Pawn target) =>
        StationComp?.CanTalkToOfficer(target) == true;

    internal void TransitionToKidnap() => lord?.ReceiveMemo(KidnapMemo);
    internal void TransitionToCallSupport() => lord?.ReceiveMemo(CallSupportMemo);
    internal void TransitionToCombat() => lord?.ReceiveMemo(CombatMemo);
    internal void TransitionToPatrol() => lord?.ReceiveMemo(PatrolMemo);

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var patrolToil = new LordToil_StationPatrol();
        graph.StartingToil = patrolToil;

        var kidnapToil = new LordToil_StationKidnap();
        graph.AddToil(kidnapToil);

        var callSupportToil = new LordToil_StationCallSupport();
        graph.AddToil(callSupportToil);

        var combatToil = new LordToil_StationCombat();
        graph.AddToil(combatToil);

        // Patrol -> Kidnap (when open crate spotted while non-hostile)
        var toKidnap = new Transition(patrolToil, kidnapToil);
        toKidnap.AddTrigger(new Trigger_Memo(KidnapMemo));
        toKidnap.AddPostAction(new TransitionAction_WakeAll());
        toKidnap.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toKidnap);

        // Kidnap -> Patrol (if all colonists left)
        var kidnapToPatrol = new Transition(kidnapToil, patrolToil);
        kidnapToPatrol.AddTrigger(new Trigger_Memo(PatrolMemo));
        kidnapToPatrol.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(kidnapToPatrol);

        // Patrol / Kidnap -> CallSupport (guard attacked while radio functional & non-hostile)
        var toCallSupport = new Transition(patrolToil, callSupportToil);
        toCallSupport.AddSource(kidnapToil);
        toCallSupport.AddTrigger(new Trigger_Memo(CallSupportMemo));
        toCallSupport.AddPostAction(new TransitionAction_WakeAll());
        toCallSupport.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toCallSupport);

        // Any -> Combat (radio broken/destroyed when attacked, or support called, or Kingdom became hostile)
        var toCombat = new Transition(patrolToil, combatToil);
        toCombat.AddSource(kidnapToil);
        toCombat.AddSource(callSupportToil);
        toCombat.AddTrigger(new Trigger_Memo(CombatMemo));
        toCombat.AddTrigger(new Trigger_BecamePlayerEnemy());
        toCombat.AddPostAction(new TransitionAction_WakeAll());
        toCombat.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toCombat);

        return graph;
    }

    internal void OpenOfficerDialogue(Pawn colonist)
    {
        MapComponent_TransferStation comp = StationComp;
        Pawn activeOfficer = comp?.ActiveOfficer;
        if (comp == null || activeOfficer == null || !comp.CanTalkToOfficer(activeOfficer))
            return;

        string officerName = activeOfficer.Name?.ToStringShort ?? activeOfficer.LabelShort ?? "";
        var node = new DiaNode("LastAutumn_StationOfficerDialogue".Translate(officerName));

        var orderOption = new DiaOption("LastAutumn_StationOfficerPresentOrder".Translate())
        {
            action = () => comp.TryPresentForgedReroutingOrder(colonist),
            resolveTree = true
        };
        if (!MapComponent_TransferStation.HasForgedReroutingOrder(colonist))
            orderOption.Disable("LastAutumn_StationOfficerMissingOrder".Translate());

        node.options.Add(orderOption);
        node.options.Add(new DiaOption("LastAutumn_DeserterSearcherCancel".Translate())
        {
            resolveTree = true
        });

        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_StationOfficerDialogueTitle".Translate())
        {
            closeOnCancel = true
        });
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        MapComponent_TransferStation comp = StationComp;
        if (comp == null || p == null)
            return;

        if (condition == PawnLostCondition.ExitedMap)
        {
            if (p.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
            {
                comp.NotifyColonistKidnapped(carried);
                return;
            }

            // A fleeing guard escaping the map counts as calling Kingdom support (-100 goodwill).
            bool wasFleeing = lord?.CurLordToil is LordToil_PanicFlee ||
                              p.MentalStateDef == MentalStateDefOf.PanicFlee ||
                              p.mindState?.duty?.def == DutyDefOf.ExitMapRandom ||
                              comp.CombatStarted;
            if (wasFleeing)
                comp.TriggerKingdomSupport(p, viaRadio: false);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref officer, "officer");
    }
}

public sealed class LordToil_StationPatrol : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_StationPatrol ?? DutyDefOf.WanderClose;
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

        MapComponent_TransferStation comp = Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null)
            return;

        if (comp.IsKingdomHostile)
        {
            comp.TransitionGuardsToCombat();
            return;
        }

        comp.CheckSightDetections();
    }
}

public sealed class LordToil_StationKidnap : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_StationKidnap ?? DutyDefOf.ExitMapBest;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 30 != 0)
            return;

        MapComponent_TransferStation comp = Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null)
            return;

        if (comp.IsKingdomHostile)
        {
            comp.TransitionGuardsToCombat();
            return;
        }

        bool anyTargetLeft = Map.mapPawns.FreeColonistsSpawnedCount > 0;
        if (!anyTargetLeft)
        {
            bool anyCarried = false;
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                if (lord.ownedPawns[i]?.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
                {
                    anyCarried = true;
                    break;
                }
            }

            if (!anyCarried)
                lord.ReceiveMemo(LordJob_TransferStationGuard.PatrolMemo);
        }
    }
}

public sealed class LordToil_StationCallSupport : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_StationCallSupport ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }

    public override void LordToilTick()
    {
        if (lord.ticksInToil % 10 != 0)
            return;

        MapComponent_TransferStation comp = Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null)
            return;

        if (comp.SupportCalled || comp.RadioSupportBlocked || comp.IsKingdomHostile || !comp.IsRadioIntact)
        {
            comp.TransitionGuardsToCombat();
            return;
        }

        Building_OutpostKingdomRadio radio = comp.OutpostRadio;
        bool anyCanReach = false;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn guard = lord.ownedPawns[i];
            if (guard == null || !guard.Spawned || guard.Downed || guard.Dead || guard.InMentalState)
                continue;

            if (guard.Position.AdjacentTo8WayOrInside(radio.Position))
            {
                if (radio.IsHacked)
                    comp.NotifyRadioSupportBlockedByHack(guard);
                else
                    comp.TriggerKingdomSupport(guard, viaRadio: true);
                return;
            }

            if (guard.CanReach(radio, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
                anyCanReach = true;
        }

        if (!anyCanReach)
            comp.TransitionGuardsToCombat();
    }
}

public sealed class LordToil_StationCombat : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void Init()
    {
        base.Init();
        RefreshAttackTargets();
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_StationCombat ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }

        RefreshAttackTargets();
    }

    private void RefreshAttackTargets()
    {
        if (Map?.attackTargetsCache == null)
            return;

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn guard = lord.ownedPawns[i];
            if (guard?.Spawned == true)
                Map.attackTargetsCache.UpdateTarget(guard);
        }

        List<Pawn> playerPawns = Map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
                Map.attackTargetsCache.UpdateTarget(playerPawns[i]);
        }
    }
}

public sealed class JobGiver_StationEngageHostiles : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_TransferStation comp = pawn?.Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null)
            return null;

        Pawn hostile = comp.FindNearestHostileToKingdom(pawn);
        if (hostile == null)
            return null;

        Verb verb = pawn.TryGetAttackVerb(hostile, allowManualCastWeapons: true);
        if (verb != null && !verb.verbProps.IsMeleeAttack && verb.CanHitTarget(hostile))
        {
            pawn.pather?.StopDead();
            Job shoot = JobMaker.MakeJob(JobDefOf.AttackStatic, hostile);
            shoot.expiryInterval = 180;
            shoot.checkOverrideOnExpire = true;
            return shoot;
        }

        if (pawn.CanReach(hostile, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
        {
            Job attack = JobMaker.MakeJob(JobDefOf.AttackMelee, hostile);
            attack.expiryInterval = 240;
            attack.checkOverrideOnExpire = true;
            attack.attackDoorIfTargetLost = true;
            return attack;
        }

        return null;
    }
}

public sealed class JobGiver_StationOfficerTask : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_TransferStation comp = pawn?.Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null || pawn != comp.Officer || comp.OfficerTaskMode == StationOfficerTaskMode.None)
            return null;

        if (comp.OfficerTaskMode == StationOfficerTaskMode.VerifyRadio)
        {
            Building_OutpostKingdomRadio radio = comp.OutpostRadio;
            if (radio == null || !radio.IsIntact)
            {
                comp.TickOfficerVerification(pawn, 0);
                return null;
            }

            if (pawn.Position.AdjacentTo8WayOrInside(radio.Position))
            {
                pawn.rotationTracker?.FaceTarget(radio);
                comp.TickOfficerVerification(pawn, 30);
                if (comp.OfficerTaskMode != StationOfficerTaskMode.VerifyRadio)
                    return null;
                Job wait = JobMaker.MakeJob(JobDefOf.Wait, 30);
                wait.checkOverrideOnExpire = true;
                return wait;
            }

            if (pawn.CanReach(radio, PathEndMode.Touch, Danger.Deadly))
            {
                Job gotoRadio = JobMaker.MakeJob(JobDefOf.Goto, radio);
                gotoRadio.locomotionUrgency = LocomotionUrgency.Jog;
                gotoRadio.expiryInterval = 300;
                return gotoRadio;
            }

            return null;
        }

        if (comp.OfficerTaskMode == StationOfficerTaskMode.UnlockBlueprintCrate)
        {
            Building_SupplyCrate crate = comp.BlueprintCrate;
            if (crate == null || !crate.Spawned)
            {
                comp.CompleteOfficerUnlockBlueprintCrate(pawn);
                return null;
            }

            if (pawn.Position.AdjacentTo8WayOrInside(crate.Position))
            {
                pawn.rotationTracker?.FaceTarget(crate);
                comp.CompleteOfficerUnlockBlueprintCrate(pawn);
                return null;
            }

            if (pawn.CanReach(crate, PathEndMode.Touch, Danger.Deadly))
            {
                Job gotoCrate = JobMaker.MakeJob(JobDefOf.Goto, crate);
                gotoCrate.locomotionUrgency = LocomotionUrgency.Jog;
                gotoCrate.expiryInterval = 300;
                return gotoCrate;
            }
        }

        return null;
    }
}

public sealed class JobGiver_StationPatrol : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        MapComponent_TransferStation comp = map?.GetComponent<MapComponent_TransferStation>();
        if (map == null || comp == null)
            return null;

        // Verification can switch to unlocking within this same think-tree pass.
        if (pawn == comp.Officer && comp.OfficerTaskMode != StationOfficerTaskMode.None)
            return JobMaker.MakeJob(JobDefOf.Wait, 15);

        IReadOnlyList<IntVec3> points = comp.PatrolPointsFor(pawn);
        if (points != null && points.Count > 0)
        {
            int start = Rand.Range(0, points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                IntVec3 candidate = points[(start + i) % points.Count];
                if (candidate != pawn.Position && candidate.InBounds(map) && candidate.Standable(map) &&
                    pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some))
                {
                    Job job = JobMaker.MakeJob(JobDefOf.GotoWander, candidate);
                    job.locomotionUrgency = LocomotionUrgency.Walk;
                    job.expiryInterval = 1800;
                    return job;
                }
            }
        }

        // Keep the officer out of the duty's unrestricted wander fallback.
        return pawn == comp.Officer ? JobMaker.MakeJob(JobDefOf.Wait, 60) : null;
    }
}

public sealed class JobGiver_StationKidnapColonists : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null)
            return null;

        // Already carrying a player colonist -> rush to map edge!
        if (pawn.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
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

        List<Pawn> colonists = map.mapPawns?.FreeColonistsSpawned;
        if (colonists == null || colonists.Count == 0)
            return null;

        // First prioritize kidnapping any downed colonist not yet reserved.
        Pawn bestDowned = null;
        float bestDownedDist = float.MaxValue;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn c = colonists[i];
            if (c == null || c.Dead || !c.Downed || !c.Spawned)
                continue;
            if (!pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Deadly))
                continue;

            float d = (c.Position - pawn.Position).LengthHorizontalSquared;
            if (d < bestDownedDist)
            {
                bestDownedDist = d;
                bestDowned = c;
            }
        }

        if (bestDowned != null && RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exitSpot))
        {
            Job kidnapJob = JobMaker.MakeJob(JobDefOf.Kidnap, bestDowned, exitSpot);
            kidnapJob.count = 1;
            return kidnapJob;
        }

        // Otherwise knock down the nearest standing player colonist (non-lethal via Harmony Pawn.Kill patch).
        Pawn bestStanding = null;
        float bestStandingDist = float.MaxValue;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn c = colonists[i];
            if (c == null || c.Dead || c.Downed || !c.Spawned)
                continue;
            if (!pawn.CanReach(c, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
                continue;

            float d = (c.Position - pawn.Position).LengthHorizontalSquared;
            if (d < bestStandingDist)
            {
                bestStandingDist = d;
                bestStanding = c;
            }
        }

        if (bestStanding != null)
        {
            Job attackJob = JobMaker.MakeJob(JobDefOf.AttackMelee, bestStanding);
            attackJob.maxNumMeleeAttacks = 1;
            attackJob.expiryInterval = Rand.Range(240, 480);
            attackJob.attackDoorIfTargetLost = true;
            attackJob.killIncappedTarget = false;
            return attackJob;
        }

        return null;
    }
}

public sealed class JobGiver_RunToOutpostRadio : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_TransferStation comp = pawn?.Map?.GetComponent<MapComponent_TransferStation>();
        Building_OutpostKingdomRadio radio = comp?.OutpostRadio;
        if (radio == null || !radio.IsIntact || comp.RadioSupportBlocked || comp.SupportCalled)
            return null;

        if (pawn.Position.AdjacentTo8WayOrInside(radio.Position))
        {
            if (radio.IsHacked)
                comp.NotifyRadioSupportBlockedByHack(pawn);
            else
                comp.TriggerKingdomSupport(pawn, viaRadio: true);
            return null;
        }

        if (pawn.CanReach(radio, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
        {
            Job job = JobMaker.MakeJob(JobDefOf.Goto, radio);
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            job.expiryInterval = 240;
            job.canBashDoors = true;
            return job;
        }

        return null;
    }
}

public sealed class JobGiver_StationHuntPlayer : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null)
            return null;

        List<Pawn> targets = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (targets == null || targets.Count == 0)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < targets.Count; i++)
        {
            Pawn candidate = targets[i];
            if (candidate == null || candidate.Dead || candidate.Downed || !candidate.Spawned)
                continue;
            if (!pawn.CanReach(candidate, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
                continue;

            float d = (candidate.Position - pawn.Position).LengthHorizontalSquared;
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = candidate;
            }
        }

        if (best == null)
            return null;

        Job job = JobMaker.MakeJob(JobDefOf.Goto, best);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        job.expiryInterval = 180;
        job.checkOverrideOnExpire = true;
        job.canBashDoors = true;
        return job;
    }
}

public sealed class FloatMenuOptionProvider_TalkToStationOfficer : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_TransferStationGuard guardLord ||
            !guardLord.CanTalkTo(clickedPawn))
        {
            return null;
        }

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_StationOfficerTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_DeserterSearch.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToStationOfficer;
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToStationOfficer : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_DeserterSearch.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_TransferStationGuard guardLord ||
            !guardLord.CanTalkTo(target));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_TransferStationGuard guardLord && guardLord.CanTalkTo(target))
                guardLord.OpenOfficerDialogue(pawn);
        });
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class TransferStationPatches
{
    static TransferStationPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(TransferStationPatches)).Patch();
    }

    // Disallow reforming caravan on Transfer Station regardless of map safety; player must exit via map edge.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanFormOrReformCaravanNow), MethodType.Getter)]
    private static void BlockCaravanReformProperty(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_TransferStation)
            __result = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanReformNow))]
    private static void BlockCaravanReformMethod(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_TransferStation)
            __result = false;
    }

    // Suppress normal goodwill loss when attacking Transfer Station guards; instead run the station's alarm/combat flow.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool HandleStationGuardDamaged(Pawn member, DamageInfo dinfo)
    {
        MapComponent_TransferStation comp = member?.Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null || !comp.IsStationGuard(member))
            return true;

        if (dinfo.Instigator?.Faction == Faction.OfPlayer && dinfo.Def.ExternalViolenceFor(member))
            comp.OnGuardAttackedByPlayer(member, dinfo);

        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressStationGuardDeathGoodwill(Pawn member, Map map)
    {
        Map resolvedMap = map ?? member?.MapHeld;
        MapComponent_TransferStation comp = resolvedMap?.GetComponent<MapComponent_TransferStation>();
        return comp == null || !comp.IsStationGuard(member);
    }

    // Suppress normal goodwill loss when attacking buildings on the Transfer Station; sight-checks handle it instead.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_BuildingTookDamage))]
    private static bool HandleStationBuildingDamaged(Building building, DamageInfo dinfo)
    {
        MapComponent_TransferStation comp = building?.Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null || !comp.IsTransferStationMap)
            return true;

        if (dinfo.Instigator is Pawn attacker && attacker.Faction == Faction.OfPlayer &&
            dinfo.Def.ExternalViolenceFor(building))
        {
            comp.OnBuildingAttackedByPlayer(attacker);
        }

        return false;
    }

    // Allow drafted player colonists to target neutral Transfer Station guards.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnGuards(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_TransferStationGuard)
            __result = true;
    }

    // Non-lethal knockdown during Kidnap mode (same pattern as Deserter).
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static bool PreventLethalKidnap(Pawn __instance, DamageInfo? dinfo)
    {
        if (dinfo?.Instigator is Pawn attacker &&
            attacker.GetLord()?.LordJob is LordJob_TransferStationGuard { IsKidnappingPlayer: true } &&
            __instance.IsFreeColonist &&
            !__instance.Dead)
        {
            HealthUtility.AdjustSeverity(__instance, HediffDefOf.Anesthetic, 1f);
            return false;
        }

        return true;
    }

    // Local combat hostility between Transfer Station guards (in Combat toil) and player pawns without forcing Kingdom hostility.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalCombatHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null || a.Destroyed || b.Destroyed)
            return;

        if (IsLocalCombatGuardVsPlayer(a, b) || IsLocalCombatGuardVsPlayer(b, a))
            __result = true;
    }

    private static bool IsLocalCombatGuardVsPlayer(Thing maybeGuard, Thing maybePlayer)
    {
        if (maybeGuard is not Pawn guard || maybePlayer.Faction?.IsPlayer != true)
            return false;

        return guard.GetLord()?.LordJob is LordJob_TransferStationGuard { IsCombatHostileToPlayer: true };
    }

    // Ensure AttackTargetFinder sees local-combat targets even when Ratkin Kingdom is still non-hostile.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeLocalCombatTargets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_TransferStation comp = map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null || !comp.IsTransferStationMap || comp.IsKingdomHostile)
            return;

        LordJob_TransferStationGuard guardLord = comp.FindGuardLordJob();
        if (guardLord == null || !guardLord.IsCombatHostileToPlayer)
            return;

        if (searcher is Pawn guard && comp.IsStationGuard(guard))
        {
            List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
            if (playerPawns != null)
            {
                for (int i = 0; i < playerPawns.Count; i++)
                {
                    Pawn target = playerPawns[i];
                    if (target != null && !target.Dead && !__result.Contains(target))
                        __result.Add(target);
                }
            }
        }
        else if (searcher.Faction == Faction.OfPlayer)
        {
            IReadOnlyList<Pawn> guards = comp.Guards;
            for (int i = 0; i < guards.Count; i++)
            {
                Pawn guardTarget = guards[i];
                if (guardTarget != null && guardTarget.Spawned && !guardTarget.Dead && !__result.Contains(guardTarget))
                    __result.Add(guardTarget);
            }
        }
    }

    // Pawn.Map is already null when a launched passenger gets Pawn.ExitMap.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(TravellingTransporters), nameof(TravellingTransporters.AddTransporter))]
    private static void TrackFlightExit(TravellingTransporters __instance, ActiveTransporterInfo contents,
        bool justLeftTheMap)
    {
        if (!justLeftTheMap || !__instance.IsPlayerControlled)
            return;

        foreach (Map map in Find.Maps)
        {
            if (map.Tile == __instance.Tile && map.Parent is Site_TransferStation station)
            {
                station.FindQuestPart()?.HandleFlightDeparture(__instance, contents);
                return;
            }
        }
    }

    // Track player pawns exiting the map via edge (blueprint pickup check + safe exit vs all kidnapped)
    // and guards exiting while carrying a colonist or fleeing.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static void TrackPawnExit(Pawn __instance)
    {
        MapComponent_TransferStation comp = __instance?.Map?.GetComponent<MapComponent_TransferStation>();
        if (comp == null || !comp.IsTransferStationMap)
            return;

        if (__instance.Faction == Faction.OfPlayer)
        {
            comp.NotifyPlayerPawnExitingMap(__instance);
        }
        else if (comp.IsStationGuard(__instance))
        {
            if (__instance.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
            {
                comp.NotifyColonistKidnapped(carried);
            }
            else if (__instance.MentalStateDef == MentalStateDefOf.PanicFlee ||
                     __instance.GetLord()?.CurLordToil is LordToil_PanicFlee ||
                     __instance.mindState?.duty?.def == DutyDefOf.ExitMapRandom ||
                     comp.CombatStarted)
            {
                comp.TriggerKingdomSupport(__instance, viaRadio: false);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(JobDriver_Kidnap), nameof(JobDriver_Kidnap.GetReport))]
    private static void UseStationKidnapReport(JobDriver_Kidnap __instance, ref string __result)
    {
        if (__instance.pawn?.GetLord()?.LordJob is LordJob_TransferStationGuard &&
            __instance.job?.targetA.Thing is Pawn victim &&
            JobDefOf.Kidnap?.reportString != null)
        {
            __result = JobUtility.GetResolvedJobReport(JobDefOf.Kidnap.reportString, victim);
        }
    }
}
