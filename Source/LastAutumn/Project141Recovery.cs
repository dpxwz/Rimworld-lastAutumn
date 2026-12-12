using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public enum SnakeInTheNestVariant
{
    KingdomArrestRebelsHostile = 0, // A1: Kingdom non-hostile, Rebels hostile
    KingdomArrestRebelsFriendly = 1, // A2: Kingdom non-hostile, Rebels non-hostile
    RebelExtraction = 2, // B: Kingdom hostile, Rebels non-hostile, Gray Accomplice succeeded
    ThreeWayIntercept = 3 // C: Kingdom hostile, Rebels hostile or Gray Accomplice not succeeded
}

public enum Project141NegotiationState
{
    None = 0,
    WaitingForPlayer = 1,
    Accepted = 2,
    Refused = 3
}

public sealed class QuestNode_Project141Recovery : QuestNode
{
    public SnakeInTheNestVariant variant = SnakeInTheNestVariant.KingdomArrestRebelsHostile;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_RatkinRebelArmy != null &&
        LastAutumnDefs.LastAutumn_Project141Site != null &&
        LastAutumnDefs.LastAutumn_Project141Ruins != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        string colonyName = Faction.OfPlayer?.Name ?? "Project 143";

        slate.Set("resolvedQuestName", "LastAutumn_Project141RecoveryName".Translate().RawText);
        string descKey = variant switch
        {
            SnakeInTheNestVariant.KingdomArrestRebelsHostile => "LastAutumn_Project141RecoveryDescriptionA1",
            SnakeInTheNestVariant.KingdomArrestRebelsFriendly => "LastAutumn_Project141RecoveryDescriptionA2",
            SnakeInTheNestVariant.RebelExtraction => "LastAutumn_Project141RecoveryDescriptionB",
            SnakeInTheNestVariant.ThreeWayIntercept => "LastAutumn_Project141RecoveryDescriptionC",
            _ => "LastAutumn_Project141RecoveryDescriptionA1"
        };
        slate.Set("resolvedQuestDescription", descKey.Translate(colonyName).RawText);

        if (variant == SnakeInTheNestVariant.RebelExtraction && rebels != null)
        {
            var extraFactionPart = new QuestPart_ExtraFaction
            {
                inSignalEnable = quest.InitiateSignal,
                extraFaction = new ExtraFaction(rebels, ExtraFactionType.HomeFaction),
                affectedPawns = new List<Pawn>()
            };
            quest.AddPart(extraFactionPart);
        }

        QuestPart_Project141Recovery part = quest.AddPart<QuestPart_Project141Recovery>();
        part.inSignalEnable = quest.InitiateSignal;
        part.variant = variant;
        part.kingdom = kingdom;
        part.rebels = rebels;
        part.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        part.shuttleTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("shuttle");
    }
}

public sealed class QuestPart_Project141Recovery : QuestPartActivable
{
    internal const int ShuttleArrivalDelayTicks = 12 * GenDate.TicksPerHour;
    internal const int ShuttleWaitDurationTicks = 72 * GenDate.TicksPerHour;
    internal const int DelayedDropTicks = 2 * GenDate.TicksPerDay;

    // Placeholder goodwill penalties.
    internal const int RefuseRebelsGoodwillPenalty = 50;
    internal const int HandedToRebelsKingdomGoodwillPenalty = 35;

    internal SnakeInTheNestVariant variant = SnakeInTheNestVariant.KingdomArrestRebelsHostile;
    internal Faction kingdom;
    internal Faction rebels;
    internal string siteTag;
    internal string shuttleTag;

    internal Site_Project141 site;
    internal Pawn engineer;
    internal List<Pawn> initialPawns = new();
    internal Thing threeWayBlueprint;
    internal Thing threeWayCore;

    private bool siteSpawned;
    private bool siteMapGenerated;
    private bool siteMapExited;
    private bool engineerExtractedAsTempColonist;
    private bool handedEngineerToRebels;
    private int shuttleArrivalTick = -1;
    private bool shuttleSpawned;
    private bool shuttleForcedAwayByFailure;
    private bool shuttleCompletedSuccessfully;

