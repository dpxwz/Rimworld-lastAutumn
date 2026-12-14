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

public sealed class QuestNode_WhoIsTheMole : QuestNode
{
    internal const int InternCount = 4;
    internal const int Contribution = 12;
    internal const int RebelAlertDelayTicks = 12 * GenDate.TicksPerHour;
    internal const int MoleEscapedGoodwillPenalty = 40;
    internal const int FirstEspionageMinDelayTicks = 5 * GenDate.TicksPerHour;
    internal const int FirstEspionageMaxDelayTicks = 9 * GenDate.TicksPerHour;
    internal const int EspionageMinIntervalTicks = 8 * GenDate.TicksPerHour;
    internal const int EspionageMaxIntervalTicks = 15 * GenDate.TicksPerHour;
    internal const int EspionageRetryDelayTicks = 2 * GenDate.TicksPerHour;
    internal const int EspionageWorkDurationTicks = GenDate.TicksPerHour;

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.LastAutumn_AcademyIntern ?? LastAutumnDefs.RatkinColonist) != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int days = Rand.RangeInclusive(5, 7);

        PawnKindDef kind = LastAutumnDefs.LastAutumn_AcademyIntern ?? LastAutumnDefs.RatkinColonist;
        var lodgers = new List<Pawn>(InternCount);
        for (int i = 0; i < InternCount; i++)
        {
            Pawn intern = quest.GeneratePawn_NewTemp(kind, kingdom, map.Tile,
                mustBeCapableOfViolence: false, forceGenerateNewPawn: true, allowAddictions: false, allowPregnant: false);
            QuestNode_AcademyInterns.ClampInternSkills(intern);
            lodgers.Add(intern);
        }

        int moleIndex = Rand.Range(0, InternCount);
        Pawn mole = lodgers[moleIndex];
        var innocents = new List<Pawn>(InternCount - 1);
        for (int i = 0; i < lodgers.Count; i++)
        {
            if (i != moleIndex)
                innocents.Add(lodgers[i]);
        }

        quest.ExtraFaction(kingdom, lodgers, ExtraFactionType.HomeFaction);

        string innocentsTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("innocents");
        string moleTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("mole");
        for (int i = 0; i < innocents.Count; i++)
            QuestUtility.AddQuestTag(ref innocents[i].questTags, innocentsTag);
        QuestUtility.AddQuestTag(ref mole.questTags, moleTag);

        slate.Set("lodgers", lodgers);
        slate.Set("innocents", innocents);
        slate.Set("mole", mole);
        slate.Set("moleTag", moleTag);
        slate.Set("kingdom", kingdom);
        slate.Set("stayTicks", days * GenDate.TicksPerDay);
        slate.Set("stayDays", days);

        // Disguise initially as an ordinary Academy Interns hospitality quest.
        slate.Set("resolvedQuestName", "LastAutumn_AcademyInternsName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_AcademyInternsDescription".Translate(InternCount, days).RawText);
        slate.Set("arrivalLabel", "LastAutumn_AcademyInternsArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_AcademyInternsArrivalText".Translate(InternCount, days).RawText);
        slate.Set("pickupLabel", "LastAutumn_AcademyInternsPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_AcademyInternsPickupText".Translate().RawText);

        // Identical reward formula to QuestNode_AcademyInterns.
        float rewardValue = KingdomQuestRewards.CalculateHospitalityRewardValue(
            map, slate, guestCount: InternCount, days: days, perGuestDayValue: 25f, pointsScale: 0.20f, minRewardValue: 420f);
        string success = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");
        slate.Set("successSignal", success);
    }
}

public sealed class QuestNode_WhoIsTheMoleFinalize : QuestNode
{
    protected override bool TestRunInt(Slate slate) => true;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = slate.Get<Faction>("kingdom") ?? LastAutumnCampaign.GetOrCreateKingdom();
        Pawn mole = slate.Get<Pawn>("mole");
        List<Pawn> innocents = slate.Get<List<Pawn>>("innocents");
        string moleTag = slate.Get<string>("moleTag");
        Thing pickupShipThing = slate.Get<Thing>("pickupShipThing");
        TransportShip pickUpShip = slate.Get<TransportShip>("pickUpShip");

