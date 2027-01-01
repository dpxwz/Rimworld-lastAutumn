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

public sealed class QuestNode_BlindSpotRelay : QuestNode
{
    internal const int FailGoodwillPenalty = 20;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_BorderWeatherStationSite != null &&
        LastAutumnDefs.LastAutumn_BorderWeatherStation != null &&
        LastAutumnDefs.LastAutumn_WeatherMonitoringDevice != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();
        slate.Set("resolvedQuestName", "LastAutumn_BlindSpotRelayName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_BlindSpotRelayDescription".Translate(
            Faction.OfPlayer.Name).RawText);

        var part = QuestGen.quest.AddPart<QuestPart_BlindSpotRelay>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        part.kingdom = kingdom;
        part.rebels = rebels;
    }
}

public sealed class QuestPart_BlindSpotRelay : QuestPartActivable
{
    internal string siteTag;
    internal Faction kingdom;
    internal Faction rebels;
    internal Site_BorderWeatherStation site;

    private bool campaignNotified;
    private bool failGoodwillPenaltyApplied;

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

        site = (Site_BorderWeatherStation)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_BorderWeatherStation,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_BorderWeatherStationSite);
        site.doorsAlwaysOpenForPlayerPawns = true;
        site.forceRemoveWorldObjectWhenMapRemoved = true;
        site.linkedQuest = quest;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
        Disable();
    }

    internal void NotifyRelayInstalled()
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        NotifyCampaignResolvedOnce();

        if (quest?.State == QuestState.Ongoing)
        {
            Current.Game?.GetComponent<LastAutumnRebelIntel>()?.ReadDocument("Relay", 2);
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_BlindSpotRelaySuccessLabel".Translate(),
                "LastAutumn_BlindSpotRelaySuccessText".Translate(),
                LetterDefOf.PositiveEvent,
                site != null ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: rebels ?? LastAutumnCampaign.FindRebelFaction(),
                quest: quest);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        }
    }

    internal void NotifyDeviceDestroyed()
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        NotifyCampaignResolvedOnce();

        if (quest?.State == QuestState.Ongoing)
        {
            ApplyFailureGoodwillPenaltyOnce();
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_BlindSpotRelayDeviceDestroyedLabel".Translate(),
                "LastAutumn_BlindSpotRelayDeviceDestroyedText".Translate(),
                LetterDefOf.NegativeEvent,
                site != null ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: rebels ?? LastAutumnCampaign.FindRebelFaction(),
                quest: quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }
    }

    internal void NotifyAbandonedMap()
    {
        if (site != null)
            site.questEndedAwaitingExit = true;

        NotifyCampaignResolvedOnce();

        if (quest?.State == QuestState.Ongoing)
        {
            ApplyFailureGoodwillPenaltyOnce();
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_BlindSpotRelayAbandonedLabel".Translate(),
                "LastAutumn_BlindSpotRelayAbandonedText".Translate(),
                LetterDefOf.NegativeEvent,
                site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: rebels ?? LastAutumnCampaign.FindRebelFaction(),
                quest: quest);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
        }
    }

    private void ApplyFailureGoodwillPenaltyOnce()
    {
        if (failGoodwillPenaltyApplied)
            return;

        failGoodwillPenaltyApplied = true;
        HistoryEventDef reason = LastAutumnDefs.LastAutumn_BlindSpotRelayFailed
            ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_BlindSpotRelayFailed");
        GlobalTargetInfo? look = site?.Spawned == true
            ? (GlobalTargetInfo?)new GlobalTargetInfo(site)
            : null;
        LastAutumnCampaign.TryAffectRebelGoodwill(
            -QuestNode_BlindSpotRelay.FailGoodwillPenalty,
            reason,
            look,
            rebels);
    }

    private void NotifyCampaignResolvedOnce()
    {
        if (campaignNotified)
            return;

        campaignNotified = true;
        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyBlindSpotRelayResolved(quest);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (quest != null && quest.State == QuestState.EndedFailed)
            ApplyFailureGoodwillPenaltyOnce();

        if (quest != null && quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
            NotifyCampaignResolvedOnce();

        if (site == null)
            return;

        site.questEndedAwaitingExit = true;
        // Keep the site open while the player is still on the map; Site_BorderWeatherStation removes it after they leave.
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
        Scribe_Values.Look(ref campaignNotified, "campaignNotified");
        Scribe_Values.Look(ref failGoodwillPenaltyApplied, "failGoodwillPenaltyApplied");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && site != null)
        {
            site.linkedQuest = quest;
            site.forceRemoveWorldObjectWhenMapRemoved = true;
        }
    }
}

public sealed class Site_BorderWeatherStation : Site
{
    internal Quest linkedQuest;
    internal bool questEndedAwaitingExit;

    public override AcceptanceReport CanBeSettled => false;

