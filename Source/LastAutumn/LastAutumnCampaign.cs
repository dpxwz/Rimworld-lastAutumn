using System;
using System.Collections.Generic;
using CutsceneFramework;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace LastAutumn;

internal enum RebelQuestOfferKind
{
    None = 0,
    GhostParcel = 1,
    BlindSpotRelay = 2,
    SwitchThePrince = 3,
    Project144Raid = 4
}

public sealed class LastAutumnCampaign : GameComponent
{
    private const int WeatherDetectionDelayTicks = 7 * GenDate.TicksPerDay;
    private const int DeserterQuestDelayTicks = 3 * GenDate.TicksPerDay;
    private const int WinterTaxDelayTicks = 7 * GenDate.TicksPerDay;
    private const int SnowpiercerDelayTicks = 7 * GenDate.TicksPerDay;
    // Placeholder delay for the guaranteed Chapter 5 whiteout incident.
    private const int Chapter5WhiteoutDelayTicks = 14 * GenDate.TicksPerDay;
    private const int RebelContactDelayTicks = 3 * GenDate.TicksPerDay;
    private const int RebelDeliveryDelayTicks = GenDate.TicksPerDay;
    private const int GrayAccompliceDelayTicks = GenDate.TicksPerDay;
    private const int WhoIsTheMoleRollIntervalTicks = GenDate.TicksPerDay;
    private const float WhoIsTheMoleDailyChance = 0.15f;
    private const float TimeBoundCommsTriggerChance = 0.25f;
    private const float ConcealmentBelowHalfThreshold = 0.4999f;

    private Building_EnergyTower tower;
    private ChapterDef currentChapter;
    private List<IncidentDef> fixedIncidentPool = new List<IncidentDef>();
    private List<IncidentDef> randomIncidentPool = new List<IncidentDef>();
    private List<IncidentDef> timedIncidentPool = new List<IncidentDef>();
    private List<ChapterDef> pendingCutscenes = new List<ChapterDef>();
    private HashSet<int> debugTriggeredQuestIds = new HashSet<int>();
    private int kingdomContribution;
    private int nextKingdomQuestTick;
    private List<QuestScriptDef> recentKingdomQuests = new List<QuestScriptDef>();
    private int nextFreeBasicRecruitTick;
    private int nextFreeKingdomCaravanTick;
    private KingdomRecruitOffer activeBasicOffer;
    private KingdomRecruitOffer activeAdvancedOffer;
    private List<PendingRecruitArrival> pendingRecruitArrivals = new List<PendingRecruitArrival>();
    private List<PendingBoilerSparesReturn> pendingBoilerSparesReturns = new List<PendingBoilerSparesReturn>();
    private bool mineralProspectingIssued;
    private bool mineralProspectingPending;
    private bool weatherDetectionIssued;
    private bool weatherDetectionPending;
    private bool weatherProbeUnlocked;
    private int deserterQuestTick = -1;
    private bool deserterQuestIssued;
    private int winterTaxTick = -1;
    private bool winterTaxIssued;
    private bool project141Issued;
    private bool project141Pending;
    private int snowpiercerTick = -1;
    private bool snowpiercerIssued;
    private int chapter5WhiteoutTick = -1;
    private bool chapter5WhiteoutTriggered;
    private List<PendingKingdomSpecialComms> pendingSpecialComms = new List<PendingKingdomSpecialComms>();
    private bool introHazelnutCommsScheduled;
    private bool introMetaHintsCommsScheduled;
    private bool royalHearingHintsCommsScheduled;
    private bool snowpiercerCompletedCommsScheduled;
    private bool concealmentBelowHalfCommsScheduled;
    private bool doubleAgentProbeCommsScheduled;
    private List<KingdomSpecialCommsKind> triggeredTimeBoundKingdomComms = new List<KingdomSpecialCommsKind>();
    private int rebelContactCommsTick = -1;
    private bool rebelContactCommsScheduled;
    private RebelContactChoice rebelContactChoice;
    private int rebelDeliveryTick = -1;
    private bool rebelDeliveryIssued;
    private List<PendingRebelSpecialComms> pendingRebelSpecialComms = new List<PendingRebelSpecialComms>();
    private bool introRebelRadioCommsScheduled;
    private List<RebelSpecialCommsKind> triggeredTimeBoundRebelComms = new List<RebelSpecialCommsKind>();
    private bool ghostParcelIssued;
    private bool ghostParcelCompleted;
    private GhostParcelOutcome ghostParcelOutcome;
    private int grayAccompliceTick = -1;
    private bool grayAccompliceIssued;
    private bool grayAccompliceResolved;
    private bool grayAccompliceSucceeded;
    private bool grayAccompliceSuccessCommsScheduled;
    private bool blindSpotRelayIssued;
    private bool blindSpotRelayResolved;
    private bool switchThePrinceIssued;
    private bool project144RaidIssued;
    private bool rebelPermanentlyHostileToPlayer;
    private bool whoIsTheMoleTriggered;
    private bool whoIsTheMoleRetired;
    private int whoIsTheMoleNextRollTick = -1;
    private bool royalHearingUnlocked;
    private bool royalHearingPending;
    private bool royalHearingAppliedForBlueprint;
    private bool royalHearingInteriorIssued;
    private bool royalHearingInspectorateIssued;
    private bool royalHearingEngineeringIssued;
    private bool royalHearingInteriorCompleted;
    private bool royalHearingInspectorateCompleted;
    private bool royalHearingEngineeringCompleted;
    private bool royalHearingFinalRewardGranted;
    private bool commissarSquadTier1Triggered;
    private bool commissarSquadTier2Triggered;

    public LastAutumnCampaign(Game game)
    {
    }

    public Building_EnergyTower Tower => tower;
    public ChapterDef CurrentChapter => currentChapter;
    public IReadOnlyList<IncidentDef> FixedIncidentPool => fixedIncidentPool;
    public IReadOnlyList<IncidentDef> RandomIncidentPool => randomIncidentPool;
    public IReadOnlyList<IncidentDef> TimedIncidentPool => timedIncidentPool;
    internal int KingdomContribution => kingdomContribution;
    internal int KingdomQuestCooldownRemaining => Math.Max(0, nextKingdomQuestTick - Find.TickManager.TicksGame);
    internal int FreeBasicRecruitCooldownRemaining => Math.Max(0, nextFreeBasicRecruitTick - Find.TickManager.TicksGame);
    internal bool IsBasicRecruitmentFree => FreeBasicRecruitCooldownRemaining == 0;
    internal int FreeKingdomCaravanCooldownRemaining => Math.Max(0, nextFreeKingdomCaravanTick - Find.TickManager.TicksGame);
    internal bool IsKingdomCaravanFree => FreeKingdomCaravanCooldownRemaining == 0;
    internal bool IsKingdomCaravanDisabledByChapter => currentChapter?.number > 3;
    internal KingdomRecruitOffer ActiveBasicOffer => activeBasicOffer;
    internal KingdomRecruitOffer ActiveAdvancedOffer => activeAdvancedOffer;
    internal List<PendingRecruitArrival> PendingRecruitArrivals => pendingRecruitArrivals;
    internal List<PendingBoilerSparesReturn> PendingBoilerSparesReturns => pendingBoilerSparesReturns;
    internal PendingKingdomSpecialComms ActiveSpecialComms =>
        pendingSpecialComms.Count > 0 ? pendingSpecialComms[0] : null;
    internal PendingRebelSpecialComms ActiveRebelSpecialComms =>
        pendingRebelSpecialComms.Count > 0 ? pendingRebelSpecialComms[0] : null;
    internal PendingRebelSpecialComms GetOrScheduleActiveRebelSpecialComms()
    {
        if (!introRebelRadioCommsScheduled)
        {
            introRebelRadioCommsScheduled = true;
            pendingRebelSpecialComms.Insert(0, new PendingRebelSpecialComms(RebelSpecialCommsKind.IntroRebelRadio));
        }

        if (pendingRebelSpecialComms.Count == 0)
            TryRollTimeBoundRebelSpecialComms();

        return ActiveRebelSpecialComms;
    }
    internal void EnqueueRebelSpecialComms(RebelSpecialCommsKind kind)
    {
        if (kind == RebelSpecialCommsKind.None)
            return;

        pendingRebelSpecialComms.Add(new PendingRebelSpecialComms(kind));
    }
    private void EnqueueRebelSpecialCommsUnique(RebelSpecialCommsKind kind)
    {
        if (kind == RebelSpecialCommsKind.None || pendingRebelSpecialComms.Exists(c => c != null && c.Kind == kind))
            return;

        pendingRebelSpecialComms.Add(new PendingRebelSpecialComms(kind));
    }
    internal void CompleteRebelSpecialComms(PendingRebelSpecialComms comms)
    {
        if (comms == null)
            return;

        bool removed = pendingRebelSpecialComms.Remove(comms);
        if (removed && comms.Kind == RebelSpecialCommsKind.WhoIsTheMoleAlert)
            WhoIsTheMoleUtility.NotifyAllActiveQuestsIntelDelivered();
    }
    internal void RemovePendingRebelSpecialComms(RebelSpecialCommsKind kind)
    {
        if (kind == RebelSpecialCommsKind.None)
            return;

        pendingRebelSpecialComms.RemoveAll(c => c == null || c.Kind == kind);
    }
    internal bool GhostParcelIssued => ghostParcelIssued;
    internal bool GhostParcelCompleted => ghostParcelCompleted;
    internal GhostParcelOutcome GhostParcelResult => ghostParcelOutcome;
    internal bool GrayAccompliceIssued => grayAccompliceIssued;
    internal bool GrayAccompliceResolved => grayAccompliceResolved;
    internal bool BlindSpotRelayIssued => blindSpotRelayIssued;
    internal bool BlindSpotRelayResolved => blindSpotRelayResolved;
    internal bool SwitchThePrinceIssued => switchThePrinceIssued;
    internal bool Project144RaidIssued => project144RaidIssued;
    internal bool RebelPermanentlyHostileToPlayer => rebelPermanentlyHostileToPlayer;

