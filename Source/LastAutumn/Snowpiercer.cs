using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public enum SnowpiercerVariant
{
    KingdomRescue = 0,
    RebelIntel = 1,
    SelfIntercept = 2
}

public sealed class QuestNode_Snowpiercer : QuestNode
{
    public SnowpiercerVariant variant = SnowpiercerVariant.KingdomRescue;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_SnowpiercerSite != null &&
        LastAutumnDefs.LastAutumn_SnowpiercerPart != null &&
        (variant != SnowpiercerVariant.SelfIntercept ||
            (LastAutumnDefs.LastAutumn_SnowpiercerDecoySite != null &&
             LastAutumnDefs.LastAutumn_SnowpiercerDecoyPart != null));

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = variant == SnowpiercerVariant.RebelIntel
            ? LastAutumnCampaign.GetOrCreateRebelFaction()
            : null;

        string colonyName = Faction.OfPlayer?.Name ?? "Project 143";
        switch (variant)
        {
            case SnowpiercerVariant.KingdomRescue:
                slate.Set("resolvedQuestName", "LastAutumn_SnowpiercerName".Translate().RawText);
                slate.Set("resolvedQuestDescription", "LastAutumn_SnowpiercerDescription".Translate(colonyName).RawText);
                quest.charity = true;
                break;

            case SnowpiercerVariant.RebelIntel:
                slate.Set("resolvedQuestName", "LastAutumn_SnowpiercerName".Translate().RawText);
                slate.Set("resolvedQuestDescription", "LastAutumn_SnowpiercerRebelDescription".Translate(colonyName).RawText);
                break;

            case SnowpiercerVariant.SelfIntercept:
                slate.Set("resolvedQuestName", "LastAutumn_SnowpiercerName".Translate().RawText);
                slate.Set("resolvedQuestDescription", "LastAutumn_SnowpiercerInterceptDescription".Translate(colonyName).RawText);
                break;
        }

        QuestPart_ExtraFaction extraFactionPart = null;
        if (variant == SnowpiercerVariant.KingdomRescue && kingdom != null)
        {
            extraFactionPart = new QuestPart_ExtraFaction
            {
                inSignalEnable = quest.InitiateSignal,
                extraFaction = new ExtraFaction(kingdom, ExtraFactionType.HomeFaction),
                affectedPawns = new List<Pawn>()
            };
            quest.AddPart(extraFactionPart);
        }

        var part = quest.AddPart<QuestPart_Snowpiercer>();
        part.inSignalEnable = quest.InitiateSignal;
        part.variant = variant;
        part.kingdom = kingdom;
        part.rebels = rebels;
        part.shuttleTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("shuttle");
    }
}

public sealed class QuestPart_Snowpiercer : QuestPartActivable
{
    internal const int HandWarmerDurationTicks = 12 * GenDate.TicksPerHour; // 30,000 ticks
    internal const int ShuttleArrivalDelayTicks = 12 * GenDate.TicksPerHour; // 30,000 ticks
    internal const int ShuttleWaitDurationTicks = 72 * GenDate.TicksPerHour; // 180,000 ticks
    internal const int WorkerCount = 4;
    internal const int HostileSoldierCount = 6; // Matches the 6 guard stations in LastAutumn_SnowpiercerPrefab for Variants A & B

    internal SnowpiercerVariant variant;
    internal Faction kingdom;
    internal Faction rebels;
    internal string shuttleTag;

    internal Site_Snowpiercer realSite;
    internal List<Site_SnowpiercerDecoy> decoySites = new();

    internal Pawn engineer;
    internal List<Pawn> workers = new();
    internal List<Pawn> rescuedPawns = new();

    internal Thing spawnedBlueprint;
    internal List<Thing> spawnedCores = new();

    private bool sitesSpawned;
    private bool trainMapGenerated;
    private bool trainMapExited;
    private int shuttleArrivalTick = -1;
    private bool shuttleSpawned;
    private bool shuttleForcedAwayByFailure;
    private bool shuttleCompletedSuccessfully;

    internal Thing shuttleThing;
    internal TransportShip transportShip;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (realSite?.Spawned == true)
                yield return realSite;

            if (decoySites != null)
            {
                for (int i = 0; i < decoySites.Count; i++)
                {
                    if (decoySites[i]?.Spawned == true)
                        yield return decoySites[i];
                }
            }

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
            if (quest?.State != QuestState.Ongoing || variant != SnowpiercerVariant.KingdomRescue)
                return null;