    internal QuestPart_BlindSpotRelay FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_BlindSpotRelay part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_BlindSpotRelay candidate) &&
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

        // The border weather station can only be entered once; leaving always removes the site.
        alsoRemoveWorldObject = true;
        return true;
    }

    public override void Notify_MyMapRemoved(Map map)
    {
        base.Notify_MyMapRemoved(map);
        QuestPart_BlindSpotRelay questPart = FindQuestPart();
        if (!questEndedAwaitingExit && questPart?.quest?.State == QuestState.Ongoing)
            questPart.NotifyAbandonedMap();
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        MapComponent_BorderWeatherStation comp = HasMap ? Map.GetComponent<MapComponent_BorderWeatherStation>() : null;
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

public sealed class MapComponent_BorderWeatherStation : MapComponent
{
    internal const float SpotRadius = 12f;

    internal const int TrespassGoodwillPenalty = 10;
    internal const int TamperGoodwillPenalty = 40;
    internal const int GuardEscapedGoodwillPenalty = 80;
    internal const int FreshSightCooldownTicks = 90;
    internal const int LingerRewarnTicks = 240;
    internal const int GlobalTrespassGraceTicks = 60;
    internal const int TamperWarnIntervalTicks = 180;
    internal const int ReinforcementIntervalTicks = 6 * GenDate.TicksPerHour;

    private bool isWeatherStationMap;
    private Faction kingdom;
    private Building_WeatherMonitoringDevice weatherDevice;
    private List<Pawn> guards = new();
    private List<IntVec3> patrolPoints = new();
    private List<WeatherStationGuardPatrolState> guardPatrolStates = new();

    private int trespassSightCount;
    private int lastGlobalTrespassWarnTick = -1000;
    private int lastTamperWarnTick = -1000;
    private bool tamperLetterSent;
    private bool combatStarted;
    private bool fleeTriggered;
    private bool escapeGoodwillSettled;
    private int nextReinforcementTick = -1;
    private bool reinforcementNoticeSent;
    private bool relayCompleted;
    private bool deviceDestroyedHandled;

    // Transient sight-edge state to distinguish discrete sightings without spamming every tick.
    private readonly HashSet<int> currentlySeenColonistIds = new();
    private readonly Dictionary<int, int> colonistLastWarnTicks = new();

    public MapComponent_BorderWeatherStation(Map map) : base(map)
    {
    }

    internal bool IsWeatherStationMap => isWeatherStationMap || map?.Parent is Site_BorderWeatherStation;
    internal Faction Kingdom => kingdom ??= LastAutumnCampaign.GetOrCreateKingdom();
    internal Building_WeatherMonitoringDevice WeatherDevice => weatherDevice;
    internal IReadOnlyList<Pawn> Guards => guards;
    internal IReadOnlyList<IntVec3> PatrolPoints => patrolPoints;
    internal IReadOnlyList<WeatherStationGuardPatrolState> GuardPatrolStates => guardPatrolStates;
    internal bool IsKingdomHostile => Kingdom != null && Kingdom.HostileTo(Faction.OfPlayer);
    internal bool CombatStarted => combatStarted;
    internal bool FleeTriggered => fleeTriggered;

    internal void InitializeStation(
        Faction stationKingdom,
        Building_WeatherMonitoringDevice device,
        List<Pawn> stationGuards,
        List<IntVec3> waypoints,
        List<WeatherStationGuardPatrolState> patrolStates = null)
    {
        isWeatherStationMap = true;
        kingdom = stationKingdom;
        weatherDevice = device;
        guards = stationGuards != null ? new List<Pawn>(stationGuards) : new List<Pawn>();
        patrolPoints = waypoints != null ? new List<IntVec3>(waypoints) : new List<IntVec3>();
        guardPatrolStates = patrolStates != null
            ? new List<WeatherStationGuardPatrolState>(patrolStates)
            : new List<WeatherStationGuardPatrolState>();
    }

    internal WeatherStationGuardPatrolState GetPatrolState(Pawn pawn)
    {
        if (pawn == null || guardPatrolStates == null)
            return null;

        for (int i = 0; i < guardPatrolStates.Count; i++)
        {
            WeatherStationGuardPatrolState state = guardPatrolStates[i];
            if (state?.guard == pawn)
                return state;
        }

        return null;
    }

    internal bool IsStationGuard(Pawn pawn) =>
        pawn != null && IsWeatherStationMap && guards.Contains(pawn);

    internal LordJob_WeatherStationGuard FindGuardLordJob()
    {
        if (map?.lordManager?.lords == null)
            return null;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_WeatherStationGuard job)
                return job;
        }

        return null;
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
        if (!IsWeatherStationMap || IsKingdomHostile || combatStarted || fleeTriggered)
            return;

        List<Pawn> colonists = map.mapPawns?.FreeColonistsSpawned;
        if (colonists == null || colonists.Count == 0)
        {
            currentlySeenColonistIds.Clear();
            return;
        }

        int ticks = Find.TickManager.TicksGame;

        // 1. Highest priority: colonist caught actively interacting with the weather monitoring device.
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn colonist = colonists[i];
            if (colonist == null || !colonist.Spawned || colonist.Dead || colonist.Downed)
                continue;

            if (!IsInteractingWithWeatherDevice(colonist))
                continue;

            if (!TryFindSeeingGuardForPawn(colonist, out Pawn spotter))
                continue;

            currentlySeenColonistIds.Add(colonist.thingIDNumber);
            colonistLastWarnTicks[colonist.thingIDNumber] = ticks;

            if (ticks - lastTamperWarnTick < TamperWarnIntervalTicks)
                return;

            lastTamperWarnTick = ticks;
            lastGlobalTrespassWarnTick = ticks;
            HandleTamperingSpotted(spotter, colonist);
            return;
        }

        // 2. Normal sightings of trespassing colonists:
        //    Every sighting warns the colonist to leave immediately; goodwill drops from the 2nd sighting onward.
        bool warnedThisCheck = false;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn colonist = colonists[i];
            if (colonist == null || !colonist.Spawned || colonist.Dead || colonist.Downed)
                continue;

            int id = colonist.thingIDNumber;
            if (!TryFindSeeingGuardForPawn(colonist, out Pawn spotter))
            {
                currentlySeenColonistIds.Remove(id);
                continue;
            }

            bool wasSeen = currentlySeenColonistIds.Contains(id);
            currentlySeenColonistIds.Add(id);

            if (warnedThisCheck || ticks - lastGlobalTrespassWarnTick < GlobalTrespassGraceTicks)
                continue;

            colonistLastWarnTicks.TryGetValue(id, out int lastWarn);
            bool shouldTrigger = !wasSeen
                ? ticks - lastWarn >= FreshSightCooldownTicks
                : ticks - lastWarn >= LingerRewarnTicks;

            if (!shouldTrigger)
                continue;

            warnedThisCheck = true;
            lastGlobalTrespassWarnTick = ticks;
            colonistLastWarnTicks[id] = ticks;
            HandleTrespassSpotted(spotter, colonist);
            if (IsKingdomHostile)
                return;
        }
    }

    private static bool IsInteractingWithWeatherDevice(Pawn colonist) =>
        colonist?.jobs?.curDriver is JobDriver_InstallSignalRelay { IsActivelyInstalling: true };

    private void HandleTamperingSpotted(Pawn spotter, Pawn colonist)
    {
        string spotterName = ResolveGuardName(spotter);
        string colonistName = colonist?.Name?.ToStringShort ?? colonist?.LabelShort ?? "";
        Faction fac = Kingdom;

        int actualDrop = 0;
        if (fac != null)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                fac,
                -TamperGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_WeatherStationCaughtTampering,
                canSendMessage: true,
                canSendHostilityLetter: true,
                lookTarget: colonist);
            actualDrop = Math.Max(0, -actualDelta);
        }

        Messages.Message(
            "LastAutumn_WeatherStationTamperingSpottedMsg".Translate(spotterName, colonistName, actualDrop),
            new LookTargets(spotter, colonist),
            MessageTypeDefOf.ThreatBig);

        if (!tamperLetterSent)
        {
            tamperLetterSent = true;
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_WeatherStationTamperingSpottedLabel".Translate(),
                "LastAutumn_WeatherStationTamperingSpottedText".Translate(spotterName, colonistName, actualDrop),
                LetterDefOf.ThreatSmall,
                new LookTargets(spotter, colonist),
                relatedFaction: fac);
        }

        if (IsKingdomHostile)
            TransitionGuardsToCombat();
    }

    private void HandleTrespassSpotted(Pawn spotter, Pawn colonist)
    {
        trespassSightCount++;
        string spotterName = ResolveGuardName(spotter);
        string colonistName = colonist?.Name?.ToStringShort ?? colonist?.LabelShort ?? "";

        if (trespassSightCount <= 1)
        {
            Messages.Message(
                "LastAutumn_WeatherStationFirstSightWarning".Translate(spotterName, colonistName),
                new LookTargets(spotter, colonist),
                MessageTypeDefOf.ThreatSmall);
            return;
        }

        Faction fac = Kingdom;
        int actualDrop = 0;
        if (fac != null)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                fac,
                -TrespassGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_WeatherStationTrespassWarning,
                canSendMessage: true,
                canSendHostilityLetter: true,
                lookTarget: colonist);
            actualDrop = Math.Max(0, -actualDelta);
        }

        Messages.Message(
            "LastAutumn_WeatherStationRepeatSightWarning".Translate(spotterName, colonistName, actualDrop),
            new LookTargets(spotter, colonist),
            MessageTypeDefOf.ThreatSmall);

        if (IsKingdomHostile)
            TransitionGuardsToCombat();
    }

    internal void OnGuardAttackedByPlayer(Pawn guard, DamageInfo dinfo)
    {
        if (!IsWeatherStationMap || guard == null)
            return;

        combatStarted = true;
        CheckGuardCasualties();
        if (!fleeTriggered)
            FindGuardLordJob()?.TransitionToCombat();
    }

    internal void OnGuardDownedOrDied(Pawn guard)
    {
        if (!IsWeatherStationMap || guard == null || !IsStationGuard(guard))
            return;

        BeginGuardFlee(guard);
    }

    internal void TransitionGuardsToCombat()
    {
        combatStarted = true;
        if (!fleeTriggered)
            FindGuardLordJob()?.TransitionToCombat();
    }

    internal void CheckGuardCasualties()
    {
        if (!IsWeatherStationMap || fleeTriggered)
            return;

        for (int i = 0; i < guards.Count; i++)
        {
            Pawn guard = guards[i];
            if (guard == null)
                continue;

            bool casualty = guard.Dead || guard.Destroyed || guard.Downed;
            if (!casualty)
                continue;

            if (combatStarted || !IsDownedPurelyByCold(guard))
            {
                BeginGuardFlee(guard);
                return;
            }
        }
    }

    private static bool IsDownedPurelyByCold(Pawn guard)
    {
        if (guard == null || guard.Dead || guard.Destroyed || !guard.Downed || guard.health?.hediffSet == null)
            return false;

        Hediff hypo = guard.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Hypothermia);
        if (hypo == null || hypo.Severity < 0.6f)
            return false;

        return !guard.health.hediffSet.HasNaturallyHealingInjury();
    }

    private void BeginGuardFlee(Pawn fallenGuard)
    {
        if (fleeTriggered)
            return;

        fleeTriggered = true;
        combatStarted = true;

        bool hasConsciousSurvivor = false;
        Pawn survivor = null;
        for (int i = 0; i < guards.Count; i++)
        {
            Pawn g = guards[i];
            if (g != null && g != fallenGuard && g.Spawned && !g.Dead && !g.Downed)
            {
                hasConsciousSurvivor = true;
                survivor = g;
                break;
            }
        }

        if (hasConsciousSurvivor)
        {
            Messages.Message(
                "LastAutumn_WeatherStationGuardFleeingMsg".Translate(ResolveGuardName(survivor)),
                new LookTargets(survivor),
                MessageTypeDefOf.ThreatBig);
        }

        FindGuardLordJob()?.TransitionToFlee();
    }

    internal void OnGuardEscapedMap(Pawn guard)
    {
        if (!IsWeatherStationMap || !fleeTriggered || escapeGoodwillSettled)
            return;

        escapeGoodwillSettled = true;
        Faction fac = Kingdom;
        string guardName = ResolveGuardName(guard);

        int actualDrop = 0;
        if (fac != null)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                fac,
                -GuardEscapedGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_WeatherStationCommissariatEscaped,
                canSendMessage: true,
                canSendHostilityLetter: true);
            actualDrop = Math.Max(0, -actualDelta);
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WeatherStationGuardEscapedLabel".Translate(guardName),
            "LastAutumn_WeatherStationGuardEscapedText".Translate(guardName, actualDrop),
            LetterDefOf.ThreatBig,
            map?.Parent != null ? new LookTargets(map.Parent) : LookTargets.Invalid,
            relatedFaction: fac);
    }

    internal void NotifyRelayInstalled()
    {
        if (relayCompleted)
            return;

        relayCompleted = true;
        GetQuestPart()?.NotifyRelayInstalled();
    }

    internal void NotifyDeviceDestroyed()
    {
        if (relayCompleted || deviceDestroyedHandled)
            return;

        deviceDestroyedHandled = true;
        GetQuestPart()?.NotifyDeviceDestroyed();
    }

    internal Pawn FindNearestHostileToKingdom(Pawn searcher)
    {
        Faction fac = Kingdom;
        if (fac == null || searcher == null || !searcher.Spawned)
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

    private QuestPart_BlindSpotRelay GetQuestPart() =>
        (map?.Parent as Site_BorderWeatherStation)?.FindQuestPart();

    private static string ResolveGuardName(Pawn guard) =>
        guard?.Name?.ToStringShort ?? guard?.LabelShort ?? "LastAutumn_WeatherStationGuardFallbackName".Translate().RawText;

    public override void MapComponentTick()
    {
        if (!IsWeatherStationMap)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks % 10 == 0)
            CheckGuardCasualties();

        if (ticks % 30 == 0)
        {
            if (!relayCompleted && !deviceDestroyedHandled &&
                (weatherDevice == null || weatherDevice.Destroyed))
            {
                NotifyDeviceDestroyed();
            }

            TickHostileReinforcements(ticks);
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
                Messages.Message("LastAutumn_WeatherStationReinforcementsInbound".Translate(),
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
            customLetterLabel = "LastAutumn_WeatherStationReinforcementLabel".Translate(),
            customLetterText = "LastAutumn_WeatherStationReinforcementText".Translate(fac.Name)
        };

        IncidentDefOf.RaidEnemy?.Worker?.TryExecute(parms);
    }

    internal string GetReinforcementInspectLine()
    {
        if (!IsWeatherStationMap || !IsKingdomHostile || nextReinforcementTick < 0)
            return null;

        int remaining = Math.Max(0, nextReinforcementTick - Find.TickManager.TicksGame);
        return "LastAutumn_WeatherStationReinforcementCountdown".Translate(remaining.ToStringTicksToPeriod());
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isWeatherStationMap, "isWeatherStationMap", false);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref weatherDevice, "weatherDevice");
        Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
        Scribe_Collections.Look(ref patrolPoints, "patrolPoints", LookMode.Value);
        Scribe_Collections.Look(ref guardPatrolStates, "guardPatrolStates", LookMode.Deep);
        Scribe_Values.Look(ref trespassSightCount, "trespassSightCount", 0);
        Scribe_Values.Look(ref lastGlobalTrespassWarnTick, "lastGlobalTrespassWarnTick", -1000);
        Scribe_Values.Look(ref lastTamperWarnTick, "lastTamperWarnTick", -1000);
        Scribe_Values.Look(ref tamperLetterSent, "tamperLetterSent", false);
        Scribe_Values.Look(ref combatStarted, "combatStarted", false);
        Scribe_Values.Look(ref fleeTriggered, "fleeTriggered", false);
        Scribe_Values.Look(ref escapeGoodwillSettled, "escapeGoodwillSettled", false);
        Scribe_Values.Look(ref nextReinforcementTick, "nextReinforcementTick", -1);
        Scribe_Values.Look(ref reinforcementNoticeSent, "reinforcementNoticeSent", false);
        Scribe_Values.Look(ref relayCompleted, "relayCompleted", false);
        Scribe_Values.Look(ref deviceDestroyedHandled, "deviceDestroyedHandled", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            guards ??= new List<Pawn>();
            guards.RemoveAll(p => p == null);
            patrolPoints ??= new List<IntVec3>();
            guardPatrolStates ??= new List<WeatherStationGuardPatrolState>();
            guardPatrolStates.RemoveAll(s => s == null || s.guard == null || s.waypoints == null || s.waypoints.Count == 0);
        }
    }
}

