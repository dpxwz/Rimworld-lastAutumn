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
    SwitchThePrince = 3
}

public enum Project144RouteMode
{
    None = 0,
    KingdomAmbush,
    RebelAssault,
    BetrayKingdom,
    BetrayRebels
}

public enum Project144EntryVariant
{
    None = 0,
    EntryA,
    EntryB,
    EntryC,
    EntryD
}

public enum Project144EndgameTrack
{
    Unresolved = 0,
    Kingdom,
    Rebel,
    Neutral
}

public enum Project144WorldOutcome
{
    Unknown = 0,
    KingdomWon,
    RebelsWon,
    Destroyed
}

public enum Project144ResolutionKind
{
    None = 0,
    SkippedEntryD,
    DeclinedByPlayer,
    ExpiredChapter5,
    CancelledPreEntryHostility,
    VictoryA,
    VictoryB,
    VictoryC1_Full,
    VictoryC1_Premature,
    VictoryC2,
    FailedDefendersWiped,
    FailedRebelsWiped,
    FailedTowerDestroyed,
    FailedFriendlyHostile,
    FailedAbandoned
}

public enum Project144BetrayalFlag
{
    None = 0,
    BetrayedKingdom,
    BetrayedRebels
}

public enum FactionPowerShift
{
    Weakened = -1,
    Normal = 0,
    Empowered = 1
}

public sealed class LastAutumnCampaign : GameComponent
{
    private const int WeatherDetectionDelayTicks = 7 * GenDate.TicksPerDay;
    private const int DeserterQuestDelayTicks = 3 * GenDate.TicksPerDay;
    private const int WinterTaxDelayTicks = 7 * GenDate.TicksPerDay;
    // Placeholder delay for Chapter 3 Snake in the Nest (Project 141) trigger.
    private const int Project141DelayTicks = 2 * GenDate.TicksPerDay;
    private const int SnowpiercerDelayTicks = 7 * GenDate.TicksPerDay;
    // Placeholder delays / penalties for Project 144 Chapter 4 trigger & Chapter 5 cutoff.
    internal const int Project144PostSnowpiercerDelayTicks = 3 * GenDate.TicksPerDay;
    internal const int Project144Chapter4FallbackDelayTicks = 15 * GenDate.TicksPerDay;
    internal const int Project144Chapter5ExpiredAcceptedGoodwillPenalty = 20;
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
    private bool kingdomRadioBootSeen;
    private bool rebelRadioBootSeen;
    private int nextKingdomQuestTick;
    private List<QuestScriptDef> recentKingdomQuests = new List<QuestScriptDef>();
    private int nextFreeBasicRecruitTick;
    private int nextFreeKingdomCaravanTick;
    private KingdomRecruitOffer activeBasicOffer;
    private KingdomRecruitOffer activeAdvancedOffer;
    private List<PendingRecruitArrival> pendingRecruitArrivals = new List<PendingRecruitArrival>();
    private List<PendingBoilerSparesReturn> pendingBoilerSparesReturns = new List<PendingBoilerSparesReturn>();
    private List<PendingSnakeInTheNestDrop> pendingSnakeInTheNestDrops = new List<PendingSnakeInTheNestDrop>();
    private bool mineralProspectingIssued;
    private bool mineralProspectingPending;
    private bool weatherDetectionIssued;
    private bool weatherDetectionPending;
    private bool weatherProbeUnlocked;
    private int deserterQuestTick = -1;
    private bool deserterQuestIssued;
    private int winterTaxTick = -1;
    private bool winterTaxIssued;
    private int project141Tick = -1;
    private bool project141Issued;
    private bool project141Pending;
    private int snowpiercerTick = -1;
    private bool snowpiercerIssued;
    private int chapter5WhiteoutTick = -1;
    private bool chapter5WhiteoutTriggered;
    private Chapter5Director chapter5Director;
    internal Chapter5Director Director => chapter5Director;
    public Chapter5Branch WhiteoutBranch => chapter5Director?.Branch ?? Chapter5Branch.None;
    public Chapter5Ending WhiteoutEnding => chapter5Director?.Outcome ?? Chapter5Ending.None;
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
    private bool project144TriggerEvaluated;
    private bool project144Resolved;
    private int project144Chapter4EnteredTick = -1;
    private int project144SnowpiercerEndedTick = -1;
    private Project144EntryVariant project144EntryVariant;
    private bool project144RebelOfferDeclinedInEntryC;
    private Project144RouteMode project144ChosenRoute;
    private Project144EndgameTrack project144EndgameTrack;
    private Project144WorldOutcome project144WorldOutcome;
    private Project144ResolutionKind project144ResolutionKind;
    private Project144BetrayalFlag project144BetrayalFlag;
    private FactionPowerShift project144KingdomPowerShift = FactionPowerShift.Normal;
    private FactionPowerShift project144RebelPowerShift = FactionPowerShift.Normal;
    private bool project144PlayerViolatedHoldFire;
    private bool project144DowngradedByPostVictoryHostility;
    private bool kingdomPermanentlyHostileToPlayer;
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