            if (!shuttleSpawned && shuttleArrivalTick >= 0)
            {
                int ticksLeft = Math.Max(0, shuttleArrivalTick - Find.TickManager.TicksGame);
                return "LastAutumn_SnowpiercerStatusShuttleCountdown".Translate(ticksLeft.ToStringTicksToPeriod()).RawText;
            }

            if (shuttleSpawned && !shuttleCompletedSuccessfully && engineer != null)
            {
                return "LastAutumn_SnowpiercerStatusShuttleWaiting".Translate(engineer.LabelShort).RawText;
            }

            return null;
        }
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TrySpawnSites();
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (quest?.State != QuestState.Ongoing)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (!sitesSpawned && (ticks - EnableTick) % GenDate.TicksPerHour == 0)
            TrySpawnSites();

        if (variant != SnowpiercerVariant.KingdomRescue)
            return;

        if (ticks % 15 == 0)
        {
            if (LastAutumnCampaign.KingdomIsHostile)
            {
                FailQuestHostile();
                return;
            }

            if (trainMapGenerated && !shuttleCompletedSuccessfully && IsEngineerDeadOrLost())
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
            variant == SnowpiercerVariant.KingdomRescue &&
            !shuttleCompletedSuccessfully &&
            pawn != null && pawn == engineer)
        {
            FailQuestEngineerDead();
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (quest?.State != QuestState.Ongoing || variant != SnowpiercerVariant.KingdomRescue || string.IsNullOrEmpty(shuttleTag))
            return;

        if (signal.tag == shuttleTag + ".SentSatisfied")
        {
            if (shuttleForcedAwayByFailure)
                return;

            HandleShuttleSentSatisfied(signal);
        }
        else if (signal.tag == shuttleTag + ".SentUnsatisfied")
        {
            if (shuttleForcedAwayByFailure)
                return;

            FailQuestShuttleMissed();
        }
        else if (signal.tag == shuttleTag + ".Destroyed")
        {
            if (shuttleForcedAwayByFailure)
                return;

            FailQuestShuttleDestroyed();
        }
    }

    private void TrySpawnSites()
    {
        if (sitesSpawned)
            return;

        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null)
            return;

        int needed = variant == SnowpiercerVariant.SelfIntercept ? 3 : 1;
        var tiles = new List<PlanetTile>(needed);
        for (int i = 0; i < needed; i++)
        {
            int minDist = variant == SnowpiercerVariant.SelfIntercept ? 3 : 2;
            int maxDist = variant == SnowpiercerVariant.SelfIntercept ? 12 : 10;
            if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, minDist, maxDist,
                    selectLandmarkChance: 0f,
                    validator: t => !tiles.Contains(t) &&
                        !Find.WorldObjects.AnyWorldObjectAt(t) &&
                        Find.WorldReachability.CanReach(home.Tile, t)))
            {
                return;
            }
            tiles.Add(tile);
        }

        if (variant == SnowpiercerVariant.SelfIntercept)
            tiles.Shuffle();

        realSite = (Site_Snowpiercer)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_SnowpiercerPart,
            tiles[0],
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_SnowpiercerSite);
        realSite.doorsAlwaysOpenForPlayerPawns = true;
        realSite.forceRemoveWorldObjectWhenMapRemoved = true;
        realSite.linkedQuest = quest;
        realSite.variant = variant;
        realSite.disguisedAsSuspectedSignal = variant == SnowpiercerVariant.SelfIntercept;
        Find.WorldObjects.Add(realSite);

        decoySites.Clear();
        for (int i = 1; i < tiles.Count; i++)
        {
            var decoy = (Site_SnowpiercerDecoy)SiteMaker.MakeSite(
                LastAutumnDefs.LastAutumn_SnowpiercerDecoyPart,
                tiles[i],
                faction: null,
                threatPoints: 0f,
                worldObjectDef: LastAutumnDefs.LastAutumn_SnowpiercerDecoySite);
            decoy.doorsAlwaysOpenForPlayerPawns = true;
            decoy.forceRemoveWorldObjectWhenMapRemoved = true;
            decoy.linkedQuest = quest;
            Find.WorldObjects.Add(decoy);
            decoySites.Add(decoy);
        }

        sitesSpawned = true;
    }

    internal void RegisterTrainContents(Pawn spawnedEngineer, List<Pawn> spawnedWorkers, Thing blueprint, List<Thing> cores)
    {
        trainMapGenerated = true;
        engineer = spawnedEngineer;
        workers = spawnedWorkers != null ? new List<Pawn>(spawnedWorkers) : new List<Pawn>();
        spawnedBlueprint = blueprint;
        spawnedCores = cores != null ? new List<Thing>(cores) : new List<Thing>();
    }

    internal bool IsUnrescuedPassenger(Pawn pawn)
    {
        if (pawn == null || pawn.Dead || pawn.Destroyed || quest?.State != QuestState.Ongoing)
            return false;
        if (variant != SnowpiercerVariant.KingdomRescue)
            return false;
        if (rescuedPawns.Contains(pawn) || pawn.Faction == Faction.OfPlayer)
            return false;

        return pawn == engineer || workers.Contains(pawn);
    }

    internal bool IsEngineer(Pawn pawn) => pawn != null && pawn == engineer;

    internal bool IsRescuedSnowpiercerPawn(Pawn pawn) =>
        quest?.State == QuestState.Ongoing &&
        variant == SnowpiercerVariant.KingdomRescue &&
        pawn != null &&
        rescuedPawns.Contains(pawn) &&
        pawn.Faction == Faction.OfPlayer;

    internal bool IsRescuedWorker(Pawn pawn) =>
        quest?.State == QuestState.Ongoing &&
        variant == SnowpiercerVariant.KingdomRescue &&
        pawn != null &&
        workers.Contains(pawn) &&
        rescuedPawns.Contains(pawn) &&
        pawn.Faction == Faction.OfPlayer;

    internal bool RescuePassenger(Pawn target)
    {
        if (!IsUnrescuedPassenger(target))
            return false;

        PawnKindDef originalKind = target.kindDef;
        string originalTitle = target.story?.title;

        target.GetLord()?.Notify_PawnLost(target, PawnLostCondition.ChangedFaction);
        target.SetFaction(Faction.OfPlayer);
        if (originalKind != null && target.kindDef != originalKind)
            target.ChangeKind(originalKind);
        if (target.story != null && !originalTitle.NullOrEmpty())
            target.story.title = originalTitle;

        rescuedPawns.AddUnique(target);

        QuestPart_ExtraFaction extraFactionPart = quest.GetFirstPartOfType<QuestPart_ExtraFaction>();
        if (extraFactionPart != null)
            extraFactionPart.affectedPawns.AddUnique(target);

        string msgKey = target == engineer ? "LastAutumn_RescuedEngineerMsg" : "LastAutumn_RescuedWorkerMsg";
        Messages.Message(msgKey.Translate(target.LabelShort), target, MessageTypeDefOf.PositiveEvent);
        return true;
    }

    internal bool AreAllKeySuppliesRemovedFromMap(Map map)
    {
        if (spawnedBlueprint == null || spawnedBlueprint.Destroyed || spawnedBlueprint.MapHeld == map)
            return false;

        if (spawnedCores == null || spawnedCores.Count < 2)
            return false;

        for (int i = 0; i < spawnedCores.Count; i++)
        {
            Thing core = spawnedCores[i];
            if (core == null || core.Destroyed || core.MapHeld == map)
                return false;
        }

        return true;
    }

    internal bool IsEngineerOnMap(Map map) =>
        engineer != null && !engineer.Dead && !engineer.Destroyed && engineer.MapHeld == map;

    internal void HandleTrainMapRemoved(bool engineerLeftOnMap, bool allLootTaken)
    {
        if (trainMapExited || quest?.State != QuestState.Ongoing)
            return;

        trainMapExited = true;

        if (variant == SnowpiercerVariant.KingdomRescue)
        {
            if (engineerLeftOnMap || IsEngineerDeadOrLost())
            {
                FailQuestEngineerAbandoned();
                return;
            }

            shuttleArrivalTick = Find.TickManager.TicksGame + ShuttleArrivalDelayTicks;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_SnowpiercerShuttleScheduledLabel".Translate(),
                "LastAutumn_SnowpiercerShuttleScheduledText".Translate(ResolveEngineerName()),
                LetterDefOf.PositiveEvent,
                engineer?.GetCaravan() is Caravan c ? new LookTargets(c) : LookTargets.Invalid,
                relatedFaction: kingdom,
                quest: quest);
            return;
        }

        // Variants A and B complete once the blueprint and both cores have been extracted from the train site.
        if (allLootTaken)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_SnowpiercerLootSuccessLabel".Translate(),
                "LastAutumn_SnowpiercerLootSuccessText".Translate(),
                LetterDefOf.PositiveEvent,
                LookTargets.Invalid,
                relatedFaction: variant == SnowpiercerVariant.RebelIntel ? rebels : null,
                quest: quest);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        }
        else
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_SnowpiercerLootFailLabel".Translate(),
                "LastAutumn_SnowpiercerLootFailText".Translate(),
                LetterDefOf.NegativeEvent,
                LookTargets.Invalid,
                relatedFaction: variant == SnowpiercerVariant.RebelIntel ? rebels : null,
                quest: quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }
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
            Log.Error("[Last Autumn] Snowpiercer could not resolve Shuttle / Ship_Shuttle defs.");
            return;
        }

        Faction fac = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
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

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerShuttleArrivedLabel".Translate(),
            "LastAutumn_SnowpiercerShuttleArrivedText".Translate(ResolveEngineerName()),
            LetterDefOf.PositiveEvent,
            new LookTargets(landingSpot, home),
            relatedFaction: fac,
            quest: quest);
    }

    private void HandleShuttleSentSatisfied(Signal signal)
    {
        shuttleCompletedSuccessfully = true;

        var boarded = new HashSet<Pawn>();
        if (signal.args.TryGetArg("SENT", out List<Thing> sentThings) && sentThings != null)
        {
            for (int i = 0; i < sentThings.Count; i++)
            {
                if (sentThings[i] is Pawn p)
                    boarded.Add(p);
            }
        }
        else if (shuttleThing?.TryGetComp<CompTransporter>() is CompTransporter transporter)
        {
            for (int i = 0; i < transporter.innerContainer.Count; i++)
            {
                if (transporter.innerContainer[i] is Pawn p)
                    boarded.Add(p);
            }
        }

        int totalWorkers = workers.Count > 0 ? workers.Count : WorkerCount;
        int boardedWorkers = 0;
        for (int i = 0; i < workers.Count; i++)
        {
            if (workers[i] != null && boarded.Contains(workers[i]))
                boardedWorkers++;
        }

        bool allWorkersBoarded = boardedWorkers >= totalWorkers;

        if (ModsConfig.IdeologyActive)
        {
            HistoryEventDef charityEvent = allWorkersBoarded
                ? DefDatabase<HistoryEventDef>.GetNamedSilentFail("CharityFulfilled_ShuttleCrashRescue")
                : DefDatabase<HistoryEventDef>.GetNamedSilentFail("CharityRefused_ShuttleCrashRescue");
            if (charityEvent != null)
                Find.HistoryEventsManager.RecordEvent(new HistoryEvent(charityEvent));
        }

        ReleaseRemainingTemporaryColonists(exclude: boarded);

        string label = allWorkersBoarded
            ? "LastAutumn_SnowpiercerSuccessAllWorkersLabel".Translate().RawText
            : "LastAutumn_SnowpiercerSuccessPartialWorkersLabel".Translate().RawText;
        string text = allWorkersBoarded
            ? "LastAutumn_SnowpiercerSuccessAllWorkersText".Translate(ResolveEngineerName(), totalWorkers).RawText
            : "LastAutumn_SnowpiercerSuccessPartialWorkersText".Translate(ResolveEngineerName(), boardedWorkers, totalWorkers).RawText;

        Find.LetterStack?.ReceiveLetter(
            label,
            text,
            LetterDefOf.PositiveEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
            quest: quest);

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifySnowpiercerCompleted(quest, variant);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    private void FailQuestEngineerDead()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseRemainingTemporaryColonists();

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerFailEngineerDeadLabel".Translate(),
            "LastAutumn_SnowpiercerFailEngineerDeadText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestEngineerAbandoned()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseRemainingTemporaryColonists();

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerFailEngineerAbandonedLabel".Translate(),
            "LastAutumn_SnowpiercerFailEngineerAbandonedText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestShuttleMissed()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ReleaseRemainingTemporaryColonists();

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerFailShuttleMissedLabel".Translate(),
            "LastAutumn_SnowpiercerFailShuttleMissedText".Translate(ResolveEngineerName()),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestShuttleDestroyed()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ReleaseRemainingTemporaryColonists();

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerFailShuttleDestroyedLabel".Translate(),
            "LastAutumn_SnowpiercerFailShuttleDestroyedText".Translate(),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private void FailQuestHostile()
    {
        if (quest?.State != QuestState.Ongoing)
            return;

        ForceShuttleAway();
        ReleaseRemainingTemporaryColonists();

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerFailHostileLabel".Translate(),
            "LastAutumn_SnowpiercerFailHostileText".Translate(),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: kingdom,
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

    private void ReleaseRemainingTemporaryColonists(HashSet<Pawn> exclude = null)
    {
        var toRelease = new List<Pawn>();
        for (int i = 0; i < rescuedPawns.Count; i++)
        {
            Pawn p = rescuedPawns[i];
            if (p == null || p.Dead || p.Destroyed)
                continue;
            if (exclude != null && exclude.Contains(p))
                continue;
            if (p.Faction != Faction.OfPlayer)
                continue;

            toRelease.Add(p);
        }

        if (toRelease.Count == 0)
            return;

        // Release pawns in caravans first, ensuring empty caravans are cleaned up.
        var affectedCaravans = new HashSet<Caravan>();
        for (int i = 0; i < toRelease.Count; i++)
        {
            Caravan c = toRelease[i].GetCaravan();
            if (c != null)
                affectedCaravans.Add(c);
        }

        // Group spawned pawns by map so LeaveQuestPartUtility builds one exit Lord per map.
        var byMap = new Dictionary<Map, List<Pawn>>();
        var unspawned = new List<Pawn>();
        for (int i = 0; i < toRelease.Count; i++)
        {
            Pawn p = toRelease[i];
            if (p.Spawned && p.Map != null)
            {
                if (!byMap.TryGetValue(p.Map, out List<Pawn> list))
                {
                    list = new List<Pawn>();
                    byMap[p.Map] = list;
                }
                list.Add(p);
            }
            else
            {
                unspawned.Add(p);
            }
        }

        foreach (var kv in byMap)
            LeaveQuestPartUtility.MakePawnsLeave(kv.Value, sendLetter: false, quest, wakeUp: true);

        if (unspawned.Count > 0)
            LeaveQuestPartUtility.MakePawnsLeave(unspawned, sendLetter: false, quest, wakeUp: false);

        foreach (Caravan c in affectedCaravans)
        {
            if (c != null && !c.Destroyed && c.PawnsListForReading.Count == 0)
                c.Destroy();
        }
    }

    private bool IsEngineerDeadOrLost()
    {
        if (engineer == null)
            return true;
        return engineer.Dead || engineer.Destroyed || engineer.Discarded;
    }

    private string ResolveEngineerName() =>
        engineer?.Name?.ToStringShort ?? engineer?.LabelShort ?? "LastAutumn_EngineerTitle".Translate().RawText;

    public override void Cleanup()
    {
        base.Cleanup();

        if (!shuttleCompletedSuccessfully)
            ReleaseRemainingTemporaryColonists();

        if (realSite != null && !realSite.HasMap)
            QuestPart_DestroyWorldObject.TryRemove(realSite);

        if (decoySites != null)
        {
            for (int i = 0; i < decoySites.Count; i++)
            {
                Site_SnowpiercerDecoy decoy = decoySites[i];
                if (decoy != null && !decoy.HasMap)
                    QuestPart_DestroyWorldObject.TryRemove(decoy);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref variant, "variant", SnowpiercerVariant.KingdomRescue);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_Values.Look(ref shuttleTag, "shuttleTag");
        Scribe_References.Look(ref realSite, "realSite");
        Scribe_Collections.Look(ref decoySites, "decoySites", LookMode.Reference);
        Scribe_References.Look(ref engineer, "engineer");
        Scribe_Collections.Look(ref workers, "workers", LookMode.Reference);
        Scribe_Collections.Look(ref rescuedPawns, "rescuedPawns", LookMode.Reference);
        Scribe_References.Look(ref spawnedBlueprint, "spawnedBlueprint");
        Scribe_Collections.Look(ref spawnedCores, "spawnedCores", LookMode.Reference);
        Scribe_Values.Look(ref sitesSpawned, "sitesSpawned", false);
        Scribe_Values.Look(ref trainMapGenerated, "trainMapGenerated", false);
        Scribe_Values.Look(ref trainMapExited, "trainMapExited", false);
        Scribe_Values.Look(ref shuttleArrivalTick, "shuttleArrivalTick", -1);
        Scribe_Values.Look(ref shuttleSpawned, "shuttleSpawned", false);
        Scribe_Values.Look(ref shuttleForcedAwayByFailure, "shuttleForcedAwayByFailure", false);
        Scribe_Values.Look(ref shuttleCompletedSuccessfully, "shuttleCompletedSuccessfully", false);
        Scribe_References.Look(ref shuttleThing, "shuttleThing");
        Scribe_References.Look(ref transportShip, "transportShip");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            decoySites ??= new List<Site_SnowpiercerDecoy>();
            decoySites.RemoveAll(s => s == null);
            workers ??= new List<Pawn>();
            workers.RemoveAll(p => p == null);
            rescuedPawns ??= new List<Pawn>();
            rescuedPawns.RemoveAll(p => p == null);
            spawnedCores ??= new List<Thing>();
            spawnedCores.RemoveAll(t => t == null);

            if (realSite != null)
            {
                realSite.linkedQuest = quest;
                realSite.variant = variant;
                realSite.disguisedAsSuspectedSignal = variant == SnowpiercerVariant.SelfIntercept;
                realSite.forceRemoveWorldObjectWhenMapRemoved = true;
            }
            for (int i = 0; i < decoySites.Count; i++)
            {
                decoySites[i].linkedQuest = quest;
                decoySites[i].forceRemoveWorldObjectWhenMapRemoved = true;
            }
        }
    }
}

public sealed class Site_Snowpiercer : Site
{
    internal Quest linkedQuest;
    internal SnowpiercerVariant variant;
    internal bool disguisedAsSuspectedSignal;

    private bool pendingExitSnapshot;
    private bool snapshotEngineerOnMap;
    private bool snapshotAllLootTaken;

    public override AcceptanceReport CanBeSettled => false;

    public override string Label => disguisedAsSuspectedSignal
        ? "LastAutumn_SnowpiercerSuspectedSiteLabel".Translate().RawText
        : base.Label;

    public override string GetDescription() => disguisedAsSuspectedSignal
        ? "LastAutumn_SnowpiercerSuspectedSiteDesc".Translate().RawText
        : base.GetDescription();

    internal QuestPart_Snowpiercer FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_Snowpiercer part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_Snowpiercer candidate) &&
                    candidate.realSite == this)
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
        SnowpiercerUtility.EnsurePermanentWhiteout(Map);
        if (disguisedAsSuspectedSignal)
        {
            disguisedAsSuspectedSignal = false;
            Messages.Message("LastAutumn_SnowpiercerRealFoundMsg".Translate(), this, MessageTypeDefOf.PositiveEvent);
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

        QuestPart_Snowpiercer questPart = FindQuestPart();
        if (questPart != null)
        {
            pendingExitSnapshot = true;
            snapshotEngineerOnMap = questPart.IsEngineerOnMap(Map);
            snapshotAllLootTaken = questPart.AreAllKeySuppliesRemovedFromMap(Map);
        }

        // Single-entry site: always removed when all player pawns leave.
        alsoRemoveWorldObject = true;
        return true;
    }

    public override void Notify_MyMapRemoved(Map map)
    {
        base.Notify_MyMapRemoved(map);
        QuestPart_Snowpiercer questPart = FindQuestPart();
        if (questPart == null)
            return;

        bool engineerOnMap = pendingExitSnapshot ? snapshotEngineerOnMap : questPart.IsEngineerOnMap(map);
        bool allLootTaken = pendingExitSnapshot ? snapshotAllLootTaken : questPart.AreAllKeySuppliesRemovedFromMap(map);
        pendingExitSnapshot = false;
        questPart.HandleTrainMapRemoved(engineerOnMap, allLootTaken);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
        Scribe_Values.Look(ref variant, "variant", SnowpiercerVariant.KingdomRescue);
        Scribe_Values.Look(ref disguisedAsSuspectedSignal, "disguisedAsSuspectedSignal", false);
    }
}