    internal Thing shuttleThing;
    internal TransportShip transportShip;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site?.Spawned == true)
                yield return site;

            if (shuttleThing != null && !shuttleThing.Destroyed && shuttleThing.Spawned)
                yield return shuttleThing;

            if (engineer != null && !engineer.Dead && !engineer.Destroyed)
            {
                if (engineer.Spawned)
                    yield return engineer;
                else if (engineer.GetCaravan() is Caravan caravan)
                    yield return caravan;
            }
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

    public override string DescriptionPart
    {
        get
        {
            if (quest?.State != QuestState.Ongoing || variant == SnakeInTheNestVariant.ThreeWayIntercept)
                return null;

            if (!shuttleSpawned && shuttleArrivalTick >= 0)
            {
                int ticksLeft = Math.Max(0, shuttleArrivalTick - Find.TickManager.TicksGame);
                string key = variant == SnakeInTheNestVariant.RebelExtraction
                    ? "LastAutumn_Project141StatusRebelShuttleCountdown"
                    : "LastAutumn_Project141StatusKingdomShuttleCountdown";
                return key.Translate(ticksLeft.ToStringTicksToPeriod()).RawText;
            }

            if (shuttleSpawned && !shuttleCompletedSuccessfully && engineer != null)
            {
                string key = variant == SnakeInTheNestVariant.RebelExtraction
                    ? "LastAutumn_Project141StatusRebelShuttleWaiting"
                    : "LastAutumn_Project141StatusKingdomShuttleWaiting";
                return key.Translate(ResolveEngineerName()).RawText;
            }

            return null;
        }
    }

    internal bool IsKingdomRoute =>
        variant == SnakeInTheNestVariant.KingdomArrestRebelsHostile ||
        variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly;

    internal bool IsRebelRoute => variant == SnakeInTheNestVariant.RebelExtraction;

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TrySpawnSite();
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (quest?.State != QuestState.Ongoing)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (!siteSpawned && (ticks - EnableTick) % GenDate.TicksPerHour == 0)
            TrySpawnSite();

        if (variant == SnakeInTheNestVariant.ThreeWayIntercept)
            return;

        if (ticks % 15 == 0)
        {
            if (IsKingdomRoute && !handedEngineerToRebels && LastAutumnCampaign.KingdomIsHostile)
            {
                FailQuestHostile(kingdom);
                return;
            }

            if (IsRebelRoute && LastAutumnCampaign.RebelsAreHostile)
            {
                FailQuestHostile(rebels);
                return;
            }

            if (siteMapGenerated && !shuttleCompletedSuccessfully && !handedEngineerToRebels && IsEngineerDeadOrLost())
            {
                FailQuestEngineerDead();
                return;
            }
        }

        if (!shuttleSpawned && shuttleArrivalTick >= 0 && ticks >= shuttleArrivalTick)
            TrySpawnPickupShuttle();
    }

    public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
    {
        base.Notify_PawnKilled(pawn, dinfo);
        if (quest?.State == QuestState.Ongoing &&
            variant != SnakeInTheNestVariant.ThreeWayIntercept &&
            !shuttleCompletedSuccessfully &&
            !handedEngineerToRebels &&
            pawn != null &&
            pawn == engineer)
        {
            FailQuestEngineerDead();
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (quest?.State != QuestState.Ongoing ||
            variant == SnakeInTheNestVariant.ThreeWayIntercept ||
            string.IsNullOrEmpty(shuttleTag))
        {
            return;
        }

        if (signal.tag == shuttleTag + ".SentSatisfied")
        {
            if (!shuttleForcedAwayByFailure)
                HandleShuttleSentSatisfied();
        }
        else if (signal.tag == shuttleTag + ".SentUnsatisfied")
        {
            if (!shuttleForcedAwayByFailure)
                FailQuestShuttleMissed();
        }
        else if (signal.tag == shuttleTag + ".Destroyed")
        {
            if (!shuttleForcedAwayByFailure)
                FailQuestShuttleDestroyed();
        }
    }

    private void TrySpawnSite()
    {
        if (siteSpawned)
            return;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 2, 12,
                selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                    Find.WorldReachability.CanReach(home.Tile, t)))
        {
            return;
        }

        site = (Site_Project141)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_Project141Ruins,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_Project141Site);
        site.doorsAlwaysOpenForPlayerPawns = true;
        site.forceRemoveWorldObjectWhenMapRemoved = true;
        site.linkedQuest = quest;
        site.variant = variant;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
        siteSpawned = true;
    }

    internal void RegisterSiteContents(Pawn spawnedEngineer, List<Pawn> spawnedAllies, Thing blueprint, Thing core)
    {
        siteMapGenerated = true;
        engineer = spawnedEngineer;
        initialPawns = spawnedAllies != null ? new List<Pawn>(spawnedAllies) : new List<Pawn>();
        threeWayBlueprint = blueprint;
        threeWayCore = core;
    }

    internal bool IsWaitingEngineerForB(Pawn pawn) =>
        quest?.State == QuestState.Ongoing &&
        variant == SnakeInTheNestVariant.RebelExtraction &&
        !engineerExtractedAsTempColonist &&
        pawn != null &&
        pawn == engineer &&
        !pawn.Dead &&
        !pawn.Destroyed &&
        pawn.Faction != Faction.OfPlayer;

    internal bool IsExtractedTempColonist(Pawn pawn) =>
        quest?.State == QuestState.Ongoing &&
        variant == SnakeInTheNestVariant.RebelExtraction &&
        engineerExtractedAsTempColonist &&
        pawn != null &&
        pawn == engineer &&
        pawn.Faction == Faction.OfPlayer;

    internal bool IsProtectedArrestTarget(Pawn pawn) =>
        quest?.State == QuestState.Ongoing &&
        IsKingdomRoute &&
        !handedEngineerToRebels &&
        !shuttleCompletedSuccessfully &&
        pawn != null &&
        pawn == engineer &&
        !pawn.IsPrisonerOfColony;

    internal bool ExtractEngineerForRebels(Pawn target)
    {
        if (!IsWaitingEngineerForB(target))
            return false;

        Map map = target.Map;
        PawnKindDef originalKind = target.kindDef;
        string originalTitle = target.story?.title;

        target.GetLord()?.Notify_PawnLost(target, PawnLostCondition.ChangedFaction);
        target.SetFaction(Faction.OfPlayer);
        if (originalKind != null && target.kindDef != originalKind)
            target.ChangeKind(originalKind);
        if (target.story != null && !originalTitle.NullOrEmpty())
            target.story.title = originalTitle;

        engineerExtractedAsTempColonist = true;

        QuestPart_ExtraFaction extraFactionPart = quest.GetFirstPartOfType<QuestPart_ExtraFaction>();
        if (extraFactionPart != null)
            extraFactionPart.affectedPawns.AddUnique(target);

        Messages.Message(
            "LastAutumn_Project141ExtractedEngineerMsg".Translate(target.LabelShort),
            target,
            MessageTypeDefOf.PositiveEvent);

        map?.GetComponent<MapComponent_Project141>()?.TriggerKingdomAmbushForB();
        return true;
    }

    internal void HandleA2AcceptedHandover(Pawn negotiator, Map map)
    {
        if (quest?.State != QuestState.Ongoing || variant != SnakeInTheNestVariant.KingdomArrestRebelsFriendly || handedEngineerToRebels)
            return;

        handedEngineerToRebels = true;

        Faction rebelFac = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        Faction kingdomFac = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();

        if (engineer != null && !engineer.Dead && !engineer.Destroyed)
        {
            if (engineer.ParentHolder is Pawn_CarryTracker carrier)
                carrier.TryDropCarriedThing(carrier.pawn.Position, ThingPlaceMode.Near, out _);

            if (engineer.IsPrisoner || engineer.guest != null)
                engineer.guest?.SetGuestStatus(null);

            if (rebelFac != null && engineer.Faction != rebelFac)
                engineer.SetFaction(rebelFac);

            engineer.jobs?.StopAll();
        }

        map?.GetComponent<MapComponent_Project141>()?.OnA2NegotiationAccepted(engineer);

        int goodwillDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
            kingdomFac,
            -HandedToRebelsKingdomGoodwillPenalty,
            reason: LastAutumnDefs.LastAutumn_Project141HandedToRebels,
            canSendMessage: false,
            canSendHostilityLetter: true);

        ScheduleDelayedRebelRewardDrop(fromA2Handover: true);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141A2HandedOverLabel".Translate(),
            "LastAutumn_Project141A2HandedOverText".Translate(ResolveEngineerName(), goodwillDelta),
            LetterDefOf.NegativeEvent,
            engineer != null && engineer.Spawned ? new LookTargets(engineer) : LookTargets.Invalid,
            relatedFaction: kingdomFac,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void HandleA2RefusedHandover(bool leftMapWithoutTalking, Map map)
    {
        if (quest?.State != QuestState.Ongoing || variant != SnakeInTheNestVariant.KingdomArrestRebelsFriendly)
            return;

        Faction rebelFac = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        int goodwillDelta = LastAutumnCampaign.TryAffectRebelGoodwill(
            -RefuseRebelsGoodwillPenalty,
            LastAutumnDefs.LastAutumn_Project141RefusedRebels,
            preferredRebels: rebelFac);

        if (leftMapWithoutTalking)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141A2IgnoredRebelsLabel".Translate(),
                "LastAutumn_Project141A2IgnoredRebelsText".Translate(goodwillDelta),
                LetterDefOf.NegativeEvent,
                LookTargets.Invalid,
                relatedFaction: rebelFac,
                quest: quest);
        }
        else
        {
            map?.GetComponent<MapComponent_Project141>()?.OnA2NegotiationRefused();
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141A2RefusedRebelsLabel".Translate(),
                "LastAutumn_Project141A2RefusedRebelsText".Translate(goodwillDelta),
                LetterDefOf.ThreatBig,
                map != null ? new LookTargets(map.Center, map) : LookTargets.Invalid,
                relatedFaction: rebelFac,
                quest: quest);
        }
    }

    internal bool IsEngineerOnMap(Map map) =>
        engineer != null && !engineer.Dead && !engineer.Destroyed && engineer.MapHeld == map;

    internal bool IsEngineerSecuredByPlayerOutside(Map removedMap)
    {
        if (engineer == null || engineer.Dead || engineer.Destroyed || engineer.Discarded)
            return false;
        if (engineer.MapHeld == removedMap)
            return false;

        if (IsKingdomRoute)
        {
            if (engineer.IsPrisonerOfColony)
                return true;
            if (engineer.GetCaravan() is Caravan caravan && caravan.Faction == Faction.OfPlayer)
                return true;
            if (engineer.MapHeld != null && engineer.MapHeld.IsPlayerHome)
                return true;
            return false;
        }

        if (IsRebelRoute)
        {
            return engineer.Faction == Faction.OfPlayer &&
                (engineer.GetCaravan() != null || engineer.MapHeld?.IsPlayerHome == true);
        }

        return false;
    }

    internal bool AreThreeWayRewardsExtractedFromMap(Map map)
    {
        bool blueprintTaken = threeWayBlueprint != null && !threeWayBlueprint.Destroyed && threeWayBlueprint.MapHeld != map;
        bool coreTaken = threeWayCore != null && !threeWayCore.Destroyed && threeWayCore.MapHeld != map;
        return blueprintTaken && coreTaken;
    }

    internal void HandleSiteMapRemoved(
        Map removedMap,
        bool engineerLeftOnMap,
        bool a2IgnoredNegotiator,
        bool threeWayRewardsExtracted)
    {
        if (siteMapExited || quest?.State != QuestState.Ongoing)
            return;

        siteMapExited = true;

        if (variant == SnakeInTheNestVariant.ThreeWayIntercept)
        {
            if (threeWayRewardsExtracted)
            {
                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project141CSuccessLabel".Translate(),
                    "LastAutumn_Project141CSuccessText".Translate(),
                    LetterDefOf.PositiveEvent,
                    LookTargets.Invalid,
                    quest: quest);
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            }
            else
            {
                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project141CFailLabel".Translate(),
                    "LastAutumn_Project141CFailText".Translate(),
                    LetterDefOf.NeutralEvent,
                    LookTargets.Invalid,
                    quest: quest);
                quest.End(QuestEndOutcome.Fail, sendLetter: false);
            }
            return;
        }

        if (handedEngineerToRebels)
            return;

        if (variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly && a2IgnoredNegotiator)
            HandleA2RefusedHandover(leftMapWithoutTalking: true, map: null);

        if (engineerLeftOnMap || !IsEngineerSecuredByPlayerOutside(removedMap))
        {
            FailQuestEngineerAbandoned();
            return;
        }

        shuttleArrivalTick = Find.TickManager.TicksGame + ShuttleArrivalDelayTicks;
        Faction shuttleFac = IsRebelRoute
            ? (rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction())
            : (kingdom ?? LastAutumnCampaign.GetOrCreateKingdom());

        string labelKey = IsRebelRoute
            ? "LastAutumn_Project141RebelShuttleScheduledLabel"
            : "LastAutumn_Project141KingdomShuttleScheduledLabel";
        string textKey = IsRebelRoute
            ? "LastAutumn_Project141RebelShuttleScheduledText"
            : "LastAutumn_Project141KingdomShuttleScheduledText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(ResolveEngineerName()),
            LetterDefOf.PositiveEvent,
            engineer?.GetCaravan() is Caravan c ? new LookTargets(c) : LookTargets.Invalid,
            relatedFaction: shuttleFac,
            quest: quest);
    }

    private void TrySpawnPickupShuttle()
    {
        if (shuttleSpawned || quest?.State != QuestState.Ongoing)
            return;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null)
            return;

        ThingDef shuttleDef = ThingDefOf.Shuttle;
        TransportShipDef shipDef = TransportShipDefOf.Ship_Shuttle;
        if (shuttleDef == null || shipDef == null)
        {
            Log.Error("[Last Autumn] Project 141 could not resolve Shuttle / Ship_Shuttle defs.");
            return;
        }

        Faction fac = IsRebelRoute
            ? (rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction())
            : (kingdom ?? LastAutumnCampaign.GetOrCreateKingdom());

        shuttleThing = ThingMaker.MakeThing(shuttleDef);
        CompShuttle compShuttle = shuttleThing.TryGetComp<CompShuttle>();
        if (compShuttle == null)
        {
            shuttleThing.Destroy();
            shuttleThing = null;
            return;
        }

        compShuttle.requiredPawns = engineer != null ? new List<Pawn> { engineer } : new List<Pawn>();
        compShuttle.acceptColonists = false;
        compShuttle.onlyAcceptColonists = false;
        compShuttle.allowSlaves = false;
        QuestUtility.AddQuestTag(ref shuttleThing.questTags, shuttleTag);

        transportShip = TransportShipMaker.MakeTransportShip(shipDef, null, shuttleThing);
        compShuttle.shipParent = transportShip;
        QuestUtility.AddQuestTag(ref transportShip.questTags, shuttleTag);

        IntVec3 landingSpot = DropCellFinder.GetBestShuttleLandingSpot(home, fac ?? Faction.OfPlayer);
        if (!landingSpot.IsValid)
            landingSpot = DropCellFinder.TradeDropSpot(home);

        var arrive = (ShipJob_Arrive)ShipJobMaker.MakeShipJob(ShipJobDefOf.Arrive);
        arrive.cell = landingSpot;
        arrive.mapParent = home.Parent;
        arrive.factionForArrival = fac;
        transportShip.AddJob(arrive);

        var wait = (ShipJob_WaitTime)ShipJobMaker.MakeShipJob(ShipJobDefOf.WaitTime);
        wait.duration = ShuttleWaitDurationTicks;
        wait.leaveImmediatelyWhenSatisfied = false;
        wait.showGizmos = true;
        transportShip.AddJob(wait);

        var flyAway = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
        flyAway.dropMode = TransportShipDropMode.All;
        transportShip.AddJob(flyAway);

        transportShip.Start();
        shuttleSpawned = true;

        string labelKey = IsRebelRoute
            ? "LastAutumn_Project141RebelShuttleArrivedLabel"
            : "LastAutumn_Project141KingdomShuttleArrivedLabel";
        string textKey = IsRebelRoute
            ? "LastAutumn_Project141RebelShuttleArrivedText"
            : "LastAutumn_Project141KingdomShuttleArrivedText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(ResolveEngineerName()),
            LetterDefOf.PositiveEvent,
            new LookTargets(landingSpot, home),
            relatedFaction: fac,
            quest: quest);
    }

    private void HandleShuttleSentSatisfied()
    {
        shuttleCompletedSuccessfully = true;

        if (IsKingdomRoute)
        {
            Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
            IntVec3 dropSpot = IntVec3.Invalid;
            if (home != null)
                dropSpot = SnakeInTheNestDropUtility.DropChapter3BlueprintAndCore(home);

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141KingdomSuccessLabel".Translate(),
                "LastAutumn_Project141KingdomSuccessText".Translate(ResolveEngineerName()),
                LetterDefOf.PositiveEvent,
                dropSpot.IsValid && home != null ? new LookTargets(dropSpot, home) : LookTargets.Invalid,
                relatedFaction: kingdom,
                quest: quest);

            quest.End(QuestEndOutcome.Success, sendLetter: false);
            return;
        }

        if (IsRebelRoute)
        {
            ScheduleDelayedRebelRewardDrop(fromA2Handover: false);

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141RebelSuccessLabel".Translate(),
                "LastAutumn_Project141RebelSuccessText".Translate(ResolveEngineerName()),
                LetterDefOf.PositiveEvent,
                LookTargets.Invalid,
                relatedFaction: rebels,
                quest: quest);

            quest.End(QuestEndOutcome.Success, sendLetter: false);
        }
    }

    private void ScheduleDelayedRebelRewardDrop(bool fromA2Handover)
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;

        Map home = campaign.Tower?.Map ?? Find.AnyPlayerHomeMap;
        campaign.AddPendingSnakeInTheNestDrop(new PendingSnakeInTheNestDrop
        {
            deliverTick = Find.TickManager.TicksGame + DelayedDropTicks,
            targetMapParent = home?.Parent,
            fromA2Handover = fromA2Handover
        });
    }

    private void FailQuestEngineerDead()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseTempColonistIfNeeded();

        Faction related = IsRebelRoute ? rebels : kingdom;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141FailEngineerDeadLabel".Translate(),
            "LastAutumn_Project141FailEngineerDeadText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: related,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestEngineerAbandoned()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseTempColonistIfNeeded();

        Faction related = IsRebelRoute ? rebels : kingdom;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141FailEngineerAbandonedLabel".Translate(),
            "LastAutumn_Project141FailEngineerAbandonedText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: related,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestShuttleMissed()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ReleaseTempColonistIfNeeded();

        Faction related = IsRebelRoute ? rebels : kingdom;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141FailShuttleMissedLabel".Translate(),
            "LastAutumn_Project141FailShuttleMissedText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: related,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestShuttleDestroyed()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ReleaseTempColonistIfNeeded();

        Faction related = IsRebelRoute ? rebels : kingdom;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141FailShuttleDestroyedLabel".Translate(),
            "LastAutumn_Project141FailShuttleDestroyedText".Translate(),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: related,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestHostile(Faction hostileFaction)
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseTempColonistIfNeeded();

        string labelKey = IsRebelRoute
            ? "LastAutumn_Project141FailRebelsHostileLabel"
            : "LastAutumn_Project141FailKingdomHostileLabel";
        string textKey = IsRebelRoute
            ? "LastAutumn_Project141FailRebelsHostileText"
            : "LastAutumn_Project141FailKingdomHostileText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: hostileFaction,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void ForceShuttleAway()
    {
        shuttleForcedAwayByFailure = true;
        shuttleArrivalTick = -1;

        if (transportShip == null || transportShip.Disposed)
            return;

        var unload = (ShipJob_Unload)ShipJobMaker.MakeShipJob(ShipJobDefOf.Unload);
        unload.dropMode = TransportShipDropMode.All;
        var flyAway = (ShipJob_FlyAway)ShipJobMaker.MakeShipJob(ShipJobDefOf.FlyAway);
        flyAway.dropMode = TransportShipDropMode.All;

        transportShip.ForceJob(unload);
        transportShip.AddJob(flyAway);
    }

    private void ReleaseTempColonistIfNeeded()
    {
        if (!IsRebelRoute || !engineerExtractedAsTempColonist || engineer == null || engineer.Dead || engineer.Destroyed)
            return;
        if (engineer.Faction != Faction.OfPlayer)
            return;

        Caravan c = engineer.GetCaravan();
        LeaveQuestPartUtility.MakePawnsLeave(new List<Pawn> { engineer }, sendLetter: false, quest, wakeUp: engineer.Spawned);
        if (c != null && !c.Destroyed && c.PawnsListForReading.Count == 0)
            c.Destroy();
    }

    private bool IsEngineerDeadOrLost() =>
        engineer == null || engineer.Dead || engineer.Destroyed || engineer.Discarded;

    internal string ResolveEngineerName() =>
        engineer?.Name?.ToStringShort ?? engineer?.LabelShort ?? "LastAutumn_EngineerTitle".Translate().RawText;

    public override void Cleanup()
    {
        base.Cleanup();

        if (!shuttleCompletedSuccessfully)
            ReleaseTempColonistIfNeeded();

        if (site != null && !site.HasMap)
            QuestPart_DestroyWorldObject.TryRemove(site);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref variant, "variant", SnakeInTheNestVariant.KingdomArrestRebelsHostile);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_Values.Look(ref siteTag, "siteTag");
        Scribe_Values.Look(ref shuttleTag, "shuttleTag");
        Scribe_References.Look(ref site, "site");
        Scribe_References.Look(ref engineer, "engineer");
        Scribe_Collections.Look(ref initialPawns, "initialPawns", LookMode.Reference);
        Scribe_References.Look(ref threeWayBlueprint, "threeWayBlueprint");
        Scribe_References.Look(ref threeWayCore, "threeWayCore");
        Scribe_Values.Look(ref siteSpawned, "siteSpawned", false);
        Scribe_Values.Look(ref siteMapGenerated, "siteMapGenerated", false);
        Scribe_Values.Look(ref siteMapExited, "siteMapExited", false);
        Scribe_Values.Look(ref engineerExtractedAsTempColonist, "engineerExtractedAsTempColonist", false);
        Scribe_Values.Look(ref handedEngineerToRebels, "handedEngineerToRebels", false);
        Scribe_Values.Look(ref shuttleArrivalTick, "shuttleArrivalTick", -1);
        Scribe_Values.Look(ref shuttleSpawned, "shuttleSpawned", false);
        Scribe_Values.Look(ref shuttleForcedAwayByFailure, "shuttleForcedAwayByFailure", false);
        Scribe_Values.Look(ref shuttleCompletedSuccessfully, "shuttleCompletedSuccessfully", false);
        Scribe_References.Look(ref shuttleThing, "shuttleThing");
        Scribe_References.Look(ref transportShip, "transportShip");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            initialPawns ??= new List<Pawn>();
            initialPawns.RemoveAll(p => p == null);

            if (site != null)
            {
                site.linkedQuest = quest;
                site.variant = variant;
                site.forceRemoveWorldObjectWhenMapRemoved = true;
            }
        }
    }
}

