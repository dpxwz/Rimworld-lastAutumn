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
using Verse.Sound;

namespace LastAutumn;

public sealed class QuestNode_Project144Raid : QuestNode
{
    // Placeholder reward / penalty constants across all Project 144 routes (Spec §§ 7 & 8.2).
    internal const int VictoryAContributionReward = 200;
    internal const int VictoryAContributionRewardHoldFireViolated = 100;
    internal const int VictoryAKingdomGoodwillReward = 20;

    internal const int VictoryBRebelGoodwillReward = 30;
    internal const int VictoryC1FullRebelGoodwillReward = 80;
    internal const int VictoryC1PrematureRebelGoodwillReward = 30;

    internal const int VictoryC2ContributionReward = 500;
    internal const int VictoryC2KingdomGoodwillReward = 50;

    internal const int FailADefendersWipedKingdomPenalty = 25;
    internal const int FailAAbandonedKingdomPenalty = 30;

    internal const int FailBTowerDestroyedRebelPenalty = 20;
    internal const int FailBRebelsWipedRebelPenalty = 20;
    internal const int FailBAbandonedRebelPenalty = 30;

    internal const int FailC1RebelsWipedRebelPenalty = 20;
    internal const int FailC1AbandonedRebelPenalty = 30;

    internal const int FailC2DefendersWipedKingdomPenalty = 30;
    internal const int FailC2AbandonedKingdomPenalty = 30;

    internal const int RadioExposedKingdomGoodwillPenalty = 200;

    public Project144RouteMode defaultRouteMode = Project144RouteMode.RebelAssault;
    public Project144EntryVariant defaultEntryVariant = Project144EntryVariant.EntryB;

    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        LastAutumnDefs.Rakinia != null &&
        LastAutumnDefs.LastAutumn_RatkinRebelArmy != null &&
        LastAutumnDefs.LastAutumn_Project144Site != null &&
        LastAutumnDefs.LastAutumn_Project144Part != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        Faction rebels = LastAutumnCampaign.GetOrCreateRebelFaction();

        Project144RouteMode routeMode = slate.TryGet("project144RouteMode", out Project144RouteMode slateRoute) &&
                                        slateRoute != Project144RouteMode.None
            ? slateRoute
            : defaultRouteMode;
        Project144EntryVariant entryVariant = slate.TryGet("project144EntryVariant", out Project144EntryVariant slateEntry) &&
                                              slateEntry != Project144EntryVariant.None
            ? slateEntry
            : defaultEntryVariant;

        string playerName = Faction.OfPlayer?.Name ?? "Project 143";
        (string name, string desc) = QuestPart_Project144Raid.BuildQuestText(routeMode, entryVariant, playerName, c1CounterAttackStarted: false);
        slate.Set("resolvedQuestName", name);
        slate.Set("resolvedQuestDescription", desc);

        var part = QuestGen.quest.AddPart<QuestPart_Project144Raid>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        part.kingdom = kingdom;
        part.rebels = rebels;
        part.InitializeRoute(routeMode, entryVariant);
    }
}

public sealed class QuestPart_Project144Raid : QuestPartActivable
{
    internal string siteTag;
    internal Faction kingdom;
    internal Faction rebels;
    internal Site_Project144 site;

    private Project144RouteMode routeMode = Project144RouteMode.RebelAssault;
    private Project144EntryVariant entryVariant = Project144EntryVariant.EntryB;
    private bool siteEntered;
    private bool betrayalLocked;
    private bool c1CounterAttackStarted;

    internal Project144RouteMode RouteMode => routeMode;
    internal Project144EntryVariant EntryVariant => entryVariant;
    internal bool BetrayalLocked => betrayalLocked;
    internal bool HasEnteredSiteMap => siteEntered || site?.HasMap == true;

    internal Project144BetrayalFlag CurrentBetrayalFlag => routeMode switch
    {
        Project144RouteMode.BetrayKingdom => Project144BetrayalFlag.BetrayedKingdom,
        Project144RouteMode.BetrayRebels => Project144BetrayalFlag.BetrayedRebels,
        _ => Project144BetrayalFlag.None
    };

    internal bool IsKingdomAlignedRoute =>
        routeMode == Project144RouteMode.KingdomAmbush || routeMode == Project144RouteMode.BetrayRebels;

    internal bool IsRebelAlignedRoute =>
        routeMode == Project144RouteMode.RebelAssault || routeMode == Project144RouteMode.BetrayKingdom;

    internal bool CanExplicitlyDecline =>
        quest?.State == QuestState.NotYetAccepted &&
        routeMode == Project144RouteMode.RebelAssault;