public sealed class Site_SnowpiercerDecoy : Site
{
    internal Quest linkedQuest;

    public override AcceptanceReport CanBeSettled => false;

    public override void PostMapGenerate()
    {
        base.PostMapGenerate();
        SnowpiercerUtility.EnsurePermanentWhiteout(Map);
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_SnowpiercerDecoyArrivedLabel".Translate(),
            "LastAutumn_SnowpiercerDecoyArrivedText".Translate(),
            LetterDefOf.NeutralEvent,
            new LookTargets(Map.Center, Map),
            quest: linkedQuest);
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

        alsoRemoveWorldObject = true;
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
    }
}

public sealed class LordJob_SnowpiercerPassengers : LordJob
{
    private IntVec3 shelterSpot;

    public LordJob_SnowpiercerPassengers() { }

    public LordJob_SnowpiercerPassengers(IntVec3 shelterSpot)
    {
        this.shelterSpot = shelterSpot;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var shelterToil = new LordToil_SnowpiercerShelter(shelterSpot);
        graph.StartingToil = shelterToil;
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref shelterSpot, "shelterSpot");
    }
}

internal sealed class LordToil_SnowpiercerShelter : LordToil
{
    private readonly IntVec3 shelterSpot;

    public LordToil_SnowpiercerShelter(IntVec3 shelterSpot)
    {
        this.shelterSpot = shelterSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_SnowpiercerShelter ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, shelterSpot);
        }
    }
}