        // Add the mole tracker BEFORE quest end parts so SentSatisfied/SentUnsatisfied are processed prior to Cleanup.
        var tracker = quest.AddPart<QuestPart_WhoIsTheMole>();
        tracker.inSignalEnable = slate.Get<string>("inSignal");
        tracker.mapParent = map?.Parent;
        tracker.kingdom = kingdom;
        tracker.mole = mole;
        if (innocents != null)
            tracker.innocents.AddRange(innocents);
        tracker.pickupShipThing = pickupShipThing;
        tracker.pickUpShip = pickUpShip;
        tracker.stayDays = slate.Get("stayDays", 5);
        tracker.inSignalShuttleSentSatisfied = QuestGenUtility.HardcodedSignalWithQuestID("pickupShipThing.SentSatisfied");
        tracker.inSignalShuttleSentUnsatisfied = QuestGenUtility.HardcodedSignalWithQuestID("pickupShipThing.SentUnsatisfied");
        if (!string.IsNullOrEmpty(moleTag))
        {
            tracker.inSignalMoleLeftMap = moleTag + ".LeftMap";
            tracker.inSignalMoleBanished = moleTag + ".Banished";
            tracker.inSignalMoleLeftBehind = moleTag + ".LeftBehind";
            tracker.inSignalMoleArrested = moleTag + ".Arrested";
            tracker.inSignalMoleDestroyed = moleTag + ".Destroyed";
            tracker.inSignalMoleRanWild = moleTag + ".RanWild";
            tracker.inSignalMoleChangedFaction = moleTag + ".ChangedFaction";
        }

        string success = slate.Get<string>("successSignal") ?? "pickupShipThing.SentSatisfied";
        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);

        // Only the 3 innocent interns and the pickup shuttle can cause quest failure; nothing happening to the mole fails the quest.
        foreach (string failure in new[]
        {
            "innocents.Destroyed",
            "innocents.Arrested",
            "innocents.LeftMap",
            "innocents.LeftBehind",
            "innocents.SurgeryViolation",
            "innocents.RanWild",
            "pickupShipThing.Destroyed",
            "pickupShipThing.SentUnsatisfied",
            "pickupShipThing.LeftBehind"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }
}