public sealed class Site_Project141 : Site
{
    internal Quest linkedQuest;
    internal SnakeInTheNestVariant variant = SnakeInTheNestVariant.KingdomArrestRebelsHostile;

    private bool pendingExitSnapshot;
    private bool snapshotEngineerOnMap;
    private bool snapshotA2IgnoredNegotiator;
    private bool snapshotThreeWayRewardsExtracted;

    public override AcceptanceReport CanBeSettled => false;

    internal QuestPart_Project141Recovery FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_Project141Recovery part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_Project141Recovery candidate) &&
                    candidate.site == this)
                {
                    linkedQuest = quests[i];
                    return candidate;
                }
            }
        }

        return null;
    }

    public override void PostMapGenerate()
    {
        base.PostMapGenerate();
        if (variant == SnakeInTheNestVariant.ThreeWayIntercept)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141CEntryLabel".Translate(),
                "LastAutumn_Project141CEntryText".Translate(),
                LetterDefOf.ThreatBig,
                new LookTargets(Map.Center, Map),
                quest: linkedQuest);
        }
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

        QuestPart_Project141Recovery questPart = FindQuestPart();
        MapComponent_Project141 comp = Map.GetComponent<MapComponent_Project141>();
        if (questPart != null)
        {
            pendingExitSnapshot = true;
            snapshotEngineerOnMap = questPart.IsEngineerOnMap(Map);
            snapshotA2IgnoredNegotiator = comp != null && comp.IsWaitingForA2Negotiation;
            snapshotThreeWayRewardsExtracted = questPart.AreThreeWayRewardsExtractedFromMap(Map);
        }

        alsoRemoveWorldObject = true;
        return true;
    }

    public override void Notify_MyMapRemoved(Map map)
    {
        base.Notify_MyMapRemoved(map);
        QuestPart_Project141Recovery questPart = FindQuestPart();
        if (questPart == null)
            return;

        bool engineerOnMap = pendingExitSnapshot ? snapshotEngineerOnMap : questPart.IsEngineerOnMap(map);
        bool a2Ignored = pendingExitSnapshot && snapshotA2IgnoredNegotiator;
        bool threeWayExtracted = pendingExitSnapshot ? snapshotThreeWayRewardsExtracted : questPart.AreThreeWayRewardsExtractedFromMap(map);
        pendingExitSnapshot = false;

        questPart.HandleSiteMapRemoved(map, engineerOnMap, a2Ignored, threeWayExtracted);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
        Scribe_Values.Look(ref variant, "variant", SnakeInTheNestVariant.KingdomArrestRebelsHostile);
    }
}