    internal bool CanSwitchToC1
    {
        get
        {
            if (quest?.State != QuestState.Ongoing ||
                routeMode != Project144RouteMode.KingdomAmbush ||
                betrayalLocked ||
                HasEnteredSiteMap ||
                entryVariant != Project144EntryVariant.EntryC)
            {
                return false;
            }

            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign == null || campaign.CurrentChapter?.number >= 5 || campaign.Project144RebelOfferDeclinedInEntryC)
                return false;

            Faction rebelFaction = LastAutumnCampaign.FindRebelFaction();
            return !LastAutumnCampaign.RebelsAreHostile &&
                   rebelFaction != null &&
                   rebelFaction.PlayerRelationKind == FactionRelationKind.Ally;
        }
    }

    internal bool CanSwitchToC2
    {
        get
        {
            if (quest?.State != QuestState.Ongoing ||
                routeMode != Project144RouteMode.RebelAssault ||
                betrayalLocked ||
                HasEnteredSiteMap ||
                entryVariant != Project144EntryVariant.EntryC)
            {
                return false;
            }

            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign == null || campaign.CurrentChapter?.number >= 5 || campaign.Project144RebelOfferDeclinedInEntryC)
                return false;

            return !LastAutumnCampaign.KingdomIsHostile;
        }
    }

    internal void InitializeRoute(Project144RouteMode initialRoute, Project144EntryVariant initialEntry)
    {
        routeMode = initialRoute == Project144RouteMode.None ? Project144RouteMode.RebelAssault : initialRoute;
        entryVariant = initialEntry == Project144EntryVariant.None
            ? (routeMode == Project144RouteMode.KingdomAmbush ? Project144EntryVariant.EntryA : Project144EntryVariant.EntryB)
            : initialEntry;
    }

    internal void CollapseEntryVariant(Project144EntryVariant newVariant)
    {
        entryVariant = newVariant;
        RefreshQuestText();
    }

    internal static (string name, string desc) BuildQuestText(
        Project144RouteMode mode,
        Project144EntryVariant entry,
        string playerName,
        bool c1CounterAttackStarted)
    {
        switch (mode)
        {
            case Project144RouteMode.KingdomAmbush:
            {
                string name = "LastAutumn_Project144KingdomName".Translate().RawText;
                string desc = entry == Project144EntryVariant.EntryC
                    ? "LastAutumn_Project144KingdomDescEntryC".Translate(playerName).RawText
                    : "LastAutumn_Project144KingdomDescription".Translate(playerName).RawText;
                return (name, desc);
            }

            case Project144RouteMode.BetrayKingdom:
            {
                string name = "LastAutumn_Project144C1Name".Translate().RawText;
                string desc = c1CounterAttackStarted
                    ? "LastAutumn_Project144C1CounterAttackDescription".Translate(playerName).RawText
                    : "LastAutumn_Project144C1Description".Translate(playerName).RawText;
                return (name, desc);
            }

            case Project144RouteMode.BetrayRebels:
            {
                string name = "LastAutumn_Project144C2Name".Translate().RawText;
                string desc = "LastAutumn_Project144C2Description".Translate(playerName).RawText;
                return (name, desc);
            }

            case Project144RouteMode.RebelAssault:
            default:
            {
                string name = "LastAutumn_Project144RaidName".Translate().RawText;
                string desc = entry == Project144EntryVariant.EntryC
                    ? "LastAutumn_Project144RaidDescEntryC".Translate(playerName).RawText
                    : "LastAutumn_Project144RaidDescription".Translate(playerName).RawText;
                return (name, desc);
            }
        }
    }

    internal void RefreshQuestText()
    {
        if (quest == null)
            return;

        string playerName = Faction.OfPlayer?.Name ?? "Project 143";
        (string name, string desc) = BuildQuestText(routeMode, entryVariant, playerName, c1CounterAttackStarted);
        quest.name = name;
        quest.description = desc;
    }

    internal void UpdateQuestObjectiveForC1CounterAttack()
    {
        if (routeMode != Project144RouteMode.BetrayKingdom)
            return;

        c1CounterAttackStarted = true;
        RefreshQuestText();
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

    public override string DescriptionPart
    {
        get
        {
            if (quest?.State != QuestState.Ongoing)
                return null;

            MapComponent_Project144Raid comp = site?.HasMap == true
                ? site.Map.GetComponent<MapComponent_Project144Raid>()
                : null;
            return comp?.GetStatusInspectString();
        }
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyProject144QuestAccepted(this);
        TrySpawnSite();
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        if (quest?.State != QuestState.Ongoing)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks % 30 == 0)
        {
            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            if (campaign?.CurrentChapter?.number >= 5)
            {
                NotifyChapter5Expired();
                return;
            }
        }

        if (site == null && (ticks - EnableTick) % GenDate.TicksPerHour == 0)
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

        site = (Site_Project144)SiteMaker.MakeSite(
            LastAutumnDefs.LastAutumn_Project144Part,
            tile,
            faction: null,
            threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_Project144Site);
        site.doorsAlwaysOpenForPlayerPawns = true;
        site.linkedQuest = quest;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
    }

    internal void NotifySiteMapEntered()
    {
        siteEntered = true;
    }

    internal void ExecuteExplicitDecline()
    {
        if (!CanExplicitlyDecline)
            return;

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyProject144RebelOfferDeclined(this);
    }

    internal bool SwitchToBetrayKingdom()
    {
        if (!CanSwitchToC1)
            return false;

        routeMode = Project144RouteMode.BetrayKingdom;
        betrayalLocked = true;
        RefreshQuestText();

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        campaign?.NotifyProject144RouteSwitched(Project144RouteMode.BetrayKingdom, Project144BetrayalFlag.BetrayedKingdom);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144SwitchedToC1Label".Translate(),
            "LastAutumn_Project144SwitchedToC1Text".Translate(),
            LetterDefOf.NeutralEvent,
            site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
            relatedFaction: rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction(),
            quest: quest);
        return true;
    }

    internal bool SwitchToBetrayRebels()
    {
        if (!CanSwitchToC2)
            return false;

        routeMode = Project144RouteMode.BetrayRebels;
        betrayalLocked = true;
        RefreshQuestText();

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        campaign?.NotifyProject144RouteSwitched(Project144RouteMode.BetrayRebels, Project144BetrayalFlag.BetrayedRebels);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144SwitchedToC2Label".Translate(),
            "LastAutumn_Project144SwitchedToC2Text".Translate(),
            LetterDefOf.NeutralEvent,
            site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
            relatedFaction: kingdom ?? LastAutumnCampaign.GetOrCreateKingdom(),
            quest: quest);
        return true;
    }

    internal void DowngradeC1ToPureBPreEntry()
    {
        if (routeMode != Project144RouteMode.BetrayKingdom || HasEnteredSiteMap)
            return;

        routeMode = Project144RouteMode.RebelAssault;
        entryVariant = Project144EntryVariant.EntryB;
        betrayalLocked = true;
        RefreshQuestText();

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyProject144RouteSwitched(
            Project144RouteMode.RebelAssault,
            Project144BetrayalFlag.None);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144C1DowngradedToBLabel".Translate(),
            "LastAutumn_Project144C1DowngradedToBText".Translate(),
            LetterDefOf.NegativeEvent,
            site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
            relatedFaction: rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction(),
            quest: quest);
    }

    internal void DowngradeC2ToPureAPreEntry()
    {
        if (routeMode != Project144RouteMode.BetrayRebels || HasEnteredSiteMap)
            return;

        routeMode = Project144RouteMode.KingdomAmbush;
        entryVariant = Project144EntryVariant.EntryA;
        betrayalLocked = true;
        RefreshQuestText();

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyProject144RouteSwitched(
            Project144RouteMode.KingdomAmbush,
            Project144BetrayalFlag.None);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144C2DowngradedToALabel".Translate(),
            "LastAutumn_Project144C2DowngradedToAText".Translate(),
            LetterDefOf.NegativeEvent,
            site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
            relatedFaction: kingdom ?? LastAutumnCampaign.GetOrCreateKingdom(),
            quest: quest);
    }

    internal void AbortPreEntryHostility()
    {
        if (quest == null || (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted))
            return;

        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
            if (!site.HasMap)
                QuestPart_DestroyWorldObject.TryRemove(site);
        }

        Faction relatedFaction = IsKingdomAlignedRoute
            ? (kingdom ?? LastAutumnCampaign.FindKingdom())
            : (rebels ?? LastAutumnCampaign.FindRebelFaction());

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144PreEntryHostilityAbortLabel".Translate(),
            "LastAutumn_Project144PreEntryHostilityAbortText".Translate(),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: relatedFaction,
            quest: quest);

        Current.Game?.GetComponent<LastAutumnCampaign>()?.SettleProject144Outcome(
            Project144EndgameTrack.Neutral,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.CancelledPreEntryHostility,
            CurrentBetrayalFlag,
            routeMode);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void SilentCloseWithoutSettlement()
    {
        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
            if (!site.HasMap)
                QuestPart_DestroyWorldObject.TryRemove(site);
        }

        if (quest != null && (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted))
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void NotifyChapter5Expired(bool sendLetter = true)
    {
        if (quest == null || (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted))
            return;

        bool wasAccepted = quest.State == QuestState.Ongoing;

        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction issuer = IsKingdomAlignedRoute
            ? (kingdom ?? LastAutumnCampaign.FindKingdom())
            : (rebels ?? LastAutumnCampaign.FindRebelFaction());

        int actualPenalty = 0;
        if (wasAccepted && issuer != null)
        {
            int delta = IsKingdomAlignedRoute
                ? LastAutumnCampaign.TryAffectFactionGoodwill(
                    issuer,
                    -LastAutumnCampaign.Project144Chapter5ExpiredAcceptedGoodwillPenalty,
                    reason: LastAutumnDefs.LastAutumn_Project144ExpiredPenalty,
                    canSendMessage: true,
                    canSendHostilityLetter: true)
                : LastAutumnCampaign.TryAffectRebelGoodwill(
                    -LastAutumnCampaign.Project144Chapter5ExpiredAcceptedGoodwillPenalty,
                    LastAutumnDefs.LastAutumn_Project144ExpiredPenalty,
                    preferredRebels: issuer);
            actualPenalty = Math.Max(0, -delta);
        }

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Neutral,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.ExpiredChapter5,
            CurrentBetrayalFlag,
            wasAccepted ? routeMode : Project144RouteMode.None);

        if (sendLetter)
        {
            string text = wasAccepted
                ? "LastAutumn_Project144ExpiredChapter5AcceptedText".Translate(actualPenalty).RawText
                : "LastAutumn_Project144ExpiredChapter5Text".Translate().RawText;

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144ExpiredChapter5Label".Translate(),
                text,
                LetterDefOf.NegativeEvent,
                site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid,
                relatedFaction: issuer,
                quest: quest);
        }

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void NotifyVictoryA(bool violatedHoldFire, GlobalTargetInfo? lookTarget)
    {
        UnlockSiteAfterOutcome();
        if (quest?.State != QuestState.Ongoing)
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();

        int contribution = violatedHoldFire
            ? QuestNode_Project144Raid.VictoryAContributionRewardHoldFireViolated
            : QuestNode_Project144Raid.VictoryAContributionReward;
        campaign?.AddKingdomContribution(contribution);

        int actualGain = Math.Max(0, LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom,
            QuestNode_Project144Raid.VictoryAKingdomGoodwillReward,
            reason: LastAutumnDefs.LastAutumn_Project144KingdomSuccess,
            canSendMessage: true,
            canSendHostilityLetter: false,
            lookTarget: lookTarget));

        campaign?.LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_Project144BetrayedRebelsHostile);

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Kingdom,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.VictoryA,
            Project144BetrayalFlag.None,
            Project144RouteMode.KingdomAmbush,
            kingdomAmbushDestroyed: false,
            playerViolatedHoldFire: violatedHoldFire);

        string textKey = violatedHoldFire
            ? "LastAutumn_Project144VictoryAViolatedText"
            : "LastAutumn_Project144VictoryAText";

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144VictoryALabel".Translate(),
            textKey.Translate(contribution, actualGain),
            LetterDefOf.PositiveEvent,
            ResolveLookTargets(lookTarget),
            relatedFaction: resolvedKingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyVictoryB(GlobalTargetInfo? lookTarget)
    {
        UnlockSiteAfterOutcome();
        if (quest?.State != QuestState.Ongoing)
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();

        EnsureKingdomHostileAfterRebelVictory();

        int actualGain = Math.Max(0, LastAutumnCampaign.TryAffectRebelGoodwill(
            QuestNode_Project144Raid.VictoryBRebelGoodwillReward,
            LastAutumnDefs.LastAutumn_Project144RaidSuccess,
            lookTarget,
            resolvedRebels));

        DropRebelVictorySupplyPack(isRichC1Pack: false);

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Rebel,
            Project144WorldOutcome.RebelsWon,
            Project144ResolutionKind.VictoryB,
            Project144BetrayalFlag.None,
            Project144RouteMode.RebelAssault);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144VictoryLabel".Translate(),
            "LastAutumn_Project144VictoryText".Translate(actualGain),
            LetterDefOf.PositiveEvent,
            ResolveLookTargets(lookTarget),
            relatedFaction: resolvedRebels,
            quest: quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyVictoryC1(bool prematureBetrayal, bool violatedHoldFire, GlobalTargetInfo? lookTarget)
    {
        UnlockSiteAfterOutcome();
        if (quest?.State != QuestState.Ongoing)
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedRebels = rebels ?? LastAutumnCampaign.GetOrCreateRebelFaction();

        EnsureKingdomHostileAfterRebelVictory();

        int rewardGoodwill = prematureBetrayal
            ? QuestNode_Project144Raid.VictoryC1PrematureRebelGoodwillReward
            : QuestNode_Project144Raid.VictoryC1FullRebelGoodwillReward;

        int actualGain = Math.Max(0, LastAutumnCampaign.TryAffectRebelGoodwill(
            rewardGoodwill,
            LastAutumnDefs.LastAutumn_Project144RaidSuccess,
            lookTarget,
            resolvedRebels));

        DropRebelVictorySupplyPack(isRichC1Pack: !prematureBetrayal);

        Project144ResolutionKind resolution = prematureBetrayal
            ? Project144ResolutionKind.VictoryC1_Premature
            : Project144ResolutionKind.VictoryC1_Full;

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Rebel,
            Project144WorldOutcome.RebelsWon,
            resolution,
            Project144BetrayalFlag.BetrayedKingdom,
            Project144RouteMode.BetrayKingdom,
            kingdomAmbushDestroyed: !prematureBetrayal,
            playerViolatedHoldFire: violatedHoldFire);

        string labelKey = prematureBetrayal
            ? "LastAutumn_Project144VictoryC1PrematureLabel"
            : "LastAutumn_Project144VictoryC1FullLabel";
        string textKey = prematureBetrayal
            ? "LastAutumn_Project144VictoryC1PrematureText"
            : "LastAutumn_Project144VictoryC1FullText";

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(actualGain),
            LetterDefOf.PositiveEvent,
            ResolveLookTargets(lookTarget),
            relatedFaction: resolvedRebels,
            quest: quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyVictoryC2(GlobalTargetInfo? lookTarget)
    {
        UnlockSiteAfterOutcome();
        if (quest?.State != QuestState.Ongoing)
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();

        campaign?.AddKingdomContribution(QuestNode_Project144Raid.VictoryC2ContributionReward);

        int actualGain = Math.Max(0, LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom,
            QuestNode_Project144Raid.VictoryC2KingdomGoodwillReward,
            reason: LastAutumnDefs.LastAutumn_Project144KingdomSuccess,
            canSendMessage: true,
            canSendHostilityLetter: false,
            lookTarget: lookTarget));

        campaign?.LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_Project144BetrayedRebelsHostile);

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Kingdom,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.VictoryC2,
            Project144BetrayalFlag.BetrayedRebels,
            Project144RouteMode.BetrayRebels);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144VictoryC2Label".Translate(),
            "LastAutumn_Project144VictoryC2Text".Translate(
                QuestNode_Project144Raid.VictoryC2ContributionReward,
                actualGain),
            LetterDefOf.PositiveEvent,
            ResolveLookTargets(lookTarget),
            relatedFaction: resolvedKingdom,
            quest: quest);

        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyCombatFailure(
        Project144ResolutionKind resolutionKind,
        Project144WorldOutcome worldOutcome,
        string labelKey,
        string textKey,
        GlobalTargetInfo? lookTarget,
        bool allowReform,
        bool violatedHoldFire = false)
    {
        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            if (allowReform)
                site.allowCaravanReform = true;
        }

        if (quest?.State != QuestState.Ongoing)
            return;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        Faction resolvedRebels = rebels ?? LastAutumnCampaign.FindRebelFaction();

        int appliedPenalty = 0;
        Faction relatedFaction = IsKingdomAlignedRoute ? resolvedKingdom : resolvedRebels;

        if (routeMode == Project144RouteMode.BetrayRebels &&
            resolutionKind == Project144ResolutionKind.FailedDefendersWiped)
        {
            // Spec § 8.2: C2 defenders wiped -> rebels permanently hostile + Kingdom goodwill -30.
            campaign?.LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_Project144BetrayedRebelsHostile);
        }

        if (resolutionKind != Project144ResolutionKind.FailedFriendlyHostile)
        {
            int penaltyAmount = ResolveFailurePenaltyAmount(routeMode, resolutionKind);
            if (penaltyAmount > 0)
            {
                int delta = IsKingdomAlignedRoute
                    ? LastAutumnCampaign.TryAffectFactionGoodwill(
                        resolvedKingdom,
                        -penaltyAmount,
                        reason: LastAutumnDefs.LastAutumn_Project144KingdomFailed,
                        canSendMessage: true,
                        canSendHostilityLetter: true,
                        lookTarget: lookTarget)
                    : LastAutumnCampaign.TryAffectRebelGoodwill(
                        -penaltyAmount,
                        LastAutumnDefs.LastAutumn_Project144RaidFailed,
                        lookTarget,
                        resolvedRebels);
                appliedPenalty = Math.Max(0, -delta);
            }
        }

        campaign?.SettleProject144Outcome(
            Project144EndgameTrack.Neutral,
            worldOutcome,
            resolutionKind,
            CurrentBetrayalFlag,
            routeMode,
            kingdomAmbushDestroyed: false,
            playerViolatedHoldFire: violatedHoldFire);

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(appliedPenalty),
            LetterDefOf.NegativeEvent,
            ResolveLookTargets(lookTarget),
            relatedFaction: relatedFaction,
            quest: quest);

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    private static int ResolveFailurePenaltyAmount(Project144RouteMode mode, Project144ResolutionKind kind)
    {
        return (mode, kind) switch
        {
            (Project144RouteMode.KingdomAmbush, Project144ResolutionKind.FailedDefendersWiped) =>
                QuestNode_Project144Raid.FailADefendersWipedKingdomPenalty,
            (Project144RouteMode.KingdomAmbush, Project144ResolutionKind.FailedAbandoned) =>
                QuestNode_Project144Raid.FailAAbandonedKingdomPenalty,
            (Project144RouteMode.RebelAssault, Project144ResolutionKind.FailedTowerDestroyed) =>
                QuestNode_Project144Raid.FailBTowerDestroyedRebelPenalty,
            (Project144RouteMode.RebelAssault, Project144ResolutionKind.FailedRebelsWiped) =>
                QuestNode_Project144Raid.FailBRebelsWipedRebelPenalty,
            (Project144RouteMode.RebelAssault, Project144ResolutionKind.FailedAbandoned) =>
                QuestNode_Project144Raid.FailBAbandonedRebelPenalty,
            (Project144RouteMode.BetrayKingdom, Project144ResolutionKind.FailedRebelsWiped) =>
                QuestNode_Project144Raid.FailC1RebelsWipedRebelPenalty,
            (Project144RouteMode.BetrayKingdom, Project144ResolutionKind.FailedAbandoned) =>
                QuestNode_Project144Raid.FailC1AbandonedRebelPenalty,
            (Project144RouteMode.BetrayRebels, Project144ResolutionKind.FailedDefendersWiped) =>
                QuestNode_Project144Raid.FailC2DefendersWipedKingdomPenalty,
            (Project144RouteMode.BetrayRebels, Project144ResolutionKind.FailedAbandoned) =>
                QuestNode_Project144Raid.FailC2AbandonedKingdomPenalty,
            _ => 0
        };
    }

    private void EnsureKingdomHostileAfterRebelVictory()
    {
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (resolvedKingdom == null || resolvedKingdom.IsPlayer || Faction.OfPlayer == null)
            return;

        if (!resolvedKingdom.HostileTo(Faction.OfPlayer))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(
                resolvedKingdom,
                -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                canSendMessage: true,
                canSendHostilityLetter: true,
                reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);
            if (!resolvedKingdom.HostileTo(Faction.OfPlayer))
            {
                Faction.OfPlayer.TryAffectGoodwillWith(
                    resolvedKingdom,
                    -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                    canSendMessage: false,
                    canSendHostilityLetter: false,
                    reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);
            }
        }
    }

    private static void DropRebelVictorySupplyPack(bool isRichC1Pack)
    {
        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null)
            return;

        // Placeholder rebel supply drop pods (B standard vs C1 rich reward pack, Spec § 7).
        var entries = isRichC1Pack
            ? new (ThingDef def, int count)[]
            {
                (ThingDefOf.ComponentSpacer, 8),
                (ThingDefOf.ComponentIndustrial, 25),
                (ThingDefOf.Plasteel, 150),
                (ThingDefOf.Gold, 60),
                (ThingDefOf.MedicineUltratech ?? ThingDefOf.MedicineIndustrial, 12),
                (LastAutumnDefs.LastAutumn_PrefabricatedMaterial ?? ThingDefOf.Steel, 120)
            }
            : new (ThingDef def, int count)[]
            {
                (ThingDefOf.ComponentIndustrial, 12),
                (ThingDefOf.MedicineIndustrial, 10),
                (ThingDefOf.MealSurvivalPack, 20),
                (LastAutumnDefs.LastAutumn_Coal ?? ThingDefOf.Steel, 100)
            };

        var things = new List<Thing>();
        for (int i = 0; i < entries.Length; i++)
        {
            ThingDef def = entries[i].def;
            int remaining = entries[i].count;
            if (def == null || remaining <= 0)
                continue;

            int stackLimit = def.stackLimit > 0 ? def.stackLimit : 1;
            while (remaining > 0)
            {
                int batch = Math.Min(remaining, stackLimit);
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = batch;
                things.Add(t);
                remaining -= batch;
            }
        }

        if (things.Count == 0)
            return;

        IntVec3 dropSpot = DropCellFinder.TradeDropSpot(home);
        if (!dropSpot.IsValid)
            dropSpot = DropCellFinder.RandomDropSpot(home);
        DropPodUtility.DropThingsNear(dropSpot, home, things, canRoofPunch: false, forbid: false);
    }

    private void UnlockSiteAfterOutcome()
    {
        if (site != null)
        {
            site.questEndedAwaitingExit = true;
            site.allowCaravanReform = true;
        }
    }

    private LookTargets ResolveLookTargets(GlobalTargetInfo? lookTarget) =>
        lookTarget.HasValue && lookTarget.Value.IsValid
            ? new LookTargets(lookTarget.Value)
            : (site?.Spawned == true ? new LookTargets(site) : LookTargets.Invalid);

    public override void Cleanup()
    {
        base.Cleanup();
        if (site == null)
            return;

        site.questEndedAwaitingExit = true;
        site.allowCaravanReform = true;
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
        Scribe_Values.Look(ref routeMode, "routeMode", Project144RouteMode.RebelAssault);
        Scribe_Values.Look(ref entryVariant, "entryVariant", Project144EntryVariant.EntryB);
        Scribe_Values.Look(ref siteEntered, "siteEntered", false);
        Scribe_Values.Look(ref betrayalLocked, "betrayalLocked", false);
        Scribe_Values.Look(ref c1CounterAttackStarted, "c1CounterAttackStarted", false);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && site != null)
            site.linkedQuest = quest;
    }
}

public sealed class Site_Project144 : Site
{
    internal Quest linkedQuest;
    internal bool questEndedAwaitingExit;
    internal bool allowCaravanReform;

    public override AcceptanceReport CanBeSettled => false;

    internal bool CanAllowCaravanReform =>
        allowCaravanReform ||
        (HasMap && Map.GetComponent<MapComponent_Project144Raid>()?.AllowsCaravanReform == true);

    internal QuestPart_Project144Raid FindQuestPart()
    {
        if (linkedQuest != null && linkedQuest.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
            return part;

        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                if (quests[i].TryGetFirstPartOfType(out QuestPart_Project144Raid candidate) &&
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
        FindQuestPart()?.NotifySiteMapEntered();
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

        MapComponent_Project144Raid comp = Map.GetComponent<MapComponent_Project144Raid>();
        comp?.MarkMapClosing();
        comp?.NotifyAllPlayerColonistsLeftMap();

        // EC-03: Reconcile post-victory faction hostility when leaving the site map.
        Current.Game?.GetComponent<LastAutumnCampaign>()?.ReconcileProject144PostVictoryHostility();

        alsoRemoveWorldObject = true;
        return true;
    }

    public override string GetInspectString()
    {
        string baseText = base.GetInspectString();
        MapComponent_Project144Raid comp = HasMap ? Map.GetComponent<MapComponent_Project144Raid>() : null;
        string extra = comp?.GetStatusInspectString();
        if (extra.NullOrEmpty())
            return baseText;

        return baseText.NullOrEmpty() ? extra : baseText + "\n" + extra;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref linkedQuest, "linkedQuest");
        Scribe_Values.Look(ref questEndedAwaitingExit, "questEndedAwaitingExit", false);
        Scribe_Values.Look(ref allowCaravanReform, "allowCaravanReform", false);
    }
}

public sealed class Building_Project144EnergyTower : Building
{
    private bool allowDetonation;