public sealed class QuestPart_WhoIsTheMole : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal Pawn mole;
    internal List<Pawn> innocents = new List<Pawn>();
    internal Thing pickupShipThing;
    internal TransportShip pickUpShip;
    internal int stayDays = 5;

    internal string inSignalShuttleSentSatisfied;
    internal string inSignalShuttleSentUnsatisfied;
    internal string inSignalMoleLeftMap;
    internal string inSignalMoleBanished;
    internal string inSignalMoleLeftBehind;
    internal string inSignalMoleArrested;
    internal string inSignalMoleDestroyed;
    internal string inSignalMoleRanWild;
    internal string inSignalMoleChangedFaction;

    private bool arrivalRecorded;
    private int arrivalTick = -1;
    private bool radioAlertSent;
    private bool radioIntelDelivered;
    private int nextEspionageTick = -1;
    private JobDef lastEspionageJobDef;
    private bool moleRemovedFromShuttle;
    private bool moleEscapedPenaltyApplied;
    private bool outcomeCommsQueued;

    internal Pawn Mole => mole;
    internal bool RadioIntelDelivered => radioIntelDelivered;
    internal int NextEspionageTick => nextEspionageTick;
    internal JobDef LastEspionageJobDef => lastEspionageJobDef;
    internal bool MoleEscapedPenaltyApplied => moleEscapedPenaltyApplied;
    internal bool IsActiveMole(Pawn pawn) =>
        pawn != null && pawn == mole && State == QuestPartState.Enabled && quest?.State == QuestState.Ongoing;

    public override void QuestPartTick()
    {
        if (quest == null || quest.State != QuestState.Ongoing || State != QuestPartState.Enabled)
            return;

        if (!arrivalRecorded)
        {
            if (HasAnyInternSpawned() || Find.TickManager.TicksGame - EnableTick >= 300)
            {
                arrivalRecorded = true;
                arrivalTick = Find.TickManager.TicksGame;
                ScheduleFirstEspionage();
            }
        }

        if (arrivalRecorded && !radioAlertSent && !LastAutumnCampaign.RebelsAreHostile &&
            Find.TickManager.TicksGame - arrivalTick >= QuestNode_WhoIsTheMole.RebelAlertDelayTicks)
        {
            SendRebelRadioAlert();
        }

        SyncShuttleRequirements();
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (State != QuestPartState.Enabled || quest == null || quest.State != QuestState.Ongoing)
            return;

        if (signal.tag == inSignalShuttleSentSatisfied || signal.tag == inSignalShuttleSentUnsatisfied)
        {
            bool moleBoarded = false;
            if (mole != null)
            {
                if (signal.args.TryGetArg("SENT", out List<Thing> sentThings) && sentThings != null)
                    moleBoarded = sentThings.Contains(mole);
                else if (IsMoleInPickupShuttle())
                    moleBoarded = true;
            }

            if (moleBoarded)
                ApplyMoleEscapedPenalty(leftOnShuttle: true);
            return;
        }

        if (signal.tag == inSignalMoleLeftMap || signal.tag == inSignalMoleBanished ||
            signal.tag == inSignalMoleLeftBehind)
        {
            RemoveMoleFromShuttle();
            if (mole != null && !mole.Dead && !mole.Destroyed && !mole.IsPrisoner && !mole.IsKidnapped() &&
                !IsMoleInPickupShuttle())
            {
                ApplyMoleEscapedPenalty(leftOnShuttle: false);
            }
            return;
        }

        if (signal.tag == inSignalMoleArrested || signal.tag == inSignalMoleDestroyed ||
            signal.tag == inSignalMoleRanWild || signal.tag == inSignalMoleChangedFaction)
        {
            SyncShuttleRequirements();
        }
    }

    internal bool NotifyIntelDelivered()
    {
        if (radioIntelDelivered)
            return false;

        radioIntelDelivered = true;
        if (quest == null || quest.Historical)
            return false;

        quest.name = "LastAutumn_WhoIsTheMoleName".Translate().RawText;
        string baseDesc = "LastAutumn_AcademyInternsDescription".Translate(QuestNode_WhoIsTheMole.InternCount, stayDays).RawText;
        string intelNote = "LastAutumn_WhoIsTheMoleIntelAppendix".Translate(QuestNode_WhoIsTheMole.MoleEscapedGoodwillPenalty).RawText;
        quest.description = baseDesc + "\n\n" + intelNote;
        Messages.Message("LastAutumn_WhoIsTheMoleQuestUpdated".Translate(), MessageTypeDefOf.NeutralEvent, historical: false);
        return true;
    }

    internal void ScheduleNextEspionage(JobDef executedJobDef)
    {
        lastEspionageJobDef = executedJobDef;
        nextEspionageTick = Find.TickManager.TicksGame + Rand.RangeInclusive(
            QuestNode_WhoIsTheMole.EspionageMinIntervalTicks,
            QuestNode_WhoIsTheMole.EspionageMaxIntervalTicks);
    }

    internal void ScheduleEspionageRetry()
    {
        nextEspionageTick = Find.TickManager.TicksGame + QuestNode_WhoIsTheMole.EspionageRetryDelayTicks;
    }

    private void ScheduleFirstEspionage()
    {
        nextEspionageTick = Find.TickManager.TicksGame + Rand.RangeInclusive(
            QuestNode_WhoIsTheMole.FirstEspionageMinDelayTicks,
            QuestNode_WhoIsTheMole.FirstEspionageMaxDelayTicks);
    }

    private bool HasAnyInternSpawned()
    {
        if (mole?.Spawned == true)
            return true;

        for (int i = 0; i < innocents.Count; i++)
        {
            if (innocents[i]?.Spawned == true)
                return true;
        }

        return false;
    }

    private void SendRebelRadioAlert()
    {
        radioAlertSent = true;
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        campaign?.EnqueueRebelSpecialComms(RebelSpecialCommsKind.WhoIsTheMoleAlert);

        Map map = ResolveHomeMap();
        Thing rebelRadio = WhoIsTheMoleUtility.FindRebelRadio(map);
        LookTargets look = rebelRadio != null ? new LookTargets(rebelRadio) : LookTargets.Invalid;

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WhoIsTheMoleAlertLetterLabel".Translate(),
            "LastAutumn_WhoIsTheMoleAlertLetterText".Translate(),
            LetterDefOf.ThreatSmall,
            look,
            relatedFaction: LastAutumnCampaign.FindRebelFaction(),
            quest: quest);
        Find.TickManager?.Pause();
    }

    private void SyncShuttleRequirements()
    {
        if (moleRemovedFromShuttle)
            return;

        if (!IsMoleStillRequiredForShuttle())
            RemoveMoleFromShuttle();
    }

    private bool IsMoleStillRequiredForShuttle()
    {
        if (mole == null || mole.Destroyed || mole.Dead || mole.IsPrisoner || mole.IsPrisonerOfColony)
            return false;

        if (IsMoleInPickupShuttle())
            return true;

        if (mole.Faction != Faction.OfPlayer)
            return false;

        if (!mole.Spawned && !IsMoleInIncomingDropPod())
            return false;

        return true;
    }

    private bool IsMoleInPickupShuttle()
    {
        if (mole == null || pickupShipThing == null)
            return false;

        CompTransporter transporter = pickupShipThing.TryGetComp<CompTransporter>();
        return transporter?.innerContainer != null && transporter.innerContainer.Contains(mole);
    }

    private bool IsMoleInIncomingDropPod() =>
        mole != null && (mole.ParentHolder is ActiveTransporterInfo || mole.ParentHolder is CompTransporter);

    private void RemoveMoleFromShuttle()
    {
        if (moleRemovedFromShuttle)
            return;

        moleRemovedFromShuttle = true;
        if (mole == null)
            return;

        CompShuttle shuttleComp = pickupShipThing?.TryGetComp<CompShuttle>();
        if (shuttleComp != null)
        {
            shuttleComp.requiredPawns?.Remove(mole);
            shuttleComp.pawnsToIgnoreIfDownedOfNotOnTheMap?.Remove(mole);
        }

        CompTransporter transporter = pickupShipThing?.TryGetComp<CompTransporter>();
        if (transporter?.leftToLoad != null)
        {
            for (int i = transporter.leftToLoad.Count - 1; i >= 0; i--)
            {
                TransferableOneWay tr = transporter.leftToLoad[i];
                if (tr?.things == null)
                    continue;

                tr.things.Remove(mole);
                if (tr.things.Count == 0)
                    transporter.leftToLoad.RemoveAt(i);
            }
        }

        if (pickUpShip?.curJob is ShipJob_Wait activeWait)
            activeWait.sendAwayIfAllDespawned?.Remove(mole);

        if (quest?.PartsListForReading != null)
        {
            List<QuestPart> parts = quest.PartsListForReading;
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] is QuestPart_ShuttleDelay shuttleDelay)
                    shuttleDelay.lodgers?.Remove(mole);
            }
        }
    }

    private void ApplyMoleEscapedPenalty(bool leftOnShuttle)
    {
        if (moleEscapedPenaltyApplied)
            return;

        moleEscapedPenaltyApplied = true;
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.FindKingdom();
        int actualDrop = 0;
        if (resolvedKingdom != null && !resolvedKingdom.IsPlayer)
        {
            int actualDelta = LastAutumnCampaign.TryAffectFactionGoodwill(
                resolvedKingdom,
                -QuestNode_WhoIsTheMole.MoleEscapedGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_MoleEscapedWithIntel,
                canSendMessage: true,
                canSendHostilityLetter: true);
            actualDrop = System.Math.Max(0, -actualDelta);
        }

        string moleLabel = mole?.Name?.ToStringFull ?? mole?.LabelShort ?? "";
        string textKey = leftOnShuttle
            ? "LastAutumn_WhoIsTheMoleEscapedShuttleText"
            : "LastAutumn_WhoIsTheMoleEscapedMapText";
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WhoIsTheMoleEscapedLabel".Translate(),
            textKey.Translate(moleLabel, actualDrop),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: resolvedKingdom,
            quest: quest);
    }

    private Map ResolveHomeMap() =>
        mapParent?.Map
        ?? mole?.MapHeld
        ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map
        ?? Find.AnyPlayerHomeMap;

    public override void Cleanup()
    {
        base.Cleanup();

        // Remove any unread alert from the rebel radio if the quest has already ended.
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        campaign?.RemovePendingRebelSpecialComms(RebelSpecialCommsKind.WhoIsTheMoleAlert);

        if (!outcomeCommsQueued && quest != null && quest.EverAccepted &&
            (quest.State == QuestState.EndedSuccess || quest.State == QuestState.EndedFailed) &&
            (radioAlertSent || moleEscapedPenaltyApplied))
        {
            outcomeCommsQueued = true;
            bool moleNeutralized = !moleEscapedPenaltyApplied &&
                (mole == null || mole.Dead || mole.Destroyed || mole.IsPrisoner || mole.IsPrisonerOfColony);
            bool moleStopped = !moleEscapedPenaltyApplied &&
                (quest.State == QuestState.EndedSuccess || moleNeutralized);
            campaign?.NotifyWhoIsTheMoleOutcome(moleStopped);
        }

        // If the mole is still an untouched free guest when the quest ends (e.g., quest failed), make them leave
        // without touching arrested or recruited pawns.
        if (!moleRemovedFromShuttle && mole != null && !mole.Dead && !mole.Destroyed &&
            mole.Faction == Faction.OfPlayer && !mole.IsPrisoner && !mole.IsPrisonerOfColony &&
            !IsMoleInPickupShuttle())
        {
            LeaveQuestPartUtility.MakePawnsLeave(Gen.YieldSingle(mole), sendLetter: false, quest, wakeUp: true);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref mole, "mole");
        Scribe_Collections.Look(ref innocents, "innocents", LookMode.Reference);
        Scribe_References.Look(ref pickupShipThing, "pickupShipThing");
        Scribe_References.Look(ref pickUpShip, "pickUpShip");
        Scribe_Values.Look(ref stayDays, "stayDays", 5);
        Scribe_Values.Look(ref inSignalShuttleSentSatisfied, "inSignalShuttleSentSatisfied");
        Scribe_Values.Look(ref inSignalShuttleSentUnsatisfied, "inSignalShuttleSentUnsatisfied");
        Scribe_Values.Look(ref inSignalMoleLeftMap, "inSignalMoleLeftMap");
        Scribe_Values.Look(ref inSignalMoleBanished, "inSignalMoleBanished");
        Scribe_Values.Look(ref inSignalMoleLeftBehind, "inSignalMoleLeftBehind");
        Scribe_Values.Look(ref inSignalMoleArrested, "inSignalMoleArrested");
        Scribe_Values.Look(ref inSignalMoleDestroyed, "inSignalMoleDestroyed");
        Scribe_Values.Look(ref inSignalMoleRanWild, "inSignalMoleRanWild");
        Scribe_Values.Look(ref inSignalMoleChangedFaction, "inSignalMoleChangedFaction");
        Scribe_Values.Look(ref arrivalRecorded, "arrivalRecorded");
        Scribe_Values.Look(ref arrivalTick, "arrivalTick", -1);
        Scribe_Values.Look(ref radioAlertSent, "radioAlertSent");
        Scribe_Values.Look(ref radioIntelDelivered, "radioIntelDelivered");
        Scribe_Values.Look(ref nextEspionageTick, "nextEspionageTick", -1);
        Scribe_Defs.Look(ref lastEspionageJobDef, "lastEspionageJobDef");
        Scribe_Values.Look(ref moleRemovedFromShuttle, "moleRemovedFromShuttle");
        Scribe_Values.Look(ref moleEscapedPenaltyApplied, "moleEscapedPenaltyApplied");
        Scribe_Values.Look(ref outcomeCommsQueued, "outcomeCommsQueued");

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            innocents ??= new List<Pawn>();
            innocents.RemoveAll(p => p == null);
        }
    }
}