public sealed class LordJob_WeatherStationGuard : LordJob, ISearchVisionProvider
{
    internal const string CombatMemo = "LastAutumn_WeatherStationCombat";
    internal const string FleeMemo = "LastAutumn_WeatherStationFlee";

    private Faction faction;

    public LordJob_WeatherStationGuard()
    {
    }

    public LordJob_WeatherStationGuard(Faction faction)
    {
        this.faction = faction;
    }

    // Fleeing is explicitly controlled by casualty triggers (after 1 Commissariat guard is downed or killed).
    public override bool AddFleeToil => false;

    internal bool IsCombatHostileToPlayer =>
        lord?.CurLordToil is LordToil_WeatherStationCombat;

    internal bool IsFleeing =>
        lord?.CurLordToil is LordToil_WeatherStationFlee;

    internal bool IsLocalHostileToPlayer =>
        IsCombatHostileToPlayer || IsFleeing;

    internal MapComponent_BorderWeatherStation StationComp =>
        Map?.GetComponent<MapComponent_BorderWeatherStation>();

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (lord?.CurLordToil is not LordToil_WeatherStationPatrol)
            return;

        MapComponent_BorderWeatherStation comp = StationComp;
        if (comp == null || !comp.IsWeatherStationMap || comp.IsKingdomHostile || comp.CombatStarted || comp.FleeTriggered)
            return;