    public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
    {
        if (!allowDetonation)
        {
            absorbed = true;
            return;
        }

        base.PreApplyDamage(ref dinfo, out absorbed);
    }

    internal void DetonateAndDestroy()
    {
        if (Destroyed || !Spawned || Map == null)
            return;

        Map map = Map;
        IntVec3 pos = Position;
        allowDetonation = true;

        Find.CameraDriver?.shaker?.DoShake(4f);
        GenExplosion.DoExplosion(
            center: pos,
            map: map,
            radius: 13.5f,
            damType: DamageDefOf.Bomb,
            instigator: this,
            damAmount: 250,
            armorPenetration: 1f,
            applyDamageToExplosionCellsNeighbors: true,
            chanceToStartFire: 0.45f,
            damageFalloff: true);

        IntVec3[] blastOffsets =
        {
            new IntVec3(-3, 0, -3),
            new IntVec3(3, 0, -3),
            new IntVec3(-3, 0, 3),
            new IntVec3(3, 0, 3)
        };
        for (int i = 0; i < blastOffsets.Length; i++)
        {
            IntVec3 c = pos + blastOffsets[i];
            if (c.InBounds(map))
            {
                GenExplosion.DoExplosion(
                    center: c,
                    map: map,
                    radius: 5.5f,
                    damType: DamageDefOf.Flame,
                    instigator: this,
                    damAmount: 60,
                    chanceToStartFire: 0.6f);
            }
        }

        if (!Destroyed)
            Destroy(DestroyMode.KillFinalize);
    }
}

public sealed class Apparel_DeadMansSwitch : Apparel
{
    private Pawn assignedCarrier;
    private bool consumedByTrigger;

    internal Pawn AssignedCarrier => assignedCarrier;

    internal void AssignCarrier(Pawn pawn)
    {
        assignedCarrier = pawn;
    }

    internal void ConsumeOnTrigger()
    {
        consumedByTrigger = true;
        if (!Destroyed)
            Destroy(DestroyMode.Vanish);
    }

    public override void Notify_Unequipped(Pawn pawn)
    {
        base.Notify_Unequipped(pawn);
        if (consumedByTrigger || pawn == null || pawn != assignedCarrier)
            return;

        Map resolvedMap = pawn.MapHeld ?? MapHeld;
        resolvedMap?.GetComponent<MapComponent_Project144Raid>()?.TriggerDeadMansSwitch(detached: true);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (!consumedByTrigger && assignedCarrier != null)
        {
            Map resolvedMap = assignedCarrier.MapHeld ?? MapHeld;
            resolvedMap?.GetComponent<MapComponent_Project144Raid>()?.TriggerDeadMansSwitch(detached: true);
        }

        base.Destroy(mode);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref assignedCarrier, "assignedCarrier");
        Scribe_Values.Look(ref consumedByTrigger, "consumedByTrigger", false);
    }
}

[StaticConstructorOnStartup]
public sealed class Project144TunnelSpawner : ThingWithComps
{
    private static readonly FloatRange DigDelayRangeSeconds = new FloatRange(12f, 16f);
    private static readonly Material TunnelMaterial =
        MaterialPool.MatFrom("Things/Filth/Grainy/GrainyA", ShaderDatabase.Transparent, new Color(0.47f, 0.38f, 0.32f, 0.7f));
    private static readonly ThingDef[] TunnelFilthDefs =
    {
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_Dirt,
        ThingDefOf.Filth_RubbleRock
    };

    public float reinforcementPoints;
    private int emergeTick;
    private Sustainer sustainer;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        if (!respawningAfterLoad)
            emergeTick = Find.TickManager.TicksGame + DigDelayRangeSeconds.RandomInRange.SecondsToTicks();
        CreateSustainer();
    }

    protected override void Tick()
    {
        if (!Spawned)
            return;

        sustainer?.Maintain();
        Vector3 drawPos = Position.ToVector3Shifted();

        if (Rand.MTBEventOccurs(0.3f, 1f, 1.TicksToSeconds()) &&
            CellFinder.TryFindRandomReachableNearbyCell(
                Position, Map, 3f,
                TraverseParms.For(TraverseMode.NoPassClosedDoors, Danger.Deadly, false),
                null, null, out IntVec3 filthCell))
        {
            FilthMaker.TryMakeFilth(filthCell, Map, TunnelFilthDefs.RandomElement(), 1);
        }

        if (Rand.MTBEventOccurs(0.2f, 1f, 1.TicksToSeconds()))
        {
            FleckMaker.ThrowDustPuffThick(
                new Vector3(drawPos.x, AltitudeLayer.MoteOverhead.AltitudeFor(), drawPos.z),
                Map,
                Rand.Range(1.5f, 3f),
                new Color(1f, 1f, 1f, 2.5f));
        }

        if (Find.TickManager.TicksGame >= emergeTick)
        {
            sustainer?.End();
            sustainer = null;
            Map map = Map;
            IntVec3 pos = Position;
            float pts = reinforcementPoints;
            Destroy(DestroyMode.Vanish);

            if (LastAutumnDefs.LastAutumn_Project144DrillTunnel != null)
            {
                Thing tunnel = GenSpawn.Spawn(
                    ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_Project144DrillTunnel),
                    pos, map, WipeMode.Vanish);
                Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
                if (kingdom != null && tunnel.def.CanHaveFaction)
                    tunnel.SetFactionDirect(kingdom);
            }

            map?.GetComponent<MapComponent_Project144Raid>()?.SpawnKingdomReinforcementsFromTunnel(pos, pts);
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        sustainer?.End();
        sustainer = null;
        base.DeSpawn(mode);
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        Rand.PushState();
        Rand.Seed = thingIDNumber;
        for (int i = 0; i < 6; i++)
            DrawDustPart(Rand.Range(0f, 360f), Rand.Range(0.9f, 1.1f) * Rand.Sign * 4f, Rand.Range(1f, 1.5f));
        Rand.PopState();
    }

    private void DrawDustPart(float initialAngle, float speedMultiplier, float scale)
    {
        float seconds = (Find.TickManager.TicksGame - emergeTick).TicksToSeconds();
        Vector3 pos = Position.ToVector3ShiftedWithAltitude(AltitudeLayer.Filth);
        pos.y += 0.046875f * Rand.Range(0f, 1f);

        Matrix4x4 matrix = Matrix4x4.TRS(
            pos,
            Quaternion.Euler(0f, initialAngle + speedMultiplier * seconds, 0f),
            Vector3.one * scale);
        GenDraw.DrawMeshNowOrLater(MeshPool.plane10, matrix, TunnelMaterial, drawNow: false);
    }

    private void CreateSustainer()
    {
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            if (Spawned)
                sustainer = SoundDefOf.Tunnel.TrySpawnSustainer(SoundInfo.InMap(this, MaintenanceType.PerTick));
        });
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref reinforcementPoints, "reinforcementPoints", 0f);
        Scribe_Values.Look(ref emergeTick, "emergeTick", 0);
    }
}

public sealed class MapComponent_Project144Raid : MapComponent
{
    // Placeholder timing, penalty, threshold, and troop-sizing constants (Spec §§ 5.1, 5.2, 6).
    internal const float SpotRadius = 12f;
    internal const int IllegalActionWarnIntervalTicks = 60;
    internal const int IllegalActionGoodwillPenalty = 5;

    internal const int PrepDelayTicks_RouteB = 12 * GenDate.TicksPerHour;
    internal const int PrepDelayTicks_Short = 4 * GenDate.TicksPerHour;
    internal const int SignalDelayTicks = GenDate.TicksPerHour / 2; // ~1250 ticks (~21s at 1x)
    internal const int C1SecondWaveDelayTicks = 420; // ~7 real seconds after ambush emerges
    internal const int RebelVodkaDurationTicks = 12 * GenDate.TicksPerHour;

    internal const int RouteBBaseReinforcementDelayTicks = GenDate.TicksPerHour;
    internal const int RadioDisableDelayBonusTicks = GenDate.TicksPerHour / 2;
    internal const float RadioDisablePointsReductionPerRadio = 0.10f;

    internal const int HoldFirePenaltyCooldownTicks = 75;
    internal const int HoldFireKingdomGoodwillPenalty = 15;
    internal const int FacilitySabotagePenaltyCooldownTicks = 75;
    internal const int FacilitySabotageKingdomGoodwillPenalty = 10;
    internal const int C2ForbiddenAttackExtraKingdomPenalty = 15;

    internal const float RouteADefenderCasualtySignalThreshold = 0.35f;
    internal const float RouteARebelCasualtySignalThreshold = 0.50f;
    internal const float RouteC1DecoyCasualtySignalThreshold = 0.50f;
    internal const float RouteC1DefenderCasualtySignalThreshold = 0.25f;
    internal const float RouteC2DefenderCasualtySignalThreshold = 0.35f;

    // Force-sizing placeholders satisfying Spec § 5.1 inequalities (slacking guarantees failure):
    // Route A: Rebels > 144 Defenders (wipes defenders before ambush clears if player slacks)
    internal const int RouteARebelNormalCount = 20;
    internal const int RouteARebelEliteCount = 8;
    // Route B: 144 Defenders < Rebels < 144 Defenders + Kingdom Ambush
    internal const int RouteBRebelNormalCount = 15;
    internal const int RouteBRebelEliteCount = 5;
    // Route C1: Wave1 + Wave2 Rebels < 144 Defenders + Kingdom Ambush
    internal const int RouteC1Wave1NormalCount = 4;
    internal const int RouteC1Wave1EliteCount = 1;
    internal const int RouteC1Wave2NormalCount = 10;
    internal const int RouteC1Wave2EliteCount = 4;
    // Route C2: 144 Defenders + Kingdom Ambush < C2 Reinforced Rebels
    internal const int RouteC2RebelNormalCount = 24;
    internal const int RouteC2RebelEliteCount = 10;

    private bool isProject144Map;
    private bool mapClosing;
    private Project144RouteMode routeMode = Project144RouteMode.RebelAssault;
    private Project144EntryVariant entryVariant = Project144EntryVariant.EntryB;
    private Faction kingdom;
    private Faction rebelsFaction;
    private Building_Project144EnergyTower energyTower;
    private List<Building_OutpostKingdomRadio> outpostRadios = new();
    private List<Pawn> defenders = new();
    private Pawn switchCarrier;
    private Apparel_DeadMansSwitch deadMansSwitch;
    private List<IntVec3> patrolPoints = new();

    private bool entryBriefingShown;
    private int entryTick = -1;
    private int rebelAssaultTick = -1;
    private int rebelAssaultStartTick = -1;

    private bool defendersHostileToPlayer;
    private int lastIllegalActionWarnTick = -1000;
    private int lastHoldFirePenaltyTick = -1000;
    private int lastSabotagePenaltyTick = -1000;
    private readonly Dictionary<int, int> recentBuildingAttackTicks = new();

    private bool deadMansSwitchTriggered;
    private bool towerDestroyed;

    private bool rebelAssaultSpawned;
    private List<Pawn> rebelPawns = new();
    private int c1Wave1InitialCount;
    private int secondRebelWaveTick = -1;
    private bool secondRebelWaveSpawned;

    private bool signalTriggered;
    private bool playerViolatedHoldFire;
    private bool c1PrematureBetrayal;

    private bool kingdomReinforcementsTriggered;
    private int kingdomReinforcementsTick = -1;
    private float kingdomAmbushPointsMultiplier = 1f;
    private bool tunnelSpawnerActive;
    private bool kingdomReinforcementsSpawned;
    private List<Pawn> kingdomReinforcementPawns = new();

    private bool outcomeSettled;
    private bool victoryAchieved;
    private bool allowCaravanReform;

    public MapComponent_Project144Raid(Map map) : base(map)
    {
    }

    internal bool IsProject144Map => isProject144Map || map?.Parent is Site_Project144;
    internal Project144RouteMode RouteMode => routeMode;
    internal Project144EntryVariant EntryVariant => entryVariant;
    internal Faction Kingdom => kingdom ??= LastAutumnCampaign.GetOrCreateKingdom();
    internal Faction RebelsFaction => rebelsFaction ??= LastAutumnCampaign.GetOrCreateRebelFaction();
    internal bool IsKingdomHostile => Kingdom != null && Kingdom.HostileTo(Faction.OfPlayer);
    internal bool AreDefendersHostileToPlayer => defendersHostileToPlayer || IsKingdomHostile;
    internal bool AllowsCaravanReform => allowCaravanReform;
    internal bool RebelAssaultSpawned => rebelAssaultSpawned;
    internal bool SignalTriggered => signalTriggered;
    internal bool SecondRebelWaveSpawned => secondRebelWaveSpawned;
    internal bool OutcomeSettled => outcomeSettled;
    internal bool IsEntryBriefingShown => entryBriefingShown;

    // Spec § 5.1: Old free-attack-on-defenders patch is ONLY active during Route B stealth phase (Entry C -> B).
    internal bool ShouldSuppressDefenderGoodwillLoss =>
        IsProject144Map && routeMode == Project144RouteMode.RebelAssault && !IsKingdomHostile;

    // Route B stealth sight detection only applies when Kingdom is non-hostile and defenders aren't locally hostile yet.
    internal bool ShouldUseStealthSightDetection =>
        IsProject144Map && routeMode == Project144RouteMode.RebelAssault && !IsKingdomHostile && !defendersHostileToPlayer;

    // Spec § 5.1: Damaging Kingdom facilities/radios penalizes Kingdom goodwill on A, C1 (pre-betrayal), and C2 (pre-signal).
    internal bool ShouldPenalizeFacilitySabotage =>
        IsProject144Map && !outcomeSettled && (
            routeMode == Project144RouteMode.KingdomAmbush ||
            (routeMode == Project144RouteMode.BetrayKingdom && !secondRebelWaveSpawned && !c1PrematureBetrayal) ||
            (routeMode == Project144RouteMode.BetrayRebels && !signalTriggered));

    internal bool IsHoldFireActive =>
        IsProject144Map && !outcomeSettled && !signalTriggered &&
        (routeMode == Project144RouteMode.KingdomAmbush || routeMode == Project144RouteMode.BetrayKingdom);

    internal int RebelAssaultTicksRemaining =>
        !entryBriefingShown || rebelAssaultSpawned || rebelAssaultTick < 0
            ? 0
            : Math.Max(0, rebelAssaultTick - Find.TickManager.TicksGame);

    internal bool IsKingdomReinforcementWarningActive =>
        IsProject144Map && !mapClosing && !outcomeSettled && kingdomReinforcementsTriggered && !kingdomReinforcementsSpawned;

    internal int KingdomReinforcementTicksRemaining =>
        !kingdomReinforcementsTriggered || kingdomReinforcementsTick < 0
            ? 0
            : Math.Max(0, kingdomReinforcementsTick - Find.TickManager.TicksGame);

    internal Building_Project144EnergyTower EnergyTower => energyTower;
    internal IReadOnlyList<Pawn> Defenders => defenders;
    internal IReadOnlyList<Pawn> RebelPawns => rebelPawns;
    internal IReadOnlyList<Pawn> KingdomReinforcementPawns => kingdomReinforcementPawns;
    internal IReadOnlyList<IntVec3> PatrolPoints => patrolPoints;