internal static class WhoIsTheMoleUtility
{
    internal static QuestPart_WhoIsTheMole FindActivePartForMole(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return null;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.State != QuestState.Ongoing ||
                quest.root != LastAutumnDefs.LastAutumn_WhoIsTheMole)
            {
                continue;
            }

            QuestPart_WhoIsTheMole part = quest.GetFirstPartOfType<QuestPart_WhoIsTheMole>();
            if (part != null && part.IsActiveMole(pawn))
                return part;
        }

        return null;
    }

    internal static bool IsKnownMoleForGoodwillSuppression(Pawn pawn)
    {
        if (pawn == null || Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.root != LastAutumnDefs.LastAutumn_WhoIsTheMole)
                continue;

            QuestPart_WhoIsTheMole part = quest.GetFirstPartOfType<QuestPart_WhoIsTheMole>();
            if (part != null && part.Mole == pawn)
                return true;
        }

        return false;
    }

    internal static bool NotifyAllActiveQuestsIntelDelivered()
    {
        if (Find.QuestManager == null)
            return false;

        bool updated = false;
        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.State != QuestState.Ongoing ||
                quest.root != LastAutumnDefs.LastAutumn_WhoIsTheMole)
            {
                continue;
            }

            if (quest.GetFirstPartOfType<QuestPart_WhoIsTheMole>()?.NotifyIntelDelivered() == true)
                updated = true;
        }

        return updated;
    }

    internal static bool HasActiveIntelDeliveredQuest()
    {
        if (Find.QuestManager == null)
            return false;

        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest == null || quest.State != QuestState.Ongoing ||
                quest.root != LastAutumnDefs.LastAutumn_WhoIsTheMole)
            {
                continue;
            }

            if (quest.GetFirstPartOfType<QuestPart_WhoIsTheMole>()?.RadioIntelDelivered == true)
                return true;
        }

        return false;
    }

    internal static Thing FindRebelRadio(Map map)
    {
        if (map == null)
            return null;

        if (LastAutumnDefs.LastAutumn_RebelRadio != null)
        {
            List<Thing> radios = map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_RebelRadio);
            for (int i = 0; i < radios.Count; i++)
            {
                if (radios[i] is { Spawned: true, Destroyed: false })
                    return radios[i];
            }
        }

        ThingDef minifiedRadioDef = LastAutumnDefs.LastAutumn_RebelRadio?.minifiedDef
            ?? DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_MinifiedRebelRadio");
        if (minifiedRadioDef != null)
        {
            List<Thing> packed = map.listerThings.ThingsOfDef(minifiedRadioDef);
            for (int i = 0; i < packed.Count; i++)
            {
                if (packed[i] is { Spawned: true, Destroyed: false })
                    return packed[i];
            }
        }

        return null;
    }

    internal static Thing FindReachableRebelRadio(Pawn pawn)
    {
        if (pawn?.Map == null)
            return null;

        Thing radio = FindRebelRadio(pawn.Map);
        if (radio != null && pawn.CanReach(radio, PathEndMode.Touch, Danger.Some))
            return radio;

        return null;
    }

    internal static Building_HeatingNode FindReachableHeatingPipe(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null)
            return null;

        var surfacePipes = new List<Building_HeatingNode>();
        var undergroundPipes = new List<Building_HeatingNode>();
        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] is not Building_HeatingNode { IsPipe: true } pipe || !pipe.Spawned || pipe.Destroyed)
                continue;

            if (pipe.def.GetModExtension<HeatingPipeGraphic>() != null)
                surfacePipes.Add(pipe);
            else
                undergroundPipes.Add(pipe);
        }

        Building_HeatingNode chosen = PickReachableFromList(pawn, surfacePipes);
        if (chosen != null)
            return chosen;

        return PickReachableFromList(pawn, undergroundPipes);
    }

    private static Building_HeatingNode PickReachableFromList(Pawn pawn, List<Building_HeatingNode> list)
    {
        if (list.Count == 0)
            return null;

        // Sample randomly first to avoid pathing checks on hundreds of pipe segments.
        int attempts = Mathf.Min(16, list.Count);
        for (int i = 0; i < attempts; i++)
        {
            Building_HeatingNode candidate = list.RandomElement();
            if (pawn.CanReach(candidate, PathEndMode.Touch, Danger.Some))
                return candidate;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (pawn.CanReach(list[i], PathEndMode.Touch, Danger.Some))
                return list[i];
        }

        return null;
    }

    internal static Building_ResearchBench FindReachableResearchBench(Pawn pawn)
    {
        Map map = pawn?.Map;
        if (map == null)
            return null;

        var candidates = new List<Building_ResearchBench>();
        foreach (Building_ResearchBench bench in map.listerBuildings.AllBuildingsColonistOfClass<Building_ResearchBench>())
        {
            if (bench == null || !bench.Spawned || bench.Destroyed)
                continue;

            if (CanReachResearchBench(pawn, bench))
                candidates.Add(bench);
        }

        return candidates.Count > 0 ? candidates.RandomElement() : null;
    }

    internal static bool CanReachResearchBench(Pawn pawn, Building_ResearchBench bench)
    {
        if (pawn == null || bench == null || !bench.Spawned)
            return false;

        if (bench.def.hasInteractionCell && bench.InteractionCell.InBounds(bench.Map) &&
            bench.InteractionCell.Standable(bench.Map) &&
            pawn.CanReach(bench.InteractionCell, PathEndMode.OnCell, Danger.Some))
        {
            return true;
        }

        return pawn.CanReach(bench, PathEndMode.Touch, Danger.Some);
    }

    internal static bool IsSabotageableWeapon(Thing thing)
    {
        if (thing == null || thing.Destroyed || !thing.def.IsWeapon)
            return false;

        if (!thing.def.useHitPoints || thing.MaxHitPoints <= 1 || thing.HitPoints <= 0)
            return false;

        // Exclude non-weapon resources that have melee tools (e.g. wood logs, beer).
        if (thing.def.IsIngestible || thing.def.IsStuff)
            return false;

        bool classifiedAsWeapon = (ThingCategoryDefOf.Weapons != null && thing.def.IsWithinCategory(ThingCategoryDefOf.Weapons)) ||
                                  !thing.def.weaponTags.NullOrEmpty() ||
                                  !thing.def.weaponClasses.NullOrEmpty();
        return classifiedAsWeapon;
    }

    internal static bool TryFindReachableStoredWeapon(Pawn pawn, out Thing weapon, out Thing accessTarget)
    {
        weapon = null;
        accessTarget = null;
        Map map = pawn?.Map;
        if (map?.haulDestinationManager == null)
            return false;

        var highHpCandidates = new List<(Thing weapon, Thing accessTarget)>();
        var lowHpCandidates = new List<(Thing weapon, Thing accessTarget)>();
        var seenWeapons = new HashSet<Thing>();

        // 1. All SlotGroups: covers Zone_Stockpile, vanilla Building_Storage (shelves),
        // LWM Deep Storage, and Adaptive Storage Framework (AdaptiveStorage.ThingClass : Building_Storage).
        List<SlotGroup> groups = map.haulDestinationManager.AllGroupsListForReading;
        for (int i = 0; i < groups.Count; i++)
        {
            SlotGroup group = groups[i];
            if (group?.parent == null)
                continue;

            Thing storageBuilding = group.parent as Thing;
            foreach (Thing item in group.HeldThings)
            {
                if (!seenWeapons.Add(item) || !IsSabotageableWeapon(item))
                    continue;

                if (!item.Spawned || !pawn.CanReserve(item))
                    continue;

                // Move to the storage building when stored in a Building_Storage / ASF container so
                // impassable multi-tile containers are always reachable via PathEndMode.Touch.
                Thing moveTarget = storageBuilding != null && storageBuilding.Spawned ? storageBuilding : item;
                if (!pawn.CanReach(moveTarget, PathEndMode.Touch, Danger.Some))
                    continue;

                if (item.HitPoints > item.MaxHitPoints * 0.5f)
                    highHpCandidates.Add((item, moveTarget));
                else
                    lowHpCandidates.Add((item, moveTarget));
            }
        }

        // 2. Fallback for container-based IHaulDestination + IThingHolder storages that despawn stored items
        // inside a ThingOwner rather than keeping them spawned on SlotGroup cells.
        List<IHaulDestination> destinations = map.haulDestinationManager.AllHaulDestinationsListForReading;
        for (int i = 0; i < destinations.Count; i++)
        {
            if (destinations[i] is not Thing containerThing || !containerThing.Spawned || containerThing.Destroyed)
                continue;

            if (containerThing is not IThingHolder holder)
                continue;

            ThingOwner directlyHeld = holder.GetDirectlyHeldThings();
            if (directlyHeld == null || directlyHeld.Count == 0)
                continue;

            if (!pawn.CanReach(containerThing, PathEndMode.Touch, Danger.Some))
                continue;

            for (int j = 0; j < directlyHeld.Count; j++)
            {
                Thing item = directlyHeld[j];
                if (!seenWeapons.Add(item) || !IsSabotageableWeapon(item))
                    continue;

                if (item.Spawned && !pawn.CanReserve(item))
                    continue;

                if (item.HitPoints > item.MaxHitPoints * 0.5f)
                    highHpCandidates.Add((item, containerThing));
                else
                    lowHpCandidates.Add((item, containerThing));
            }
        }

        List<(Thing weapon, Thing accessTarget)> chosenPool = highHpCandidates.Count > 0 ? highHpCandidates : lowHpCandidates;
        if (chosenPool.Count == 0)
            return false;

        var picked = chosenPool.RandomElement();
        weapon = picked.weapon;
        accessTarget = picked.accessTarget;
        return true;
    }

    internal static bool IsWeaponStillInStorage(Thing weapon, Thing accessTarget)
    {
        if (weapon == null || weapon.Destroyed)
            return false;

        if (weapon.Spawned)
            return weapon.GetSlotGroup() != null;

        if (accessTarget is IThingHolder holder && accessTarget.Spawned && !accessTarget.Destroyed)
        {
            ThingOwner held = holder.GetDirectlyHeldThings();
            return held != null && held.Contains(weapon);
        }

        return false;
    }
}