public sealed class MapComponent_Project141 : MapComponent
{
    private const float PlaceholderAmbushThreatFactor = 0.85f;
    private const float PlaceholderAmbushMinPoints = 450f;
    private const float PlaceholderAmbushMaxPoints = 1600f;

    private bool isProject141Map;
    private SnakeInTheNestVariant variant = SnakeInTheNestVariant.KingdomArrestRebelsHostile;
    private Site_Project141 site;
    private IntVec3 ruinsCenter;

    private Pawn engineer;
    private List<Pawn> initialBodyguards = new();
    private List<Pawn> localHostilePawns = new();
    private bool localHostilityActive;

    private bool captureOrExtractTriggered;
    private List<Pawn> ambushPawns = new();
    private bool ambushDefeated;

    private Project141NegotiationState negotiationState = Project141NegotiationState.None;
    private Pawn negotiator;
    private List<Pawn> negotiationSquad = new();

    private List<Pawn> threeWayKingdomPawns = new();
    private List<Pawn> threeWayRebelPawns = new();
    private Thing threeWayBlueprint;
    private Thing threeWayCore;

    public MapComponent_Project141(Map map) : base(map) { }

    internal bool IsProject141Map => isProject141Map;
    internal SnakeInTheNestVariant Variant => variant;
    internal Pawn Engineer => engineer;
    internal bool LocalHostilityActive => localHostilityActive;
    internal bool IsWaitingForA2Negotiation =>
        variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly &&
        negotiationState == Project141NegotiationState.WaitingForPlayer;
    internal IReadOnlyList<Pawn> LocalHostilePawns => localHostilePawns;

    internal bool ShouldBlockCaravanReform
    {
        get
        {
            if (!isProject141Map)
                return false;

            return variant switch
            {
                SnakeInTheNestVariant.KingdomArrestRebelsHostile =>
                    !captureOrExtractTriggered || !ambushDefeated,

                SnakeInTheNestVariant.KingdomArrestRebelsFriendly =>
                    negotiationState switch
                    {
                        Project141NegotiationState.WaitingForPlayer => false,
                        Project141NegotiationState.Accepted => false,
                        Project141NegotiationState.Refused => !ambushDefeated,
                        _ => !captureOrExtractTriggered || !ambushDefeated
                    },

                SnakeInTheNestVariant.RebelExtraction =>
                    !captureOrExtractTriggered || !ambushDefeated,

                SnakeInTheNestVariant.ThreeWayIntercept => false,
                _ => false
            };
        }
    }

    internal void InitializeForSite(
        Site_Project141 siteParent,
        QuestPart_Project141Recovery questPart,
        SnakeInTheNestVariant chosenVariant,
        IntVec3 center)
    {
        isProject141Map = true;
        site = siteParent;
        variant = chosenVariant;
        ruinsCenter = center;
    }

    internal void RegisterInitialDefenders(Pawn targetEngineer, List<Pawn> bodyguards, bool useLocalHostility)
    {
        engineer = targetEngineer;
        initialBodyguards = bodyguards != null ? new List<Pawn>(bodyguards) : new List<Pawn>();
        localHostilePawns.Clear();
        localHostilityActive = useLocalHostility;
        if (useLocalHostility)
        {
            if (engineer != null)
                localHostilePawns.AddUnique(engineer);
            for (int i = 0; i < initialBodyguards.Count; i++)
            {
                if (initialBodyguards[i] != null)
                    localHostilePawns.AddUnique(initialBodyguards[i]);
            }
        }
    }

    internal void RegisterWaitingEngineer(Pawn targetEngineer)
    {
        engineer = targetEngineer;
        localHostilePawns.Clear();
        localHostilityActive = false;
    }

    internal void RegisterThreeWayForces(
        Pawn targetEngineer,
        List<Pawn> kingdomForce,
        List<Pawn> rebelForce,
        Thing blueprint,
        Thing core)
    {
        engineer = targetEngineer;
        threeWayKingdomPawns = kingdomForce != null ? new List<Pawn>(kingdomForce) : new List<Pawn>();
        threeWayRebelPawns = rebelForce != null ? new List<Pawn>(rebelForce) : new List<Pawn>();
        threeWayBlueprint = blueprint;
        threeWayCore = core;
    }

    internal QuestPart_Project141Recovery FindQuestPart() =>
        site?.FindQuestPart() ?? (map?.Parent as Site_Project141)?.FindQuestPart();

    internal bool IsLocalHostilePawn(Pawn pawn)
    {
        if (!isProject141Map || !localHostilityActive || pawn == null || pawn.Dead || pawn.Destroyed)
            return false;
        if (pawn.IsPrisoner || pawn.Faction == Faction.OfPlayer)
            return false;
        return localHostilePawns.Contains(pawn);
    }

    internal bool ShouldSuppressRebelGoodwill(Pawn pawn)
    {
        if (!isProject141Map || variant != SnakeInTheNestVariant.KingdomArrestRebelsFriendly || pawn == null)
            return false;
        // Suppress goodwill changes caused by fighting/capturing the initial local-hostile engineer + bodyguards
        // (and refused squad whose goodwill penalty is already applied explicitly by the quest).
        return pawn == engineer || initialBodyguards.Contains(pawn) ||
            (negotiationState == Project141NegotiationState.Refused && negotiationSquad.Contains(pawn));
    }

    internal bool IsPeacefulNegotiationSquadMember(Pawn pawn) =>
        isProject141Map &&
        variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly &&
        negotiationState == Project141NegotiationState.WaitingForPlayer &&
        pawn != null &&
        negotiationSquad.Contains(pawn);

    internal void OnNegotiationSquadAttackedByPlayer()
    {
        if (!IsWaitingForA2Negotiation)
            return;

        FindQuestPart()?.HandleA2RefusedHandover(leftMapWithoutTalking: false, map: map);
    }

    public override void MapComponentTick()
    {
        base.MapComponentTick();
        if (!isProject141Map || Find.TickManager.TicksGame % 15 != 0)
            return;

        if ((variant == SnakeInTheNestVariant.KingdomArrestRebelsHostile ||
             variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly) &&
            !captureOrExtractTriggered &&
            engineer != null &&
            !engineer.Dead &&
            !engineer.Destroyed &&
            IsEngineerCapturedOrCarriedByPlayer(engineer))
        {
            OnEngineerCaptured();
        }

        if (variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly &&
            negotiationState == Project141NegotiationState.WaitingForPlayer)
        {
            TickA2NegotiatorStatus();
        }

        if (captureOrExtractTriggered && !ambushDefeated && ambushPawns.Count > 0)
        {
            if (AreAllAmbushPawnsNeutralized())
            {
                ambushDefeated = true;
                Messages.Message(
                    "LastAutumn_Project141AmbushDefeatedMsg".Translate(),
                    MessageTypeDefOf.PositiveEvent);
            }
        }
    }

    internal void NotifyEngineerBecamePrisoner(Pawn pawn)
    {
        if (!isProject141Map || captureOrExtractTriggered || pawn == null || pawn != engineer)
            return;

        if (variant == SnakeInTheNestVariant.KingdomArrestRebelsHostile ||
            variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly)
        {
            OnEngineerCaptured();
        }
    }

    private static bool IsEngineerCapturedOrCarriedByPlayer(Pawn target)
    {
        if (target.IsPrisonerOfColony)
            return true;

        if (target.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn?.Faction == Faction.OfPlayer)
        {
            JobDef jobDef = carrier.pawn.CurJobDef;
            if (jobDef == JobDefOf.Capture || jobDef == JobDefOf.Arrest || jobDef == JobDefOf.TakeToBedToOperate ||
                jobDef == JobDefOf.HaulToCell || jobDef == JobDefOf.EscortPrisonerToBed || jobDef == null)
            {
                return true;
            }
            return true;
        }

        return false;
    }