    internal void InitializeCompound(
        Project144RouteMode mode,
        Project144EntryVariant entry,
        Faction compoundKingdom,
        Building_Project144EnergyTower tower,
        List<Building_OutpostKingdomRadio> radios,
        List<Pawn> compoundDefenders,
        Pawn carrier,
        Apparel_DeadMansSwitch switchItem,
        List<IntVec3> waypoints)
    {
        isProject144Map = true;
        routeMode = mode == Project144RouteMode.None ? Project144RouteMode.RebelAssault : mode;
        entryVariant = entry == Project144EntryVariant.None ? Project144EntryVariant.EntryB : entry;
        kingdom = compoundKingdom;
        rebelsFaction = LastAutumnCampaign.GetOrCreateRebelFaction();
        energyTower = tower;
        outpostRadios = radios != null ? new List<Building_OutpostKingdomRadio>(radios) : new List<Building_OutpostKingdomRadio>();
        defenders = compoundDefenders != null ? new List<Pawn>(compoundDefenders) : new List<Pawn>();
        switchCarrier = carrier;
        deadMansSwitch = switchItem;
        patrolPoints = waypoints != null ? new List<IntVec3>(waypoints) : new List<IntVec3>();
    }

    internal bool IsOriginalDefender(Pawn pawn) =>
        pawn != null && IsProject144Map && defenders.Contains(pawn);

    internal bool IsKingdomReinforcement(Pawn pawn) =>
        pawn != null && IsProject144Map && kingdomReinforcementPawns.Contains(pawn);

    internal bool IsRebelPawn(Pawn pawn) =>
        pawn != null && IsProject144Map && rebelPawns.Contains(pawn);

    internal bool IsNoFleeProject144Pawn(Pawn pawn) =>
        pawn != null && IsProject144Map &&
        (defenders.Contains(pawn) || rebelPawns.Contains(pawn) || kingdomReinforcementPawns.Contains(pawn));

    internal void MarkMapClosing()
    {
        mapClosing = true;
    }

    internal int CountFunctionalRadios()
    {
        int count = 0;
        for (int i = 0; i < outpostRadios.Count; i++)
        {
            if (outpostRadios[i]?.IsFunctional == true)
                count++;
        }
        return count;
    }

    internal int CountDisabledRadios()
    {
        int total = Math.Max(4, outpostRadios.Count);
        return Math.Max(0, total - CountFunctionalRadios());
    }

    internal bool AreAllRadiosDisabled() => CountFunctionalRadios() == 0;

    internal List<GlobalTargetInfo> GetActiveRadioTargets()
    {
        var list = new List<GlobalTargetInfo>();
        for (int i = 0; i < outpostRadios.Count; i++)
        {
            if (outpostRadios[i]?.IsFunctional == true)
                list.Add(outpostRadios[i]);
        }

        if (list.Count == 0 && energyTower?.Spawned == true)
            list.Add(energyTower);

        return list;
    }