public sealed class JobGiver_MoleEspionage : ThinkNode_JobGiver
{
    protected override Job TryGiveJob(Pawn pawn)
    {
        QuestPart_WhoIsTheMole part = WhoIsTheMoleUtility.FindActivePartForMole(pawn);
        if (part == null)
            return null;

        if (!pawn.Spawned || pawn.Map == null || !pawn.Map.IsPlayerHome ||
            pawn.Faction != Faction.OfPlayer || pawn.IsPrisoner || pawn.Downed ||
            pawn.Drafted || pawn.InMentalState || pawn.IsBurning() || pawn.GetLord() != null)
        {
            return null;
        }

        if (pawn.needs?.food != null && pawn.needs.food.CurLevelPercentage < 0.25f)
            return null;

        if (pawn.needs?.rest != null && pawn.needs.rest.CurLevelPercentage < 0.22f)
            return null;

        if (part.NextEspionageTick < 0 || Find.TickManager.TicksGame < part.NextEspionageTick)
            return null;

        var available = new List<Job>(4);

        if (LastAutumnDefs.LastAutumn_MoleRecordChannel != null &&
            WhoIsTheMoleUtility.FindReachableRebelRadio(pawn) is Thing radio)
        {
            available.Add(JobMaker.MakeJob(LastAutumnDefs.LastAutumn_MoleRecordChannel, radio));
        }

        if (LastAutumnDefs.LastAutumn_MoleMapPipes != null &&
            WhoIsTheMoleUtility.FindReachableHeatingPipe(pawn) is Building_HeatingNode pipe)
        {
            available.Add(JobMaker.MakeJob(LastAutumnDefs.LastAutumn_MoleMapPipes, pipe));
        }

        if (LastAutumnDefs.LastAutumn_MoleInspectResearch != null &&
            WhoIsTheMoleUtility.FindReachableResearchBench(pawn) is Building_ResearchBench bench)
        {
            available.Add(JobMaker.MakeJob(LastAutumnDefs.LastAutumn_MoleInspectResearch, bench));
        }

        if (LastAutumnDefs.LastAutumn_MoleSabotageWeapon != null &&
            WhoIsTheMoleUtility.TryFindReachableStoredWeapon(pawn, out Thing weapon, out Thing accessTarget))
        {
            available.Add(JobMaker.MakeJob(LastAutumnDefs.LastAutumn_MoleSabotageWeapon, weapon, accessTarget));
        }

        if (available.Count == 0)
        {
            part.ScheduleEspionageRetry();
            return null;
        }

        Job chosen;
        if (available.Count > 1 && part.LastEspionageJobDef != null)
        {
            var varied = available.FindAll(j => j.def != part.LastEspionageJobDef);
            chosen = varied.Count > 0 ? varied.RandomElement() : available.RandomElement();
        }
        else
        {
            chosen = available.RandomElement();
        }

        part.ScheduleNextEspionage(chosen.def);
        return chosen;
    }
}