        IReadOnlyList<Pawn> stationGuards = comp.Guards;
        if (stationGuards == null)
            return;

        for (int i = 0; i < stationGuards.Count; i++)
        {
            Pawn guard = stationGuards[i];
            if (SearchVisionOverlayUtility.CanPawnSee(guard, map))
                results.Add(new SearchSightSource(guard, MapComponent_BorderWeatherStation.SpotRadius));
        }
    }

    internal void TransitionToCombat() => lord?.ReceiveMemo(CombatMemo);
    internal void TransitionToFlee() => lord?.ReceiveMemo(FleeMemo);

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var patrolToil = new LordToil_WeatherStationPatrol();
        graph.StartingToil = patrolToil;

        var combatToil = new LordToil_WeatherStationCombat();
        graph.AddToil(combatToil);

        var fleeToil = new LordToil_WeatherStationFlee();
        graph.AddToil(fleeToil);

        // Patrol -> Combat when attacked or Kingdom becomes hostile.
        var toCombat = new Transition(patrolToil, combatToil);
        toCombat.AddTrigger(new Trigger_Memo(CombatMemo));
        toCombat.AddTrigger(new Trigger_BecamePlayerEnemy());
        toCombat.AddPostAction(new TransitionAction_WakeAll());
        toCombat.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toCombat);

        // Patrol / Combat -> Flee as soon as one Commissariat guard dies or is downed.
        var toFlee = new Transition(patrolToil, fleeToil);
        toFlee.AddSource(combatToil);
        toFlee.AddTrigger(new Trigger_Memo(FleeMemo));
        toFlee.AddPostAction(new TransitionAction_WakeAll());
        toFlee.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toFlee);

        return graph;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        MapComponent_BorderWeatherStation comp = StationComp;
        if (comp == null || p == null)
            return;

        if (condition == PawnLostCondition.ExitedMap && (IsFleeing || comp.FleeTriggered))
            comp.OnGuardEscapedMap(p);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
    }
}