    internal LordJob_Project144Defenders FindDefenderLordJob()
    {
        if (map?.lordManager?.lords == null)
            return null;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_Project144Defenders job)
                return job;
        }
        return null;
    }

    internal void TransitionAllRebelLordsToHold()
    {
        if (map?.lordManager?.lords == null)
            return;

        for (int i = 0; i < map.lordManager.lords.Count; i++)
        {
            if (map.lordManager.lords[i]?.LordJob is LordJob_Project144Rebels job)
                job.TransitionToHold();
        }
    }

    internal void OnBuildingAttackedByPlayer(Pawn attacker)
    {
        if (attacker != null && IsProject144Map)
            recentBuildingAttackTicks[attacker.thingIDNumber] = Find.TickManager.TicksGame;
    }

    internal void OnOutpostRadioHacked(Building_OutpostKingdomRadio radio, Pawn hacker)
    {
        if (!IsProject144Map || outcomeSettled || mapClosing)
            return;

        if (ShouldPenalizeFacilitySabotage)
            OnFacilitySabotagedByPlayer(hacker, radio);
    }

    internal void OnFacilitySabotagedByPlayer(Thing instigator, Thing target)
    {
        if (!ShouldPenalizeFacilitySabotage)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks - lastSabotagePenaltyTick < FacilitySabotagePenaltyCooldownTicks)
            return;

        lastSabotagePenaltyTick = ticks;
        int penalty = routeMode == Project144RouteMode.BetrayRebels
            ? C2ForbiddenAttackExtraKingdomPenalty
            : FacilitySabotageKingdomGoodwillPenalty;

        int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
            Kingdom,
            -penalty,
            reason: LastAutumnDefs.LastAutumn_Project144FacilitySabotage,
            canSendMessage: true,
            canSendHostilityLetter: true,
            lookTarget: target != null ? new GlobalTargetInfo(target) : (GlobalTargetInfo?)null));

        Messages.Message(
            "LastAutumn_Project144SabotageForbiddenMsg".Translate(actualDrop),
            target != null ? new LookTargets(target) : LookTargets.Invalid,
            MessageTypeDefOf.ThreatSmall);

        CheckImmediateFriendlyHostilityFailure();
    }

    internal void OnC2ForbiddenDefenderAttack(Pawn defender, DamageInfo dinfo)
    {
        if (!IsProject144Map || outcomeSettled || routeMode != Project144RouteMode.BetrayRebels)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (ticks - lastSabotagePenaltyTick >= FacilitySabotagePenaltyCooldownTicks)
        {
            lastSabotagePenaltyTick = ticks;
            int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                Kingdom,
                -C2ForbiddenAttackExtraKingdomPenalty,
                reason: LastAutumnDefs.LastAutumn_Project144FacilitySabotage,
                canSendMessage: true,
                canSendHostilityLetter: true,
                lookTarget: defender));

            Messages.Message(
                "LastAutumn_Project144C2DefenderAttackMsg".Translate(actualDrop),
                new LookTargets(defender),
                MessageTypeDefOf.ThreatSmall);
        }

        CheckImmediateFriendlyHostilityFailure();
    }

    internal void OnPlayerViolatedHoldFire(Pawn rebelTarget, DamageInfo dinfo)
    {
        if (!IsHoldFireActive)
            return;

        playerViolatedHoldFire = true;
        Current.Game?.GetComponent<LastAutumnCampaign>()?.MarkProject144HoldFireViolated();

        int ticks = Find.TickManager.TicksGame;
        if (ticks - lastHoldFirePenaltyTick >= HoldFirePenaltyCooldownTicks)
        {
            lastHoldFirePenaltyTick = ticks;
            int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                Kingdom,
                -HoldFireKingdomGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_Project144HoldFireViolated,
                canSendMessage: true,
                canSendHostilityLetter: true,
                lookTarget: rebelTarget));

            Messages.Message(
                "LastAutumn_Project144HoldFireViolatedMsg".Translate(actualDrop),
                rebelTarget != null ? new LookTargets(rebelTarget) : LookTargets.Invalid,
                MessageTypeDefOf.ThreatSmall);
        }

        if (CheckImmediateFriendlyHostilityFailure())
            return;

        // EC-01 anti-softlock: if player violates hold-fire and kills/downs >= 50% of rebels on Route A, trigger signal early.
        if (routeMode == Project144RouteMode.KingdomAmbush &&
            rebelAssaultSpawned && !signalTriggered &&
            GetRebelCasualtyFraction(rebelPawns.Count) >= RouteARebelCasualtySignalThreshold)
        {
            TriggerKingdomSignal(ticks);
        }
    }

    internal void OnC1PrematureDefenderAttack(Pawn defender, DamageInfo dinfo)
    {
        if (!IsProject144Map || outcomeSettled || routeMode != Project144RouteMode.BetrayKingdom)
            return;

        if (secondRebelWaveSpawned || c1PrematureBetrayal)
            return;

        // EC-05: Prematurely attacking 144 defenders on C1 blows cover, downgrades reward to B-level, and immediately triggers ambush + Wave 2.
        c1PrematureBetrayal = true;
        defendersHostileToPlayer = true;
        ForceKingdomGoodwillDropOnExposure();
        RefreshAllAttackTargets();
        TransitionDefendersToCombat();

        int ticks = Find.TickManager.TicksGame;
        if (!rebelAssaultSpawned)
            LaunchRebelAssault(ticks);

        if (!signalTriggered)
            TriggerKingdomSignal(ticks);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144C1PrematureBetrayalLabel".Translate(),
            "LastAutumn_Project144C1PrematureBetrayalText".Translate(),
            LetterDefOf.NegativeEvent,
            new LookTargets(defender),
            relatedFaction: RebelsFaction,
            quest: GetQuestPart()?.quest);
    }

    internal void OnDefenderAttackedByPlayer(Pawn defender, DamageInfo dinfo)
    {
        if (!IsProject144Map || defender == null)
            return;

        if (!defendersHostileToPlayer)
        {
            defendersHostileToPlayer = true;
            RefreshAllAttackTargets();
        }

        FindDefenderLordJob()?.TransitionToCombat();
    }

    internal void TransitionDefendersToCombat()
    {
        RefreshAllAttackTargets();
        FindDefenderLordJob()?.TransitionToCombat();
    }

    internal void RefreshAllAttackTargets()
    {
        if (map?.attackTargetsCache == null)
            return;

        UpdateList(defenders);
        UpdateList(rebelPawns);
        UpdateList(kingdomReinforcementPawns);

        List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
                map.attackTargetsCache.UpdateTarget(playerPawns[i]);
        }

        void UpdateList(List<Pawn> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i]?.Spawned == true)
                    map.attackTargetsCache.UpdateTarget(list[i]);
            }
        }
    }

    internal bool CanGuardSeePawn(Pawn guard, Pawn target) =>
        SearchVisionOverlayUtility.CanPawnSeePawn(guard, map, target, SpotRadius);

    internal bool TryFindSeeingDefenderForPawn(Pawn target, out Pawn spotter)
    {
        spotter = null;
        for (int i = 0; i < defenders.Count; i++)
        {
            Pawn guard = defenders[i];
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
        if (!ShouldUseStealthSightDetection)
            return;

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

            if (TryFindSeeingDefenderForPawn(colonist, out Pawn spotter))
            {
                lastIllegalActionWarnTick = ticks;
                string spotterName = spotter.Name?.ToStringShort ?? spotter.LabelShort ?? "";
                string colonistName = colonist.Name?.ToStringShort ?? colonist.LabelShort ?? "";
                Faction fac = Kingdom;

                int actualDrop = 0;
                if (fac != null)
                {
                    int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                        fac,
                        -IllegalActionGoodwillPenalty,
                        reason: LastAutumnDefs.LastAutumn_Project144CaughtTampering,
                        canSendMessage: true,
                        canSendHostilityLetter: true,
                        lookTarget: colonist);
                    actualDrop = Math.Max(0, -actualDelta);
                }

                Messages.Message(
                    "LastAutumn_Project144CaughtTamperingMsg".Translate(spotterName, colonistName, actualDrop),
                    new LookTargets(spotter, colonist),
                    MessageTypeDefOf.ThreatSmall);

                if (IsKingdomHostile)
                {
                    defendersHostileToPlayer = true;
                    TransitionDefendersToCombat();
                }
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

    internal void TriggerDeadMansSwitch(bool detached)
    {
        if (!IsProject144Map || mapClosing || routeMode != Project144RouteMode.RebelAssault ||
            deadMansSwitchTriggered || towerDestroyed)
        {
            return;
        }

        deadMansSwitchTriggered = true;
        towerDestroyed = true;

        deadMansSwitch?.ConsumeOnTrigger();

        IntVec3 towerPos = energyTower?.Spawned == true ? energyTower.Position : map.Center;
        energyTower?.DetonateAndDestroy();

        if (!outcomeSettled)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            string textKey = detached
                ? "LastAutumn_Project144FailTowerDetachedText"
                : "LastAutumn_Project144FailTowerCarrierDeadText";
            GetQuestPart()?.NotifyCombatFailure(
                Project144ResolutionKind.FailedTowerDestroyed,
                Project144WorldOutcome.Destroyed,
                "LastAutumn_Project144FailTowerDestroyedLabel",
                textKey,
                new GlobalTargetInfo(towerPos, map),
                allowReform: true);
        }
        else
        {
            // Even after mission victory, the switch remains armed until leaving the map (EC-08: does not flip outcome).
            string textKey = detached
                ? "LastAutumn_Project144PostVictoryDetachedText"
                : "LastAutumn_Project144PostVictoryCarrierDeadText";
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144FailTowerDestroyedLabel".Translate(),
                textKey.Translate(),
                LetterDefOf.ThreatBig,
                new LookTargets(towerPos, map),
                relatedFaction: RebelsFaction);
        }
    }

    internal void CheckDeadMansSwitchIntegrity()
    {
        // Only active on Route B when a Dead Man's Switch was generated.
        if (routeMode != Project144RouteMode.RebelAssault || switchCarrier == null ||
            deadMansSwitchTriggered || towerDestroyed || mapClosing)
        {
            return;
        }

        // If the player peacefully transported the living carrier off the map still wearing the switch, do not detonate.
        if (switchCarrier.MapHeld != map &&
            !switchCarrier.Dead &&
            !switchCarrier.Destroyed &&
            deadMansSwitch != null &&
            !deadMansSwitch.Destroyed &&
            deadMansSwitch.Wearer == switchCarrier)
        {
            return;
        }

        if (switchCarrier.Dead || switchCarrier.Destroyed)
        {
            TriggerDeadMansSwitch(detached: false);
            return;
        }

        if (deadMansSwitch == null || deadMansSwitch.Destroyed || deadMansSwitch.Wearer != switchCarrier)
        {
            TriggerDeadMansSwitch(detached: true);
        }
    }

    public override void MapComponentTick()
    {
        if (!IsProject144Map || mapClosing)
            return;

        int ticks = Find.TickManager.TicksGame;

        if (!entryBriefingShown && map.mapPawns?.FreeColonistsSpawnedCount > 0)
            HandlePlayerEnteredMap(ticks);

        if (ticks % 5 == 0)
            CheckDeadMansSwitchIntegrity();

        if (!entryBriefingShown || ticks % 15 != 0)
            return;

        if (outcomeSettled)
            return;

        // EC-09: Chapter 5 hard cutoff while on the map.
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign?.CurrentChapter?.number >= 5)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            GetQuestPart()?.NotifyChapter5Expired();
            return;
        }

        // EC-02: Immediate failure if aligned friendly faction turned hostile during combat.
        if (CheckImmediateFriendlyHostilityFailure())
            return;

        // 1. Check prep countdown -> rebel arrival (and EC-06: on Route B, clearing all defenders early immediately triggers rebel arrival + fixed ambush).
        if (!rebelAssaultSpawned)
        {
            bool prepDone = rebelAssaultTick >= 0 && ticks >= rebelAssaultTick;
            bool routeBEarlyClear = routeMode == Project144RouteMode.RebelAssault && AreAllOriginalDefendersNeutralized();
            if (prepDone || routeBEarlyClear)
                LaunchRebelAssault(ticks);
        }

        // 2. Check signal trigger for A, C1, C2 after rebels enter.
        if (rebelAssaultSpawned && !signalTriggered &&
            routeMode is Project144RouteMode.KingdomAmbush or Project144RouteMode.BetrayKingdom or Project144RouteMode.BetrayRebels)
        {
            CheckSignalTrigger(ticks);
        }

        // 3. Check Kingdom drill-tunnel reinforcement spawn (Route B delayed ambush, or A/C1/C2 triggered ambush).
        if (kingdomReinforcementsTriggered && !tunnelSpawnerActive && !kingdomReinforcementsSpawned &&
            kingdomReinforcementsTick >= 0 && ticks >= kingdomReinforcementsTick)
        {
            SpawnKingdomTunnelSpawner();
        }

        // 4. Route C1: Check Wave 2 rebel encirclement arrival after Kingdom ambush emerges.
        if (routeMode == Project144RouteMode.BetrayKingdom &&
            kingdomReinforcementsSpawned && !secondRebelWaveSpawned &&
            secondRebelWaveTick >= 0 && ticks >= secondRebelWaveTick)
        {
            SpawnC1SecondRebelWave();
        }

        // 5. Route-specific failure & victory checks.
        if (EvaluateRouteOutcomes())
            return;

        // 6. EC-07: Check failure if all player colonists left the map prematurely.
        if (map.mapPawns.FreeColonistsSpawnedCount == 0 && !AnyPlayerColonistIncomingOrCarried())
            NotifyAllPlayerColonistsLeftMap();
    }

    private bool CheckImmediateFriendlyHostilityFailure()
    {
        if (outcomeSettled || !entryBriefingShown)
            return false;

        bool kingdomAligned = routeMode is Project144RouteMode.KingdomAmbush or Project144RouteMode.BetrayRebels;
        if (kingdomAligned && IsKingdomHostile)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            GetQuestPart()?.NotifyCombatFailure(
                Project144ResolutionKind.FailedFriendlyHostile,
                Project144WorldOutcome.KingdomWon,
                "LastAutumn_Project144FailKingdomHostileLabel",
                "LastAutumn_Project144FailKingdomHostileText",
                ResolvePrimaryLookTarget(),
                allowReform: true,
                violatedHoldFire: playerViolatedHoldFire);
            return true;
        }

        bool rebelAligned = routeMode is Project144RouteMode.RebelAssault or Project144RouteMode.BetrayKingdom;
        if (rebelAligned && LastAutumnCampaign.RebelsAreHostile)
        {
            outcomeSettled = true;
            allowCaravanReform = true;
            GetQuestPart()?.NotifyCombatFailure(
                Project144ResolutionKind.FailedFriendlyHostile,
                Project144WorldOutcome.KingdomWon,
                "LastAutumn_Project144FailRebelsHostileLabel",
                "LastAutumn_Project144FailRebelsHostileText",
                ResolvePrimaryLookTarget(),
                allowReform: true,
                violatedHoldFire: playerViolatedHoldFire);
            return true;
        }

        return false;
    }

    private void CheckSignalTrigger(int ticks)
    {
        bool timeElapsed = rebelAssaultStartTick >= 0 && ticks >= rebelAssaultStartTick + SignalDelayTicks;
        float defenderCasualty = GetDefenderCasualtyFraction();

        switch (routeMode)
        {
            case Project144RouteMode.KingdomAmbush:
            {
                float rebelCasualty = GetRebelCasualtyFraction(rebelPawns.Count);
                if (timeElapsed ||
                    defenderCasualty >= RouteADefenderCasualtySignalThreshold ||
                    rebelCasualty >= RouteARebelCasualtySignalThreshold)
                {
                    TriggerKingdomSignal(ticks);
                }
                break;
            }

            case Project144RouteMode.BetrayKingdom:
            {
                // EC-04: Wave 1 decoy casualties >= 50% (including 100% wipe) triggers Kingdom ambush instead of failing!
                float wave1Casualty = GetRebelCasualtyFraction(Math.Max(1, c1Wave1InitialCount));
                if (timeElapsed ||
                    wave1Casualty >= RouteC1DecoyCasualtySignalThreshold ||
                    defenderCasualty >= RouteC1DefenderCasualtySignalThreshold)
                {
                    TriggerKingdomSignal(ticks);
                }
                break;
            }

            case Project144RouteMode.BetrayRebels:
            {
                if (timeElapsed ||
                    defenderCasualty >= RouteC2DefenderCasualtySignalThreshold ||
                    AreAllRebelsNeutralized())
                {
                    TriggerKingdomSignal(ticks);
                }
                break;
            }
        }
    }

    private void TriggerKingdomSignal(int ticks)
    {
        if (signalTriggered)
            return;

        signalTriggered = true;
        kingdomReinforcementsTriggered = true;
        kingdomReinforcementsTick = ticks; // Spawn tunnel immediately on next check / right now.
        kingdomAmbushPointsMultiplier = 1f;

        if (routeMode == Project144RouteMode.BetrayRebels)
        {
            // Spec § 5.2 C2: Upon signal, lock rebels permanently hostile to player.
            Current.Game?.GetComponent<LastAutumnCampaign>()?.LockRebelsPermanentlyHostileToPlayer(
                LastAutumnDefs.LastAutumn_Project144BetrayedRebelsHostile);
            RefreshAllAttackTargets();
        }

        SoundDefOf.RadioComms_Ambience?.PlayOneShotOnCamera();

        string labelKey;
        string textKey;
        switch (routeMode)
        {
            case Project144RouteMode.KingdomAmbush:
                labelKey = "LastAutumn_Project144SignalALabel";
                textKey = "LastAutumn_Project144SignalAText";
                break;
            case Project144RouteMode.BetrayKingdom:
                labelKey = "LastAutumn_Project144SignalC1Label";
                textKey = "LastAutumn_Project144SignalC1Text";
                break;
            case Project144RouteMode.BetrayRebels:
                labelKey = "LastAutumn_Project144SignalC2Label";
                textKey = "LastAutumn_Project144SignalC2Text";
                break;
            default:
                labelKey = "LastAutumn_Project144SignalALabel";
                textKey = "LastAutumn_Project144SignalAText";
                break;
        }

        Find.LetterStack?.ReceiveLetter(
            labelKey.Translate(),
            textKey.Translate(),
            LetterDefOf.ThreatBig,
            energyTower?.Spawned == true ? new LookTargets(energyTower) : LookTargets.Invalid,
            relatedFaction: Kingdom,
            quest: GetQuestPart()?.quest);

        SpawnKingdomTunnelSpawner();
    }

    private bool EvaluateRouteOutcomes()
    {
        switch (routeMode)
        {
            case Project144RouteMode.KingdomAmbush:
            {
                if (AreAllOriginalDefendersNeutralized())
                {
                    outcomeSettled = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyCombatFailure(
                        Project144ResolutionKind.FailedDefendersWiped,
                        Project144WorldOutcome.RebelsWon,
                        "LastAutumn_Project144FailDefendersWipedLabel",
                        "LastAutumn_Project144FailDefendersWipedAText",
                        ResolvePrimaryLookTarget(),
                        allowReform: true,
                        violatedHoldFire: playerViolatedHoldFire);
                    return true;
                }

                if (rebelAssaultSpawned && AreAllRebelsNeutralized() && !IsKingdomHostile)
                {
                    outcomeSettled = true;
                    victoryAchieved = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyVictoryA(playerViolatedHoldFire, ResolvePrimaryLookTarget());
                    return true;
                }
                return false;
            }

            case Project144RouteMode.RebelAssault:
            {
                if (rebelAssaultSpawned && AreAllRebelsIncapacitated())
                {
                    outcomeSettled = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyCombatFailure(
                        Project144ResolutionKind.FailedRebelsWiped,
                        Project144WorldOutcome.KingdomWon,
                        "LastAutumn_Project144FailRebelsWipedLabel",
                        "LastAutumn_Project144FailRebelsWipedText",
                        ResolvePrimaryLookTarget(),
                        allowReform: true);
                    return true;
                }

                // EC-06: Victory strictly requires rebel assault spawned AND guaranteed Kingdom ambush neutralized.
                if (rebelAssaultSpawned &&
                    kingdomReinforcementsSpawned &&
                    !towerDestroyed &&
                    AreAllOriginalDefendersNeutralized() &&
                    AreAllKingdomReinforcementsNeutralized() &&
                    !AreAllRebelsIncapacitated() &&
                    !LastAutumnCampaign.RebelsAreHostile)
                {
                    outcomeSettled = true;
                    victoryAchieved = true;
                    allowCaravanReform = true;
                    TransitionAllRebelLordsToHold();
                    GetQuestPart()?.NotifyVictoryB(ResolvePrimaryLookTarget());
                    return true;
                }
                return false;
            }

            case Project144RouteMode.BetrayKingdom:
            {
                // EC-04: FailedRebelsWiped ONLY allowed after Wave 2 has spawned!
                if (secondRebelWaveSpawned && AreAllRebelsIncapacitated())
                {
                    outcomeSettled = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyCombatFailure(
                        Project144ResolutionKind.FailedRebelsWiped,
                        Project144WorldOutcome.KingdomWon,
                        "LastAutumn_Project144FailRebelsWipedLabel",
                        "LastAutumn_Project144FailRebelsWipedText",
                        ResolvePrimaryLookTarget(),
                        allowReform: true,
                        violatedHoldFire: playerViolatedHoldFire);
                    return true;
                }

                if (secondRebelWaveSpawned &&
                    kingdomReinforcementsSpawned &&
                    AreAllOriginalDefendersNeutralized() &&
                    AreAllKingdomReinforcementsNeutralized() &&
                    !AreAllRebelsIncapacitated() &&
                    !LastAutumnCampaign.RebelsAreHostile)
                {
                    outcomeSettled = true;
                    victoryAchieved = true;
                    allowCaravanReform = true;
                    TransitionAllRebelLordsToHold();
                    GetQuestPart()?.NotifyVictoryC1(c1PrematureBetrayal, playerViolatedHoldFire, ResolvePrimaryLookTarget());
                    return true;
                }
                return false;
            }

            case Project144RouteMode.BetrayRebels:
            {
                if (AreAllOriginalDefendersNeutralized())
                {
                    outcomeSettled = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyCombatFailure(
                        Project144ResolutionKind.FailedDefendersWiped,
                        Project144WorldOutcome.RebelsWon,
                        "LastAutumn_Project144FailDefendersWipedLabel",
                        "LastAutumn_Project144FailDefendersWipedC2Text",
                        ResolvePrimaryLookTarget(),
                        allowReform: true);
                    return true;
                }

                if (rebelAssaultSpawned && AreAllRebelsNeutralized() && !IsKingdomHostile)
                {
                    outcomeSettled = true;
                    victoryAchieved = true;
                    allowCaravanReform = true;
                    GetQuestPart()?.NotifyVictoryC2(ResolvePrimaryLookTarget());
                    return true;
                }
                return false;
            }

            default:
                return false;
        }
    }

    private void HandlePlayerEnteredMap(int ticks)
    {
        entryBriefingShown = true;
        entryTick = ticks;
        int prepDelay = routeMode == Project144RouteMode.RebelAssault
            ? PrepDelayTicks_RouteB
            : PrepDelayTicks_Short;
        rebelAssaultTick = ticks + prepDelay;

        GetQuestPart()?.NotifySiteMapEntered();

        string labelKey;
        string textKey;
        Faction relatedFaction;
        switch (routeMode)
        {
            case Project144RouteMode.KingdomAmbush:
                labelKey = "LastAutumn_Project144EntryBriefingALabel";
                textKey = "LastAutumn_Project144EntryBriefingAText";
                relatedFaction = Kingdom;
                break;

            case Project144RouteMode.BetrayKingdom:
                labelKey = "LastAutumn_Project144EntryBriefingC1Label";
                textKey = "LastAutumn_Project144EntryBriefingC1Text";
                relatedFaction = RebelsFaction;
                break;

            case Project144RouteMode.BetrayRebels:
                labelKey = "LastAutumn_Project144EntryBriefingC2Label";
                textKey = "LastAutumn_Project144EntryBriefingC2Text";
                relatedFaction = Kingdom;
                break;

            case Project144RouteMode.RebelAssault:
            default:
                labelKey = "LastAutumn_Project144EntryBriefingLabel";
                textKey = "LastAutumn_Project144EntryBriefingText";
                relatedFaction = RebelsFaction;
                break;
        }

        string label = labelKey.Translate().RawText;
        string text = textKey.Translate().RawText;
        LookTargets look = energyTower?.Spawned == true ? new LookTargets(energyTower) : LookTargets.Invalid;

        Find.LetterStack?.ReceiveLetter(
            label,
            text,
            LetterDefOf.NeutralEvent,
            look,
            relatedFaction: relatedFaction,
            quest: GetQuestPart()?.quest);

        Find.WindowStack?.Add(new Dialog_MessageBox(text, "OK".Translate(), title: label));
    }

    private void LaunchRebelAssault(int ticks)
    {
        rebelAssaultSpawned = true;
        rebelAssaultStartTick = ticks;
        Faction rebels = RebelsFaction;

        PawnKindDef rebelKind = LastAutumnDefs.RatkinRebel
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebel")
            ?? LastAutumnDefs.RatkinSoldier;
        PawnKindDef eliteKind = LastAutumnDefs.RatkinRebelElite
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebelElite")
            ?? rebelKind;

        rebelPawns.Clear();

        switch (routeMode)
        {
            case Project144RouteMode.KingdomAmbush:
            {
                IntVec3 entry1 = FindRebelEntryCell();
                IntVec3 entry2 = FindRebelEntryCell(avoidCell: entry1);
                SpawnRebelWaveGroup(rebelKind, RouteARebelNormalCount / 2, eliteKind, RouteARebelEliteCount / 2, rebels, entry1);
                SpawnRebelWaveGroup(rebelKind, RouteARebelNormalCount - RouteARebelNormalCount / 2,
                    eliteKind, RouteARebelEliteCount - RouteARebelEliteCount / 2, rebels, entry2);
                TransitionDefendersToCombat();

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project144RebelsArrivedALabel".Translate(),
                    "LastAutumn_Project144RebelsArrivedAText".Translate(),
                    LetterDefOf.ThreatBig,
                    rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                    relatedFaction: rebels,
                    quest: GetQuestPart()?.quest);
                break;
            }

            case Project144RouteMode.BetrayKingdom:
            {
                IntVec3 entry = FindRebelEntryCell();
                SpawnRebelWaveGroup(rebelKind, RouteC1Wave1NormalCount, eliteKind, RouteC1Wave1EliteCount, rebels, entry);
                c1Wave1InitialCount = rebelPawns.Count;
                TransitionDefendersToCombat();

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project144RebelsArrivedC1Wave1Label".Translate(),
                    "LastAutumn_Project144RebelsArrivedC1Wave1Text".Translate(),
                    LetterDefOf.NeutralEvent,
                    rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                    relatedFaction: rebels,
                    quest: GetQuestPart()?.quest);
                break;
            }

            case Project144RouteMode.BetrayRebels:
            {
                IntVec3 entry1 = FindRebelEntryCell();
                IntVec3 entry2 = FindRebelEntryCell(avoidCell: entry1);
                SpawnRebelWaveGroup(rebelKind, RouteC2RebelNormalCount / 2, eliteKind, RouteC2RebelEliteCount / 2, rebels, entry1);
                SpawnRebelWaveGroup(rebelKind, RouteC2RebelNormalCount - RouteC2RebelNormalCount / 2,
                    eliteKind, RouteC2RebelEliteCount - RouteC2RebelEliteCount / 2, rebels, entry2);
                TransitionDefendersToCombat();

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project144RebelsArrivedC2Label".Translate(),
                    "LastAutumn_Project144RebelsArrivedC2Text".Translate(),
                    LetterDefOf.ThreatBig,
                    rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                    relatedFaction: rebels,
                    quest: GetQuestPart()?.quest);
                break;
            }

            case Project144RouteMode.RebelAssault:
            default:
            {
                IntVec3 entry = FindRebelEntryCell();
                SpawnRebelWaveGroup(rebelKind, RouteBRebelNormalCount, eliteKind, RouteBRebelEliteCount, rebels, entry);
                TransitionDefendersToCombat();

                // Spec § 5.2 Route B: Fixed Kingdom ambush ALWAYS triggers regardless of radios; disabled radios add delay & reduce points.
                int activeRadios = CountFunctionalRadios();
                int disabledRadios = Math.Min(4, CountDisabledRadios());
                int ambushDelay = RouteBBaseReinforcementDelayTicks + disabledRadios * RadioDisableDelayBonusTicks;
                kingdomAmbushPointsMultiplier = Math.Max(0.60f, 1f - disabledRadios * RadioDisablePointsReductionPerRadio);

                kingdomReinforcementsTriggered = true;
                kingdomReinforcementsTick = ticks + ambushDelay;
                defendersHostileToPlayer = true;
                ForceKingdomGoodwillDropOnExposure();
                RefreshAllAttackTargets();

                int reductionPercent = Mathf.RoundToInt((1f - kingdomAmbushPointsMultiplier) * 100f);
                string labelKey = disabledRadios > 0
                    ? "LastAutumn_Project144AssaultStartedWeakenedAmbushLabel"
                    : "LastAutumn_Project144AssaultExposedLabel";
                string textKey = disabledRadios > 0
                    ? "LastAutumn_Project144AssaultStartedWeakenedAmbushText"
                    : "LastAutumn_Project144AssaultExposedText";

                string body = disabledRadios > 0
                    ? textKey.Translate(disabledRadios, ambushDelay.ToStringTicksToPeriod(), reductionPercent).RawText
                    : textKey.Translate(activeRadios).RawText;

                Find.LetterStack?.ReceiveLetter(
                    labelKey.Translate(),
                    body,
                    LetterDefOf.ThreatBig,
                    rebelPawns.Count > 0 ? new LookTargets(rebelPawns[0]) : LookTargets.Invalid,
                    relatedFaction: Kingdom,
                    quest: GetQuestPart()?.quest);
                break;
            }
        }
    }

    private void SpawnC1SecondRebelWave()
    {
        if (secondRebelWaveSpawned)
            return;

        secondRebelWaveSpawned = true;
        Faction rebels = RebelsFaction;

        PawnKindDef rebelKind = LastAutumnDefs.RatkinRebel
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebel")
            ?? LastAutumnDefs.RatkinSoldier;
        PawnKindDef eliteKind = LastAutumnDefs.RatkinRebelElite
            ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinRebelElite")
            ?? rebelKind;

        // Spawn encirclement wave from two distinct map edges.
        IntVec3 edge1 = FindRebelEntryCell();
        IntVec3 edge2 = FindRebelEntryCell(avoidCell: edge1);

        int halfNorm = RouteC1Wave2NormalCount / 2;
        int halfElite = RouteC1Wave2EliteCount / 2;
        var spawnedWave2 = new List<Pawn>();
        spawnedWave2.AddRange(SpawnRebelWaveGroup(rebelKind, halfNorm, eliteKind, halfElite, rebels, edge1));
        spawnedWave2.AddRange(SpawnRebelWaveGroup(
            rebelKind, RouteC1Wave2NormalCount - halfNorm,
            eliteKind, RouteC1Wave2EliteCount - halfElite,
            rebels, edge2));

        // Flip Kingdom to hostile and update quest objective immediately.
        defendersHostileToPlayer = true;
        ForceKingdomGoodwillDropOnExposure();
        RefreshAllAttackTargets();
        TransitionDefendersToCombat();

        GetQuestPart()?.UpdateQuestObjectiveForC1CounterAttack();

        LookTargets look = spawnedWave2.Count > 0 ? new LookTargets(spawnedWave2[0]) : LookTargets.Invalid;
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144C1Wave2EncirclementLabel".Translate(),
            "LastAutumn_Project144C1Wave2EncirclementText".Translate(),
            LetterDefOf.PositiveEvent,
            look,
            relatedFaction: rebels,
            quest: GetQuestPart()?.quest);
    }

    private IntVec3 FindRebelEntryCell(IntVec3? avoidCell = null)
    {
        IntVec3 best = IntVec3.Invalid;
        float bestDistSq = -1f;
        int attempts = avoidCell.HasValue ? 6 : 1;

        for (int i = 0; i < attempts; i++)
        {
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 candidate, map, CellFinder.EdgeRoadChance_Hostile))
                CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map), map, CellFinder.EdgeRoadChance_Hostile, out candidate);

            if (!candidate.IsValid)
                continue;

            if (!avoidCell.HasValue)
                return candidate;

            float dSq = (candidate - avoidCell.Value).LengthHorizontalSquared;
            if (dSq > bestDistSq)
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }

        return best.IsValid ? best : map.Center;
    }

    private List<Pawn> SpawnRebelWaveGroup(
        PawnKindDef normalKind,
        int normalCount,
        PawnKindDef eliteKind,
        int eliteCount,
        Faction faction,
        IntVec3 entryCell)
    {
        var groupPawns = new List<Pawn>();
        SpawnRebelBatch(normalKind, normalCount, faction, entryCell, groupPawns);
        SpawnRebelBatch(eliteKind, eliteCount, faction, entryCell, groupPawns);

        if (groupPawns.Count > 0 && faction != null)
        {
            IntVec3 holdPoint = energyTower?.Spawned == true ? energyTower.Position : map.Center;
            var lordJob = new LordJob_Project144Rebels(faction, holdPoint);
            LordMaker.MakeNewLord(faction, lordJob, map, groupPawns);
        }

        return groupPawns;
    }

    private void SpawnRebelBatch(PawnKindDef kind, int count, Faction faction, IntVec3 entryCell, List<Pawn> groupOut)
    {
        if (kind == null || count <= 0)
            return;

        HediffDef vodkaWarmth = LastAutumnDefs.LastAutumn_RatkinVodkaWarmth
            ?? DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_RatkinVodkaWarmth");

        for (int i = 0; i < count; i++)
        {
            var request = new PawnGenerationRequest(
                kind,
                faction: faction,
                tile: map.Tile,
                mustBeCapableOfViolence: true,
                allowDowned: false,
                forceGenerateNewPawn: true,
                developmentalStages: DevelopmentalStage.Adult);
            Pawn rebel = PawnGenerator.GeneratePawn(request);

            if (vodkaWarmth != null && rebel.health != null)
            {
                Hediff hediff = rebel.health.AddHediff(vodkaWarmth);
                HediffComp_Disappears disappears = hediff?.TryGetComp<HediffComp_Disappears>();
                if (disappears != null)
                    disappears.ticksToDisappear = RebelVodkaDurationTicks;
            }

            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(entryCell, map, 6);
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
                spawnCell = entryCell;

            GenSpawn.Spawn(rebel, spawnCell, map, Rot4.Random);
            rebelPawns.Add(rebel);
            groupOut?.Add(rebel);
        }
    }

    private void ForceKingdomGoodwillDropOnExposure()
    {
        Faction fac = Kingdom;
        if (fac == null || fac.IsPlayer || Faction.OfPlayer == null || fac.HostileTo(Faction.OfPlayer))
            return;

        Faction.OfPlayer.TryAffectGoodwillWith(
            fac,
            -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
            canSendMessage: true,
            canSendHostilityLetter: true,
            reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);

        if (!fac.HostileTo(Faction.OfPlayer))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(
                fac,
                -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                canSendMessage: false,
                canSendHostilityLetter: false,
                reason: LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);
        }
    }

    private void SpawnKingdomTunnelSpawner()
    {
        if (tunnelSpawnerActive || kingdomReinforcementsSpawned)
            return;

        tunnelSpawnerActive = true;

        if (!TryFindTunnelCellMatchingGuerrillaFormula(out IntVec3 tunnelCell))
            tunnelCell = map.Center;

        float points = CalculateKingdomReinforcementPoints();
        var spawner = (Project144TunnelSpawner)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_Project144TunnelSpawner);
        spawner.reinforcementPoints = points;
        GenSpawn.Spawn(spawner, tunnelCell, map, WipeMode.FullRefund);

        Find.TickManager?.slower?.SignalForceNormalSpeedShort();
        if (routeMode == Project144RouteMode.RebelAssault)
        {
            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144TunnelIncomingLabel".Translate(),
                "LastAutumn_Project144TunnelIncomingText".Translate(),
                LetterDefOf.ThreatBig,
                new LookTargets(spawner),
                relatedFaction: Kingdom,
                quest: GetQuestPart()?.quest);
        }
    }

    private bool TryFindTunnelCellMatchingGuerrillaFormula(out IntVec3 result)
    {
        var candidates = new List<IntVec3>();
        List<PowerNet> nets = map.powerNetManager?.AllNetsListForReading;
        if (nets != null)
        {
            for (int i = 0; i < nets.Count; i++)
            {
                List<CompPowerTrader> powerComps = nets[i]?.powerComps;
                if (powerComps == null)
                    continue;

                for (int j = 0; j < powerComps.Count; j++)
                {
                    Thing parent = powerComps[j]?.parent;
                    if (parent == null || !parent.Spawned)
                        continue;

                    if (CellFinder.TryFindRandomCellNear(
                            parent.Position, map, 3,
                            vec => vec.InBounds(map) && !vec.UsesOutdoorTemperature(map) && vec.Standable(map),
                            out IntVec3 temp))
                    {
                        candidates.Add(temp);
                    }
                }
            }
        }

        if (candidates.Count > 0)
        {
            result = candidates.RandomElement();
            return true;
        }

        IntVec3 anchor = energyTower?.Spawned == true ? energyTower.Position : map.Center;
        if (CellFinder.TryFindRandomCellNear(
                anchor, map, 22,
                vec => vec.InBounds(map) && !vec.UsesOutdoorTemperature(map) && vec.Standable(map),
                out result))
        {
            return true;
        }

        return CellFinder.TryFindRandomCellNear(
            anchor, map, 16,
            vec => vec.InBounds(map) && vec.Standable(map),
            out result);
    }

    private float CalculateKingdomReinforcementPoints()
    {
        Map home = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        float localPoints = StorytellerUtility.DefaultThreatPointsNow(map);
        float homePoints = home != null ? StorytellerUtility.DefaultThreatPointsNow(home) * 0.75f : localPoints;
        float combined = Mathf.Max(localPoints, homePoints);

        // Route-tuned placeholder points satisfying Spec § 5.1 force inequalities:
        return routeMode switch
        {
            Project144RouteMode.KingdomAmbush => Mathf.Clamp(combined * 0.85f, 1100f, 2000f),
            Project144RouteMode.RebelAssault => Mathf.Clamp(Mathf.Max(combined, 2800f) * kingdomAmbushPointsMultiplier, 1700f, 4200f),
            Project144RouteMode.BetrayKingdom => Mathf.Clamp(Mathf.Max(combined * 1.25f, 2800f), 2800f, 4500f),
            Project144RouteMode.BetrayRebels => Mathf.Clamp(combined * 0.85f, 1200f, 2200f),
            _ => Mathf.Clamp(combined, 1400f, 3500f)
        };
    }

    internal void SpawnKingdomReinforcementsFromTunnel(IntVec3 tunnelCell, float points)
    {
        tunnelSpawnerActive = false;
        kingdomReinforcementsSpawned = true;

        Faction fac = Kingdom;
        if (fac == null)
            return;

        float minPoints = fac.def?.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) ?? 400f;
        var groupParms = new PawnGroupMakerParms
        {
            groupKind = PawnGroupKindDefOf.Combat,
            tile = map.Tile,
            faction = fac,
            points = Mathf.Max(points, minPoints),
            raidStrategy = RaidStrategyDefOf.ImmediateAttack,
            inhabitants = false
        };

        var generated = new List<Pawn>(PawnGroupMakerUtility.GeneratePawns(groupParms, warnOnZeroResults: false));
        if (generated.Count == 0)
        {
            PawnKindDef soldier = LastAutumnDefs.RatkinSoldier ?? LastAutumnDefs.RatkinColonist;
            for (int i = 0; i < 8; i++)
            {
                generated.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                    soldier, fac, tile: map.Tile, mustBeCapableOfViolence: true, allowDowned: false,
                    forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult)));
            }
        }

        kingdomReinforcementPawns.Clear();
        for (int i = 0; i < generated.Count; i++)
        {
            Pawn pawn = generated[i];
            if (pawn == null)
                continue;

            IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(tunnelCell, map, 3);
            if (!spawnCell.InBounds(map) || !spawnCell.Standable(map))
                spawnCell = tunnelCell;

            GenSpawn.Spawn(pawn, spawnCell, map, Rot4.Random);
            SoundDefOf.CryptosleepCasket_Eject.PlayOneShot(new TargetInfo(tunnelCell, map));
            kingdomReinforcementPawns.Add(pawn);
        }

        if (kingdomReinforcementPawns.Count > 0)
        {
            var lordJob = new LordJob_Project144KingdomReinforcements(fac);
            LordMaker.MakeNewLord(fac, lordJob, map, kingdomReinforcementPawns);
        }

        if (routeMode == Project144RouteMode.BetrayKingdom && !secondRebelWaveSpawned && secondRebelWaveTick < 0)
            secondRebelWaveTick = Find.TickManager.TicksGame + C1SecondWaveDelayTicks;

        RefreshAllAttackTargets();
    }

    internal bool IsEnemyNeutralized(Pawn pawn) =>
        pawn == null ||
        pawn.Destroyed ||
        pawn.Dead ||
        pawn.Downed ||
        pawn.IsPrisoner ||
        !pawn.Spawned ||
        pawn.Map != map;

    private float GetDefenderCasualtyFraction()
    {
        if (defenders.Count == 0)
            return 1f;

        int neutralized = 0;
        for (int i = 0; i < defenders.Count; i++)
        {
            if (IsEnemyNeutralized(defenders[i]))
                neutralized++;
        }
        return neutralized / (float)defenders.Count;
    }

    private float GetRebelCasualtyFraction(int denominator)
    {
        if (denominator <= 0)
            return 1f;

        int neutralized = 0;
        int limit = Math.Min(rebelPawns.Count, denominator);
        for (int i = 0; i < limit; i++)
        {
            if (IsEnemyNeutralized(rebelPawns[i]))
                neutralized++;
        }
        neutralized += Math.Max(0, denominator - limit);
        return neutralized / (float)denominator;
    }

    private bool AreAllOriginalDefendersNeutralized()
    {
        for (int i = 0; i < defenders.Count; i++)
        {
            if (!IsEnemyNeutralized(defenders[i]))
                return false;
        }
        return true;
    }

    private bool AreAllKingdomReinforcementsNeutralized()
    {
        if (!kingdomReinforcementsTriggered)
            return true;

        if (tunnelSpawnerActive || !kingdomReinforcementsSpawned)
            return false;

        for (int i = 0; i < kingdomReinforcementPawns.Count; i++)
        {
            if (!IsEnemyNeutralized(kingdomReinforcementPawns[i]))
                return false;
        }
        return true;
    }

    private bool AreAllRebelsNeutralized()
    {
        if (rebelPawns.Count == 0)
            return true;

        for (int i = 0; i < rebelPawns.Count; i++)
        {
            if (!IsEnemyNeutralized(rebelPawns[i]))
                return false;
        }
        return true;
    }

    private bool AreAllRebelsIncapacitated()
    {
        if (rebelPawns.Count == 0)
            return true;

        for (int i = 0; i < rebelPawns.Count; i++)
        {
            Pawn p = rebelPawns[i];
            if (p != null && !p.Destroyed && !p.Dead && !p.Downed && !p.IsPrisoner && p.Spawned && p.Map == map)
                return false;
        }
        return true;
    }

    private bool AnyPlayerColonistIncomingOrCarried()
    {
        if (TransporterUtility.IncomingTransporterPreventingMapRemoval(map))
            return true;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns != null)
        {
            for (int i = 0; i < allPawns.Count; i++)
            {
                if (allPawns[i]?.carryTracker?.CarriedThing is Pawn carried && carried.IsFreeColonist)
                    return true;
            }
        }
        return false;
    }

    private GlobalTargetInfo? ResolvePrimaryLookTarget() =>
        energyTower?.Spawned == true
            ? (GlobalTargetInfo?)new GlobalTargetInfo(energyTower)
            : (map.Parent != null ? (GlobalTargetInfo?)new GlobalTargetInfo(map.Parent) : null);

    internal void NotifyAllPlayerColonistsLeftMap()
    {
        if (!IsProject144Map || !entryBriefingShown || outcomeSettled)
            return;

        outcomeSettled = true;
        Project144WorldOutcome worldOutcome = routeMode == Project144RouteMode.KingdomAmbush
            ? Project144WorldOutcome.RebelsWon
            : Project144WorldOutcome.KingdomWon;
        string textKey = routeMode is Project144RouteMode.KingdomAmbush or Project144RouteMode.BetrayRebels
            ? "LastAutumn_Project144FailAbandonedKingdomText"
            : "LastAutumn_Project144FailAbandonedText";

        GetQuestPart()?.NotifyCombatFailure(
            Project144ResolutionKind.FailedAbandoned,
            worldOutcome,
            "LastAutumn_Project144FailAbandonedLabel",
            textKey,
            map.Parent != null ? (GlobalTargetInfo?)new GlobalTargetInfo(map.Parent) : null,
            allowReform: false,
            violatedHoldFire: playerViolatedHoldFire);
    }

    internal Pawn FindNearestHostileForDefender(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns == null)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn candidate = allPawns[i];
            if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                candidate.IsPrisoner || !candidate.Spawned)
            {
                continue;
            }

            bool hostile = searcher.HostileTo(candidate) ||
                           (AreDefendersHostileToPlayer && candidate.Faction == Faction.OfPlayer);
            if (!hostile)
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

    internal Pawn FindNearestTargetForRebel(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;

        CheckList(defenders);
        CheckList(kingdomReinforcementPawns);

        // Also engage hostile player pawns in range (e.g., Route A when rebels are hostile to player, or C2 after signal/provocation).
        List<Pawn> playerPawns = map.mapPawns?.SpawnedPawnsInFaction(Faction.OfPlayer);
        if (playerPawns != null)
        {
            for (int i = 0; i < playerPawns.Count; i++)
            {
                Pawn candidate = playerPawns[i];
                if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                    candidate.IsPrisoner || !candidate.Spawned || !searcher.HostileTo(candidate))
                {
                    continue;
                }

                float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = candidate;
                }
            }
        }

        if (best != null)
            return best;

        // Fallback: any other standing hostile pawn on map.
        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns != null)
        {
            for (int i = 0; i < allPawns.Count; i++)
            {
                Pawn candidate = allPawns[i];
                if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                    candidate.IsPrisoner || !candidate.Spawned || !searcher.HostileTo(candidate))
                {
                    continue;
                }

                float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = candidate;
                }
            }
        }

        return best;

        void CheckList(List<Pawn> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Pawn candidate = list[i];
                if (IsEnemyNeutralized(candidate))
                    continue;

                float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = candidate;
                }
            }
        }
    }

    internal Pawn FindNearestTargetForReinforcement(Pawn searcher)
    {
        if (searcher == null || !searcher.Spawned)
            return null;

        IReadOnlyList<Pawn> allPawns = map.mapPawns?.AllPawnsSpawned;
        if (allPawns == null)
            return null;

        Pawn best = null;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn candidate = allPawns[i];
            if (candidate == null || candidate == searcher || candidate.Dead || candidate.Downed ||
                candidate.IsPrisoner || !candidate.Spawned)
            {
                continue;
            }

            // CRITICAL: Only target player pawns when actually hostile to player (allies in A/C2, hostile in B/C1)!
            bool target = candidate.Faction == RebelsFaction || searcher.HostileTo(candidate);
            if (!target)
                continue;

            float d = (candidate.Position - searcher.Position).LengthHorizontalSquared;
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = candidate;
            }
        }

        return best;
    }

    internal string GetStatusInspectString()
    {
        if (!IsProject144Map || !entryBriefingShown)
            return null;

        if (victoryAchieved)
            return "LastAutumn_Project144StatusVictory".Translate();

        if (outcomeSettled)
            return "LastAutumn_Project144StatusFailed".Translate();

        if (routeMode == Project144RouteMode.RebelAssault)
        {
            if (IsKingdomReinforcementWarningActive)
            {
                return "LastAutumn_Project144StatusReinforcementCountdown".Translate(
                    KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
            }

            if (!rebelAssaultSpawned)
            {
                return "LastAutumn_Project144StatusAssaultCountdown".Translate(
                    RebelAssaultTicksRemaining.ToStringTicksToPeriod(),
                    CountFunctionalRadios());
            }

            return "LastAutumn_Project144StatusAssaultActive".Translate();
        }

        if (!rebelAssaultSpawned)
        {
            return "LastAutumn_Project144StatusPrepCountdown".Translate(
                RebelAssaultTicksRemaining.ToStringTicksToPeriod());
        }

        if (!signalTriggered)
        {
            return routeMode == Project144RouteMode.BetrayRebels
                ? "LastAutumn_Project144StatusAwaitingSignalC2".Translate()
                : "LastAutumn_Project144StatusHoldFireAwaitingSignal".Translate();
        }

        if (routeMode == Project144RouteMode.BetrayKingdom)
        {
            return secondRebelWaveSpawned
                ? "LastAutumn_Project144StatusC1CounterAttack".Translate()
                : "LastAutumn_Project144StatusC1AmbushIncoming".Translate();
        }

        return "LastAutumn_Project144StatusCombatActive".Translate();
    }

    private QuestPart_Project144Raid GetQuestPart() =>
        (map?.Parent as Site_Project144)?.FindQuestPart();

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isProject144Map, "isProject144Map", false);
        Scribe_Values.Look(ref mapClosing, "mapClosing", false);
        Scribe_Values.Look(ref routeMode, "routeMode", Project144RouteMode.RebelAssault);
        Scribe_Values.Look(ref entryVariant, "entryVariant", Project144EntryVariant.EntryB);
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref rebelsFaction, "rebelsFaction");
        Scribe_References.Look(ref energyTower, "energyTower");
        Scribe_Collections.Look(ref outpostRadios, "outpostRadios", LookMode.Reference);
        Scribe_Collections.Look(ref defenders, "defenders", LookMode.Reference);
        Scribe_References.Look(ref switchCarrier, "switchCarrier");
        Scribe_References.Look(ref deadMansSwitch, "deadMansSwitch");
        Scribe_Collections.Look(ref patrolPoints, "patrolPoints", LookMode.Value);
        Scribe_Values.Look(ref entryBriefingShown, "entryBriefingShown", false);
        Scribe_Values.Look(ref entryTick, "entryTick", -1);
        Scribe_Values.Look(ref rebelAssaultTick, "rebelAssaultTick", -1);
        Scribe_Values.Look(ref rebelAssaultStartTick, "rebelAssaultStartTick", -1);
        Scribe_Values.Look(ref defendersHostileToPlayer, "defendersHostileToPlayer", false);
        Scribe_Values.Look(ref lastIllegalActionWarnTick, "lastIllegalActionWarnTick", -1000);
        Scribe_Values.Look(ref lastHoldFirePenaltyTick, "lastHoldFirePenaltyTick", -1000);
        Scribe_Values.Look(ref lastSabotagePenaltyTick, "lastSabotagePenaltyTick", -1000);
        Scribe_Values.Look(ref deadMansSwitchTriggered, "deadMansSwitchTriggered", false);
        Scribe_Values.Look(ref towerDestroyed, "towerDestroyed", false);
        Scribe_Values.Look(ref rebelAssaultSpawned, "rebelAssaultSpawned", false);
        Scribe_Collections.Look(ref rebelPawns, "rebelPawns", LookMode.Reference);
        Scribe_Values.Look(ref c1Wave1InitialCount, "c1Wave1InitialCount", 0);
        Scribe_Values.Look(ref secondRebelWaveTick, "secondRebelWaveTick", -1);
        Scribe_Values.Look(ref secondRebelWaveSpawned, "secondRebelWaveSpawned", false);
        Scribe_Values.Look(ref signalTriggered, "signalTriggered", false);
        Scribe_Values.Look(ref playerViolatedHoldFire, "playerViolatedHoldFire", false);
        Scribe_Values.Look(ref c1PrematureBetrayal, "c1PrematureBetrayal", false);
        Scribe_Values.Look(ref kingdomReinforcementsTriggered, "kingdomReinforcementsTriggered", false);
        Scribe_Values.Look(ref kingdomReinforcementsTick, "kingdomReinforcementsTick", -1);
        Scribe_Values.Look(ref kingdomAmbushPointsMultiplier, "kingdomAmbushPointsMultiplier", 1f);
        Scribe_Values.Look(ref tunnelSpawnerActive, "tunnelSpawnerActive", false);
        Scribe_Values.Look(ref kingdomReinforcementsSpawned, "kingdomReinforcementsSpawned", false);
        Scribe_Collections.Look(ref kingdomReinforcementPawns, "kingdomReinforcementPawns", LookMode.Reference);
        Scribe_Values.Look(ref outcomeSettled, "outcomeSettled", false);
        Scribe_Values.Look(ref victoryAchieved, "victoryAchieved", false);
        Scribe_Values.Look(ref allowCaravanReform, "allowCaravanReform", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            outpostRadios ??= new List<Building_OutpostKingdomRadio>();
            outpostRadios.RemoveAll(r => r == null);
            defenders ??= new List<Pawn>();
            defenders.RemoveAll(p => p == null);
            patrolPoints ??= new List<IntVec3>();
            rebelPawns ??= new List<Pawn>();
            rebelPawns.RemoveAll(p => p == null);
            kingdomReinforcementPawns ??= new List<Pawn>();
            kingdomReinforcementPawns.RemoveAll(p => p == null);
        }
    }
}