    private void OnEngineerCaptured()
    {
        if (captureOrExtractTriggered)
            return;

        captureOrExtractTriggered = true;
        // Stop treating the captured engineer as locally hostile once captured.
        if (engineer != null)
            localHostilePawns.Remove(engineer);

        Faction rebels = FindQuestPart()?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        if (rebels == null)
        {
            ambushDefeated = true;
            return;
        }

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        float basePoints = home != null ? StorytellerUtility.DefaultThreatPointsNow(home) : 800f;
        float raidPoints = Mathf.Clamp(basePoints * PlaceholderAmbushThreatFactor, PlaceholderAmbushMinPoints, PlaceholderAmbushMaxPoints);

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Hostile))
            entryCell = CellFinder.RandomEdgeCell(map);

        if (variant == SnakeInTheNestVariant.KingdomArrestRebelsHostile)
        {
            List<Pawn> raiders = Project141Utility.SpawnCombatGroupAtEdge(map, rebels, raidPoints, entryCell, minCount: 4, maxCount: 10);
            ambushPawns.Clear();
            ambushPawns.AddRange(raiders);

            if (raiders.Count > 0)
            {
                LordMaker.MakeNewLord(
                    rebels,
                    new LordJob_AssaultColony(rebels, canKidnap: false, canTimeoutOrFlee: true, sappers: false, useAvoidGridSmart: true, canSteal: false),
                    map,
                    raiders);
            }
            else
            {
                ambushDefeated = true;
            }

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141A1RebelRaidLabel".Translate(),
                "LastAutumn_Project141A1RebelRaidText".Translate(),
                LetterDefOf.ThreatBig,
                raiders.Count > 0 ? new LookTargets(raiders) : new LookTargets(entryCell, map),
                relatedFaction: rebels,
                quest: FindQuestPart()?.quest);
            return;
        }

        if (variant == SnakeInTheNestVariant.KingdomArrestRebelsFriendly)
        {
            List<Pawn> squad = Project141Utility.SpawnCombatGroupAtEdge(map, rebels, raidPoints, entryCell, minCount: 4, maxCount: 9);
            negotiationSquad.Clear();
            negotiationSquad.AddRange(squad);

            if (squad.Count == 0)
            {
                ambushDefeated = true;
                return;
            }

            negotiator = SelectNegotiator(squad);
            negotiationState = Project141NegotiationState.WaitingForPlayer;

            IntVec3 meetSpot = FindNegotiationSpot(entryCell);
            LordMaker.MakeNewLord(
                rebels,
                new LordJob_Project141RebelNegotiation(rebels, negotiator, meetSpot),
                map,
                squad);

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project141A2RebelArrivalLabel".Translate(),
                "LastAutumn_Project141A2RebelArrivalText".Translate(negotiator?.LabelShort ?? ""),
                LetterDefOf.NeutralEvent,
                negotiator != null ? new LookTargets(negotiator) : new LookTargets(squad),
                relatedFaction: rebels,
                quest: FindQuestPart()?.quest);
        }
    }

    internal void TriggerKingdomAmbushForB()
    {
        if (captureOrExtractTriggered)
            return;

        captureOrExtractTriggered = true;
        Faction kingdom = FindQuestPart()?.kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            ambushDefeated = true;
            return;
        }

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        float basePoints = home != null ? StorytellerUtility.DefaultThreatPointsNow(home) : 800f;
        float raidPoints = Mathf.Clamp(basePoints * PlaceholderAmbushThreatFactor, PlaceholderAmbushMinPoints, PlaceholderAmbushMaxPoints);

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entryCell, map, CellFinder.EdgeRoadChance_Hostile))
            entryCell = CellFinder.RandomEdgeCell(map);

        List<Pawn> raiders = Project141Utility.SpawnCombatGroupAtEdge(map, kingdom, raidPoints, entryCell, minCount: 4, maxCount: 10);
        ambushPawns.Clear();
        ambushPawns.AddRange(raiders);

        if (raiders.Count > 0)
        {
            LordMaker.MakeNewLord(
                kingdom,
                new LordJob_AssaultColony(kingdom, canKidnap: false, canTimeoutOrFlee: true, sappers: false, useAvoidGridSmart: true, canSteal: false),
                map,
                raiders);
        }
        else
        {
            ambushDefeated = true;
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project141BKingdomAmbushLabel".Translate(),
            "LastAutumn_Project141BKingdomAmbushText".Translate(),
            LetterDefOf.ThreatBig,
            raiders.Count > 0 ? new LookTargets(raiders) : new LookTargets(entryCell, map),
            relatedFaction: kingdom,
            quest: FindQuestPart()?.quest);
    }

    internal void OnA2NegotiationAccepted(Pawn handedEngineer)
    {
        negotiationState = Project141NegotiationState.Accepted;
        ambushDefeated = true;
        localHostilityActive = false;
        localHostilePawns.Clear();

        Faction rebels = FindQuestPart()?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        var exiting = new List<Pawn>();
        for (int i = 0; i < negotiationSquad.Count; i++)
        {
            Pawn p = negotiationSquad[i];
            if (p != null && p.Spawned && !p.Dead && !p.Downed && !p.IsPrisoner)
                exiting.AddUnique(p);
        }
        for (int i = 0; i < initialBodyguards.Count; i++)
        {
            Pawn p = initialBodyguards[i];
            if (p != null && p.Spawned && !p.Dead && !p.Downed && !p.IsPrisoner)
                exiting.AddUnique(p);
        }

        if (handedEngineer != null && handedEngineer.Spawned && !handedEngineer.Dead)
            exiting.AddUnique(handedEngineer);

        // Detach from old lords before building the escort-exit lord.
        for (int i = 0; i < exiting.Count; i++)
        {
            Lord oldLord = exiting[i].GetLord();
            oldLord?.RemovePawn(exiting[i]);
        }

        if (exiting.Count > 0 && rebels != null)
        {
            LordMaker.MakeNewLord(
                rebels,
                new LordJob_Project141EscortEngineerExit(handedEngineer),
                map,
                exiting);
        }
    }

    internal void OnA2NegotiationRefused()
    {
        negotiationState = Project141NegotiationState.Refused;
        ambushDefeated = false;

        Faction rebels = FindQuestPart()?.rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();
        bool rebelsNowHostile = rebels?.HostileTo(Faction.OfPlayer) == true;

        var attackers = new List<Pawn>();
        for (int i = 0; i < negotiationSquad.Count; i++)
        {
            Pawn p = negotiationSquad[i];
            if (p == null || p.Dead || p.Destroyed || !p.Spawned)
                continue;

            p.GetLord()?.RemovePawn(p);
            attackers.Add(p);

            if (!rebelsNowHostile)
            {
                localHostilityActive = true;
                localHostilePawns.AddUnique(p);
            }
        }

        ambushPawns.Clear();
        ambushPawns.AddRange(attackers);

        if (attackers.Count > 0 && rebels != null)
        {
            LordMaker.MakeNewLord(
                rebels,
                new LordJob_AssaultColony(rebels, canKidnap: false, canTimeoutOrFlee: true, sappers: false, useAvoidGridSmart: true, canSteal: false),
                map,
                attackers);
        }
        else
        {
            ambushDefeated = true;
        }
    }

    private void TickA2NegotiatorStatus()
    {
        if (negotiator != null && negotiator.Spawned && !negotiator.Dead && !negotiator.Downed && !negotiator.IsPrisoner)
            return;

        Pawn replacement = SelectNegotiator(negotiationSquad);
        if (replacement != null)
        {
            negotiator = replacement;
            if (replacement.GetLord()?.LordJob is LordJob_Project141RebelNegotiation job)
                job.SetSpeaker(replacement);
            return;
        }

        // Entire negotiation squad was lost before talking.
        negotiationState = Project141NegotiationState.Refused;
        ambushDefeated = true;
    }

    private bool AreAllAmbushPawnsNeutralized()
    {
        for (int i = 0; i < ambushPawns.Count; i++)
        {
            Pawn p = ambushPawns[i];
            if (p == null || p.Dead || p.Destroyed || p.Downed || p.IsPrisoner || !p.Spawned)
                continue;
            if (p.InMentalState && p.MentalStateDef == MentalStateDefOf.PanicFlee)
                continue;
            if (p.GetLord()?.CurLordToil is LordToil_PanicFlee or LordToil_ExitMap or LordToil_ExitMapTraderFighting)
                continue;

            return false;
        }

        return true;
    }

    private static Pawn SelectNegotiator(List<Pawn> squad)
    {
        Pawn fallback = null;
        for (int i = 0; i < squad.Count; i++)
        {
            Pawn p = squad[i];
            if (p == null || !p.Spawned || p.Dead || p.Downed || p.IsPrisoner)
                continue;

            if (p.kindDef == LastAutumnDefs.RatkinRebelElite)
                return p;

            fallback ??= p;
        }

        return fallback;
    }

    private IntVec3 FindNegotiationSpot(IntVec3 entryCell)
    {
        IntVec3 anchor = engineer != null && engineer.Spawned ? engineer.Position : ruinsCenter;
        Vector3 dir = (entryCell - anchor).ToVector3();
        if (dir.sqrMagnitude > 0.01f)
            dir.Normalize();
        else
            dir = new Vector3(0f, 0f, -1f);

        IntVec3 desired = anchor + new IntVec3(Mathf.RoundToInt(dir.x * 16f), 0, Mathf.RoundToInt(dir.z * 16f));
        desired.x = Mathf.Clamp(desired.x, 4, map.Size.x - 5);
        desired.z = Mathf.Clamp(desired.z, 4, map.Size.z - 5);

        if (CellFinder.TryFindRandomCellNear(desired, map, 10, c => c.InBounds(map) && c.Standable(map) && !c.Fogged(map), out IntVec3 spot))
            return spot;

        return CellFinder.StandableCellNear(ruinsCenter, map, 18f);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isProject141Map, "isProject141Map", false);
        Scribe_Values.Look(ref variant, "variant", SnakeInTheNestVariant.KingdomArrestRebelsHostile);
        Scribe_References.Look(ref site, "site");
        Scribe_Values.Look(ref ruinsCenter, "ruinsCenter");
        Scribe_References.Look(ref engineer, "engineer");
        Scribe_Collections.Look(ref initialBodyguards, "initialBodyguards", LookMode.Reference);
        Scribe_Collections.Look(ref localHostilePawns, "localHostilePawns", LookMode.Reference);
        Scribe_Values.Look(ref localHostilityActive, "localHostilityActive", false);
        Scribe_Values.Look(ref captureOrExtractTriggered, "captureOrExtractTriggered", false);
        Scribe_Collections.Look(ref ambushPawns, "ambushPawns", LookMode.Reference);
        Scribe_Values.Look(ref ambushDefeated, "ambushDefeated", false);
        Scribe_Values.Look(ref negotiationState, "negotiationState", Project141NegotiationState.None);
        Scribe_References.Look(ref negotiator, "negotiator");
        Scribe_Collections.Look(ref negotiationSquad, "negotiationSquad", LookMode.Reference);
        Scribe_Collections.Look(ref threeWayKingdomPawns, "threeWayKingdomPawns", LookMode.Reference);
        Scribe_Collections.Look(ref threeWayRebelPawns, "threeWayRebelPawns", LookMode.Reference);
        Scribe_References.Look(ref threeWayBlueprint, "threeWayBlueprint");
        Scribe_References.Look(ref threeWayCore, "threeWayCore");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            initialBodyguards ??= new List<Pawn>();
            initialBodyguards.RemoveAll(p => p == null);
            localHostilePawns ??= new List<Pawn>();
            localHostilePawns.RemoveAll(p => p == null);
            ambushPawns ??= new List<Pawn>();
            ambushPawns.RemoveAll(p => p == null);
            negotiationSquad ??= new List<Pawn>();
            negotiationSquad.RemoveAll(p => p == null);
            threeWayKingdomPawns ??= new List<Pawn>();
            threeWayKingdomPawns.RemoveAll(p => p == null);
            threeWayRebelPawns ??= new List<Pawn>();
            threeWayRebelPawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class LordJob_Project141Defenders : LordJob
{
    private IntVec3 defendSpot;

    public LordJob_Project141Defenders() { }

    public LordJob_Project141Defenders(IntVec3 defendSpot)
    {
        this.defendSpot = defendSpot;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.StartingToil = new LordToil_Project141Defend(defendSpot);
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref defendSpot, "defendSpot");
    }
}