public sealed class JobDriver_MoleRecordChannel : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => pawn.IsPrisoner || pawn.Faction != Faction.OfPlayer);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil work = Toils_General.Wait(QuestNode_WhoIsTheMole.EspionageWorkDurationTicks, TargetIndex.A);
        work.WithProgressBarToilDelay(TargetIndex.A);
        work.socialMode = RandomSocialMode.Off;
        yield return work;
    }
}

public sealed class JobDriver_MoleMapPipes : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => pawn.IsPrisoner || pawn.Faction != Faction.OfPlayer);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil work = Toils_General.Wait(QuestNode_WhoIsTheMole.EspionageWorkDurationTicks, TargetIndex.A);
        work.WithProgressBarToilDelay(TargetIndex.A);
        work.socialMode = RandomSocialMode.Off;
        yield return work;
    }
}

public sealed class JobDriver_MoleInspectResearch : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => pawn.IsPrisoner || pawn.Faction != Faction.OfPlayer);

        PathEndMode pathEnd = PathEndMode.Touch;
        if (TargetA.Thing is Building_ResearchBench bench && bench.def.hasInteractionCell &&
            bench.InteractionCell.InBounds(Map) && bench.InteractionCell.Standable(Map) &&
            pawn.CanReach(bench.InteractionCell, PathEndMode.OnCell, Danger.Some))
        {
            pathEnd = PathEndMode.InteractionCell;
        }

        yield return Toils_Goto.GotoThing(TargetIndex.A, pathEnd);

        Toil work = Toils_General.Wait(QuestNode_WhoIsTheMole.EspionageWorkDurationTicks, TargetIndex.A);
        work.WithProgressBarToilDelay(TargetIndex.A);
        work.socialMode = RandomSocialMode.Off;
        yield return work;
    }
}