public sealed class LordToil_WeatherStationPatrol : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_WeatherStationPatrol ?? DutyDefOf.WanderClose;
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

        MapComponent_BorderWeatherStation comp = Map?.GetComponent<MapComponent_BorderWeatherStation>();
        if (comp == null)
            return;

        if (comp.FleeTriggered)
        {
            comp.FindGuardLordJob()?.TransitionToFlee();
            return;
        }

        if (comp.IsKingdomHostile)
        {
            comp.TransitionGuardsToCombat();
            return;
        }

        comp.CheckSightDetections();
    }
}

public sealed class LordToil_WeatherStationCombat : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void Init()
    {
        base.Init();
        RefreshAttackTargets(Map, lord);
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_WeatherStationCombat ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }

        RefreshAttackTargets(Map, lord);
    }

    internal static void RefreshAttackTargets(Map map, Lord lord)
    {
        if (map?.attackTargetsCache == null || lord?.ownedPawns == null)
            return;

        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn guard = lord.ownedPawns[i];
            if (guard?.Spawned == true)
                map.attackTargetsCache.UpdateTarget(guard);
        }

        List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
                map.attackTargetsCache.UpdateTarget(playerPawns[i]);
        }
    }
}

public sealed class LordToil_WeatherStationFlee : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;

    public override void Init()
    {
        base.Init();
        LordToil_WeatherStationCombat.RefreshAttackTargets(Map, lord);
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_WeatherStationFlee ?? DutyDefOf.ExitMapBest;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }

        LordToil_WeatherStationCombat.RefreshAttackTargets(Map, lord);
    }
}