public sealed class LordJob_SnowpiercerDefenders : LordJob
{
    private IntVec3 defendSpot;

    public LordJob_SnowpiercerDefenders() { }

    public LordJob_SnowpiercerDefenders(IntVec3 defendSpot)
    {
        this.defendSpot = defendSpot;
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var defendToil = new LordToil_SnowpiercerDefend(defendSpot);
        graph.StartingToil = defendToil;
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref defendSpot, "defendSpot");
    }
}

internal sealed class LordToil_SnowpiercerDefend : LordToil
{
    private readonly IntVec3 defendSpot;

    public LordToil_SnowpiercerDefend(IntVec3 defendSpot)
    {
        this.defendSpot = defendSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_SnowpiercerDefendTrain ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState == null)
                continue;
            pawn.mindState.duty = new PawnDuty(dutyDef, defendSpot, 14f);
        }
    }
}

public sealed class FloatMenuOptionProvider_RescueTrainPassenger : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn colonist = context.FirstSelectedPawn;
        if (colonist == null || !colonist.IsColonistPlayerControlled || clickedPawn == null || clickedPawn == colonist)
            return null;

        QuestPart_Snowpiercer part = SnowpiercerUtility.FindActiveQuestPartForUnrescuedPassenger(clickedPawn);
        if (part == null)
            return null;

        string labelKey = part.IsEngineer(clickedPawn)
            ? "LastAutumn_RescueEngineerOption"
            : "LastAutumn_RescueWorkerOption";
        TaggedString label = labelKey.Translate(clickedPawn.LabelShort);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        JobDef rescueJobDef = LastAutumnDefs.LastAutumn_RescueTrainPassenger;
        if (rescueJobDef == null)
            return null;

        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(rescueJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.High);

        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_RescueTrainPassenger : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => target.Dead || SnowpiercerUtility.FindActiveQuestPartForUnrescuedPassenger(target) == null);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil rescue = ToilMaker.MakeToil("RescueTrainPassenger");
        rescue.initAction = () =>
        {
            QuestPart_Snowpiercer part = SnowpiercerUtility.FindActiveQuestPartForUnrescuedPassenger(target);
            part?.RescuePassenger(target);
        };
        rescue.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return rescue;
    }
}