public sealed class JobDriver_MoleSabotageWeapon : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        Thing weapon = TargetA.Thing;
        if (weapon != null && weapon.Spawned)
            return pawn.Reserve(weapon, job, 1, -1, null, errorOnFailed);
        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => TargetA.Thing == null || TargetA.Thing.Destroyed);
        this.FailOnDespawnedOrNull(TargetIndex.B);
        this.FailOn(() => pawn.IsPrisoner || pawn.Faction != Faction.OfPlayer);
        this.FailOn(() => !WhoIsTheMoleUtility.IsWeaponStillInStorage(TargetA.Thing, TargetB.Thing));

        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);

        Toil sabotage = Toils_General.Wait(QuestNode_WhoIsTheMole.EspionageWorkDurationTicks, TargetIndex.B);
        sabotage.WithProgressBarToilDelay(TargetIndex.B);
        sabotage.socialMode = RandomSocialMode.Off;
        yield return sabotage;

        Toil applyDamage = ToilMaker.MakeToil("ApplyMoleWeaponSabotage");
        applyDamage.defaultCompleteMode = ToilCompleteMode.Instant;
        applyDamage.initAction = () =>
        {
            Thing weapon = TargetA.Thing;
            if (weapon == null || weapon.Destroyed || !weapon.def.useHitPoints || weapon.MaxHitPoints <= 1)
                return;

            int loss = Mathf.Max(1, Mathf.RoundToInt(weapon.MaxHitPoints * 0.5f));
            int newHp = weapon.HitPoints - loss;
            if (newHp <= 0)
            {
                if (weapon.def.destroyable)
                    weapon.Destroy(DestroyMode.Vanish);
                else
                    weapon.HitPoints = 1;
            }
            else
            {
                weapon.HitPoints = newHp;
            }
        };
        yield return applyDamage;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class WhoIsTheMolePatches
{
    static WhoIsTheMolePatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(WhoIsTheMolePatches)).Patch();
    }

    // Dealing with the covert mole (arresting, attacking, killing, stripping, or operating on them)
    // must not trigger Kingdom goodwill penalties or hostility.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool SuppressMoleDamageGoodwill(Pawn member) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    private static bool SuppressMoleCaptureGoodwill(Pawn member) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberStripped))]
    private static bool SuppressMoleStripGoodwill(Pawn member) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressMoleDeathGoodwill(Pawn member) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberExitedMap))]
    private static bool SuppressMoleExitGoodwill(Pawn member) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RecipeWorker), "ReportViolation")]
    private static bool SuppressMoleViolationReport(Pawn pawn) =>
        !WhoIsTheMoleUtility.IsKnownMoleForGoodwillSuppression(pawn);
}