internal sealed class LordToil_Project141Defend : LordToil
{
    private readonly IntVec3 defendSpot;

    public LordToil_Project141Defend(IntVec3 defendSpot)
    {
        this.defendSpot = defendSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141Guard ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, defendSpot, 14f);
        }
    }
}

public sealed class LordJob_Project141WaitingEngineer : LordJob
{
    private IntVec3 waitSpot;

    public LordJob_Project141WaitingEngineer() { }

    public LordJob_Project141WaitingEngineer(IntVec3 waitSpot)
    {
        this.waitSpot = waitSpot;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.StartingToil = new LordToil_Project141WaitForExtraction(waitSpot);
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref waitSpot, "waitSpot");
    }
}

internal sealed class LordToil_Project141WaitForExtraction : LordToil
{
    private readonly IntVec3 waitSpot;

    public LordToil_Project141WaitForExtraction(IntVec3 waitSpot)
    {
        this.waitSpot = waitSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141WaitForExtraction ?? DutyDefOf.WanderClose;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, waitSpot, 4f);
        }
    }
}

public sealed class LordJob_Project141RebelNegotiation : LordJob
{
    private Faction faction;
    private Pawn speaker;
    private IntVec3 meetSpot;
    private bool resolved;

    public LordJob_Project141RebelNegotiation() { }

    public LordJob_Project141RebelNegotiation(Faction faction, Pawn speaker, IntVec3 meetSpot)
    {
        this.faction = faction;
        this.speaker = speaker;
        this.meetSpot = meetSpot;
    }

    public override bool AddFleeToil => false;

    internal void SetSpeaker(Pawn newSpeaker) => speaker = newSpeaker;

    internal bool CanTalkTo(Pawn pawn)
    {
        if (resolved || pawn == null || pawn != speaker)
            return false;
        if (!pawn.Spawned || pawn.Dead || pawn.Downed || pawn.IsPrisoner)
            return false;
        if (faction != null && faction.HostileTo(Faction.OfPlayer))
            return false;
        return pawn.Map?.GetComponent<MapComponent_Project141>()?.IsWaitingForA2Negotiation == true;
    }

    internal void OpenDialogue(Pawn colonist)
    {
        if (!CanTalkTo(speaker) || colonist == null)
            return;

        Map map = speaker.Map;
        MapComponent_Project141 comp = map?.GetComponent<MapComponent_Project141>();
        QuestPart_Project141Recovery part = comp?.FindQuestPart();
        if (part == null)
            return;

        string engineerName = part.ResolveEngineerName();
        var root = new DiaNode("LastAutumn_Project141A2DialogueIntro".Translate(speaker.LabelShort, engineerName));

        var acceptOption = new DiaOption("LastAutumn_Project141A2DialogueAccept".Translate())
        {
            action = () =>
            {
                resolved = true;
                part.HandleA2AcceptedHandover(speaker, map);
            },
            resolveTree = true
        };
        root.options.Add(acceptOption);

        var refuseOption = new DiaOption("LastAutumn_Project141A2DialogueRefuse".Translate())
        {
            action = () =>
            {
                resolved = true;
                part.HandleA2RefusedHandover(leftMapWithoutTalking: false, map: map);
            },
            resolveTree = true
        };
        root.options.Add(refuseOption);

        var deferOption = new DiaOption("LastAutumn_Project141A2DialogueDefer".Translate())
        {
            resolveTree = true
        };
        root.options.Add(deferOption);

        Find.WindowStack.Add(new Dialog_NodeTree(root, delayInteractivity: true, radioMode: false,
            title: "LastAutumn_Project141A2DialogueTitle".Translate(speaker.LabelShort)));
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var travelToil = new LordToil_Travel(meetSpot);
        var negotiateToil = new LordToil_Project141Negotiate(meetSpot);
        graph.AddToil(travelToil);
        graph.AddToil(negotiateToil);
        graph.StartingToil = travelToil;

        var arrived = new Transition(travelToil, negotiateToil);
        arrived.AddTrigger(new Trigger_Memo("TravelArrived"));
        graph.AddTransition(arrived);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref speaker, "speaker");
        Scribe_Values.Look(ref meetSpot, "meetSpot");
        Scribe_Values.Look(ref resolved, "resolved", false);
    }
}

internal sealed class LordToil_Project141Negotiate : LordToil
{
    private readonly IntVec3 meetSpot;

    public LordToil_Project141Negotiate(IntVec3 meetSpot)
    {
        this.meetSpot = meetSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141Negotiate ?? DutyDefOf.WanderClose;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, meetSpot, 5f);
        }
    }
}

public sealed class LordJob_Project141EscortEngineerExit : LordJob
{
    internal Pawn engineer;

    public LordJob_Project141EscortEngineerExit() { }

    public LordJob_Project141EscortEngineerExit(Pawn engineer)
    {
        this.engineer = engineer;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.StartingToil = new LordToil_Project141EscortExit();
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref engineer, "engineer");
    }
}

internal sealed class LordToil_Project141EscortExit : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141EscortExit ?? DutyDefOf.ExitMapBest;
        Pawn engineer = (lord.LordJob as LordJob_Project141EscortEngineerExit)?.engineer;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = engineer != null && pawn != engineer
                ? new PawnDuty(dutyDef, engineer)
                : new PawnDuty(DutyDefOf.ExitMapBest);
        }
    }
}

public sealed class JobGiver_Project141EscortEngineerExit : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn?.Map == null || pawn.GetLord()?.LordJob is not LordJob_Project141EscortEngineerExit escort)
            return null;

        Pawn engineer = escort.engineer;
        if (engineer == null || engineer == pawn || engineer.Dead || engineer.Destroyed)
            return null;

        if (engineer.ParentHolder is Pawn_CarryTracker carrier && carrier.pawn != null)
        {
            if (carrier.pawn == pawn)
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

            if (carrier.pawn.Spawned && carrier.pawn.Map == pawn.Map)
            {
                Job follow = JobMaker.MakeJob(JobDefOf.FollowClose, carrier.pawn);
                follow.expiryInterval = 200;
                follow.checkOverrideOnExpire = true;
                return follow;
            }

            return null;
        }

        if (!engineer.Spawned || engineer.Map != pawn.Map)
            return null;

        if (engineer.Downed &&
            pawn.CanReserveAndReach(engineer, PathEndMode.OnCell, Danger.Deadly) &&
            RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 carryExit))
        {
            JobDef carryDef = LastAutumnDefs.LastAutumn_Project141CarryEngineerOut ?? JobDefOf.Kidnap;
            Job carryJob = JobMaker.MakeJob(carryDef, engineer, carryExit);
            carryJob.count = 1;
            return carryJob;
        }

        return null;
    }
}

public sealed class JobDriver_Project141CarryEngineerOut : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => TargetA.Thing is not Pawn target || target.Dead || !target.Downed);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);

        Toil exit = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
        exit.AddPreInitAction(() =>
        {
            job.exitMapOnArrival = true;
            job.locomotionUrgency = LocomotionUrgency.Jog;
        });
        yield return exit;
    }
}

public sealed class LordJob_Project141ThreeWayBattle : LordJob
{
    internal const string RivalDefeatedMemo = "RivalFactionDefeated";
    // Placeholder linger duration after winning the three-way skirmish (~2.5 in-game hours).
    internal const int PostVictoryLingerTicks = 6250;

    private Faction ownFaction;
    private Faction rivalFaction;
    private IntVec3 battleCenter;

    public LordJob_Project141ThreeWayBattle() { }

    public LordJob_Project141ThreeWayBattle(Faction ownFaction, Faction rivalFaction, IntVec3 battleCenter)
    {
        this.ownFaction = ownFaction;
        this.rivalFaction = rivalFaction;
        this.battleCenter = battleCenter;
    }

    internal Faction RivalFaction => rivalFaction;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var fightToil = new LordToil_Project141ThreeWayFight(battleCenter);
        var lingerToil = new LordToil_Project141ThreeWayLinger(battleCenter);
        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: false, interruptCurrentJob: true);

        graph.AddToil(fightToil);
        graph.AddToil(lingerToil);
        graph.AddToil(exitToil);
        graph.StartingToil = fightToil;

        var toLinger = new Transition(fightToil, lingerToil);
        toLinger.AddTrigger(new Trigger_Memo(RivalDefeatedMemo));
        graph.AddTransition(toLinger);

        var toExit = new Transition(lingerToil, exitToil);
        toExit.AddTrigger(new Trigger_TicksPassed(PostVictoryLingerTicks));
        graph.AddTransition(toExit);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref ownFaction, "ownFaction");
        Scribe_References.Look(ref rivalFaction, "rivalFaction");
        Scribe_Values.Look(ref battleCenter, "battleCenter");
    }
}