public sealed class LordJob_Project144Defenders : LordJob, ISearchVisionProvider
{
    internal const string CombatMemo = "LastAutumn_Project144DefenderCombat";

    private Faction faction;

    public LordJob_Project144Defenders()
    {
    }

    public LordJob_Project144Defenders(Faction faction)
    {
        this.faction = faction;
    }

    // Defenders fight to the last pawn and never flee.
    public override bool AddFleeToil => false;

    internal MapComponent_Project144Raid RaidComp => Map?.GetComponent<MapComponent_Project144Raid>();

    internal void TransitionToCombat() => lord?.ReceiveMemo(CombatMemo);

    void ISearchVisionProvider.CollectActiveSightSources(Map map, List<SearchSightSource> results)
    {
        if (lord?.CurLordToil is not LordToil_Project144DefenderPatrol)
            return;

        MapComponent_Project144Raid comp = RaidComp;
        if (comp == null || !comp.ShouldUseStealthSightDetection)
            return;

        IReadOnlyList<Pawn> guards = comp.Defenders;
        if (guards == null)
            return;

        for (int i = 0; i < guards.Count; i++)
        {
            Pawn guard = guards[i];
            if (SearchVisionOverlayUtility.CanPawnSee(guard, map))
                results.Add(new SearchSightSource(guard, MapComponent_Project144Raid.SpotRadius));
        }
    }

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var patrolToil = new LordToil_Project144DefenderPatrol();
        graph.StartingToil = patrolToil;