internal static class SnowpiercerUtility
{
    internal static void EnsurePermanentWhiteout(Map map)
    {
        if (map == null || LastAutumnDefs.LastAutumn_Whiteout == null)
            return;

        GameConditionDef whiteoutDef = DefDatabase<GameConditionDef>.GetNamedSilentFail("LastAutumn_Whiteout");
        if (whiteoutDef != null && !map.gameConditionManager.ConditionIsActive(whiteoutDef))
        {
            GameCondition condition = GameConditionMaker.MakeConditionPermanent(whiteoutDef);
            map.gameConditionManager.RegisterCondition(condition);
        }

        if (map.weatherManager.curWeather != LastAutumnDefs.LastAutumn_Whiteout)
            map.weatherManager.TransitionTo(LastAutumnDefs.LastAutumn_Whiteout);

        // The storm is already underway when the caravan arrives at either site.
        map.weatherManager.curWeatherAge = Math.Max(map.weatherManager.curWeatherAge, (int)WeatherManager.TransitionTicks);
        map.GetComponent<MapComponent_WhiteoutVisuals>()?.SkipArrivalSweep();
    }

    internal static void ApplyHandWarmerWarmth(Pawn pawn)
    {
        if (pawn?.health == null)
            return;

        HediffDef warmthDef = LastAutumnDefs.LastAutumn_HandWarmerWarmth
            ?? DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_HandWarmerWarmth");
        if (warmthDef == null)
            return;

        Hediff existing = pawn.health.hediffSet.GetFirstHediffOfDef(warmthDef);
        Hediff hediff = existing ?? pawn.health.AddHediff(warmthDef);
        if (hediff is HediffWithComps withComps)
        {
            HediffComp_Disappears disappears = withComps.TryGetComp<HediffComp_Disappears>();
            if (disappears != null)
                disappears.ticksToDisappear = QuestPart_Snowpiercer.HandWarmerDurationTicks;
        }
    }