internal sealed class LordToil_Project141ThreeWayFight : LordToil
{
    private readonly IntVec3 battleCenter;

    public LordToil_Project141ThreeWayFight(IntVec3 battleCenter)
    {
        this.battleCenter = battleCenter;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141ThreeWayFight ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, battleCenter, 16f);
        }
    }

    public override void LordToilTick()
    {
        // Wait at least a short grace window after spawning before evaluating victory.
        if (lord.ticksInToil < 300 || lord.ticksInToil % 60 != 0)
            return;

        if (lord.LordJob is not LordJob_Project141ThreeWayBattle battle || battle.RivalFaction == null)
            return;

        if (!HasActiveCombatantOfFaction(Map, battle.RivalFaction))
            lord.ReceiveMemo(LordJob_Project141ThreeWayBattle.RivalDefeatedMemo);
    }

    private static bool HasActiveCombatantOfFaction(Map map, Faction faction)
    {
        if (map?.mapPawns == null || faction == null)
            return false;

        List<Pawn> pawns = map.mapPawns.SpawnedPawnsInFaction(faction);
        if (pawns == null)
            return false;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            if (p != null && !p.Dead && !p.Downed && !p.IsPrisoner)
                return true;
        }

        return false;
    }
}

internal sealed class LordToil_Project141ThreeWayLinger : LordToil
{
    private readonly IntVec3 battleCenter;

    public LordToil_Project141ThreeWayLinger(IntVec3 battleCenter)
    {
        this.battleCenter = battleCenter;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project141Guard ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, battleCenter, 12f);
        }
    }
}

public sealed class FloatMenuOptionProvider_TalkToProject141Negotiator : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn?.GetLord()?.LordJob is not LordJob_Project141RebelNegotiation negotiation ||
            !negotiation.CanTalkTo(clickedPawn))
        {
            return null;
        }

        Pawn colonist = context.FirstSelectedPawn;
        if (colonist == null || !colonist.IsColonistPlayerControlled)
            return null;

        TaggedString label = "LastAutumn_Project141TalkToNegotiatorOption".Translate(clickedPawn.LabelShort);
        if (!colonist.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
            return new FloatMenuOption("LastAutumn_Project141CannotTalkOption".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToProject141Negotiator
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToProject141Negotiator");
        if (talkJobDef == null)
            return null;

        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);

        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToProject141Negotiator : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking) ||
            target.GetLord()?.LordJob is not LordJob_Project141RebelNegotiation negotiation ||
            !negotiation.CanTalkTo(target));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_Project141RebelNegotiation negotiation &&
                negotiation.CanTalkTo(target))
            {
                negotiation.OpenDialogue(pawn);
            }
        });
    }
}

public sealed class FloatMenuOptionProvider_ExtractDefectingEngineer : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn colonist = context.FirstSelectedPawn;
        if (colonist == null || !colonist.IsColonistPlayerControlled || clickedPawn == null || clickedPawn == colonist)
            return null;

        QuestPart_Project141Recovery part = Project141Utility.FindActiveQuestPartForWaitingEngineer(clickedPawn);
        if (part == null)
            return null;

        TaggedString label = "LastAutumn_Project141ExtractEngineerOption".Translate(clickedPawn.LabelShort);
        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        JobDef extractJobDef = LastAutumnDefs.LastAutumn_ExtractDefectingEngineer
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_ExtractDefectingEngineer");
        if (extractJobDef == null)
            return null;

        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(extractJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.High);

        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_ExtractDefectingEngineer : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => target.Dead || Project141Utility.FindActiveQuestPartForWaitingEngineer(target) == null);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil extract = ToilMaker.MakeToil("ExtractDefectingEngineer");
        extract.initAction = () =>
        {
            QuestPart_Project141Recovery part = Project141Utility.FindActiveQuestPartForWaitingEngineer(target);
            part?.ExtractEngineerForRebels(target);
        };
        extract.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return extract;
    }
}

public sealed class PendingSnakeInTheNestDrop : IExposable
{
    public int deliverTick;
    public MapParent targetMapParent;
    public bool fromA2Handover;

    public void ExposeData()
    {
        Scribe_Values.Look(ref deliverTick, "deliverTick");
        Scribe_References.Look(ref targetMapParent, "targetMapParent");
        Scribe_Values.Look(ref fromA2Handover, "fromA2Handover", false);
    }
}

internal static class SnakeInTheNestDropUtility
{
    internal static IntVec3 DropChapter3BlueprintAndCore(Map map)
    {
        if (map == null)
            return IntVec3.Invalid;

        IntVec3 landingCell = DropCellFinder.TradeDropSpot(map);
        if (!DropCellFinder.IsGoodDropSpot(landingCell, map, allowFogged: false, canRoofPunch: false))
            landingCell = DropCellFinder.RandomDropSpot(map);
        if (!landingCell.IsValid)
            return IntVec3.Invalid;

        var pod = new ActiveTransporterInfo();
        ThingDef blueprintDef = LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerBlueprintCore");
        if (blueprintDef != null)
            pod.innerContainer.TryAdd(ThingMaker.MakeThing(blueprintDef), canMergeWithExistingStacks: false);

        ThingDef coreDef = LastAutumnDefs.LastAutumn_EnergyTowerCore
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_EnergyTowerCore");
        if (coreDef != null)
            pod.innerContainer.TryAdd(ThingMaker.MakeThing(coreDef), canMergeWithExistingStacks: false);

        if (pod.innerContainer.Count == 0)
            return IntVec3.Invalid;

        DropPodUtility.MakeDropPodAt(landingCell, map, pod);
        return landingCell;
    }

    internal static void ProcessPendingDrops(LastAutumnCampaign campaign)
    {
        List<PendingSnakeInTheNestDrop> pending = campaign?.PendingSnakeInTheNestDrops;
        if (pending == null || pending.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            PendingSnakeInTheNestDrop entry = pending[i];
            if (entry == null)
            {
                pending.RemoveAt(i);
                continue;
            }

            if (now < entry.deliverTick)
                continue;

            Map map = entry.targetMapParent?.Map ?? campaign.Tower?.Map ?? Find.AnyPlayerHomeMap;
            if (map == null)
                continue;

            IntVec3 landingCell = DropChapter3BlueprintAndCore(map);
            if (!landingCell.IsValid)
                continue;

            string labelKey = entry.fromA2Handover
                ? "LastAutumn_Project141A2RebelDropLabel"
                : "LastAutumn_Project141BRebelDropLabel";
            string textKey = entry.fromA2Handover
                ? "LastAutumn_Project141A2RebelDropText"
                : "LastAutumn_Project141BRebelDropText";

            Find.LetterStack?.ReceiveLetter(
                labelKey.Translate(),
                textKey.Translate(),
                LetterDefOf.PositiveEvent,
                new TargetInfo(landingCell, map),
                relatedFaction: LastAutumnCampaign.FindRebelFaction());

            pending.RemoveAt(i);
        }
    }
}

internal static class Project141Utility
{
    internal static List<Pawn> SpawnCombatGroupAtEdge(
        Map map,
        Faction faction,
        float points,
        IntVec3 entryCell,
        int minCount,
        int maxCount)
    {
        var spawned = new List<Pawn>();
        if (map == null || faction == null)
            return spawned;

        var groupParms = new PawnGroupMakerParms
        {
            faction = faction,
            groupKind = PawnGroupKindDefOf.Combat,
            points = Mathf.Max(points, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat)),
            tile = map.Tile,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            inhabitants = false,
            seed = Rand.Int
        };

        var generated = new List<Pawn>();
        foreach (Pawn p in PawnGroupMakerUtility.GeneratePawns(groupParms, warnOnZeroResults: false))
        {
            if (p != null)
                generated.Add(p);
        }

        // Trim if huge, or top up with basic combatants if group generation produced too few.
        while (generated.Count > maxCount)
        {
            Pawn extra = generated[generated.Count - 1];
            generated.RemoveAt(generated.Count - 1);
            extra.Destroy();
        }

        PawnKindDef fallbackKind = faction.def == LastAutumnDefs.LastAutumn_RatkinRebelArmy
            ? (LastAutumnDefs.RatkinRebel ?? LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist)
            : (LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist);