    // All rebel quests unlock strictly in linear order plus each quest's extra conditions.
    internal RebelQuestOfferKind GetNextOfferableRebelQuest()
    {
        if (RebelsAreHostile)
            return RebelQuestOfferKind.None;

        if (!ghostParcelIssued)
        {
            return LastAutumnDefs.LastAutumn_GhostParcel != null
                ? RebelQuestOfferKind.GhostParcel
                : RebelQuestOfferKind.None;
        }

        if (!ghostParcelCompleted)
            return RebelQuestOfferKind.None;

        if (!grayAccompliceResolved)
        {
            if (grayAccompliceIssued && !HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_GrayAccomplice))
            {
                grayAccompliceResolved = true;
                EnsureWhoIsTheMoleScheduled();
            }
            else
            {
                return RebelQuestOfferKind.None;
            }
        }

        if (!blindSpotRelayIssued)
        {
            return LastAutumnDefs.LastAutumn_BlindSpotRelay != null
                ? RebelQuestOfferKind.BlindSpotRelay
                : RebelQuestOfferKind.None;
        }

        if (!blindSpotRelayResolved)
        {
            if (!HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_BlindSpotRelay))
                blindSpotRelayResolved = true;
            else
                return RebelQuestOfferKind.None;
        }

        if (!switchThePrinceIssued && !IsProject141RecoveryCompleted())
        {
            return currentChapter?.number >= 3 && LastAutumnDefs.LastAutumn_SwitchThePrince != null
                ? RebelQuestOfferKind.SwitchThePrince
                : RebelQuestOfferKind.None;
        }

        if (switchThePrinceIssued && HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_SwitchThePrince))
            return RebelQuestOfferKind.None;

        if (!project144RaidIssued)
        {
            return currentChapter?.number == 4 && LastAutumnDefs.LastAutumn_Project144Raid != null
                ? RebelQuestOfferKind.Project144Raid
                : RebelQuestOfferKind.None;
        }

        return RebelQuestOfferKind.None;
    }

    internal bool IsProject141RecoveryCompleted()
    {
        QuestScriptDef project141Def = LastAutumnDefs.LastAutumn_Project141Recovery;
        if (project141Def == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == project141Def && quest.State == QuestState.EndedSuccess)
                return true;
        }

        return false;
    }

    internal bool IsBlindSpotRelaySucceeded()
    {
        QuestScriptDef blindSpotDef = LastAutumnDefs.LastAutumn_BlindSpotRelay;
        if (blindSpotDef == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == blindSpotDef && quest.State == QuestState.EndedSuccess)
                return true;
        }

        return false;
    }

    private bool HasActiveNonDebugQuest(QuestScriptDef questDef)
    {
        if (questDef == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == questDef && !IsDebugTriggeredQuest(quest) &&
                (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted))
            {
                return true;
            }
        }

        return false;
    }

    internal bool CanOfferGhostParcelQuest() =>
        GetNextOfferableRebelQuest() == RebelQuestOfferKind.GhostParcel;

    internal bool CanOfferBlindSpotRelayQuest() =>
        GetNextOfferableRebelQuest() == RebelQuestOfferKind.BlindSpotRelay;

    internal bool CanOfferSwitchThePrinceQuest() =>
        GetNextOfferableRebelQuest() == RebelQuestOfferKind.SwitchThePrince;

    internal bool CanOfferProject144RaidQuest() =>
        GetNextOfferableRebelQuest() == RebelQuestOfferKind.Project144Raid;

    internal Quest TryStartGhostParcelQuest(Map preferredMap = null)
    {
        if (!CanOfferGhostParcelQuest())
            return null;

        Quest quest = TryStartRebelQuest(LastAutumnDefs.LastAutumn_GhostParcel, preferredMap);
        if (quest != null)
            ghostParcelIssued = true;
        return quest;
    }

    internal void NotifyGhostParcelCompleted(Quest quest, GhostParcelOutcome outcome)
    {
        ghostParcelOutcome = outcome;
        if (!IsDebugTriggeredQuest(quest) || ghostParcelIssued)
        {
            ghostParcelIssued = true;
            ghostParcelCompleted = true;
            if (!grayAccompliceIssued && !grayAccompliceResolved && grayAccompliceTick < 0)
                grayAccompliceTick = Find.TickManager.TicksGame + GrayAccompliceDelayTicks;
        }

        RebelSpecialCommsKind commsKind = outcome switch
        {
            GhostParcelOutcome.Intact => RebelSpecialCommsKind.GhostParcelIntact,
            GhostParcelOutcome.Opened => RebelSpecialCommsKind.GhostParcelOpened,
            _ => RebelSpecialCommsKind.GhostParcelIncomplete
        };
        EnqueueRebelSpecialComms(commsKind);
    }

    internal void NotifyGrayAccompliceResolved(Quest quest, bool succeeded = false)
    {
        if (!IsDebugTriggeredQuest(quest) || grayAccompliceIssued)
        {
            grayAccompliceIssued = true;
            grayAccompliceResolved = true;
            EnsureWhoIsTheMoleScheduled();
        }

        if (succeeded)
        {
            grayAccompliceSucceeded = true;
            if (!grayAccompliceSuccessCommsScheduled && !RebelsAreHostile)
            {
                grayAccompliceSuccessCommsScheduled = true;
                EnqueueRebelSpecialCommsUnique(RebelSpecialCommsKind.GrayAccompliceSucceeded);
            }
        }
    }

    internal void NotifyWhoIsTheMoleOutcome(bool moleStopped)
    {
        if (RebelsAreHostile)
            return;

        EnqueueRebelSpecialCommsUnique(moleStopped
            ? RebelSpecialCommsKind.WhoIsTheMoleSuccess
            : RebelSpecialCommsKind.WhoIsTheMoleFailed);
    }

    internal void NotifySnowpiercerCompleted(Quest quest, SnowpiercerVariant variant)
    {
        if (variant != SnowpiercerVariant.KingdomRescue)
            return;

        if (!snowpiercerCompletedCommsScheduled)
        {
            snowpiercerCompletedCommsScheduled = true;
            EnqueueSpecialCommsUnique(KingdomSpecialCommsKind.SnowpiercerCompleted);
        }
    }

    internal void NotifyConcealmentDroppedBelowHalf()
    {
        if (concealmentBelowHalfCommsScheduled)
            return;

        concealmentBelowHalfCommsScheduled = true;
        EnqueueSpecialCommsUnique(KingdomSpecialCommsKind.ConcealmentBelowHalf);
    }

    private bool HasReachedGrayAccompliceCompleted() =>
        grayAccompliceResolved || grayAccompliceSucceeded ||
        blindSpotRelayIssued || switchThePrinceIssued || project144RaidIssued;

    private bool HasProject144RaidEnded()
    {
        QuestScriptDef project144Def = LastAutumnDefs.LastAutumn_Project144Raid;
        if (project144Def == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == project144Def &&
                quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
            {
                return true;
            }
        }

        return false;
    }

    private void EnsureWhoIsTheMoleScheduled()
    {
        if (whoIsTheMoleTriggered || whoIsTheMoleRetired || !grayAccompliceResolved)
            return;

        if (currentChapter?.number >= 4)
        {
            whoIsTheMoleRetired = true;
            whoIsTheMoleNextRollTick = -1;
            return;
        }

        if (whoIsTheMoleNextRollTick < 0)
            whoIsTheMoleNextRollTick = Find.TickManager.TicksGame + WhoIsTheMoleRollIntervalTicks;
    }

    internal Quest TryStartBlindSpotRelayQuest(Map preferredMap = null)
    {
        if (!CanOfferBlindSpotRelayQuest())
            return null;

        Quest quest = TryStartRebelQuest(LastAutumnDefs.LastAutumn_BlindSpotRelay, preferredMap);
        if (quest != null)
            blindSpotRelayIssued = true;
        return quest;
    }

    internal void NotifyBlindSpotRelayResolved(Quest quest)
    {
        if (!IsDebugTriggeredQuest(quest) || blindSpotRelayIssued)
        {
            blindSpotRelayIssued = true;
            blindSpotRelayResolved = true;
        }
    }

    internal Quest TryStartSwitchThePrinceQuest(Map preferredMap = null)
    {
        if (!CanOfferSwitchThePrinceQuest())
            return null;

        Quest quest = TryStartRebelQuest(LastAutumnDefs.LastAutumn_SwitchThePrince, preferredMap);
        if (quest != null)
            switchThePrinceIssued = true;
        return quest;
    }

    internal Quest TryStartProject144RaidQuest(Map preferredMap = null)
    {
        if (!CanOfferProject144RaidQuest())
            return null;

        Quest quest = TryStartRebelQuest(LastAutumnDefs.LastAutumn_Project144Raid, preferredMap);
        if (quest != null)
            project144RaidIssued = true;
        return quest;
    }

    internal QuestPart_Project144Raid FindBetrayableProject144Quest()
    {
        if (Find.QuestManager == null || KingdomIsHostile || currentChapter?.number >= 5)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.State == QuestState.Ongoing &&
                quest.TryGetFirstPartOfType(out QuestPart_Project144Raid part) &&
                part.CanBetrayToKingdom)
            {
                return part;
            }
        }

        return null;
    }

    internal void LockRebelsPermanentlyHostileToPlayer(HistoryEventDef reason = null)
    {
        rebelPermanentlyHostileToPlayer = true;
        pendingRebelSpecialComms.Clear();

        Faction rebels = GetOrCreateRebelFaction();
        if (rebels != null && Faction.OfPlayer != null)
        {
            EnsureRebelGoodwillEnabled(rebels);
            if (reason != null)
                Find.HistoryEventsManager?.RecordEvent(new HistoryEvent(reason));
            PermanentEnemyFactions.EnforceHostileRelation(rebels, Faction.OfPlayer);
        }
    }

    private void ExpireActiveProject144QuestsForChapter5()
    {
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests == null)
            return;

        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null &&
                (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted) &&
                quest.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
            {
                part.NotifyChapter5Expired();
            }
        }
    }

    private Quest TryStartRebelQuest(QuestScriptDef questDef, Map preferredMap)
    {
        if (questDef == null || RebelsAreHostile || RebelQuest.BlockedByHostility(questDef))
            return null;

        Map map = preferredMap ?? tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null)
            return null;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return null;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return null;

        if (!quest.initiallyAccepted && !quest.PartsListForReading.Exists(part => part.PreventsAutoAccept) &&
            QuestUtility.CanAcceptQuest(quest))
        {
            quest.SetInitiallyAccepted();
        }

        Find.QuestManager.Add(quest);
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }
    internal bool RoyalHearingUnlocked => royalHearingUnlocked;
    internal bool RoyalHearingAppliedForBlueprint => royalHearingAppliedForBlueprint;
    internal bool RoyalHearingInteriorIssued => royalHearingInteriorIssued;
    internal bool RoyalHearingInspectorateIssued => royalHearingInspectorateIssued;
    internal bool RoyalHearingEngineeringIssued => royalHearingEngineeringIssued;
    internal bool RoyalHearingInteriorCompleted => royalHearingInteriorCompleted;
    internal bool RoyalHearingInspectorateCompleted => royalHearingInspectorateCompleted;
    internal bool RoyalHearingEngineeringCompleted => royalHearingEngineeringCompleted;
    internal bool CanShowApplyBoilerBlueprintOption =>
        royalHearingUnlocked && !royalHearingAppliedForBlueprint && !royalHearingFinalRewardGranted;
    internal bool CanShowRoyalHearingDepartmentOptions =>
        royalHearingUnlocked && royalHearingAppliedForBlueprint && !royalHearingFinalRewardGranted &&
        (!royalHearingInteriorIssued || !royalHearingInspectorateIssued || !royalHearingEngineeringIssued);

    internal void UnlockRoyalHearingFromQuest()
    {
        royalHearingUnlocked = true;
        royalHearingPending = false;
    }

    internal void MarkRoyalHearingAppliedForBlueprint()
    {
        royalHearingUnlocked = true;
        royalHearingAppliedForBlueprint = true;
    }

    internal Quest TryStartRoyalHearingSubQuest(RoyalHearingDepartment department, Map preferredMap = null)
    {
        QuestScriptDef questDef;
        switch (department)
        {
            case RoyalHearingDepartment.Interior:
                if (royalHearingInteriorIssued)
                    return null;
                questDef = LastAutumnDefs.LastAutumn_RoyalHearingInterior;
                break;

            case RoyalHearingDepartment.Inspectorate:
                if (royalHearingInspectorateIssued)
                    return null;
                questDef = LastAutumnDefs.LastAutumn_RoyalHearingInspectorate;
                break;

            case RoyalHearingDepartment.Engineering:
                if (royalHearingEngineeringIssued)
                    return null;
                questDef = LastAutumnDefs.LastAutumn_RoyalHearingEngineering;
                break;

            default:
                return null;
        }

        Map map = preferredMap ?? tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null || questDef == null)
            return null;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return null;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return null;

        if (!quest.initiallyAccepted && !quest.PartsListForReading.Exists(part => part.PreventsAutoAccept) &&
            QuestUtility.CanAcceptQuest(quest))
        {
            quest.SetInitiallyAccepted();
        }

        Find.QuestManager.Add(quest);
        switch (department)
        {
            case RoyalHearingDepartment.Interior:
                royalHearingInteriorIssued = true;
                break;
            case RoyalHearingDepartment.Inspectorate:
                royalHearingInspectorateIssued = true;
                break;
            case RoyalHearingDepartment.Engineering:
                royalHearingEngineeringIssued = true;
                break;
        }

        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }

    internal void NotifyRoyalHearingDepartmentCompleted(RoyalHearingDepartment department, Map preferredMap = null)
    {
        switch (department)
        {
            case RoyalHearingDepartment.Interior:
                royalHearingInteriorIssued = true;
                royalHearingInteriorCompleted = true;
                break;
            case RoyalHearingDepartment.Inspectorate:
                royalHearingInspectorateIssued = true;
                royalHearingInspectorateCompleted = true;
                break;
            case RoyalHearingDepartment.Engineering:
                royalHearingEngineeringIssued = true;
                royalHearingEngineeringCompleted = true;
                break;
            default:
                return;
        }

        if (!royalHearingInteriorCompleted || !royalHearingInspectorateCompleted ||
            !royalHearingEngineeringCompleted || royalHearingFinalRewardGranted)
        {
            return;
        }

        royalHearingFinalRewardGranted = true;
        AddKingdomContribution(RoyalHearingUtility.FinalContributionReward);

        Map map = preferredMap ?? tower?.Map ?? Find.AnyPlayerHomeMap;
        Thing blueprint = LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler != null
            ? ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler)
            : null;

        TargetInfo lookTarget = TargetInfo.Invalid;
        if (map != null && blueprint != null)
        {
            if (RoyalHearingUtility.DropThing(map, blueprint, out IntVec3 landingCell))
                lookTarget = new TargetInfo(landingCell, map);
            else
                blueprint.Destroy();
        }

        Quest parentQuest = null;
        if (Find.QuestManager != null)
        {
            List<Quest> quests = Find.QuestManager.QuestsListForReading;
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                if (q != null && q.root == LastAutumnDefs.LastAutumn_RoyalHearingThreeSeals &&
                    (q.State == QuestState.Ongoing || q.State == QuestState.NotYetAccepted))
                {
                    parentQuest = q;
                    q.End(QuestEndOutcome.Success, sendLetter: false);
                }
            }
        }

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_RoyalHearingFinalRewardLabel".Translate(),
            "LastAutumn_RoyalHearingFinalRewardText".Translate(RoyalHearingUtility.FinalContributionReward),
            LetterDefOf.PositiveEvent,
            lookTarget.IsValid ? new LookTargets(lookTarget) : LookTargets.Invalid,
            relatedFaction: FindKingdom(),
            quest: parentQuest);
    }
    internal RebelContactChoice RebelContactDecision => rebelContactChoice;
    internal void SetRebelContactChoice(RebelContactChoice choice)
    {
        rebelContactChoice = choice;
        if (choice == RebelContactChoice.Accepted)
        {
            GetOrCreateRebelFaction();
            if (!rebelDeliveryIssued && rebelDeliveryTick < 0)
                rebelDeliveryTick = Find.TickManager.TicksGame + RebelDeliveryDelayTicks;
        }
    }
    internal PendingKingdomSpecialComms GetOrScheduleActiveSpecialComms()
    {
        if (!introHazelnutCommsScheduled)
        {
            introHazelnutCommsScheduled = true;
            pendingSpecialComms.Insert(0, new PendingKingdomSpecialComms(KingdomSpecialCommsKind.IntroHazelnut));
        }

        if (!rebelContactCommsScheduled && rebelContactCommsTick >= 0 &&
            Find.TickManager.TicksGame >= rebelContactCommsTick)
        {
            rebelContactCommsScheduled = true;
            pendingSpecialComms.Add(new PendingKingdomSpecialComms(KingdomSpecialCommsKind.RebelContact));
        }

        if (!royalHearingHintsCommsScheduled && !royalHearingFinalRewardGranted &&
            (royalHearingAppliedForBlueprint || royalHearingInteriorIssued ||
             royalHearingInspectorateIssued || royalHearingEngineeringIssued))
        {
            royalHearingHintsCommsScheduled = true;
            EnqueueSpecialCommsUnique(KingdomSpecialCommsKind.RoyalHearingHints);
        }

        if (!concealmentBelowHalfCommsScheduled &&
            Current.Game?.GetComponent<LastAutumnConcealment>() is { Enabled: true } concealment &&
            concealment.Concealment < ConcealmentBelowHalfThreshold)
        {
            NotifyConcealmentDroppedBelowHalf();
        }

        if (!doubleAgentProbeCommsScheduled && !KingdomIsHostile && HasReachedGrayAccompliceCompleted())
        {
            doubleAgentProbeCommsScheduled = true;
            EnqueueSpecialCommsUnique(KingdomSpecialCommsKind.DoubleAgentProbe);
        }

        if (pendingSpecialComms.Count == 0)
            TryRollTimeBoundKingdomSpecialComms();

        return ActiveSpecialComms;
    }

    private void TryRollTimeBoundKingdomSpecialComms()
    {
        var eligible = new List<KingdomSpecialCommsKind>();
        if (CanTriggerTimeBoundKingdomComms(KingdomSpecialCommsKind.Chapter4DeadManSwitch))
            eligible.Add(KingdomSpecialCommsKind.Chapter4DeadManSwitch);

        if (eligible.Count == 0 || !Rand.Chance(TimeBoundCommsTriggerChance))
            return;

        KingdomSpecialCommsKind chosen = eligible.RandomElement();
        triggeredTimeBoundKingdomComms.Add(chosen);
        pendingSpecialComms.Add(new PendingKingdomSpecialComms(chosen));
    }

    private bool CanTriggerTimeBoundKingdomComms(KingdomSpecialCommsKind kind)
    {
        if (triggeredTimeBoundKingdomComms.Contains(kind))
            return false;

        return kind switch
        {
            KingdomSpecialCommsKind.Chapter4DeadManSwitch =>
                currentChapter?.number == 4 && !HasProject144RaidEnded(),
            _ => false
        };
    }

    private void TryRollTimeBoundRebelSpecialComms()
    {
        var eligible = new List<RebelSpecialCommsKind>();
        if (eligible.Count == 0 || !Rand.Chance(TimeBoundCommsTriggerChance))
            return;

        RebelSpecialCommsKind chosen = eligible.RandomElement();
        triggeredTimeBoundRebelComms.Add(chosen);
        pendingRebelSpecialComms.Add(new PendingRebelSpecialComms(chosen));
    }

    internal void EnqueueSpecialComms(KingdomSpecialCommsKind kind, string subjectName = null,
        Gender subjectGender = Gender.Female)
    {
        if (kind == KingdomSpecialCommsKind.None)
            return;

        pendingSpecialComms.Add(new PendingKingdomSpecialComms(kind, subjectName, subjectGender));
    }
    private void EnqueueSpecialCommsUnique(KingdomSpecialCommsKind kind, string subjectName = null,
        Gender subjectGender = Gender.Female)
    {
        if (kind == KingdomSpecialCommsKind.None || pendingSpecialComms.Exists(c => c != null && c.Kind == kind))
            return;

        pendingSpecialComms.Add(new PendingKingdomSpecialComms(kind, subjectName, subjectGender));
    }
    internal void CompleteSpecialComms(PendingKingdomSpecialComms comms)
    {
        if (comms == null)
            return;

        bool removed = pendingSpecialComms.Remove(comms);
        if (removed && comms.Kind == KingdomSpecialCommsKind.IntroHazelnut && !introMetaHintsCommsScheduled)
        {
            introMetaHintsCommsScheduled = true;
            pendingSpecialComms.Insert(0, new PendingKingdomSpecialComms(KingdomSpecialCommsKind.IntroMetaHints));
        }
    }
    internal bool HasRandomIncident(IncidentDef incident) => randomIncidentPool.Contains(incident);
    internal int Chapter5WhiteoutTick => chapter5WhiteoutTick;
    internal bool Chapter5WhiteoutTriggered => chapter5WhiteoutTriggered;
    internal bool WeatherProbeUnlocked => weatherProbeUnlocked;
    internal void UnlockWeatherProbe() => weatherProbeUnlocked = true;
    internal void AddKingdomContribution(int amount) => kingdomContribution += amount;
    internal void ResetFreeBasicRecruitmentCooldown() =>
        nextFreeBasicRecruitTick = Find.TickManager.TicksGame + KingdomRecruitmentUtility.BasicFreeCooldownTicks;
    internal void ResetFreeKingdomCaravanCooldown() =>
        nextFreeKingdomCaravanTick = Find.TickManager.TicksGame + CompKingdomRadio.CallCaravanFreeCooldownTicks;
    internal void SetActiveBasicOffer(KingdomRecruitOffer offer) => activeBasicOffer = offer;
    internal void SetActiveAdvancedOffer(KingdomRecruitOffer offer) => activeAdvancedOffer = offer;
    internal void AddPendingRecruitArrival(PendingRecruitArrival arrival)
    {
        if (arrival != null)
            pendingRecruitArrivals.Add(arrival);
    }
    internal void AddPendingBoilerSparesReturn(PendingBoilerSparesReturn pending)
    {
        if (pending != null)
            pendingBoilerSparesReturns.Add(pending);
    }
    internal void MarkDebugTriggeredQuest(int questId) => debugTriggeredQuestIds.Add(questId);
    internal bool IsDebugTriggeredQuest(Quest quest) => quest != null && debugTriggeredQuestIds.Contains(quest.id);
    public float Concealment => Current.Game?.GetComponent<LastAutumnConcealment>()?.Concealment ?? 0f;
    public float ChangeConcealment(float delta) =>
        Current.Game?.GetComponent<LastAutumnConcealment>()?.ChangeConcealment(delta) ?? 0f;

    internal Quest RequestKingdomQuest(Map map, ModContentPack radioMod)
    {
        if (KingdomQuestCooldownRemaining > 0)
            return null;

        float points = StorytellerUtility.DefaultThreatPointsNow(map);
        var slate = new Slate();
        slate.Set("points", points);
        slate.Set("map", map);
        var candidates = DefDatabase<QuestScriptDef>.AllDefsListForReading.FindAll(def =>
            def.modContentPack == radioMod && def.HasModExtension<KingdomQuest>() &&
            def.IsRootRandomSelected && def.CanRun(slate, map));
        QuestScriptDef root = KingdomQuestSelector.SelectQuestDef(
            candidates,
            recentKingdomQuests,
            def => NaturalRandomQuestChooser.GetNaturalRandomSelectionWeight(def, points, map.StoryState),
            KingdomQuestSelector.CountActiveOrPendingQuests);
        Quest quest = root != null ? QuestGen.Generate(root, slate) : null;
        if (quest == null)
        {
            Messages.Message("LastAutumn_KingdomRadioNoQuest".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return null;
        }

        if (!quest.initiallyAccepted && !quest.PartsListForReading.Exists(part => part.PreventsAutoAccept)
            && QuestUtility.CanAcceptQuest(quest))
            quest.SetInitiallyAccepted();
        Find.QuestManager.Add(quest);
        RecordKingdomQuestIssued(root, map);
        nextKingdomQuestTick = Find.TickManager.TicksGame + 72 * GenDate.TicksPerHour;
        QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }

    private void RecordKingdomQuestIssued(QuestScriptDef root, Map map)
    {
        if (root == null)
            return;

        recentKingdomQuests.Insert(0, root);
        while (recentKingdomQuests.Count > KingdomQuestSelector.RecentHistoryCapacity)
            recentKingdomQuests.RemoveAt(recentKingdomQuests.Count - 1);

        map?.StoryState?.RecordRandomQuestFired(root);
    }

    internal static bool KingdomIsHostile => FindKingdom()?.HostileTo(Faction.OfPlayer) == true;
    internal static bool RebelsAreHostile => FindRebelFaction()?.HostileTo(Faction.OfPlayer) == true;

    internal static Faction FindKingdom()
    {
        FactionDef def = LastAutumnDefs.Rakinia;
        return def == null ? null : Find.World?.factionManager?.FirstFactionOfDef(def);
    }

    internal static Faction GetOrCreateKingdom()
    {
        FactionDef def = LastAutumnDefs.Rakinia;
        if (def == null)
            return null;
        Faction kingdom = FindKingdom();
        if (kingdom == null)
        {
            kingdom = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
            Find.FactionManager.Add(kingdom);
        }
        PermanentEnemyFactions.EnforceAllHostileRelations();
        return kingdom;
    }

    internal static Faction FindRebelFaction()
    {
        FactionDef def = LastAutumnDefs.LastAutumn_RatkinRebelArmy
            ?? DefDatabase<FactionDef>.GetNamedSilentFail("LastAutumn_RatkinRebelArmy");
        return def == null ? null : Find.World?.factionManager?.FirstFactionOfDef(def);
    }

    internal static Faction GetOrCreateRebelFaction()
    {
        FactionDef def = LastAutumnDefs.LastAutumn_RatkinRebelArmy
            ?? DefDatabase<FactionDef>.GetNamedSilentFail("LastAutumn_RatkinRebelArmy");
        if (def == null)
            return null;
        Faction rebels = FindRebelFaction();
        if (rebels == null)
        {
            rebels = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def));
            Find.FactionManager.Add(rebels);
        }
        EnsureRebelGoodwillEnabled(rebels);
        PermanentEnemyFactions.EnforceAllHostileRelations();
        return rebels;
    }

    internal static void EnsureRebelGoodwillEnabled(Faction rebels)
    {
        if (rebels == null || rebels.IsPlayer)
            return;

        // Keep def.hidden=true during worldgen so RimWorld never spawns world-map settlements,
        // then unhide the runtime instance once the player engages with the rebels so native goodwill works.
        if (rebels.Hidden)
            rebels.hidden = false;

        if (Faction.OfPlayer != null && rebels.RelationWith(Faction.OfPlayer, allowNull: true) == null)
            rebels.TryMakeInitialRelationsWith(Faction.OfPlayer);
    }

    internal static int TryAffectFactionGoodwill(
        Faction faction,
        int delta,
        HistoryEventDef reason = null,
        bool canSendMessage = true,
        bool canSendHostilityLetter = true,
        GlobalTargetInfo? lookTarget = null)
    {
        if (faction == null || faction.IsPlayer || Faction.OfPlayer == null)
            return 0;

        int before = Faction.OfPlayer.GoodwillWith(faction);
        Faction.OfPlayer.TryAffectGoodwillWith(
            faction,
            delta,
            canSendMessage: canSendMessage,
            canSendHostilityLetter: canSendHostilityLetter,
            reason: reason,
            lookTarget: lookTarget);
        return Faction.OfPlayer.GoodwillWith(faction) - before;
    }

    internal static int TryAffectRebelGoodwill(
        int delta,
        HistoryEventDef reason,
        GlobalTargetInfo? lookTarget = null,
        Faction preferredRebels = null)
    {
        Faction rebels = preferredRebels ?? GetOrCreateRebelFaction();
        if (rebels == null || rebels.IsPlayer || Faction.OfPlayer == null)
            return 0;

        EnsureRebelGoodwillEnabled(rebels);
        return TryAffectFactionGoodwill(
            rebels,
            delta,
            reason: reason,
            canSendMessage: true,
            canSendHostilityLetter: true,
            lookTarget: lookTarget);
    }

    public override void ExposeData()
    {
        Scribe_References.Look(ref tower, "energyTower");
        Scribe_Defs.Look(ref currentChapter, "chapter");
        Scribe_Collections.Look(ref fixedIncidentPool, "fixedIncidentPool", LookMode.Def);
        Scribe_Collections.Look(ref randomIncidentPool, "randomIncidentPool", LookMode.Def);
        Scribe_Collections.Look(ref timedIncidentPool, "timedIncidentPool", LookMode.Def);
        Scribe_Collections.Look(ref pendingCutscenes, "pendingCutscenes", LookMode.Def);
        Scribe_Collections.Look(ref debugTriggeredQuestIds, "debugTriggeredQuestIds", LookMode.Value);
        Scribe_Values.Look(ref kingdomContribution, "kingdomContribution");
        Scribe_Values.Look(ref nextKingdomQuestTick, "nextKingdomQuestTick");
        Scribe_Collections.Look(ref recentKingdomQuests, "recentKingdomQuests", LookMode.Def);
        Scribe_Values.Look(ref nextFreeBasicRecruitTick, "nextFreeBasicRecruitTick");
        Scribe_Values.Look(ref nextFreeKingdomCaravanTick, "nextFreeKingdomCaravanTick");
        Scribe_Deep.Look(ref activeBasicOffer, "activeBasicOffer");
        Scribe_Deep.Look(ref activeAdvancedOffer, "activeAdvancedOffer");
        Scribe_Collections.Look(ref pendingRecruitArrivals, "pendingRecruitArrivals", LookMode.Deep);
        Scribe_Collections.Look(ref pendingBoilerSparesReturns, "pendingBoilerSparesReturns", LookMode.Deep);
        Scribe_Values.Look(ref mineralProspectingIssued, "mineralProspectingIssued");
        Scribe_Values.Look(ref weatherDetectionIssued, "weatherDetectionIssued");
        Scribe_Values.Look(ref weatherProbeUnlocked, "weatherProbeUnlocked");
        Scribe_Values.Look(ref deserterQuestTick, "deserterQuestTick", -1);
        Scribe_Values.Look(ref deserterQuestIssued, "deserterQuestIssued");
        Scribe_Values.Look(ref winterTaxTick, "winterTaxTick", -1);
        Scribe_Values.Look(ref winterTaxIssued, "winterTaxIssued");
        Scribe_Values.Look(ref project141Issued, "project141Issued");
        Scribe_Values.Look(ref project141Pending, "project141Pending");
        Scribe_Values.Look(ref snowpiercerTick, "snowpiercerTick", -1);
        Scribe_Values.Look(ref snowpiercerIssued, "snowpiercerIssued");
        Scribe_Values.Look(ref chapter5WhiteoutTick, "chapter5WhiteoutTick", -1);
        Scribe_Values.Look(ref chapter5WhiteoutTriggered, "chapter5WhiteoutTriggered");
        Scribe_Collections.Look(ref pendingSpecialComms, "pendingSpecialComms", LookMode.Deep);
        Scribe_Values.Look(ref introHazelnutCommsScheduled, "introHazelnutCommsScheduled");
        Scribe_Values.Look(ref introMetaHintsCommsScheduled, "introMetaHintsCommsScheduled");
        Scribe_Values.Look(ref royalHearingHintsCommsScheduled, "royalHearingHintsCommsScheduled");
        Scribe_Values.Look(ref snowpiercerCompletedCommsScheduled, "snowpiercerCompletedCommsScheduled");
        Scribe_Values.Look(ref concealmentBelowHalfCommsScheduled, "concealmentBelowHalfCommsScheduled");
        Scribe_Values.Look(ref doubleAgentProbeCommsScheduled, "doubleAgentProbeCommsScheduled");
        Scribe_Collections.Look(ref triggeredTimeBoundKingdomComms, "triggeredTimeBoundKingdomComms", LookMode.Value);
        Scribe_Values.Look(ref rebelContactCommsTick, "chapter2RebelContactTick", -1);
        Scribe_Values.Look(ref rebelContactCommsScheduled, "rebelContactCommsScheduled");
        Scribe_Values.Look(ref rebelContactChoice, "rebelContactChoice", RebelContactChoice.None);
        Scribe_Values.Look(ref rebelDeliveryTick, "rebelDeliveryTick", -1);
        Scribe_Values.Look(ref rebelDeliveryIssued, "rebelDeliveryIssued");
        Scribe_Collections.Look(ref pendingRebelSpecialComms, "pendingRebelSpecialComms", LookMode.Deep);
        Scribe_Values.Look(ref introRebelRadioCommsScheduled, "introRebelRadioCommsScheduled");
        Scribe_Collections.Look(ref triggeredTimeBoundRebelComms, "triggeredTimeBoundRebelComms", LookMode.Value);
        Scribe_Values.Look(ref ghostParcelIssued, "ghostParcelIssued");
        Scribe_Values.Look(ref ghostParcelCompleted, "ghostParcelCompleted");
        Scribe_Values.Look(ref ghostParcelOutcome, "ghostParcelOutcome", GhostParcelOutcome.None);
        Scribe_Values.Look(ref grayAccompliceTick, "grayAccompliceTick", -1);
        Scribe_Values.Look(ref grayAccompliceIssued, "grayAccompliceIssued");
        Scribe_Values.Look(ref grayAccompliceResolved, "grayAccompliceResolved");
        Scribe_Values.Look(ref grayAccompliceSucceeded, "grayAccompliceSucceeded");
        Scribe_Values.Look(ref grayAccompliceSuccessCommsScheduled, "grayAccompliceSuccessCommsScheduled");
        Scribe_Values.Look(ref blindSpotRelayIssued, "blindSpotRelayIssued");
        Scribe_Values.Look(ref blindSpotRelayResolved, "blindSpotRelayResolved");
        Scribe_Values.Look(ref switchThePrinceIssued, "switchThePrinceIssued");
        Scribe_Values.Look(ref project144RaidIssued, "project144RaidIssued");
        Scribe_Values.Look(ref rebelPermanentlyHostileToPlayer, "rebelPermanentlyHostileToPlayer");
        Scribe_Values.Look(ref whoIsTheMoleTriggered, "whoIsTheMoleTriggered");
        Scribe_Values.Look(ref whoIsTheMoleRetired, "whoIsTheMoleRetired");
        Scribe_Values.Look(ref whoIsTheMoleNextRollTick, "whoIsTheMoleNextRollTick", -1);
        Scribe_Values.Look(ref royalHearingUnlocked, "royalHearingUnlocked");
        Scribe_Values.Look(ref royalHearingAppliedForBlueprint, "royalHearingAppliedForBlueprint");
        Scribe_Values.Look(ref royalHearingInteriorIssued, "royalHearingInteriorIssued");
        Scribe_Values.Look(ref royalHearingInspectorateIssued, "royalHearingInspectorateIssued");
        Scribe_Values.Look(ref royalHearingEngineeringIssued, "royalHearingEngineeringIssued");
        Scribe_Values.Look(ref royalHearingInteriorCompleted, "royalHearingInteriorCompleted");
        Scribe_Values.Look(ref royalHearingInspectorateCompleted, "royalHearingInspectorateCompleted");
        Scribe_Values.Look(ref royalHearingEngineeringCompleted, "royalHearingEngineeringCompleted");
        Scribe_Values.Look(ref royalHearingFinalRewardGranted, "royalHearingFinalRewardGranted");
        Scribe_Values.Look(ref commissarSquadTier1Triggered, "commissarSquadTier1Triggered");
        Scribe_Values.Look(ref commissarSquadTier2Triggered, "commissarSquadTier2Triggered");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            fixedIncidentPool ??= new List<IncidentDef>();
            randomIncidentPool ??= new List<IncidentDef>();
            // Older saves may be missing random incidents added in any chapter they already reached.
            for (ChapterDef chapter = LastAutumnDefs.LastAutumn_Chapter1;
                 chapter != null && chapter.number <= currentChapter?.number;
                 chapter = chapter.nextChapter)
            {
                chapter.randomIncidents?.ApplyTo(randomIncidentPool);
            }
            timedIncidentPool ??= new List<IncidentDef>();
            pendingCutscenes ??= new List<ChapterDef>();
            debugTriggeredQuestIds ??= new HashSet<int>();
            recentKingdomQuests ??= new List<QuestScriptDef>();
            recentKingdomQuests.RemoveAll(def => def == null);
            pendingRecruitArrivals ??= new List<PendingRecruitArrival>();
            pendingRecruitArrivals.RemoveAll(a => a == null);
            pendingBoilerSparesReturns ??= new List<PendingBoilerSparesReturn>();
            pendingBoilerSparesReturns.RemoveAll(r => r == null);
            pendingSpecialComms ??= new List<PendingKingdomSpecialComms>();
            pendingSpecialComms.RemoveAll(c => c == null || c.Kind == KingdomSpecialCommsKind.None);
            triggeredTimeBoundKingdomComms ??= new List<KingdomSpecialCommsKind>();
            triggeredTimeBoundKingdomComms.RemoveAll(k => k == KingdomSpecialCommsKind.None);
            pendingRebelSpecialComms ??= new List<PendingRebelSpecialComms>();
            pendingRebelSpecialComms.RemoveAll(c => c == null || c.Kind == RebelSpecialCommsKind.None);
            triggeredTimeBoundRebelComms ??= new List<RebelSpecialCommsKind>();
            triggeredTimeBoundRebelComms.RemoveAll(k => k == RebelSpecialCommsKind.None);
            tower?.SyncChapterValues();
        }
    }

    public override void FinalizeInit()
    {
        PermanentEnemyFactions.EnforceAllHostileRelations();
        bool needsDeserterSchedule = currentChapter?.number >= 2 && deserterQuestTick < 0 && !deserterQuestIssued;
        bool needsWinterTaxSchedule = currentChapter?.number == 3 && winterTaxTick < 0 && !winterTaxIssued;
        foreach (Quest quest in Find.QuestManager.QuestsListForReading)
        {
            if (needsDeserterSchedule && quest.root == LastAutumnDefs.LastAutumn_Deserter && !IsDebugTriggeredQuest(quest))
                deserterQuestIssued = true;

            if (quest.root == LastAutumnDefs.LastAutumn_WeatherDetection)
            {
                if (!IsDebugTriggeredQuest(quest))
                    weatherDetectionIssued = true;
                if (quest.EverAccepted)
                    weatherProbeUnlocked = true;
            }

            if (needsWinterTaxSchedule && quest.root == LastAutumnDefs.LastAutumn_WinterTax && !IsDebugTriggeredQuest(quest))
                winterTaxIssued = true;

            if (quest.root == LastAutumnDefs.LastAutumn_GhostParcel && !IsDebugTriggeredQuest(quest))
            {
                ghostParcelIssued = true;
                if (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
                    ghostParcelCompleted = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_GrayAccomplice && !IsDebugTriggeredQuest(quest))
            {
                grayAccompliceIssued = true;
                if (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
                    grayAccompliceResolved = true;
                if (quest.State == QuestState.EndedSuccess)
                    grayAccompliceSucceeded = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_BlindSpotRelay && !IsDebugTriggeredQuest(quest))
            {
                blindSpotRelayIssued = true;
                if (quest.State != QuestState.Ongoing && quest.State != QuestState.NotYetAccepted)
                    blindSpotRelayResolved = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_SwitchThePrince)
            {
                if (!IsDebugTriggeredQuest(quest))
                    switchThePrinceIssued = true;
                if (quest.State is QuestState.Ongoing or QuestState.NotYetAccepted)
                    quest.GetFirstPartOfType<QuestPart_SwitchThePrince>()?.RefreshDescription();
            }

            if (quest.root == LastAutumnDefs.LastAutumn_Project144Raid && !IsDebugTriggeredQuest(quest))
                project144RaidIssued = true;

            if (quest.root == LastAutumnDefs.LastAutumn_WhoIsTheMole && !IsDebugTriggeredQuest(quest))
            {
                whoIsTheMoleTriggered = true;
                whoIsTheMoleRetired = true;
                whoIsTheMoleNextRollTick = -1;
            }

            if ((quest.root == LastAutumnDefs.LastAutumn_Snowpiercer ||
                 quest.root == LastAutumnDefs.LastAutumn_SnowpiercerRebel ||
                 quest.root == LastAutumnDefs.LastAutumn_SnowpiercerIntercept) &&
                !IsDebugTriggeredQuest(quest))
            {
                snowpiercerIssued = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_RoyalHearingThreeSeals)
                royalHearingUnlocked = true;

            if (quest.root == LastAutumnDefs.LastAutumn_RoyalHearingInterior)
            {
                royalHearingInteriorIssued = true;
                if (quest.State == QuestState.EndedSuccess)
                    royalHearingInteriorCompleted = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_RoyalHearingInspectorate)
            {
                royalHearingInspectorateIssued = true;
                if (quest.State == QuestState.EndedSuccess)
                    royalHearingInspectorateCompleted = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_RoyalHearingEngineering)
            {
                royalHearingEngineeringIssued = true;
                if (quest.State == QuestState.EndedSuccess)
                    royalHearingEngineeringCompleted = true;
            }

            if (quest.root == LastAutumnDefs.LastAutumn_MineralProspecting &&
                quest.GetFirstPartOfType<QuestPart_Choice>() == null &&
                quest.GetFirstPartOfType<QuestPart_MineralProspecting>() is QuestPart_MineralProspecting objective)
            {
                quest.description = QuestPart_MineralProspecting.TaskDescription;
                objective.AddRewardChoice();
            }
        }

        // Older saves do not record when Chapter 2 began, so offer any missing quest as soon as possible.
        if (needsDeserterSchedule && !deserterQuestIssued)
            deserterQuestTick = Find.TickManager.TicksGame;
        if (needsWinterTaxSchedule && !winterTaxIssued)
            winterTaxTick = Find.TickManager.TicksGame + WinterTaxDelayTicks;
        if (currentChapter?.number >= 4 && !winterTaxIssued)
            winterTaxIssued = true;
        if (!rebelContactCommsScheduled && rebelContactCommsTick < 0 && currentChapter?.number >= 2)
        {
            // The deserter deadline in older saves was also counted from the start of Chapter 2.
            rebelContactCommsTick = deserterQuestTick >= 0
                ? Math.Max(0, deserterQuestTick - DeserterQuestDelayTicks + RebelContactDelayTicks)
                : Find.TickManager.TicksGame;
        }

        if (rebelContactChoice == RebelContactChoice.Accepted && !rebelDeliveryIssued && rebelDeliveryTick < 0)
            rebelDeliveryTick = Find.TickManager.TicksGame + RebelDeliveryDelayTicks;

        if (rebelContactChoice == RebelContactChoice.Accepted || rebelDeliveryIssued ||
            ghostParcelIssued || grayAccompliceIssued || blindSpotRelayIssued ||
            switchThePrinceIssued || project144RaidIssued || rebelPermanentlyHostileToPlayer ||
            whoIsTheMoleTriggered)
        {
            EnsureRebelGoodwillEnabled(FindRebelFaction());
        }

        if (rebelPermanentlyHostileToPlayer)
            PermanentEnemyFactions.EnforceAllHostileRelations();

        if (currentChapter?.number >= 5)
            ExpireActiveProject144QuestsForChapter5();

        if (switchThePrinceIssued && !grayAccompliceIssued)
        {
            grayAccompliceIssued = true;
            grayAccompliceResolved = true;
        }
        else if (ghostParcelCompleted && !grayAccompliceIssued && !grayAccompliceResolved && grayAccompliceTick < 0)
        {
            grayAccompliceTick = Find.TickManager.TicksGame;
        }

        if (switchThePrinceIssued && !blindSpotRelayIssued)
        {
            blindSpotRelayIssued = true;
            blindSpotRelayResolved = true;
        }

        if (currentChapter?.number >= 4)
        {
            whoIsTheMoleRetired = true;
            whoIsTheMoleNextRollTick = -1;
        }
        else if (grayAccompliceResolved)
        {
            EnsureWhoIsTheMoleScheduled();
        }

        mineralProspectingPending = !mineralProspectingIssued && ScenPart_LastAutumn.IsEnabled;
        weatherDetectionPending = !weatherDetectionIssued && ScenPart_LastAutumn.IsEnabled;
        if (!royalHearingUnlocked && currentChapter?.number == 2 && tower?.Spawned == true &&
            tower.FindUpgradeProject(LastAutumnDefs.LastAutumn_EnergyTowerUpgradeBoiler) is Frame boilerFrame)
            NotifyBoilerProgress(boilerFrame);
        if (!project141Issued && currentChapter?.number == 3 && tower?.Spawned == true &&
            tower.FindUpgradeProject(LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore) is Frame frame)
            NotifyCoreProgress(frame);
        if (!project141Issued && currentChapter?.number >= 4)
            project141Pending = true;
        if (!snowpiercerIssued && snowpiercerTick < 0 && currentChapter?.number >= 4)
            snowpiercerTick = Find.TickManager.TicksGame + SnowpiercerDelayTicks;
        if (!chapter5WhiteoutTriggered && chapter5WhiteoutTick < 0 && currentChapter?.number >= 5)
            chapter5WhiteoutTick = Find.TickManager.TicksGame + Chapter5WhiteoutDelayTicks;
    }

    public override void GameComponentTick()
    {
        TryIssueMineralProspecting();
        TryIssueWeatherDetection();
        TryIssueDeserterQuest();
        TryIssueRoyalHearingThreeSeals();
        TryIssueWinterTaxQuest();
        TryIssueProject141Recovery();
        TryIssueSnowpiercerQuest();
        TryTriggerChapter5Whiteout();
        TryTriggerRebelDelivery();
        TryIssueGrayAccompliceQuest();
        TryRollWhoIsTheMoleQuest();
        TryTriggerKingdomCommissarSquad();
        KingdomRecruitmentUtility.ProcessPendingArrivals(this);
        BoilerSparesReturnUtility.ProcessPendingReturns(this);
    }

    private void TryTriggerKingdomCommissarSquad()
    {
        if (Find.TickManager.TicksGame % 60 != 0)
            return;

        if (commissarSquadTier1Triggered && commissarSquadTier2Triggered)
            return;

        if (KingdomIsHostile)
            return;

        KingdomGoodwillPenaltyTier tier = KingdomGoodwillPenalties.GetCurrentTier();
        if (tier != KingdomGoodwillPenaltyTier.Tier1 && tier != KingdomGoodwillPenaltyTier.Tier2)
            return;

        bool shouldTrigger = false;
        int triggerThreshold = KingdomGoodwillPenalties.Tier1GoodwillThreshold;
        if (tier == KingdomGoodwillPenaltyTier.Tier2 && !commissarSquadTier2Triggered)
        {
            // Crossing both -25 and -50 in one drop only dispatches a single commissar squad.
            shouldTrigger = true;
            triggerThreshold = KingdomGoodwillPenalties.Tier2GoodwillThreshold;
        }
        else if (tier == KingdomGoodwillPenaltyTier.Tier1 && !commissarSquadTier1Triggered)
        {
            shouldTrigger = true;
            triggerThreshold = KingdomGoodwillPenalties.Tier1GoodwillThreshold;
        }

        if (!shouldTrigger)
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null || !map.IsPlayerHome)
            return;

        if (KingdomCommissarUtility.TriggerCommissarSquad(map, triggerThreshold) != null)
        {
            commissarSquadTier1Triggered = true;
            if (tier == KingdomGoodwillPenaltyTier.Tier2)
                commissarSquadTier2Triggered = true;
        }
    }

    private void TryRollWhoIsTheMoleQuest()
    {
        if (whoIsTheMoleTriggered || whoIsTheMoleRetired || !grayAccompliceResolved)
            return;

        if (currentChapter?.number >= 4)
        {
            whoIsTheMoleRetired = true;
            whoIsTheMoleNextRollTick = -1;
            return;
        }

        if (whoIsTheMoleNextRollTick < 0)
        {
            whoIsTheMoleNextRollTick = Find.TickManager.TicksGame + WhoIsTheMoleRollIntervalTicks;
            return;
        }

        if (Find.TickManager.TicksGame < whoIsTheMoleNextRollTick)
            return;

        whoIsTheMoleNextRollTick = Find.TickManager.TicksGame + WhoIsTheMoleRollIntervalTicks;

        if (KingdomIsHostile || RebelsAreHostile ||
            RebelQuest.BlockedByHostility(LastAutumnDefs.LastAutumn_WhoIsTheMole) ||
            HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_AcademyInterns))
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_WhoIsTheMole;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        if (!Rand.Chance(WhoIsTheMoleDailyChance))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WhoIsTheMole>() == null)
            return;

        Find.QuestManager.Add(quest);
        whoIsTheMoleTriggered = true;
        whoIsTheMoleRetired = true;
        whoIsTheMoleNextRollTick = -1;
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryIssueGrayAccompliceQuest()
    {
        if (grayAccompliceIssued || grayAccompliceResolved || !ghostParcelCompleted ||
            grayAccompliceTick < 0 || Find.TickManager.TicksGame < grayAccompliceTick ||
            RebelsAreHostile || RebelQuest.BlockedByHostility(LastAutumnDefs.LastAutumn_GrayAccomplice))
        {
            return;
        }

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_GrayAccomplice;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_GrayAccomplice>() == null)
            return;

        Find.QuestManager.Add(quest);
        grayAccompliceIssued = true;
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryTriggerRebelDelivery()
    {
        if (rebelDeliveryIssued || rebelContactChoice != RebelContactChoice.Accepted ||
            rebelDeliveryTick < 0 || Find.TickManager.TicksGame < rebelDeliveryTick ||
            RebelsAreHostile)
        {
            return;
        }

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        IncidentDef incidentDef = LastAutumnDefs.LastAutumn_RebelDelivery;
        if (map == null || incidentDef?.Worker is not IncidentWorker_RebelDelivery worker)
            return;

        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
        parms.forced = true;
        parms.bypassStorytellerSettings = true;

        if (worker.TryDeliverFromCampaign(parms))
            rebelDeliveryIssued = true;
    }

    private void TryIssueProject141Recovery()
    {
        if (!project141Pending || (tower?.Map ?? Find.AnyPlayerHomeMap) is not Map map)
            return;
        var slate = new Slate();
        slate.Set("map", map);
        Quest quest = QuestGen.Generate(LastAutumnDefs.LastAutumn_Project141Recovery, slate);
        if (quest == null)
            return;
        Find.QuestManager.Add(quest);
        project141Issued = true;
        project141Pending = false;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryIssueSnowpiercerQuest()
    {
        if (snowpiercerIssued || snowpiercerTick < 0 || Find.TickManager.TicksGame < snowpiercerTick)
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null)
            return;

        QuestScriptDef questDef;
        if (!KingdomIsHostile)
            questDef = LastAutumnDefs.LastAutumn_Snowpiercer;
        else if (!RebelsAreHostile && IsBlindSpotRelaySucceeded())
            questDef = LastAutumnDefs.LastAutumn_SnowpiercerRebel;
        else
            questDef = LastAutumnDefs.LastAutumn_SnowpiercerIntercept;

        if (questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_Snowpiercer>() == null)
            return;

        snowpiercerIssued = true;
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryTriggerChapter5Whiteout()
    {
        if (chapter5WhiteoutTriggered || chapter5WhiteoutTick < 0 ||
            Find.TickManager.TicksGame < chapter5WhiteoutTick ||
            currentChapter?.number is null or < 5)
        {
            return;
        }

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        IncidentDef incidentDef = LastAutumnDefs.ResolveWhiteoutIncidentDef();
        if (map == null || incidentDef?.Worker is not IncidentWorker_Whiteout worker)
            return;

        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
        parms.forced = true;
        parms.bypassStorytellerSettings = true;

        if (worker.TryTriggerFromCampaign(parms))
            chapter5WhiteoutTriggered = true;
    }

    internal void NotifyBoilerProgress(Frame frame)
    {
        if (!royalHearingUnlocked && currentChapter?.number == 2 && tower?.Spawned == true &&
            frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeBoiler && frame.PercentComplete >= 0.25f &&
            frame.Map == tower.Map && frame.Position == tower.Position && frame.Faction == tower.Faction)
            royalHearingPending = true;
    }

    private void TryIssueRoyalHearingThreeSeals()
    {
        if (!royalHearingPending || royalHearingUnlocked)
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_RoyalHearingThreeSeals;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return;

        if (!quest.initiallyAccepted && !quest.PartsListForReading.Exists(part => part.PreventsAutoAccept) &&
            QuestUtility.CanAcceptQuest(quest))
        {
            quest.SetInitiallyAccepted();
        }

        Find.QuestManager.Add(quest);
        royalHearingUnlocked = true;
        royalHearingPending = false;
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    internal void NotifyCoreProgress(Frame frame)
    {
        if (!project141Issued && currentChapter?.number == 3 && tower?.Spawned == true &&
            frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore && frame.PercentComplete >= 0.25f &&
            frame.Map == tower.Map && frame.Position == tower.Position && frame.Faction == tower.Faction)
            project141Pending = true;
    }

    private void TryIssueMineralProspecting()
    {
        if (!mineralProspectingPending || Find.TickManager.TicksGame < GenDate.TicksPerDay ||
            KingdomQuest.BlockedByHostility(LastAutumnDefs.LastAutumn_MineralProspecting))
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null)
            return;

        mineralProspectingPending = false;
        var slate = new RimWorld.QuestGen.Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        Quest quest = RimWorld.QuestGen.QuestGen.Generate(LastAutumnDefs.LastAutumn_MineralProspecting, slate);
        if (quest?.GetFirstPartOfType<QuestPart_MineralProspecting>() == null)
            return;

        Find.QuestManager.Add(quest);
        mineralProspectingIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryIssueWeatherDetection()
    {
        if (!weatherDetectionPending || Find.TickManager.TicksGame < WeatherDetectionDelayTicks ||
            KingdomQuest.BlockedByHostility(LastAutumnDefs.LastAutumn_WeatherDetection))
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_WeatherDetection;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WeatherDetection>() == null)
            return;

        weatherDetectionPending = false;
        Find.QuestManager.Add(quest);
        weatherDetectionIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryIssueDeserterQuest()
    {
        if (deserterQuestIssued || deserterQuestTick < 0 || Find.TickManager.TicksGame < deserterQuestTick)
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_Deserter;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_DeserterFollowUp>() == null)
            return;

        Find.QuestManager.Add(quest);
        deserterQuestIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    private void TryIssueWinterTaxQuest()
    {
        if (winterTaxIssued || winterTaxTick < 0 || Find.TickManager.TicksGame < winterTaxTick)
            return;

        if (currentChapter?.number is null or >= 4)
        {
            winterTaxIssued = true;
            return;
        }

        if (currentChapter.number != 3)
            return;

        Map map = tower?.Map ?? Find.AnyPlayerHomeMap;
        QuestScriptDef questDef = LastAutumnDefs.LastAutumn_WinterTax;
        if (map == null || questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(questDef, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WinterTax>() == null)
            return;

        winterTaxIssued = true;
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    internal void StartCampaign(Map map)
    {
        if (currentChapter != null)
            return;

        ThingDef towerDef = LastAutumnDefs.LastAutumn_EnergyTower;
        IntVec3 location = map == null ? IntVec3.Invalid : FindTowerSite(map, towerDef);
        if (!location.IsValid)
        {
            Log.Error("[Last Autumn] Could not find a buildable site on the starting map for the energy tower.");
            Messages.Message("LastAutumn_NoTowerSite".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var building = (Building_EnergyTower)ThingMaker.MakeThing(towerDef);
        building.SetFactionDirect(Faction.OfPlayer);
        GenSpawn.Spawn(building, location, map, Rot4.North);
        tower = building;
        EnterChapter(LastAutumnDefs.LastAutumn_Chapter1);
    }

    internal bool TryCompleteUpgrade(Building_EnergyTowerUpgrade project)
    {
        ChapterDef next = currentChapter?.nextChapter;
        if (next == null || next.upgradeProject != project.def || tower?.Spawned != true ||
            tower.Map != project.Map || tower.Position != project.Position || tower.Faction != project.Faction)
        {
            return false;
        }

        EnterChapter(next);
        return true;
    }

    internal void AdvanceUpgradeForDevMode(Building_EnergyTower building, ChapterDef next)
    {
        if (!Prefs.DevMode || building != tower || !building.Spawned || building.Faction != Faction.OfPlayer ||
            next == null || currentChapter?.nextChapter != next)
        {
            return;
        }

        if (next.upgradeProject != null && building.FindUpgradeProject(next.upgradeProject) is Thing project)
            project.Destroy(project is Blueprint or Frame ? DestroyMode.Cancel : DestroyMode.Vanish);

        EnterChapter(next);
    }

    public override void GameComponentUpdate()
    {
        if (pendingCutscenes.Count == 0 || Current.ProgramState != ProgramState.Playing ||
            Find.CurrentMap == null || CutsceneManager.IsPlaying || WorldComponent_GravshipController.CutsceneInProgress)
        {
            return;
        }

        ChapterDef chapter = pendingCutscenes[0];
        if (tower?.Spawned != true || chapter?.entryCutscene == null)
        {
            pendingCutscenes.RemoveAt(0);
            return;
        }

        if (chapter == LastAutumnDefs.LastAutumn_Chapter1)
        {
            if (Chapter1IntroCutscene.Play(tower))
                pendingCutscenes.RemoveAt(0);
            return;
        }

        if (chapter.entryCutscene.defName == Chapter2IntroCutscene.DefName)
        {
            if (Chapter2IntroCutscene.Play(tower))
                pendingCutscenes.RemoveAt(0);
            return;
        }

        var context = new CutsceneContext { TargetMap = tower.Map };
        context.WithTarget("energyTower", tower)
            .WithVar("chapterTitle", "LastAutumn_ChapterStatus".Translate(chapter.number, chapter.LabelCap));
        if (CutsceneManager.Play(chapter.entryCutscene, context))
            pendingCutscenes.RemoveAt(0);
    }

    private void EnterChapter(ChapterDef next)
    {
        ChapterDef previous = currentChapter;
        RunEffects(previous?.onExit, previous, next);

        currentChapter = next;
        if (next.number == 2)
        {
            deserterQuestTick = Find.TickManager.TicksGame + DeserterQuestDelayTicks;
            if (!rebelContactCommsScheduled && rebelContactCommsTick < 0)
                rebelContactCommsTick = Find.TickManager.TicksGame + RebelContactDelayTicks;
        }
        if (next.number == 3 && !winterTaxIssued)
            winterTaxTick = Find.TickManager.TicksGame + WinterTaxDelayTicks;
        if (next.number >= 4 && !winterTaxIssued)
            winterTaxIssued = true;
        if (next.number >= 4)
        {
            whoIsTheMoleRetired = true;
            whoIsTheMoleNextRollTick = -1;
        }
        if (next.number == 4 && !project141Issued)
            project141Pending = true;
        if (next.number == 4 && !snowpiercerIssued && snowpiercerTick < 0)
            snowpiercerTick = Find.TickManager.TicksGame + SnowpiercerDelayTicks;
        if (next.number >= 5)
        {
            ExpireActiveProject144QuestsForChapter5();
            if (!chapter5WhiteoutTriggered && chapter5WhiteoutTick < 0)
                chapter5WhiteoutTick = Find.TickManager.TicksGame + Chapter5WhiteoutDelayTicks;
        }

        Current.Game?.GetComponent<LastAutumnConcealment>()?.OnChapterEntered(next, previous == null);
        next.fixedIncidents?.ApplyTo(fixedIncidentPool);
        next.randomIncidents?.ApplyTo(randomIncidentPool);
        next.timedIncidents?.ApplyTo(timedIncidentPool);
        tower.SyncChapterValues();
        tower.DirtyMapMesh(tower.Map);

        if (next.entryCutscene != null)
            pendingCutscenes.Add(next);

        RunEffects(next.onEnter, previous, next);
    }

    private void RunEffects(List<ChapterEffect> effects, ChapterDef previous, ChapterDef next)
    {
        if (effects == null)
            return;

        foreach (ChapterEffect effect in effects)
        {
            try
            {
                effect.Apply(this, previous, next);
            }
            catch (Exception ex)
            {
                Log.Error($"[Last Autumn] Chapter effect {effect?.GetType()} failed during transition to {next.defName}: {ex}");
            }
        }
    }

    private static IntVec3 FindTowerSite(Map map, ThingDef towerDef)
    {
        IntVec3 center = map.Center;
        IntVec3 start = MapGenerator.PlayerStartSpotValid ? MapGenerator.PlayerStartSpot : IntVec3.Invalid;
        if (CanPlaceTower(center, map, towerDef, start))
            return center;

        IntVec3 best = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        foreach (IntVec3 cell in CellRect.WholeMap(map))
        {
            int distance = cell.DistanceToSquared(center);
            if (distance < bestDistance && CanPlaceTower(cell, map, towerDef, start))
            {
                best = cell;
                bestDistance = distance;
            }
        }

        return best;
    }

    private static bool CanPlaceTower(IntVec3 center, Map map, ThingDef towerDef, IntVec3 start)
    {
        CellRect footprint = GenAdj.OccupiedRect(center, Rot4.North, towerDef.size);
        CellRect perimeter = footprint.ExpandedBy(1);
        if (!perimeter.InBounds(map) || footprint.Contains(start) ||
            !GenConstruct.CanBuildOnTerrain(towerDef, center, map, Rot4.North))
        {
            return false;
        }

        foreach (IntVec3 cell in footprint)
        {
            if (cell.InNoBuildEdgeArea(map) || cell.Roofed(map))
                return false;

            foreach (Thing thing in cell.GetThingList(map))
            {
                if (thing is Building || thing is Pawn || thing is Skyfaller || thing.def.IsBlueprint ||
                    (thing.def.category == ThingCategory.Item && GenSpawn.SpawningWipes(towerDef, thing.def)))
                {
                    return false;
                }
            }
        }

        foreach (IntVec3 cell in perimeter.EdgeCells)
        {
            bool sharesSide = (cell.x >= footprint.minX && cell.x <= footprint.maxX) ||
                              (cell.z >= footprint.minZ && cell.z <= footprint.maxZ);
            if (sharesSide && cell.Standable(map) && (!start.IsValid ||
                map.reachability.CanReach(start, cell, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors))))
            {
                return true;
            }
        }

        return false;
    }
}