    internal static QuestPart_Snowpiercer FindActiveQuestPartForUnrescuedPassenger(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Snowpiercer part = q.GetFirstPartOfType<QuestPart_Snowpiercer>();
            if (part != null && part.IsUnrescuedPassenger(pawn))
                return part;
        }

        return null;
    }

    internal static bool IsRescuedSnowpiercerPawn(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Snowpiercer part = q.GetFirstPartOfType<QuestPart_Snowpiercer>();
            if (part != null && part.IsRescuedSnowpiercerPawn(pawn))
                return true;
        }

        return false;
    }

    internal static bool IsWorkerAllowedOnShuttle(CompShuttle shuttle, Thing thing)
    {
        if (shuttle?.parent == null || thing is not Pawn pawn || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || q.State != QuestState.Ongoing)
                continue;

            QuestPart_Snowpiercer part = q.GetFirstPartOfType<QuestPart_Snowpiercer>();
            if (part != null && part.shuttleThing == shuttle.parent && part.IsRescuedWorker(pawn))
                return true;
        }

        return false;
    }
}

[StaticConstructorOnStartup]
internal static class SnowpiercerPatches
{
    static SnowpiercerPatches()
    {
        var harmony = new Harmony("alan.lastautumn");
        harmony.CreateClassProcessor(typeof(DisableReformCaravanPatch)).Patch();
        harmony.CreateClassProcessor(typeof(AllowRescuedLodgersInCaravanPatch)).Patch();
        harmony.CreateClassProcessor(typeof(AllowRescuedWorkersOnShuttlePatch)).Patch();
    }