        var combatToil = new LordToil_Project144DefenderCombat();
        graph.AddToil(combatToil);

        var toCombat = new Transition(patrolToil, combatToil);
        toCombat.AddTrigger(new Trigger_Memo(CombatMemo));
        toCombat.AddTrigger(new Trigger_BecamePlayerEnemy());
        toCombat.AddPostAction(new TransitionAction_WakeAll());
        toCombat.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toCombat);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
    }
}

public sealed class LordToil_Project144DefenderPatrol : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144DefenderPatrol ?? DutyDefOf.WanderClose;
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

        MapComponent_Project144Raid comp = Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return;

        if (comp.AreDefendersHostileToPlayer || comp.RebelAssaultSpawned)
        {
            comp.TransitionDefendersToCombat();
            return;
        }

        comp.CheckSightDetections();
    }
}

public sealed class LordToil_Project144DefenderCombat : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void Init()
    {
        base.Init();
        Map?.GetComponent<MapComponent_Project144Raid>()?.RefreshAllAttackTargets();
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144DefenderCombat ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }

        Map?.GetComponent<MapComponent_Project144Raid>()?.RefreshAllAttackTargets();
    }
}

public sealed class LordJob_Project144Rebels : LordJob
{
    internal const string HoldMemo = "LastAutumn_Project144RebelHold";

    private Faction faction;
    private IntVec3 holdSpot;

    public LordJob_Project144Rebels()
    {
    }

    public LordJob_Project144Rebels(Faction faction, IntVec3 holdSpot)
    {
        this.faction = faction;
        this.holdSpot = holdSpot;
    }

    public override bool AddFleeToil => false;

    internal void TransitionToHold() => lord?.ReceiveMemo(HoldMemo);

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var assaultToil = new LordToil_Project144RebelAssault(holdSpot);
        graph.StartingToil = assaultToil;

        var holdToil = new LordToil_Project144RebelHold(holdSpot);
        graph.AddToil(holdToil);

        var toHold = new Transition(assaultToil, holdToil);
        toHold.AddTrigger(new Trigger_Memo(HoldMemo));
        toHold.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(toHold);

        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_Values.Look(ref holdSpot, "holdSpot");
    }
}

public sealed class LordToil_Project144RebelAssault : LordToil
{
    private readonly IntVec3 targetSpot;

    public LordToil_Project144RebelAssault(IntVec3 targetSpot)
    {
        this.targetSpot = targetSpot;
    }

    public override bool AllowSatisfyLongNeeds => false;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144RebelAssault ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef, targetSpot);
        }
    }
}