    internal bool TryBeginRadioBoot(bool rebel)
    {
        ref bool seen = ref (rebel ? ref rebelRadioBootSeen : ref kingdomRadioBootSeen);
        if (seen)
            return false;
        seen = true;
        return true;
    }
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
    public bool Project144TriggerEvaluated => project144TriggerEvaluated;
    public bool Project144Resolved => project144Resolved;
    public Project144EntryVariant Project144EntryVariant => project144EntryVariant;
    internal bool Project144RebelOfferDeclinedInEntryC => project144RebelOfferDeclinedInEntryC;
    public Project144RouteMode Project144ChosenRoute => project144ChosenRoute;
    public Project144EndgameTrack Project144EndgameTrack => project144EndgameTrack;
    public Project144WorldOutcome Project144WorldOutcome => project144WorldOutcome;
    public Project144ResolutionKind Project144ResolutionKind => project144ResolutionKind;
    public Project144BetrayalFlag Project144BetrayalFlag => project144BetrayalFlag;
    public FactionPowerShift Project144KingdomPowerShift => project144KingdomPowerShift;
    public FactionPowerShift Project144RebelPowerShift => project144RebelPowerShift;
    public bool Project144PlayerViolatedHoldFire => project144PlayerViolatedHoldFire;
    public bool Project144DowngradedByPostVictoryHostility => project144DowngradedByPostVictoryHostility;
    public Project144EndgameTrack EffectiveProject144EndgameTrack
    {
        get
        {
            if (project144EndgameTrack == Project144EndgameTrack.Kingdom && KingdomIsHostile)
                return Project144EndgameTrack.Neutral;
            if (project144EndgameTrack == Project144EndgameTrack.Rebel && RebelsAreHostile)
                return Project144EndgameTrack.Neutral;
            return project144EndgameTrack;
        }
    }
    internal bool KingdomPermanentlyHostileToPlayer => kingdomPermanentlyHostileToPlayer;
    internal bool RebelPermanentlyHostileToPlayer => rebelPermanentlyHostileToPlayer;

    // Main rebel chain unlocks in linear order; Switch the Prince unlocks as a parallel side branch
    // after Ghost Parcel completes and remains offerable before Chapter 3.
    internal List<RebelQuestOfferKind> GetOfferableRebelQuests()
    {
        var offerable = new List<RebelQuestOfferKind>(2);
        if (RebelsAreHostile)
            return offerable;

        if (!ghostParcelIssued)
        {
            if (LastAutumnDefs.LastAutumn_GhostParcel != null)
                offerable.Add(RebelQuestOfferKind.GhostParcel);
            return offerable;
        }

        if (!ghostParcelCompleted)
            return offerable;

        if (!grayAccompliceResolved)
        {
            if (grayAccompliceIssued && !HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_GrayAccomplice))
            {
                grayAccompliceResolved = true;
                EnsureWhoIsTheMoleScheduled();
            }
        }