    // Disables reforming a caravan on Snowpiercer & Decoy sites even when safe,
    // which automatically enables ExitMapGrid so players can only leave via the map edges.
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanFormOrReformCaravanNow), MethodType.Getter)]
    private static class DisableReformCaravanPatch
    {
        private static void Postfix(FormCaravanComp __instance, ref bool __result)
        {
            if (__result && __instance?.parent is Site_Snowpiercer or Site_SnowpiercerDecoy)
                __result = false;
        }
    }

    // Allows rescued Snowpiercer temporary colonists (who have ExtraHomeFaction / IsQuestLodger)
    // to be included when forming caravans or loading transport pods / shuttles.
    [HarmonyPatch(typeof(CaravanFormingUtility), nameof(CaravanFormingUtility.AllSendablePawns))]
    private static class AllowRescuedLodgersInCaravanPatch
    {
        private static void Postfix(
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
                if (!SnowpiercerUtility.IsRescuedSnowpiercerPawn(pawn))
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
    }

    // Allows rescued Snowpiercer workers to board the Kingdom pickup shuttle optionally,
    // without making them mandatory for manual early takeoff (only the engineer is required).
    [HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.IsAllowed))]
    private static class AllowRescuedWorkersOnShuttlePatch
    {
        private static void Postfix(CompShuttle __instance, Thing t, ref bool __result)
        {
            if (!__result && SnowpiercerUtility.IsWorkerAllowedOnShuttle(__instance, t))
                __result = true;
        }
    }
}