public sealed class JobGiver_WeatherStationEngageHostiles : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_BorderWeatherStation comp = pawn?.Map?.GetComponent<MapComponent_BorderWeatherStation>();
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

public sealed class WeatherStationPatrolWaypointState : IExposable
{
    public IntVec3 cell;
    public int waitTicks;
    public Rot4 facing = Rot4.Invalid;

    public void ExposeData()
    {
        Scribe_Values.Look(ref cell, "cell");
        Scribe_Values.Look(ref waitTicks, "waitTicks", 0);
        Scribe_Values.Look(ref facing, "facing", Rot4.Invalid);
    }
}

public sealed class WeatherStationGuardPatrolState : IExposable
{
    public Pawn guard;
    public string routeId;
    public bool pingPong;
    public List<WeatherStationPatrolWaypointState> waypoints = new();
    public int currentIndex;
    public int stepDirection = 1;

    internal WeatherStationPatrolWaypointState CurrentWaypoint
    {
        get
        {
            if (waypoints == null || waypoints.Count == 0)
                return null;
            if (currentIndex < 0 || currentIndex >= waypoints.Count)
                currentIndex = 0;
            return waypoints[currentIndex];
        }
    }

    internal void Advance()
    {
        if (waypoints == null || waypoints.Count <= 1)
            return;

        if (!pingPong)
        {
            currentIndex = (currentIndex + 1) % waypoints.Count;
            return;
        }

        if (stepDirection >= 0)
        {
            if (currentIndex + 1 < waypoints.Count)
            {
                currentIndex++;
            }
            else
            {
                stepDirection = -1;
                currentIndex = Math.Max(0, waypoints.Count - 2);
            }
        }
        else
        {
            if (currentIndex - 1 >= 0)
            {
                currentIndex--;
            }
            else
            {
                stepDirection = 1;
                currentIndex = Math.Min(1, waypoints.Count - 1);
            }
        }
    }

    public void ExposeData()
    {
        Scribe_References.Look(ref guard, "guard");
        Scribe_Values.Look(ref routeId, "routeId");
        Scribe_Values.Look(ref pingPong, "pingPong", false);
        Scribe_Collections.Look(ref waypoints, "waypoints", LookMode.Deep);
        Scribe_Values.Look(ref currentIndex, "currentIndex", 0);
        Scribe_Values.Look(ref stepDirection, "stepDirection", 1);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            waypoints ??= new List<WeatherStationPatrolWaypointState>();
            if (stepDirection == 0)
                stepDirection = 1;
            if (waypoints.Count > 0 && (currentIndex < 0 || currentIndex >= waypoints.Count))
                currentIndex = 0;
        }
    }
}