        while (generated.Count < minCount && fallbackKind != null)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                fallbackKind,
                faction,
                PawnGenerationContext.NonPlayer,
                tile: map.Tile,
                forceGenerateNewPawn: true,
                allowDead: false,
                allowDowned: false,
                mustBeCapableOfViolence: true));
            if (p != null)
                generated.Add(p);
            else
                break;
        }

        for (int i = 0; i < generated.Count; i++)
        {
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(entryCell, map, 6);
            if (!cell.InBounds(map) || !cell.Standable(map))
                cell = entryCell;
            Pawn p = (Pawn)GenSpawn.Spawn(generated[i], cell, map, Rot4.Random);
            if (p != null)
                spawned.Add(p);
        }

        return spawned;
    }

    internal static QuestPart_Project141Recovery FindActiveQuestPartForWaitingEngineer(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Project141Recovery part = q.GetFirstPartOfType<QuestPart_Project141Recovery>();
            if (part != null && part.IsWaitingEngineerForB(pawn))
                return part;
        }

        return null;
    }

    internal static bool IsExtractedTempColonist(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Project141Recovery part = q.GetFirstPartOfType<QuestPart_Project141Recovery>();
            if (part != null && part.IsExtractedTempColonist(pawn))
                return true;
        }

        return false;
    }

    internal static bool IsProtectedArrestTarget(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Project141Recovery part = q.GetFirstPartOfType<QuestPart_Project141Recovery>();
            if (part != null && part.IsProtectedArrestTarget(pawn))
                return true;
        }

        return false;
    }

    internal static bool IsEngineerAllowedOnShuttle(CompShuttle shuttle, Pawn pawn)
    {
        if (shuttle?.parent == null || pawn == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Project141Recovery part = q.GetFirstPartOfType<QuestPart_Project141Recovery>();
            if (part != null && part.shuttleThing == shuttle.parent && part.engineer == pawn)
                return true;
        }

        return false;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class Project141Patches
{
    private static readonly MethodInfo MakeDownedMethod =
        AccessTools.Method(typeof(Pawn_HealthTracker), "MakeDowned", new[] { typeof(DamageInfo?), typeof(Hediff) });

    static Project141Patches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(Project141Patches)).Patch();
    }

    // Lock caravan reforming on Project 141 until post-capture / post-extraction ambush is defeated.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanFormOrReformCaravanNow), MethodType.Getter)]
    private static void BlockCaravanReformUntilAmbushDefeated(FormCaravanComp __instance, ref bool __result)
    {
        if (!__result || __instance?.parent is not Site_Project141 { HasMap: true } site)
            return;

        if (site.Map?.GetComponent<MapComponent_Project141>()?.ShouldBlockCaravanReform == true)
            __result = false;
    }

    // Allow B-route extracted temporary colonist engineer (quest lodger) in caravans & shuttles.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(CaravanFormingUtility), nameof(CaravanFormingUtility.AllSendablePawns))]
    private static void AllowExtractedEngineerInCaravan(
        Map map,
        bool allowEvenIfDowned,
        bool allowEvenIfInMentalState,
        bool allowEvenIfPrisonerNotSecure,
        bool allowCapturableDownedPawns,
        bool allowLodgers,
        int allowLoadAndEnterTransportersLordForGroupID,
        List<Pawn> __result)
    {
        if (allowLodgers || map?.mapPawns == null || __result == null)
            return;

        IReadOnlyList<Pawn> allPawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn pawn = allPawns[i];
            if (__result.Contains(pawn) || !pawn.IsQuestLodger() || pawn.IsQuestHelper())
                continue;
            if (!Project141Utility.IsExtractedTempColonist(pawn))
                continue;
            if (!allowEvenIfDowned && pawn.Downed)
                continue;
            if (!allowEvenIfInMentalState && pawn.InMentalState)
                continue;
            if (pawn.Faction != Faction.OfPlayer || !pawn.RaceProps.allowedOnCaravan)
                continue;

            Lord lord = pawn.GetLord();
            if (lord != null &&
                lord.LordJob is not LordJob_VoluntarilyJoinable &&
                !lord.LordJob.IsCaravanSendable &&
                !(allowLoadAndEnterTransportersLordForGroupID >= 0 &&
                  lord.LordJob is LordJob_LoadAndEnterTransporters loadLord &&
                  loadLord.transportersGroup == allowLoadAndEnterTransportersLordForGroupID))
            {
                continue;
            }

            __result.Add(pawn);
        }
    }

    // Ensure the quest shuttle always accepts the target engineer (prisoner in A1/A2 or temp colonist in B).
    [HarmonyPostfix]
    [HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.IsAllowed))]
    private static void AllowEngineerOnProject141Shuttle(CompShuttle __instance, Thing t, ref bool __result)
    {
        if (!__result && t is Pawn pawn && Project141Utility.IsEngineerAllowedOnShuttle(__instance, pawn))
            __result = true;
    }

    // Immediate hook when the target engineer becomes a prisoner of the player colony.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus))]
    private static void NotifyEngineerCaptured(Pawn_GuestTracker __instance, Faction newHost, GuestStatus guestStatus)
    {
        if (newHost != Faction.OfPlayer || guestStatus != GuestStatus.Prisoner)
            return;

        Pawn pawn = Traverse.Create(__instance).Field<Pawn>("pawn").Value;
        pawn?.MapHeld?.GetComponent<MapComponent_Project141>()?.NotifyEngineerBecamePrisoner(pawn);
    }

    // Local hostility between A2 engineer+bodyguards (or A2 refused rebels) and player pawns,
    // without making them hostile to Rebels.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalProject141ThingHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null || a.Destroyed || b.Destroyed)
            return;

        if (IsLocalHostileVsPlayer(a, b) || IsLocalHostileVsPlayer(b, a))
            __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Faction) })]
    private static void LocalProject141FactionHostility(Thing t, Faction fac, ref bool __result)
    {
        if (__result || t is not Pawn pawn || fac != Faction.OfPlayer)
            return;

        MapComponent_Project141 comp = pawn.Map?.GetComponent<MapComponent_Project141>();
        if (comp != null && comp.IsLocalHostilePawn(pawn))
            __result = true;
    }

    private static bool IsLocalHostileVsPlayer(Thing maybeHostile, Thing maybePlayer)
    {
        if (maybeHostile is not Pawn pawn || maybePlayer.Faction?.IsPlayer != true)
            return false;

        MapComponent_Project141 comp = pawn.Map?.GetComponent<MapComponent_Project141>();
        return comp != null && comp.IsLocalHostilePawn(pawn);
    }

    // Ensure AttackTargetsCache sees A2 local-hostile pawns even while Rebels are non-hostile.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeLocalProject141Targets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_Project141 comp = map?.GetComponent<MapComponent_Project141>();
        if (comp == null || !comp.IsProject141Map || !comp.LocalHostilityActive)
            return;

        if (searcher is Pawn hostile && comp.IsLocalHostilePawn(hostile))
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
            IReadOnlyList<Pawn> localHostiles = comp.LocalHostilePawns;
            for (int i = 0; i < localHostiles.Count; i++)
            {
                Pawn target = localHostiles[i];
                if (target != null && target.Spawned && !target.Dead && !target.IsPrisoner &&
                    comp.IsLocalHostilePawn(target) && !__result.Contains(target))
                {
                    __result.Add(target);
                }
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnProject141Pawns(Thing clickedThing, ref bool __result)
    {
        if (__result || clickedThing is not Pawn pawn)
            return;

        MapComponent_Project141 comp = pawn.Map?.GetComponent<MapComponent_Project141>();
        if (comp != null && (comp.IsLocalHostilePawn(pawn) || comp.IsPeacefulNegotiationSquadMember(pawn)))
            __result = true;
    }

    // Suppress vanilla goodwill penalties for A2 local-hostile engineer/bodyguards,
    // and treat attacking the peaceful A2 negotiation squad as refusing their offer.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool HandleProject141MemberTookDamage(Pawn member, DamageInfo dinfo)
    {
        MapComponent_Project141 comp = member?.Map?.GetComponent<MapComponent_Project141>();
        if (comp == null || !comp.IsProject141Map)
            return true;

        if (comp.IsPeacefulNegotiationSquadMember(member) && dinfo.Instigator?.Faction == Faction.OfPlayer)
        {
            comp.OnNegotiationSquadAttackedByPlayer();
            return false;
        }

        return !comp.ShouldSuppressRebelGoodwill(member);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool HandleProject141MemberDied(Pawn member, Map map)
    {
        MapComponent_Project141 comp = (map ?? member?.MapHeld)?.GetComponent<MapComponent_Project141>();
        if (comp == null || !comp.IsProject141Map)
            return true;

        return !comp.ShouldSuppressRebelGoodwill(member);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    private static bool SuppressProject141CaptureGoodwill(Pawn member)
    {
        MapComponent_Project141 comp = member?.MapHeld?.GetComponent<MapComponent_Project141>();
        if (comp == null || !comp.IsProject141Map)
            return true;

        if (comp.IsPeacefulNegotiationSquadMember(member))
        {
            comp.OnNegotiationSquadAttackedByPlayer();
            return false;
        }

        return !comp.ShouldSuppressRebelGoodwill(member);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    private static bool SuppressProject141LocalCombatGoodwill(
        HistoryEventDef reason, GlobalTargetInfo? lookTarget, ref bool __result)
    {
        if (reason == LastAutumnDefs.LastAutumn_Project141RefusedRebels ||
            reason == LastAutumnDefs.LastAutumn_Project141HandedToRebels)
        {
            return true;
        }

        if (lookTarget?.Thing is not Pawn targetPawn)
            return true;

        MapComponent_Project141 comp = targetPawn.MapHeld?.GetComponent<MapComponent_Project141>();
        if (comp != null && comp.ShouldSuppressRebelGoodwill(targetPawn))
        {
            __result = false;
            return false;
        }

        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberStripped))]
    private static bool SuppressProject141StripGoodwill(Pawn member)
    {
        MapComponent_Project141 comp = member?.MapHeld?.GetComponent<MapComponent_Project141>();
        return comp == null || !comp.ShouldSuppressRebelGoodwill(member);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberExitedMap))]
    private static bool SuppressProject141ExitGoodwill(Pawn member)
    {
        MapComponent_Project141 comp = member?.MapHeld?.GetComponent<MapComponent_Project141>();
        return comp == null || !comp.ShouldSuppressRebelGoodwill(member);
    }

    // Prevent RimWorld's random instant-death-on-downed roll on A1/A2 arrest target engineers,
    // while still permitting genuine lethal deaths (destroyed brain/heart, blood loss, etc.).
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static bool PreventRandomDeathOnDownedForArrestEngineer(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
    {
        if (__instance == null || __instance.Dead || !Project141Utility.IsProtectedArrestTarget(__instance))
            return true;

        if (__instance.health != null && !__instance.health.ShouldBeDead() && MakeDownedMethod != null)
        {
            MakeDownedMethod.Invoke(__instance.health, new object[] { dinfo, exactCulprit });
            return false;
        }

        return true;
    }
}