        if (grayAccompliceResolved)
        {
            if (!blindSpotRelayIssued)
            {
                if (LastAutumnDefs.LastAutumn_BlindSpotRelay != null)
                    offerable.Add(RebelQuestOfferKind.BlindSpotRelay);
            }
            else if (!blindSpotRelayResolved && !HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_BlindSpotRelay))
            {
                blindSpotRelayResolved = true;
            }
        }

        if (!switchThePrinceIssued && currentChapter != null && currentChapter.number < 3 &&
            LastAutumnDefs.LastAutumn_SwitchThePrince != null)
        {
            offerable.Add(RebelQuestOfferKind.SwitchThePrince);
        }

        return offerable;
    }

    internal RebelQuestOfferKind GetNextOfferableRebelQuest()
    {
        List<RebelQuestOfferKind> offerable = GetOfferableRebelQuests();
        return offerable.Count > 0 ? offerable[0] : RebelQuestOfferKind.None;
    }

    internal static bool IsProject141QuestDef(QuestScriptDef def) =>
        def != null &&
        (def == LastAutumnDefs.LastAutumn_Project141Recovery ||
         def == LastAutumnDefs.LastAutumn_Project141RecoveryA2 ||
         def == LastAutumnDefs.LastAutumn_Project141RecoveryB ||
         def == LastAutumnDefs.LastAutumn_Project141RecoveryC);

    internal bool IsProject141RecoveryCompleted()
    {
        if (Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && IsProject141QuestDef(quest.root) && quest.State == QuestState.EndedSuccess)
                return true;
        }

        return false;
    }

    internal bool IsGrayAccompliceSucceeded()
    {
        if (grayAccompliceSucceeded)
            return true;

        QuestScriptDef grayDef = LastAutumnDefs.LastAutumn_GrayAccomplice;
        if (grayDef == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == grayDef && quest.State == QuestState.EndedSuccess)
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
        GetOfferableRebelQuests().Contains(RebelQuestOfferKind.GhostParcel);

    internal bool CanOfferBlindSpotRelayQuest() =>
        GetOfferableRebelQuests().Contains(RebelQuestOfferKind.BlindSpotRelay);

    internal bool CanOfferSwitchThePrinceQuest() =>
        GetOfferableRebelQuests().Contains(RebelQuestOfferKind.SwitchThePrince);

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
        if (project144Resolved)
            return true;

        if (Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null &&
                (quest.root == LastAutumnDefs.LastAutumn_Project144Raid ||
                 quest.root == LastAutumnDefs.LastAutumn_Project144Kingdom) &&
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

    internal bool AreRebelsQualifiedForProject144(bool requireAlly = true)
    {
        if (RebelsAreHostile)
            return false;

        Faction rebels = FindRebelFaction();
        if (rebels == null)
            return false;

        if (requireAlly && rebels.PlayerRelationKind != FactionRelationKind.Ally)
            return false;

        if (!grayAccompliceResolved && grayAccompliceIssued &&
            !HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_GrayAccomplice))
        {
            grayAccompliceResolved = true;
            EnsureWhoIsTheMoleScheduled();
        }

        if (!blindSpotRelayResolved && blindSpotRelayIssued &&
            !HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_BlindSpotRelay))
        {
            blindSpotRelayResolved = true;
        }

        if (!ghostParcelCompleted || !grayAccompliceResolved || !blindSpotRelayResolved)
            return false;

        if (switchThePrinceIssued && HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_SwitchThePrince))
            return false;

        return true;
    }

    private bool HasActiveNonDebugSnowpiercerQuest() =>
        HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_Snowpiercer) ||
        HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_SnowpiercerRebel) ||
        HasActiveNonDebugQuest(LastAutumnDefs.LastAutumn_SnowpiercerIntercept);

    private void TryEvaluateProject144Trigger()
    {
        if (Find.TickManager.TicksGame % 30 != 0)
            return;

        if (!ScenPart_LastAutumn.IsEnabled || project144TriggerEvaluated || project144Resolved)
            return;

        if (currentChapter?.number != 4)
            return;

        int ticks = Find.TickManager.TicksGame;
        if (project144Chapter4EnteredTick < 0)
            project144Chapter4EnteredTick = ticks;

        // Primary trigger path: Snowpiercer issued and all non-debug Snowpiercer quests settled + delay.
        if (snowpiercerIssued && !HasActiveNonDebugSnowpiercerQuest())
        {
            if (project144SnowpiercerEndedTick < 0)
                project144SnowpiercerEndedTick = ticks;

            if (ticks >= project144SnowpiercerEndedTick + Project144PostSnowpiercerDelayTicks)
            {
                TriggerProject144Automatic();
                return;
            }
        }

        // Fallback trigger path: Chapter 4 elapsed >= fallback delay.
        if (ticks >= project144Chapter4EnteredTick + Project144Chapter4FallbackDelayTicks)
            TriggerProject144Automatic();
    }

    internal void TriggerProject144Automatic(Map preferredMap = null)
    {
        if (project144TriggerEvaluated || project144Resolved)
            return;

        bool kingdomNonHostile = !KingdomIsHostile;
        bool rebelsQualified = AreRebelsQualifiedForProject144();

        Project144EntryVariant variant;
        if (kingdomNonHostile && !rebelsQualified)
            variant = Project144EntryVariant.EntryA;
        else if (!kingdomNonHostile && rebelsQualified)
            variant = Project144EntryVariant.EntryB;
        else if (kingdomNonHostile && rebelsQualified)
            variant = Project144EntryVariant.EntryC;
        else
            variant = Project144EntryVariant.EntryD;

        TriggerProject144Entry(variant, preferredMap);
    }

    internal bool TriggerProject144Entry(Project144EntryVariant variant, Map preferredMap = null, bool resetForDebug = false)
    {
        Map map = preferredMap ?? tower?.Map ?? Find.AnyPlayerHomeMap;
        if (map == null && variant != Project144EntryVariant.EntryD)
            return false;

        if (resetForDebug)
            ResetProject144StateForDebug();

        if (project144TriggerEvaluated || project144Resolved)
            return false;

        project144TriggerEvaluated = true;
        project144EntryVariant = variant;
        project144RebelOfferDeclinedInEntryC = false;

        switch (variant)
        {
            case Project144EntryVariant.EntryA:
            {
                Quest q = GenerateProject144OfferQuest(
                    LastAutumnDefs.LastAutumn_Project144Kingdom,
                    Project144RouteMode.KingdomAmbush,
                    Project144EntryVariant.EntryA,
                    map);
                if (q != null)
                    project144RaidIssued = true;
                return q != null;
            }

            case Project144EntryVariant.EntryB:
            {
                Quest q = GenerateProject144OfferQuest(
                    LastAutumnDefs.LastAutumn_Project144Raid,
                    Project144RouteMode.RebelAssault,
                    Project144EntryVariant.EntryB,
                    map);
                if (q != null)
                    project144RaidIssued = true;
                return q != null;
            }

            case Project144EntryVariant.EntryC:
            {
                Quest qKingdom = GenerateProject144OfferQuest(
                    LastAutumnDefs.LastAutumn_Project144Kingdom,
                    Project144RouteMode.KingdomAmbush,
                    Project144EntryVariant.EntryC,
                    map);
                Quest qRebel = GenerateProject144OfferQuest(
                    LastAutumnDefs.LastAutumn_Project144Raid,
                    Project144RouteMode.RebelAssault,
                    Project144EntryVariant.EntryC,
                    map);
                if (qKingdom != null || qRebel != null)
                    project144RaidIssued = true;
                return qKingdom != null && qRebel != null;
            }

            case Project144EntryVariant.EntryD:
            {
                SendProject144EntryDBriefingAndSettle();
                return true;
            }

            default:
                return false;
        }
    }

    private void ResetProject144StateForDebug()
    {
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = quests.Count - 1; i >= 0; i--)
            {
                Quest q = quests[i];
                if (q != null &&
                    (q.State == QuestState.Ongoing || q.State == QuestState.NotYetAccepted) &&
                    q.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
                {
                    part.SilentCloseWithoutSettlement();
                }
            }
        }

        project144TriggerEvaluated = false;
        project144Resolved = false;
        project144EntryVariant = Project144EntryVariant.None;
        project144RebelOfferDeclinedInEntryC = false;
        project144ChosenRoute = Project144RouteMode.None;
        project144EndgameTrack = Project144EndgameTrack.Unresolved;
        project144WorldOutcome = Project144WorldOutcome.Unknown;
        project144ResolutionKind = Project144ResolutionKind.None;
        project144BetrayalFlag = Project144BetrayalFlag.None;
        project144KingdomPowerShift = FactionPowerShift.Normal;
        project144RebelPowerShift = FactionPowerShift.Normal;
        project144PlayerViolatedHoldFire = false;
        project144DowngradedByPostVictoryHostility = false;
    }

    private Quest GenerateProject144OfferQuest(
        QuestScriptDef questDef,
        Project144RouteMode routeMode,
        Project144EntryVariant entryVariant,
        Map map)
    {
        if (questDef == null || map == null)
            return null;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        slate.Set("project144RouteMode", routeMode);
        slate.Set("project144EntryVariant", entryVariant);

        if (!questDef.CanRun(slate, map))
            return null;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return null;

        // Keep NotYetAccepted with no auto-expiry; expiration is strictly handled on Chapter 5 entry.
        Find.QuestManager.Add(quest);
        if (!quest.hidden && (quest.root?.sendAvailableLetter ?? true))
            QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }

    private void SendProject144EntryDBriefingAndSettle()
    {
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144EntryDLetterLabel".Translate(),
            "LastAutumn_Project144EntryDLetterText".Translate(),
            LetterDefOf.NeutralEvent,
            LookTargets.Invalid,
            relatedFaction: FindKingdom());

        SettleProject144Outcome(
            Project144EndgameTrack.Neutral,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.SkippedEntryD,
            Project144BetrayalFlag.None,
            Project144RouteMode.None);
    }

    internal void NotifyProject144QuestAccepted(QuestPart_Project144Raid acceptedPart)
    {
        if (acceptedPart == null)
            return;

        project144RaidIssued = true;
        project144ChosenRoute = acceptedPart.RouteMode;

        // Entry C mutual exclusion: accepting one side silently closes the other pending offer.
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                Quest q = quests[i];
                if (q == null || q == acceptedPart.quest || q.State != QuestState.NotYetAccepted)
                    continue;

                if (q.TryGetFirstPartOfType(out QuestPart_Project144Raid otherPart))
                    otherPart.SilentCloseWithoutSettlement();
            }
        }
    }

    internal void NotifyProject144RouteSwitched(Project144RouteMode newRoute, Project144BetrayalFlag betrayalFlag)
    {
        project144ChosenRoute = newRoute;
        project144BetrayalFlag = betrayalFlag;
    }

    internal void NotifyProject144RebelOfferDeclined(QuestPart_Project144Raid declinedPart)
    {
        if (declinedPart == null)
            return;

        // Check if a pending Kingdom offer is still open (Entry C -> collapse to Entry A).
        QuestPart_Project144Raid pendingKingdomPart = FindPendingProject144Part(Project144RouteMode.KingdomAmbush);
        if (pendingKingdomPart != null && pendingKingdomPart != declinedPart)
        {
            project144RebelOfferDeclinedInEntryC = true;
            project144EntryVariant = Project144EntryVariant.EntryA;
            pendingKingdomPart.CollapseEntryVariant(Project144EntryVariant.EntryA);
            declinedPart.SilentCloseWithoutSettlement();

            Find.LetterStack?.ReceiveLetter(
                "LastAutumn_Project144DeclinedEntryCLabel".Translate(),
                "LastAutumn_Project144DeclinedEntryCText".Translate(),
                LetterDefOf.NeutralEvent,
                LookTargets.Invalid,
                relatedFaction: FindRebelFaction(),
                quest: pendingKingdomPart.quest);
            return;
        }

        // Entry B explicit decline: close quest, lock Kingdom permanently hostile, send aftermath briefing,
        // settle Rebel track (unless rebels are already hostile) + KingdomWon + DeclinedByPlayer.
        declinedPart.SilentCloseWithoutSettlement();
        LockKingdomPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_Project144ReinforcementsTriggered);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_Project144DeclinedEntryBLabel".Translate(),
            "LastAutumn_Project144DeclinedEntryBText".Translate(),
            LetterDefOf.NeutralEvent,
            LookTargets.Invalid,
            relatedFaction: FindRebelFaction(),
            quest: declinedPart.quest);

        SettleProject144Outcome(
            RebelsAreHostile ? Project144EndgameTrack.Neutral : Project144EndgameTrack.Rebel,
            Project144WorldOutcome.KingdomWon,
            Project144ResolutionKind.DeclinedByPlayer,
            Project144BetrayalFlag.None,
            Project144RouteMode.RebelAssault);
    }

    private QuestPart_Project144Raid FindPendingProject144Part(Project144RouteMode expectedRoute)
    {
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests == null)
            return null;

        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q != null && q.State == QuestState.NotYetAccepted &&
                q.TryGetFirstPartOfType(out QuestPart_Project144Raid part) &&
                part.RouteMode == expectedRoute)
            {
                return part;
            }
        }
        return null;
    }

    internal QuestPart_Project144Raid FindSwitchableToC1Quest()
    {
        if (Find.QuestManager == null || RebelsAreHostile || currentChapter?.number >= 5 ||
            project144RebelOfferDeclinedInEntryC)
        {
            return null;
        }

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q != null && q.State == QuestState.Ongoing &&
                q.TryGetFirstPartOfType(out QuestPart_Project144Raid part) &&
                part.CanSwitchToC1)
            {
                return part;
            }
        }
        return null;
    }

    internal QuestPart_Project144Raid FindSwitchableToC2Quest()
    {
        if (Find.QuestManager == null || KingdomIsHostile || currentChapter?.number >= 5 ||
            project144RebelOfferDeclinedInEntryC)
        {
            return null;
        }

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q != null && q.State == QuestState.Ongoing &&
                q.TryGetFirstPartOfType(out QuestPart_Project144Raid part) &&
                part.CanSwitchToC2)
            {
                return part;
            }
        }
        return null;
    }

    internal QuestPart_Project144Raid FindDeclinablePendingRebelProject144Quest()
    {
        if (Find.QuestManager == null || currentChapter?.number >= 5)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q != null && q.State == QuestState.NotYetAccepted &&
                q.TryGetFirstPartOfType(out QuestPart_Project144Raid part) &&
                part.CanExplicitlyDecline)
            {
                return part;
            }
        }
        return null;
    }

    private void TickProject144PreEntryCollapse()
    {
        if (Find.TickManager.TicksGame % 30 != 0 || Find.QuestManager == null || project144Resolved)
            return;

        QuestPart_Project144Raid pendingKingdom = null;
        QuestPart_Project144Raid pendingRebel = null;
        QuestPart_Project144Raid ongoingPreEntry = null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest q = quests[i];
            if (q == null || !q.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
                continue;

            if (q.State == QuestState.NotYetAccepted)
            {
                if (part.RouteMode == Project144RouteMode.KingdomAmbush)
                    pendingKingdom = part;
                else if (part.RouteMode == Project144RouteMode.RebelAssault)
                    pendingRebel = part;
            }
            else if (q.State == QuestState.Ongoing && !part.HasEnteredSiteMap)
            {
                ongoingPreEntry = part;
            }
        }

        // Case 1: Entry C, neither side accepted yet.
        if (pendingKingdom != null && pendingRebel != null)
        {
            bool kingdomHostile = KingdomIsHostile;
            Faction rebels = FindRebelFaction();
            bool rebelsDisqualified = RebelsAreHostile ||
                rebels == null ||
                rebels.PlayerRelationKind != FactionRelationKind.Ally;

            if (kingdomHostile && rebelsDisqualified)
            {
                pendingKingdom.SilentCloseWithoutSettlement();
                pendingRebel.SilentCloseWithoutSettlement();
                SendProject144EntryDBriefingAndSettle();
            }
            else if (kingdomHostile)
            {
                pendingKingdom.SilentCloseWithoutSettlement();
                project144EntryVariant = Project144EntryVariant.EntryB;
                pendingRebel.CollapseEntryVariant(Project144EntryVariant.EntryB);
            }
            else if (rebelsDisqualified)
            {
                pendingRebel.SilentCloseWithoutSettlement();
                project144EntryVariant = Project144EntryVariant.EntryA;
                pendingKingdom.CollapseEntryVariant(Project144EntryVariant.EntryA);
            }
            return;
        }

        // Case 2: Single pending (NotYetAccepted) quest.
        if (pendingKingdom != null && KingdomIsHostile)
        {
            pendingKingdom.AbortPreEntryHostility();
            return;
        }
        if (pendingRebel != null && RebelsAreHostile)
        {
            pendingRebel.AbortPreEntryHostility();
            return;
        }

        // Case 3: Accepted quest, before entering the Project 144 map.
        if (ongoingPreEntry != null)
        {
            switch (ongoingPreEntry.RouteMode)
            {
                case Project144RouteMode.KingdomAmbush:
                    if (KingdomIsHostile)
                        ongoingPreEntry.AbortPreEntryHostility();
                    break;

                case Project144RouteMode.RebelAssault:
                    if (RebelsAreHostile)
                        ongoingPreEntry.AbortPreEntryHostility();
                    break;

                case Project144RouteMode.BetrayKingdom:
                    if (RebelsAreHostile)
                        ongoingPreEntry.AbortPreEntryHostility();
                    else if (KingdomIsHostile)
                        ongoingPreEntry.DowngradeC1ToPureBPreEntry();
                    break;

                case Project144RouteMode.BetrayRebels:
                    if (KingdomIsHostile)
                        ongoingPreEntry.AbortPreEntryHostility();
                    else if (RebelsAreHostile)
                        ongoingPreEntry.DowngradeC2ToPureAPreEntry();
                    break;
            }
        }
    }

    internal void SettleProject144Outcome(
        Project144EndgameTrack endgameTrack,
        Project144WorldOutcome worldOutcome,
        Project144ResolutionKind resolutionKind,
        Project144BetrayalFlag betrayalFlag,
        Project144RouteMode chosenRoute,
        bool playerViolatedHoldFire = false)
    {
        if (project144Resolved)
            return;

        project144TriggerEvaluated = true;
        project144Resolved = true;
        project144ChosenRoute = chosenRoute;
        project144EndgameTrack = endgameTrack;
        project144WorldOutcome = worldOutcome;
        project144ResolutionKind = resolutionKind;
        project144BetrayalFlag = betrayalFlag;
        (project144KingdomPowerShift, project144RebelPowerShift) =
            ResolveProject144PowerShifts(chosenRoute, resolutionKind);
        if (playerViolatedHoldFire)
            project144PlayerViolatedHoldFire = true;
    }

    internal static (FactionPowerShift kingdom, FactionPowerShift rebels) ResolveProject144PowerShifts(
        Project144RouteMode chosenRoute,
        Project144ResolutionKind resolutionKind)
    {
        switch (resolutionKind)
        {
            case Project144ResolutionKind.VictoryA:
            case Project144ResolutionKind.VictoryC2:
            case Project144ResolutionKind.DeclinedByPlayer:
            case Project144ResolutionKind.SkippedEntryD:
            case Project144ResolutionKind.ExpiredChapter5:
            case Project144ResolutionKind.CancelledPreEntryHostility:
            case Project144ResolutionKind.FailedRebelsWiped:
                return (FactionPowerShift.Empowered, FactionPowerShift.Weakened);

            case Project144ResolutionKind.VictoryB:
            case Project144ResolutionKind.VictoryC1_Full:
            case Project144ResolutionKind.FailedDefendersWiped:
                return (FactionPowerShift.Weakened, FactionPowerShift.Empowered);

            case Project144ResolutionKind.VictoryC1_Premature:
                return (FactionPowerShift.Normal, FactionPowerShift.Empowered);

            case Project144ResolutionKind.FailedTowerDestroyed:
                return (FactionPowerShift.Weakened, FactionPowerShift.Weakened);

            case Project144ResolutionKind.FailedAbandoned:
                return chosenRoute is Project144RouteMode.KingdomAmbush or Project144RouteMode.BetrayRebels
                    ? (FactionPowerShift.Weakened, FactionPowerShift.Empowered)
                    : (FactionPowerShift.Empowered, FactionPowerShift.Weakened);

            case Project144ResolutionKind.FailedFriendlyHostile:
                return chosenRoute is Project144RouteMode.KingdomAmbush or Project144RouteMode.BetrayRebels
                    ? (FactionPowerShift.Normal, FactionPowerShift.Weakened)
                    : (FactionPowerShift.Empowered, FactionPowerShift.Weakened);

            default:
                return (FactionPowerShift.Normal, FactionPowerShift.Normal);
        }
    }

    internal void MarkProject144HoldFireViolated()
    {
        project144PlayerViolatedHoldFire = true;
    }

    internal void ReconcileProject144PostVictoryHostility()
    {
        if (!project144Resolved)
            return;

        if (project144EndgameTrack == Project144EndgameTrack.Kingdom && KingdomIsHostile)
        {
            project144EndgameTrack = Project144EndgameTrack.Neutral;
            project144DowngradedByPostVictoryHostility = true;
        }
        else if (project144EndgameTrack == Project144EndgameTrack.Rebel && RebelsAreHostile)
        {
            project144EndgameTrack = Project144EndgameTrack.Neutral;
            project144DowngradedByPostVictoryHostility = true;
        }
    }

    internal string FormatProject144PersistentFlagsSummary()
    {
        return
            $"=== Project 144 Persistent Flags ===\n" +
            $"TriggerEvaluated: {project144TriggerEvaluated}\n" +
            $"Resolved: {project144Resolved}\n" +
            $"EntryVariant: {project144EntryVariant}\n" +
            $"ChosenRoute: {project144ChosenRoute}\n" +
            $"EndgameTrack (stored): {project144EndgameTrack}\n" +
            $"EffectiveEndgameTrack: {EffectiveProject144EndgameTrack}\n" +
            $"WorldOutcome: {project144WorldOutcome}\n" +
            $"ResolutionKind: {project144ResolutionKind}\n" +
            $"BetrayalFlag: {project144BetrayalFlag}\n" +
            $"KingdomPowerShift: {project144KingdomPowerShift}\n" +
            $"RebelPowerShift: {project144RebelPowerShift}\n" +
            $"PlayerViolatedHoldFire: {project144PlayerViolatedHoldFire}\n" +
            $"DowngradedByPostVictoryHostility: {project144DowngradedByPostVictoryHostility}\n" +
            $"KingdomIsHostile: {KingdomIsHostile} (PermLocked={kingdomPermanentlyHostileToPlayer})\n" +
            $"RebelsAreHostile: {RebelsAreHostile} (PermLocked={rebelPermanentlyHostileToPlayer})";
    }

    internal void LockKingdomPermanentlyHostileToPlayer(HistoryEventDef reason = null)
    {
        Faction kingdom = GetOrCreateKingdom();
        if (kingdom != null && !kingdom.IsPlayer && Faction.OfPlayer != null)
        {
            // Trigger vanilla hostility transition & notifications before locking goodwill changes.
            if (!kingdomPermanentlyHostileToPlayer && !kingdom.HostileTo(Faction.OfPlayer))
            {
                Faction.OfPlayer.TryAffectGoodwillWith(
                    kingdom,
                    -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                    canSendMessage: true,
                    canSendHostilityLetter: true,
                    reason: reason);
                if (!kingdom.HostileTo(Faction.OfPlayer))
                {
                    Faction.OfPlayer.TryAffectGoodwillWith(
                        kingdom,
                        -QuestNode_Project144Raid.RadioExposedKingdomGoodwillPenalty,
                        canSendMessage: false,
                        canSendHostilityLetter: false,
                        reason: reason);
                }
            }
            else if (reason != null && !kingdomPermanentlyHostileToPlayer)
            {
                Find.HistoryEventsManager?.RecordEvent(new HistoryEvent(reason));
            }
        }

        kingdomPermanentlyHostileToPlayer = true;
        if (kingdom != null && Faction.OfPlayer != null)
            PermanentEnemyFactions.EnforceHostileRelation(kingdom, Faction.OfPlayer);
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
        bool handledAnyQuest = false;
        if (quests != null)
        {
            for (int i = 0; i < quests.Count; i++)
            {
                Quest quest = quests[i];
                if (quest != null &&
                    (quest.State == QuestState.Ongoing || quest.State == QuestState.NotYetAccepted) &&
                    quest.TryGetFirstPartOfType(out QuestPart_Project144Raid part))
                {
                    part.NotifyChapter5Expired(sendLetter: !handledAnyQuest);
                    handledAnyQuest = true;
                }
            }
        }

        if (!project144Resolved && ScenPart_LastAutumn.IsEnabled)
        {
            SettleProject144Outcome(
                Project144EndgameTrack.Neutral,
                Project144WorldOutcome.KingdomWon,
                Project144ResolutionKind.ExpiredChapter5,
                project144BetrayalFlag,
                project144ChosenRoute);

            if (!handledAnyQuest && !project144RaidIssued)
            {
                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_Project144ExpiredChapter5Label".Translate(),
                    "LastAutumn_Project144ExpiredChapter5SkippedText".Translate(),
                    LetterDefOf.NeutralEvent,
                    LookTargets.Invalid);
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
        else if (choice == RebelContactChoice.CutOff)
        {
            LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_RebelContactCutOffHostile);
            Messages.Message("LastAutumn_RebelContactCutOffHostileMessage".Translate(), MessageTypeDefOf.NegativeEvent);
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
    internal List<PendingSnakeInTheNestDrop> PendingSnakeInTheNestDrops => pendingSnakeInTheNestDrops;
    internal void AddPendingBoilerSparesReturn(PendingBoilerSparesReturn pending)
    {
        if (pending != null)
            pendingBoilerSparesReturns.Add(pending);
    }
    internal void AddPendingSnakeInTheNestDrop(PendingSnakeInTheNestDrop pending)
    {
        if (pending != null)
            pendingSnakeInTheNestDrops.Add(pending);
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
    internal static bool KingdomIsAlly => FindKingdom()?.PlayerRelationKind == FactionRelationKind.Ally;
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
        Scribe_Values.Look(ref kingdomRadioBootSeen, "kingdomRadioBootSeen");
        Scribe_Values.Look(ref rebelRadioBootSeen, "rebelRadioBootSeen");
        Scribe_Values.Look(ref nextKingdomQuestTick, "nextKingdomQuestTick");
        Scribe_Collections.Look(ref recentKingdomQuests, "recentKingdomQuests", LookMode.Def);
        Scribe_Values.Look(ref nextFreeBasicRecruitTick, "nextFreeBasicRecruitTick");
        Scribe_Values.Look(ref nextFreeKingdomCaravanTick, "nextFreeKingdomCaravanTick");
        Scribe_Deep.Look(ref activeBasicOffer, "activeBasicOffer");
        Scribe_Deep.Look(ref activeAdvancedOffer, "activeAdvancedOffer");
        Scribe_Collections.Look(ref pendingRecruitArrivals, "pendingRecruitArrivals", LookMode.Deep);
        Scribe_Collections.Look(ref pendingBoilerSparesReturns, "pendingBoilerSparesReturns", LookMode.Deep);
        Scribe_Collections.Look(ref pendingSnakeInTheNestDrops, "pendingSnakeInTheNestDrops", LookMode.Deep);
        Scribe_Values.Look(ref mineralProspectingIssued, "mineralProspectingIssued");
        Scribe_Values.Look(ref weatherDetectionIssued, "weatherDetectionIssued");
        Scribe_Values.Look(ref weatherProbeUnlocked, "weatherProbeUnlocked");
        Scribe_Values.Look(ref deserterQuestTick, "deserterQuestTick", -1);
        Scribe_Values.Look(ref deserterQuestIssued, "deserterQuestIssued");
        Scribe_Values.Look(ref winterTaxTick, "winterTaxTick", -1);
        Scribe_Values.Look(ref winterTaxIssued, "winterTaxIssued");
        Scribe_Values.Look(ref project141Tick, "project141Tick", -1);
        Scribe_Values.Look(ref project141Issued, "project141Issued");
        Scribe_Values.Look(ref project141Pending, "project141Pending");
        Scribe_Values.Look(ref snowpiercerTick, "snowpiercerTick", -1);
        Scribe_Values.Look(ref snowpiercerIssued, "snowpiercerIssued");
        Scribe_Values.Look(ref chapter5WhiteoutTick, "chapter5WhiteoutTick", -1);
        Scribe_Values.Look(ref chapter5WhiteoutTriggered, "chapter5WhiteoutTriggered");
        Scribe_Deep.Look(ref chapter5Director, "chapter5Director");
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
        Scribe_Values.Look(ref project144TriggerEvaluated, "project144TriggerEvaluated");
        Scribe_Values.Look(ref project144Resolved, "project144Resolved");
        Scribe_Values.Look(ref project144Chapter4EnteredTick, "project144Chapter4EnteredTick", -1);
        Scribe_Values.Look(ref project144SnowpiercerEndedTick, "project144SnowpiercerEndedTick", -1);
        Scribe_Values.Look(ref project144EntryVariant, "project144EntryVariant", Project144EntryVariant.None);
        Scribe_Values.Look(ref project144RebelOfferDeclinedInEntryC, "project144RebelOfferDeclinedInEntryC");
        Scribe_Values.Look(ref project144ChosenRoute, "project144ChosenRoute", Project144RouteMode.None);
        Scribe_Values.Look(ref project144EndgameTrack, "project144EndgameTrack", Project144EndgameTrack.Unresolved);
        Scribe_Values.Look(ref project144WorldOutcome, "project144WorldOutcome", Project144WorldOutcome.Unknown);
        Scribe_Values.Look(ref project144ResolutionKind, "project144ResolutionKind", Project144ResolutionKind.None);
        Scribe_Values.Look(ref project144BetrayalFlag, "project144BetrayalFlag", Project144BetrayalFlag.None);
        Scribe_Values.Look(ref project144KingdomPowerShift, "project144KingdomPowerShift", FactionPowerShift.Normal);
        Scribe_Values.Look(ref project144RebelPowerShift, "project144RebelPowerShift", FactionPowerShift.Normal);
        Scribe_Values.Look(ref project144PlayerViolatedHoldFire, "project144PlayerViolatedHoldFire");
        Scribe_Values.Look(ref project144DowngradedByPostVictoryHostility, "project144DowngradedByPostVictoryHostility");
        Scribe_Values.Look(ref kingdomPermanentlyHostileToPlayer, "kingdomPermanentlyHostileToPlayer");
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
            pendingSnakeInTheNestDrops ??= new List<PendingSnakeInTheNestDrop>();
            pendingSnakeInTheNestDrops.RemoveAll(d => d == null);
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

            if ((quest.root == LastAutumnDefs.LastAutumn_Project144Raid ||
                 quest.root == LastAutumnDefs.LastAutumn_Project144Kingdom) &&
                !IsDebugTriggeredQuest(quest))
            {
                project144RaidIssued = true;
                project144TriggerEvaluated = true;
            }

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

            if (IsProject141QuestDef(quest.root) && !IsDebugTriggeredQuest(quest))
            {
                project141Issued = true;
                project141Pending = false;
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

        if (rebelContactChoice == RebelContactChoice.CutOff && !rebelPermanentlyHostileToPlayer)
            LockRebelsPermanentlyHostileToPlayer(LastAutumnDefs.LastAutumn_RebelContactCutOffHostile);

        if (rebelContactChoice == RebelContactChoice.Accepted || rebelDeliveryIssued ||
            ghostParcelIssued || grayAccompliceIssued || blindSpotRelayIssued ||
            switchThePrinceIssued || project144RaidIssued || rebelPermanentlyHostileToPlayer ||
            whoIsTheMoleTriggered)
        {
            EnsureRebelGoodwillEnabled(FindRebelFaction());
        }

        if (rebelPermanentlyHostileToPlayer || kingdomPermanentlyHostileToPlayer)
            PermanentEnemyFactions.EnforceAllHostileRelations();

        if (currentChapter?.number >= 5)
            ExpireActiveProject144QuestsForChapter5();

        if (ghostParcelCompleted && !grayAccompliceIssued && !grayAccompliceResolved && grayAccompliceTick < 0)
        {
            grayAccompliceTick = Find.TickManager.TicksGame;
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
        if (!project141Issued && currentChapter?.number == 3 && project141Tick < 0)
            project141Tick = Find.TickManager.TicksGame + Project141DelayTicks;
        if (!project141Issued && currentChapter?.number >= 4)
            project141Pending = true;
        if (!snowpiercerIssued && snowpiercerTick < 0 && currentChapter?.number >= 4)
            snowpiercerTick = Find.TickManager.TicksGame + SnowpiercerDelayTicks;
        if (currentChapter?.number == 4 && project144Chapter4EnteredTick < 0 && !project144TriggerEvaluated)
            project144Chapter4EnteredTick = Find.TickManager.TicksGame;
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
        TryEvaluateProject144Trigger();
        TickProject144PreEntryCollapse();
        TryTriggerChapter5Whiteout();
        TryTriggerRebelDelivery();
        TryIssueGrayAccompliceQuest();
        TryRollWhoIsTheMoleQuest();
        TryTriggerKingdomCommissarSquad();
        KingdomRecruitmentUtility.ProcessPendingArrivals(this);
        BoilerSparesReturnUtility.ProcessPendingReturns(this);
        SnakeInTheNestDropUtility.ProcessPendingDrops(this);
    }

    private void TryTriggerKingdomCommissarSquad()
    {
        if (Find.TickManager.TicksGame % 60 != 0)
            return;

        if (KingdomCommissarUtility.IsKingdomHostileToPlayer())
        {
            KingdomCommissarUtility.HandleKingdomBecameHostile();
            return;
        }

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
        if (project141Issued)
            return;

        bool dueByTick = project141Tick >= 0 && Find.TickManager.TicksGame >= project141Tick;
        if (!project141Pending && !dueByTick)
            return;

        if ((tower?.Map ?? Find.AnyPlayerHomeMap) is not Map map)
            return;

        QuestScriptDef questDef = SelectProject141QuestDef();
        if (questDef == null)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!questDef.CanRun(slate, map))
            return;

        Quest quest = QuestGen.Generate(questDef, slate);
        if (quest == null)
            return;

        Find.QuestManager.Add(quest);
        project141Issued = true;
        project141Pending = false;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    private QuestScriptDef SelectProject141QuestDef()
    {
        if (!KingdomIsHostile)
        {
            return RebelsAreHostile
                ? LastAutumnDefs.LastAutumn_Project141Recovery
                : LastAutumnDefs.LastAutumn_Project141RecoveryA2;
        }

        if (!RebelsAreHostile && IsGrayAccompliceSucceeded())
            return LastAutumnDefs.LastAutumn_Project141RecoveryB;

        return LastAutumnDefs.LastAutumn_Project141RecoveryC;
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

    internal void BeginWhiteoutSchedule(Map map, Chapter5Branch branch, int elapsed = 0, bool demandSent = false)
    {
        if (chapter5Director != null) return;
        chapter5Director = new();
        chapter5Director.Start(this, map, branch, elapsed, demandSent);
    }

    internal void DebugStartWhiteout(Chapter5Branch branch)
    {
        if (!Prefs.DevMode || chapter5WhiteoutTriggered || tower?.Spawned != true) return;
        if (currentChapter?.number != 5) EnterChapter(LastAutumnDefs.LastAutumn_Chapter5);
        chapter5WhiteoutTick = Find.TickManager.TicksGame;
        TryTriggerChapter5Whiteout(branch);
    }

    private void TryTriggerChapter5Whiteout(Chapter5Branch branch = Chapter5Branch.None)
    {
        if (chapter5WhiteoutTriggered || chapter5WhiteoutTick < 0 ||
            Find.TickManager.TicksGame < chapter5WhiteoutTick ||
            currentChapter?.number is null or < 5)
        {
            return;
        }

        Map map = tower?.Map;
        IncidentDef incidentDef = LastAutumnDefs.ResolveWhiteoutIncidentDef();
        if (map == null || incidentDef?.Worker is not IncidentWorker_Whiteout worker)
            return;

        IncidentParms parms = StorytellerUtility.DefaultParmsNow(incidentDef.category, map);
        parms.forced = true;
        parms.bypassStorytellerSettings = true;

        if (worker.TryTriggerFromCampaign(parms))
        {
            chapter5WhiteoutTriggered = true;
            BeginWhiteoutSchedule(map, branch);
        }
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
        if (next.number == 3 && !project141Issued && project141Tick < 0)
            project141Tick = Find.TickManager.TicksGame + Project141DelayTicks;
        if (next.number >= 4 && !winterTaxIssued)
            winterTaxIssued = true;
        if (next.number >= 4)
        {
            whoIsTheMoleRetired = true;
            whoIsTheMoleNextRollTick = -1;
        }
        if (next.number == 4 && !project141Issued)
            project141Pending = true;
        if (next.number == 4 && project144Chapter4EnteredTick < 0)
            project144Chapter4EnteredTick = Find.TickManager.TicksGame;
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