public sealed class JobDriver_WeatherStationPatrolStep : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    private WeatherStationGuardPatrolState FindPatrolState() =>
        pawn?.Map?.GetComponent<MapComponent_BorderWeatherStation>()?.GetPatrolState(pawn);

    private WeatherStationPatrolWaypointState ResolveActiveWaypoint(out WeatherStationGuardPatrolState state)
    {
        state = FindPatrolState();
        WeatherStationPatrolWaypointState wp = state?.CurrentWaypoint;
        if (wp != null && wp.cell == job.targetA.Cell)
            return wp;
        return null;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        // Always yield a fixed 3-toil sequence so curToilIndex remains stable across save/load.
        Toil gotoCell = Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
        gotoCell.AddFailCondition(() => !job.targetA.Cell.InBounds(Map) || !job.targetA.Cell.Standable(Map));
        yield return gotoCell;

        Toil holdAndWatch = ToilMaker.MakeToil("WeatherStationPatrolWait");
        holdAndWatch.defaultCompleteMode = ToilCompleteMode.Delay;
        holdAndWatch.handlingFacing = true;
        holdAndWatch.initAction = () =>
        {
            WeatherStationPatrolWaypointState wp = ResolveActiveWaypoint(out _);
            int wait = wp?.waitTicks ?? 0;
            if (wait <= 0)
            {
                ReadyForNextToil();
                return;
            }

            ticksLeftThisToil = wait;
            if (wp.facing.IsValid)
                pawn.Rotation = wp.facing;
        };
        holdAndWatch.tickAction = () =>
        {
            WeatherStationPatrolWaypointState wp = ResolveActiveWaypoint(out _);
            if (wp != null && wp.facing.IsValid && pawn.Rotation != wp.facing)
                pawn.Rotation = wp.facing;
        };
        yield return holdAndWatch;

        Toil advance = ToilMaker.MakeToil("WeatherStationPatrolAdvance");
        advance.defaultCompleteMode = ToilCompleteMode.Instant;
        advance.initAction = () =>
        {
            if (ResolveActiveWaypoint(out WeatherStationGuardPatrolState state) != null)
                state.Advance();
        };
        yield return advance;
    }
}

public sealed class JobGiver_WeatherStationPatrol : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        MapComponent_BorderWeatherStation comp = map?.GetComponent<MapComponent_BorderWeatherStation>();
        if (map == null || comp == null)
            return null;

        WeatherStationGuardPatrolState state = comp.GetPatrolState(pawn);
        if (state != null && state.waypoints != null && state.waypoints.Count > 0)
        {
            JobDef stepJobDef = LastAutumnDefs.LastAutumn_WeatherStationPatrolStep
                ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_WeatherStationPatrolStep");
            int attempts = state.waypoints.Count;
            for (int i = 0; i < attempts; i++)
            {
                WeatherStationPatrolWaypointState wp = state.CurrentWaypoint;
                if (wp != null &&
                    wp.cell.InBounds(map) &&
                    wp.cell.Standable(map) &&
                    (wp.cell == pawn.Position || pawn.CanReach(wp.cell, PathEndMode.OnCell, Danger.Deadly)))
                {
                    if (stepJobDef != null)
                    {
                        Job stepJob = JobMaker.MakeJob(stepJobDef, wp.cell);
                        stepJob.locomotionUrgency = LocomotionUrgency.Walk;
                        stepJob.canBashDoors = false;
                        return stepJob;
                    }
                }

                state.Advance();
            }

            // Routed guards hold post briefly instead of falling back to random wandering.
            Job hold = JobMaker.MakeJob(JobDefOf.Wait, 60);
            hold.expiryInterval = 60;
            return hold;
        }

        // Legacy fallback for saves created before fixed patrol routes existed.
        IReadOnlyList<IntVec3> points = comp.PatrolPoints;
        if (points != null && points.Count > 0)
        {
            for (int i = 0; i < 10; i++)
            {
                IntVec3 candidate = points[Rand.Range(0, points.Count)];
                if (candidate.InBounds(map) && candidate.Standable(map) &&
                    (candidate - pawn.Position).LengthHorizontalSquared >= 9 &&
                    pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Some))
                {
                    Job job = JobMaker.MakeJob(JobDefOf.GotoWander, candidate);
                    job.locomotionUrgency = LocomotionUrgency.Walk;
                    job.expiryInterval = Rand.RangeInclusive(220, 420);
                    return job;
                }
            }
        }

        return null;
    }
}

public sealed class JobGiver_WeatherStationHuntPlayer : ThinkNode_JobGiver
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