public sealed class LordToil_Project144RebelHold : LordToil
{
    private readonly IntVec3 holdSpot;

    public LordToil_Project144RebelHold(IntVec3 holdSpot)
    {
        this.holdSpot = holdSpot;
    }

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144RebelHold ?? DutyDefOf.Defend;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef, holdSpot, 14f);
        }
    }
}

public sealed class LordJob_Project144KingdomReinforcements : LordJob
{
    private Faction faction;

    public LordJob_Project144KingdomReinforcements()
    {
    }

    public LordJob_Project144KingdomReinforcements(Faction faction)
    {
        this.faction = faction;
    }

    public override bool AddFleeToil => false;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        graph.StartingToil = new LordToil_Project144KingdomReinforcements();
        return graph;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
    }
}

public sealed class LordToil_Project144KingdomReinforcements : LordToil
{
    public override bool AllowSatisfyLongNeeds => false;
    public override bool ForceHighStoryDanger => true;

    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_Project144KingdomReinforcement ?? DutyDefOf.AssaultColony;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }
}

public sealed class JobGiver_Project144DefenderPatrol : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        Map map = pawn?.Map;
        MapComponent_Project144Raid comp = map?.GetComponent<MapComponent_Project144Raid>();
        if (map == null || comp == null)
            return null;

        IReadOnlyList<IntVec3> points = comp.PatrolPoints;
        if (points != null && points.Count > 0)
        {
            for (int i = 0; i < 8; i++)
            {
                IntVec3 candidate = points[Rand.Range(0, points.Count)];
                if (candidate.InBounds(map) && candidate.Standable(map) &&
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

public sealed class JobGiver_Project144DefenderEngageHostiles : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn hostile = comp.FindNearestHostileForDefender(pawn);
        if (hostile == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, hostile);
    }
}

public sealed class JobGiver_Project144DefenderHuntTargets : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestHostileForDefender(pawn);
        return Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

public sealed class JobGiver_Project144RebelHuntEnemies : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestTargetForRebel(pawn);
        if (target == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, target)
            ?? Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

public sealed class JobGiver_Project144ReinforcementHunt : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null)
            return null;

        Pawn target = comp.FindNearestTargetForReinforcement(pawn);
        if (target == null)
            return null;

        return Project144CombatUtility.MakeEngageJob(pawn, target)
            ?? Project144CombatUtility.MakeChaseJob(pawn, target);
    }
}

internal static class Project144CombatUtility
{
    internal static Job MakeEngageJob(Pawn pawn, Pawn hostile)
    {
        if (pawn == null || hostile == null || !hostile.Spawned)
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

    internal static Job MakeChaseJob(Pawn pawn, Pawn target)
    {
        if (pawn == null || target == null || !target.Spawned)
            return null;

        if (!pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly, canBashDoors: true))
            return null;

        Job job = JobMaker.MakeJob(JobDefOf.Goto, target);
        job.locomotionUrgency = LocomotionUrgency.Jog;
        job.expiryInterval = 180;
        job.checkOverrideOnExpire = true;
        job.canBashDoors = true;
        return job;
    }
}

public sealed class Alert_Project144KingdomReinforcements : Alert_Critical
{
    public Alert_Project144KingdomReinforcements()
    {
        defaultPriority = AlertPriority.Critical;
    }

    private MapComponent_Project144Raid FindActiveComp()
    {
        List<Map> maps = Find.Maps;
        if (maps == null)
            return null;

        for (int i = 0; i < maps.Count; i++)
        {
            MapComponent_Project144Raid comp = maps[i]?.GetComponent<MapComponent_Project144Raid>();
            if (comp != null && comp.IsKingdomReinforcementWarningActive &&
                comp.RouteMode == Project144RouteMode.RebelAssault)
            {
                return comp;
            }
        }
        return null;
    }

    public override string GetLabel()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return string.Empty;

        return "LastAutumn_Project144ReinforcementAlertLabel".Translate(
            comp.KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
    }

    public override TaggedString GetExplanation()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return TaggedString.Empty;

        return "LastAutumn_Project144ReinforcementAlertDesc".Translate(
            comp.KingdomReinforcementTicksRemaining.ToStringTicksToPeriod());
    }

    public override AlertReport GetReport()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return false;

        List<GlobalTargetInfo> culprits = comp.GetActiveRadioTargets();
        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Active;
    }
}

public sealed class Alert_Project144AssaultCountdown : Alert
{
    public Alert_Project144AssaultCountdown()
    {
        defaultPriority = AlertPriority.Medium;
    }

    private MapComponent_Project144Raid FindActiveComp()
    {
        List<Map> maps = Find.Maps;
        if (maps == null)
            return null;

        for (int i = 0; i < maps.Count; i++)
        {
            MapComponent_Project144Raid comp = maps[i]?.GetComponent<MapComponent_Project144Raid>();
            if (comp != null && comp.IsProject144Map && comp.IsEntryBriefingShown &&
                !comp.RebelAssaultSpawned && !comp.OutcomeSettled)
            {
                return comp;
            }
        }
        return null;
    }

    public override string GetLabel()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return string.Empty;

        string key = comp.RouteMode == Project144RouteMode.RebelAssault
            ? "LastAutumn_Project144AssaultAlertLabel"
            : "LastAutumn_Project144PrepAlertLabel";
        return key.Translate(comp.RebelAssaultTicksRemaining.ToStringTicksToPeriod());
    }

    public override TaggedString GetExplanation()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return TaggedString.Empty;

        if (comp.RouteMode == Project144RouteMode.RebelAssault)
        {
            return "LastAutumn_Project144AssaultAlertDesc".Translate(
                comp.RebelAssaultTicksRemaining.ToStringTicksToPeriod(),
                comp.CountFunctionalRadios());
        }

        string descKey = comp.RouteMode switch
        {
            Project144RouteMode.KingdomAmbush => "LastAutumn_Project144PrepAlertDescA",
            Project144RouteMode.BetrayKingdom => "LastAutumn_Project144PrepAlertDescC1",
            Project144RouteMode.BetrayRebels => "LastAutumn_Project144PrepAlertDescC2",
            _ => "LastAutumn_Project144PrepAlertDescA"
        };
        return descKey.Translate(comp.RebelAssaultTicksRemaining.ToStringTicksToPeriod());
    }

    public override AlertReport GetReport()
    {
        MapComponent_Project144Raid comp = FindActiveComp();
        if (comp == null)
            return false;

        return comp.EnergyTower?.Spawned == true
            ? AlertReport.CulpritIs(comp.EnergyTower)
            : AlertReport.Active;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class Project144RaidPatches
{
    static Project144RaidPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(Project144RaidPatches)).Patch();
    }

    // Spec § 4.3: Explicit "Decline Operation" button on NotYetAccepted Rebel Project 144 quest in Quest Tab.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(MainTabWindow_Quests), "DoDescription")]
    private static void DrawProject144DeclineButton(Quest ___selected, Rect innerRect, ref float curY)
    {
        if (___selected == null || ___selected.State != QuestState.NotYetAccepted)
            return;

        if (!___selected.TryGetFirstPartOfType(out QuestPart_Project144Raid part) || !part.CanExplicitlyDecline)
            return;

        var buttonRect = new Rect(innerRect.x, curY, 260f, 36f);
        Color prevColor = GUI.color;
        GUI.color = new Color(1f, 0.72f, 0.72f);
        bool clicked = Widgets.ButtonText(buttonRect, "LastAutumn_Project144DeclineBtn".Translate());
        GUI.color = prevColor;

        if (clicked)
        {
            string confirmKey = part.EntryVariant == Project144EntryVariant.EntryC
                ? "LastAutumn_Project144DeclineConfirmEntryC"
                : "LastAutumn_Project144DeclineConfirmEntryB";

            Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                confirmKey.Translate(),
                () => part.ExecuteExplicitDecline(),
                destructive: true,
                title: "LastAutumn_Project144DeclineBtn".Translate()));
        }

        curY += buttonRect.height + 10f;
    }

    // Block caravan reformation on Project 144 until combat outcome is settled or expired.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanFormOrReformCaravanNow), MethodType.Getter)]
    private static void BlockCaravanReformProperty(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_Project144 site && !site.CanAllowCaravanReform)
            __result = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FormCaravanComp), nameof(FormCaravanComp.CanReformNow))]
    private static void BlockCaravanReformMethod(FormCaravanComp __instance, ref bool __result)
    {
        if (__result && __instance.parent is Site_Project144 site && !site.CanAllowCaravanReform)
            __result = false;
    }

    // Dynamic per-route goodwill & discipline handling for defenders, reinforcements, and rebels (Spec §§ 5.1, 6 EC-01/EC-02/EC-05).
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool HandleProject144MemberDamaged(Pawn member, DamageInfo dinfo)
    {
        MapComponent_Project144Raid comp = member?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map)
            return true;

        bool isPlayerAttack = dinfo.Instigator?.Faction == Faction.OfPlayer && dinfo.Def.ExternalViolenceFor(member);

        if (comp.IsOriginalDefender(member))
        {
            if (comp.ShouldSuppressDefenderGoodwillLoss)
            {
                // Route B stealth phase (Entry C -> B): local hostility without Kingdom goodwill penalty.
                if (isPlayerAttack)
                    comp.OnDefenderAttackedByPlayer(member, dinfo);
                return false;
            }

            if (isPlayerAttack)
            {
                if (comp.RouteMode == Project144RouteMode.BetrayKingdom && !comp.SecondRebelWaveSpawned)
                    comp.OnC1PrematureDefenderAttack(member, dinfo);
                else if (comp.RouteMode == Project144RouteMode.BetrayRebels)
                    comp.OnC2ForbiddenDefenderAttack(member, dinfo);
            }

            // A / C1 / C2 / hostile-B: allow vanilla goodwill penalty to apply normally.
            return true;
        }

        if (comp.IsRebelPawn(member))
        {
            if (isPlayerAttack && comp.IsHoldFireActive)
            {
                // EC-01: Absolute hold-fire on A & C1 before Kingdom signal.
                comp.OnPlayerViolatedHoldFire(member, dinfo);
            }

            // Always return true so vanilla Rebel goodwill penalties still apply (critical for C1/B and C2 early skirmish).
            return true;
        }

        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressDefenderDeathGoodwill(Pawn member, Map map)
    {
        Map resolvedMap = map ?? member?.MapHeld;
        MapComponent_Project144Raid comp = resolvedMap?.GetComponent<MapComponent_Project144Raid>();
        return comp == null || !comp.IsOriginalDefender(member) || !comp.ShouldSuppressDefenderGoodwillLoss;
    }

    // Route B stealth uses sight checks; A / C1 (pre-betrayal) / C2 (pre-signal) penalize Kingdom facility sabotage directly.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_BuildingTookDamage))]
    private static bool HandleBuildingDamaged(Building building, DamageInfo dinfo)
    {
        MapComponent_Project144Raid comp = building?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map)
            return true;

        bool isPlayerAttack = dinfo.Instigator?.Faction == Faction.OfPlayer && dinfo.Def.ExternalViolenceFor(building);

        if (comp.ShouldSuppressDefenderGoodwillLoss)
        {
            if (isPlayerAttack && dinfo.Instigator is Pawn attacker)
                comp.OnBuildingAttackedByPlayer(attacker);
            return false;
        }

        if (isPlayerAttack && building.Faction == comp.Kingdom && comp.ShouldPenalizeFacilitySabotage)
            comp.OnFacilitySabotagedByPlayer(dinfo.Instigator, building);

        return true;
    }

    // Allow drafted player colonists to target Project 144 defenders even while Kingdom is neutral/allied.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttackOnDefenders(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn &&
            pawn.Map?.GetComponent<MapComponent_Project144Raid>()?.IsOriginalDefender(pawn) == true)
        {
            __result = true;
        }
    }

    // Local combat hostility between Project 144 defenders and player pawns during Route B stealth phase.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    private static void LocalCombatHostility(Thing a, Thing b, ref bool __result)
    {
        if (__result || a == null || b == null || a.Destroyed || b.Destroyed)
            return;

        if (IsLocalCombatDefenderVsPlayer(a, b) || IsLocalCombatDefenderVsPlayer(b, a))
            __result = true;
    }

    private static bool IsLocalCombatDefenderVsPlayer(Thing maybeDefender, Thing maybePlayer)
    {
        if (maybeDefender is not Pawn defender || maybePlayer.Faction?.IsPlayer != true || defender.IsPrisoner)
            return false;

        MapComponent_Project144Raid comp = defender.Map?.GetComponent<MapComponent_Project144Raid>();
        return comp != null && comp.AreDefendersHostileToPlayer && comp.IsOriginalDefender(defender);
    }

    // Ensure AttackTargetsCache sees local-combat targets when Kingdom is still non-hostile.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    private static void IncludeLocalCombatTargets(IAttackTargetSearcher th, List<IAttackTarget> __result)
    {
        Thing searcher = th?.Thing;
        Map map = searcher?.Map;
        MapComponent_Project144Raid comp = map?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map || !comp.AreDefendersHostileToPlayer || comp.IsKingdomHostile)
            return;

        if (searcher is Pawn defender && comp.IsOriginalDefender(defender))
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
            IReadOnlyList<Pawn> guards = comp.Defenders;
            for (int i = 0; i < guards.Count; i++)
            {
                Pawn guardTarget = guards[i];
                if (guardTarget != null && guardTarget.Spawned && !guardTarget.Dead &&
                    !guardTarget.IsPrisoner && !__result.Contains(guardTarget))
                {
                    __result.Add(guardTarget);
                }
            }
        }
    }

    private static readonly AccessTools.FieldRef<MentalStateHandler, Pawn> MentalStateHandlerPawn =
        AccessTools.FieldRefAccess<MentalStateHandler, Pawn>("pawn");

    // Defenders, rebels, and Kingdom reinforcements on Project 144 never panic-flee.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState))]
    private static bool PreventPanicFlee(MentalStateHandler __instance, MentalStateDef stateDef, ref bool __result)
    {
        if (stateDef != MentalStateDefOf.PanicFlee)
            return true;

        Pawn pawn = MentalStateHandlerPawn(__instance);
        MapComponent_Project144Raid comp = pawn?.Map?.GetComponent<MapComponent_Project144Raid>();
        if (comp != null && comp.IsNoFleeProject144Pawn(pawn))
        {
            __result = false;
            return false;
        }

        return true;
    }

    // Immediate detonation if the Dead Man's Switch carrier dies on the map (Route B only).
    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void CheckDeadMansSwitchCarrierKilled(Pawn __instance)
    {
        Map resolvedMap = __instance?.MapHeld;
        MapComponent_Project144Raid comp = resolvedMap?.GetComponent<MapComponent_Project144Raid>();
        if (comp == null || !comp.IsProject144Map)
            return;

        if (__instance.Dead && comp.IsOriginalDefender(__instance))
            comp.CheckDeadMansSwitchIntegrity();
    }

    // Mark Project 144 map as closing before teardown destroys things so the Dead Man's Switch doesn't false-fire.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapDeiniter), nameof(MapDeiniter.Deinit))]
    private static void MarkMapClosingBeforeDeinit(Map map)
    {
        map?.GetComponent<MapComponent_Project144Raid>()?.MarkMapClosing();
    }
}