public sealed class JobGiver_WeatherStationFlee : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn?.Map == null || !RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exitSpot, TraverseMode.ByPawn, canBash: true))
            return null;

        Job job = JobMaker.MakeJob(JobDefOf.Goto, exitSpot);
        job.exitMapOnArrival = true;
        job.locomotionUrgency = LocomotionUrgency.Sprint;
        job.canBashDoors = true;
        job.expiryInterval = 240;
        job.checkOverrideOnExpire = true;
        return job;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class BorderWeatherStationPatches
{
    static BorderWeatherStationPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(BorderWeatherStationPatches)).Patch();
    }

    private static MapComponent_BorderWeatherStation FindStationCompForGuard(Pawn member, Map preferredMap = null)
    {
        if (member == null)
            return null;

        Map map = preferredMap ?? member.MapHeld;
        if (map != null)
        {
            MapComponent_BorderWeatherStation comp = map.GetComponent<MapComponent_BorderWeatherStation>();
            if (comp != null && comp.IsStationGuard(member))
                return comp;
        }

        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                MapComponent_BorderWeatherStation comp = maps[i]?.GetComponent<MapComponent_BorderWeatherStation>();
                if (comp != null && comp.IsStationGuard(member))
                    return comp;
            }
        }

        return null;
    }

    // Suppress normal goodwill loss when attacking Border Weather Station Commissariat guards.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool HandleWeatherStationGuardDamaged(Pawn member, DamageInfo dinfo)
    {
        MapComponent_BorderWeatherStation comp = FindStationCompForGuard(member);
        if (comp == null)
            return true;

        if (dinfo.Instigator?.Faction == Faction.OfPlayer)
            comp.OnGuardAttackedByPlayer(member, dinfo);

        return false;
    }

    // Suppress normal goodwill loss when a Border Weather Station Commissariat guard dies; trigger flee instead.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool HandleWeatherStationGuardDied(Pawn member, Map map)
    {
        MapComponent_BorderWeatherStation comp = FindStationCompForGuard(member, map);
        if (comp == null)
            return true;

        comp.OnGuardDownedOrDied(member);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    private static bool SuppressWeatherStationGuardCaptureGoodwill(Pawn member) =>
        FindStationCompForGuard(member) == null;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberStripped))]
    private static bool SuppressWeatherStationGuardStripGoodwill(Pawn member) =>
        FindStationCompForGuard(member) == null;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberExitedMap))]
    private static bool SuppressWeatherStationGuardExitGoodwill(Pawn member) =>
        FindStationCompForGuard(member) == null;

    // Prevent stray gunfire during a firefight with the guards from triggering unintended building-damage goodwill loss.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_BuildingTookDamage))]
    private static bool SuppressBuildingDamageDuringGuardCombat(Building building)
    {
        MapComponent_BorderWeatherStation comp = building?.Map?.GetComponent<MapComponent_BorderWeatherStation>();
        return comp == null || !comp.IsWeatherStationMap || !comp.CombatStarted;
    }

    // Allow drafted player colonists to target neutral Border Weather Station guards.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnWeatherStationGuards(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && pawn.GetLord()?.LordJob is LordJob_WeatherStationGuard)
            __result = true;
    }

    // Local combat/flee hostility between station guards and player pawns without forcing Kingdom hostility.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalWeatherStationHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null || a.Destroyed || b.Destroyed)
            return;

        if (IsLocalHostileGuardVsPlayer(a, b) || IsLocalHostileGuardVsPlayer(b, a))
            __result = true;
    }

    private static bool IsLocalHostileGuardVsPlayer(Thing maybeGuard, Thing maybePlayer)
    {
        if (maybeGuard is not Pawn guard || maybePlayer.Faction?.IsPlayer != true)
            return false;

        return guard.GetLord()?.LordJob is LordJob_WeatherStationGuard { IsLocalHostileToPlayer: true };
    }

    // Ensure AttackTargetFinder sees local-combat targets (and lets player pawns intercept fleeing guards).
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeWeatherStationLocalTargets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_BorderWeatherStation comp = map?.GetComponent<MapComponent_BorderWeatherStation>();
        if (comp == null || !comp.IsWeatherStationMap || comp.IsKingdomHostile)
            return;

        LordJob_WeatherStationGuard guardLord = comp.FindGuardLordJob();
        if (guardLord == null || !guardLord.IsLocalHostileToPlayer)
            return;

        if (searcher is Pawn guard && comp.IsStationGuard(guard))
        {
            if (!guardLord.IsCombatHostileToPlayer)
                return;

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

    // Settle deferred goodwill penalty when a fleeing guard successfully exits the map.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static void TrackWeatherStationGuardExit(Pawn __instance)
    {
        MapComponent_BorderWeatherStation comp = __instance?.Map?.GetComponent<MapComponent_BorderWeatherStation>();
        if (comp == null || !comp.IsWeatherStationMap || !comp.IsStationGuard(__instance))
            return;

        if (comp.FleeTriggered || __instance.GetLord()?.LordJob is LordJob_WeatherStationGuard { IsFleeing: true })
            comp.OnGuardEscapedMap(__instance);
    }
}
