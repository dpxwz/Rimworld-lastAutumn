using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Grammar;

namespace LastAutumn;

public enum ClaimedDeathCause
{
    None = 0,
    RoofCollapse = 1,
    Hypothermia = 2
}

public enum ActualDeathCause
{
    Unknown = 0,
    RoofCollapse = 1,
    Hypothermia = 2,
    Other = 3
}

public enum WinterTaxStage
{
    AwaitingDeclaration = 0,
    AuditorInspecting = 1,
    AwaitingDeathExplanation = 2,
    Resolved = 3
}

internal static class WinterTax
{
    internal const float WealthPerCoal = 100f;
    internal const int MinExpectedCoal = 100;
    internal const float MinAuditRatio = 0.5f;
    internal const float MinNormalRatio = 0.8f;

    internal const int CoalDeliveryDays = 14;
    internal const int CorpseDeliveryDays = 7;
    internal const int ResponseDeadlineTicks = GenDate.TicksPerDay;

    internal const int MinAuditDurationTicks = 8 * GenDate.TicksPerHour;
    internal const int MaxAuditDurationTicks = 12 * GenDate.TicksPerHour;

    internal const int LowballGoodwillPenalty = 10;
    internal const int UnderreportExposedGoodwillPenalty = 15;
    internal const int ThreatenedAuditorEscapedGoodwillPenalty = 50;
    internal const int CoalOverdueGoodwillPenalty = 30;
    internal const int RefusedExplanationGoodwillPenalty = 50;
    internal const int CorpseOverdueGoodwillPenalty = 50;
    internal const int CorpseOrganMissingGoodwillPenalty = 50;
    internal const int CorpseSuspiciousGoodwillPenalty = 30;
    internal const int CorpseAcceptedGoodwillPenalty = 10;

    internal const float MaxAllowedMismatchWoundSeverity = 35f;
    internal const int BribeSilverPerShortfallCoal = 3;
    internal const int MinBribeCost = 200;

    internal const float BaseContributionPerCoal = 0.02f;
    internal const float OverSubmittedContributionPerCoal = 0.03f;

    internal static int CalculateExpectedCoal(float wealth) =>
        Mathf.Max(MinExpectedCoal, Mathf.RoundToInt(Mathf.Max(0f, wealth) / WealthPerCoal));

    internal static int CalculateMinAuditCoal(int expectedCoal) =>
        Mathf.CeilToInt(expectedCoal * MinAuditRatio);

    internal static int CalculateMinNormalCoal(int expectedCoal) =>
        Mathf.RoundToInt(expectedCoal * MinNormalRatio);

    internal static int CalculateBribeCost(int expectedCoal, int declaredCoal) =>
        Mathf.Max(MinBribeCost, Math.Max(0, expectedCoal - declaredCoal) * BribeSilverPerShortfallCoal);

    internal static int CalculateCoalContributionReward(int coalRequired, int expectedCoal)
    {
        int resolvedExpected = Math.Max(1, expectedCoal);
        int resolvedRequired = Math.Max(1, coalRequired);
        if (resolvedRequired > resolvedExpected)
        {
            int normalMax = Mathf.Max(1, Mathf.RoundToInt(resolvedExpected * BaseContributionPerCoal));
            return Mathf.Max(normalMax + 1, Mathf.RoundToInt(resolvedRequired * OverSubmittedContributionPerCoal));
        }
        return Mathf.Max(1, Mathf.RoundToInt(resolvedRequired * BaseContributionPerCoal));
    }

    internal static PawnKindDef ResolveAuditorPawnKind() =>
        LastAutumnDefs.LastAutumn_RatkinAuditor
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("LastAutumn_RatkinAuditor")
        ?? LastAutumnDefs.RatkinMerchant
        ?? LastAutumnDefs.RatkinColonist
        ?? DefDatabase<PawnKindDef>.GetNamedSilentFail("RatkinColonist")
        ?? PawnKindDefOf.Villager;

    internal static QuestPart_WinterTax FindAuditorAwaitingExplanation()
    {
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests == null)
            return null;

        for (int i = quests.Count - 1; i >= 0; i--)
        {
            Quest quest = quests[i];
            if (quest?.State != QuestState.Ongoing)
                continue;

            if (quest.TryGetFirstPartOfType(out QuestPart_WinterTax part) && part.ShouldShowRadioExplanationOption)
            {
                return part;
            }
        }
        return null;
    }

    // Keep the parts, not the pawn values. An auditor can arrive after the quest was added.
    // A separate index per quest list also keeps game loads isolated.
    private static readonly ConditionalWeakTable<List<Quest>, AuditorIndex> AuditorIndexes = new();

    private sealed class AuditorIndex
    {
        private int? revision;
        internal readonly List<QuestPart_WinterTax> Taxes = new();
        internal readonly List<QuestPart_WinterTaxCorpseDelivery> Deliveries = new();

        internal void Refresh(List<Quest> quests)
        {
            if (!ListRevision<Quest>.Changed(quests, ref revision))
                return;

            Taxes.Clear();
            Deliveries.Clear();
            for (int i = quests.Count - 1; i >= 0; i--)
            {
                Quest quest = quests[i];
                if (quest == null)
                    continue;
                if (quest.TryGetFirstPartOfType(out QuestPart_WinterTax tax))
                    Taxes.Add(tax);
                if (quest.TryGetFirstPartOfType(out QuestPart_WinterTaxCorpseDelivery delivery))
                    Deliveries.Add(delivery);
            }
        }
    }

    private static AuditorIndex CurrentAuditors()
    {
        List<Quest> quests = Find.QuestManager?.QuestsListForReading;
        if (quests == null)
            return null;
        AuditorIndex index = AuditorIndexes.GetValue(quests, static _ => new AuditorIndex());
        index.Refresh(quests);
        return index;
    }

    internal static QuestPart_WinterTax FindQuestPartForAuditor(Pawn pawn)
    {
        if (pawn == null || CurrentAuditors() is not { } index)
            return null;

        foreach (QuestPart_WinterTax part in index.Taxes)
            if (part.Auditor == pawn)
                return part;
        return null;
    }

    internal static bool IsAuditor(Pawn pawn)
    {
        if (pawn == null)
            return false;

        if (pawn.kindDef == LastAutumnDefs.LastAutumn_RatkinAuditor && LastAutumnDefs.LastAutumn_RatkinAuditor != null)
            return true;

        if (CurrentAuditors() is not { } index)
            return false;
        foreach (QuestPart_WinterTax tax in index.Taxes)
            if (tax.Auditor == pawn)
                return true;
        foreach (QuestPart_WinterTaxCorpseDelivery delivery in index.Deliveries)
            if (delivery.Auditor == pawn)
                return true;
        return false;
    }

    internal static QuestPart_WinterTaxCorpseDelivery FindActiveCorpseDelivery(Pawn auditor)
    {
        if (CurrentAuditors() is not { } index)
            return null;

        foreach (QuestPart_WinterTaxCorpseDelivery part in index.Deliveries)
            if (part.Auditor == auditor && part.quest?.State == QuestState.Ongoing)
                return part;
        return null;
    }

    internal static bool HasAuditorInCustody(Pawn auditor) =>
        auditor is { Destroyed: false, IsPrisonerOfColony: true } && !auditor.guest.Released &&
        (auditor.SpawnedOrAnyParentSpawned || auditor.GetCaravan()?.IsPlayerControlled == true ||
         ThingOwnerUtility.GetAnyParent<TravellingTransporters>(auditor)?.IsPlayerControlled == true);

    internal static string AuditorName(Pawn auditor) => auditor?.Name?.ToStringShort ?? auditor?.LabelShort ?? "";

    internal static Quest GiveCoalDeliveryQuest(Map map, int coalRequired, int expectedCoal, bool enforceAfterHostility = false)
    {
        if ((!enforceAfterHostility && LastAutumnCampaign.KingdomIsHostile) ||
            LastAutumnDefs.LastAutumn_WinterTaxCoalDelivery == null)
            return null;

        Map resolvedMap = map ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (resolvedMap == null)
            return null;

        var slate = new Slate();
        slate.Set("map", resolvedMap);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(resolvedMap));
        slate.Set("coalRequired", Math.Max(1, coalRequired));
        slate.Set("expectedCoal", Math.Max(1, expectedCoal));

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(LastAutumnDefs.LastAutumn_WinterTaxCoalDelivery, slate);
        if (quest != null && !quest.hidden)
            QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }

    internal static void ResolveUnansweredAudit(Quest quest, Map map, Pawn auditor, Faction kingdom,
        int declaredCoal, int expectedCoal, string letterTextKey)
    {
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom, -RefusedExplanationGoodwillPenalty,
            reason: LastAutumnDefs.LastAutumn_WinterTaxRefusedExplanation));

        Quest coalQuest = GiveCoalDeliveryQuest(map, declaredCoal, expectedCoal);
        TaggedString explanation = letterTextKey.Translate(AuditorName(auditor), actualDrop);
        if (coalQuest != null)
            explanation += "\n\n" + "LastAutumn_WinterTaxRefusedExplainCoalFollowUp".Translate(declaredCoal);

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WinterTaxRefusedExplainLetterLabel".Translate(), explanation,
            LetterDefOf.NegativeEvent, LookTargets.Invalid, relatedFaction: resolvedKingdom, quest: quest);
        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal static Quest GiveCorpseDeliveryQuest(Map map, Pawn auditor, ClaimedDeathCause claimedCause,
        int declaredCoal, int expectedCoal, ActualDeathCause actualDeathCause, bool tookRoofCollapseDamage)
    {
        if (LastAutumnCampaign.KingdomIsHostile || LastAutumnDefs.LastAutumn_WinterTaxCorpseDelivery == null)
            return null;

        Map resolvedMap = map ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (resolvedMap == null)
            return null;

        var slate = new Slate();
        slate.Set("map", resolvedMap);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(resolvedMap));
        slate.Set("auditor", auditor);
        slate.Set("claimedCause", (int)claimedCause);
        slate.Set("declaredCoal", Math.Max(1, declaredCoal));
        slate.Set("expectedCoal", Math.Max(1, expectedCoal));
        slate.Set("actualDeathCause", (int)actualDeathCause);
        slate.Set("tookRoofCollapseDamage", tookRoofCollapseDamage);

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(LastAutumnDefs.LastAutumn_WinterTaxCorpseDelivery, slate);
        if (quest != null && !quest.hidden)
            QuestUtility.SendLetterQuestAvailable(quest);
        return quest;
    }

    internal static void CleanInitialInjuries(Pawn pawn)
    {
        if (pawn?.health?.hediffSet?.hediffs == null)
            return;

        List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
        for (int i = hediffs.Count - 1; i >= 0; i--)
        {
            if (hediffs[i] is Hediff_Injury or Hediff_MissingPart)
                pawn.health.RemoveHediff(hediffs[i]);
        }
    }

    internal static bool HasMissingVitalOrgan(Pawn auditor)
    {
        if (auditor?.RaceProps?.body?.AllParts == null || auditor.health?.hediffSet == null)
            return false;

        List<BodyPartRecord> allParts = auditor.RaceProps.body.AllParts;
        for (int i = 0; i < allParts.Count; i++)
        {
            BodyPartRecord part = allParts[i];
            if (part?.def == null)
                continue;

            bool isVitalOrgan = part.def == BodyPartDefOf.Heart ||
                                part.def == BodyPartDefOf.Lung ||
                                part.def.defName == "Liver" ||
                                part.def.defName == "Kidney";
            if (isVitalOrgan && auditor.health.hediffSet.PartIsMissing(part))
                return true;
        }
        return false;
    }

    internal static ActualDeathCause IdentifyDeathCause(Pawn auditor, DamageInfo? dinfo, Hediff exactCulprit,
        bool tookRoofCollapseDamage)
    {
        bool collapseHit = dinfo.HasValue &&
                           (dinfo.Value.Category == DamageInfo.SourceCategory.Collapse ||
                            (dinfo.Value.Def == DamageDefOf.Crush && dinfo.Value.Instigator == null && dinfo.Value.Weapon == null));
        bool weaponFatal = dinfo.HasValue && !collapseHit &&
                           (dinfo.Value.Instigator != null || dinfo.Value.Weapon != null ||
                            dinfo.Value.Def == DamageDefOf.ExecutionCut || dinfo.Value.Def == DamageDefOf.SurgicalCut);

        if (collapseHit || (tookRoofCollapseDamage && !weaponFatal))
            return ActualDeathCause.RoofCollapse;

        if (exactCulprit?.def == HediffDefOf.Hypothermia ||
            (!weaponFatal && auditor?.health?.hediffSet?.GetFirstHediffOfDef(HediffDefOf.Hypothermia) is Hediff h && h.Severity >= 0.6f))
            return ActualDeathCause.Hypothermia;

        return ActualDeathCause.Other;
    }

    internal static bool DoesDeathCauseMatch(Pawn auditor, ClaimedDeathCause claimedCause,
        ActualDeathCause recordedCause, bool tookRoofCollapseDamage)
    {
        HediffDef crushHediff = DamageDefOf.Crush?.hediff;
        if (claimedCause == ClaimedDeathCause.RoofCollapse)
        {
            if (recordedCause == ActualDeathCause.RoofCollapse)
                return true;

            if (auditor?.health?.hediffSet?.hediffs != null)
            {
                bool hasCollapseCrush = false;
                bool hasExecution = false;
                foreach (Hediff hediff in auditor.health.hediffSet.hediffs)
                {
                    if (hediff.def == HediffDefOf.ExecutionCut || hediff.def == HediffDefOf.SurgicalCut)
                        hasExecution = true;
                    if (hediff is Hediff_Injury injury && injury.def == crushHediff &&
                        injury.sourceDef == null && injury.sourceBodyPartGroup == null)
                    {
                        hasCollapseCrush = true;
                    }
                    else if (hediff is Hediff_MissingPart missing && missing.lastInjury == crushHediff)
                    {
                        hasCollapseCrush = true;
                    }
                }
                if ((tookRoofCollapseDamage || hasCollapseCrush) && !hasExecution && recordedCause != ActualDeathCause.Hypothermia)
                    return true;
            }
            return false;
        }

        if (claimedCause == ClaimedDeathCause.Hypothermia)
        {
            if (recordedCause == ActualDeathCause.Hypothermia)
                return true;

            Hediff hypo = auditor?.health?.hediffSet?.GetFirstHediffOfDef(HediffDefOf.Hypothermia);
            if (hypo != null && hypo.Severity >= 0.6f && recordedCause != ActualDeathCause.RoofCollapse)
                return true;

            return false;
        }

        return false;
    }

    internal static float GetNonMatchingWoundSeverity(Pawn auditor, ClaimedDeathCause claimedCause, bool diedOrCrushedByRoof)
    {
        if (auditor?.health?.hediffSet?.hediffs == null)
            return 0f;

        HediffDef crushHediff = DamageDefOf.Crush?.hediff;
        HediffDef frostbiteHediff = DamageDefOf.Frostbite?.hediff;
        float total = 0f;
        Pawn_HealthTracker health = auditor.health;
        foreach (Hediff hediff in health.hediffSet.hediffs)
        {
            if (hediff is Hediff_Injury injury)
            {
                if (injury.def == frostbiteHediff)
                    continue;

                if (claimedCause == ClaimedDeathCause.RoofCollapse &&
                    injury.def == crushHediff &&
                    injury.sourceDef == null &&
                    injury.sourceBodyPartGroup == null)
                {
                    continue;
                }

                total += injury.Severity;
            }
            else if (hediff is Hediff_MissingPart missing)
            {
                if (missing.Part == null || missing.lastInjury == null)
                    continue;

                if (missing.Part.parent != null && health.hediffSet.PartIsMissing(missing.Part.parent))
                    continue;

                if (missing.lastInjury == frostbiteHediff)
                    continue;

                if (claimedCause == ClaimedDeathCause.RoofCollapse &&
                    missing.lastInjury == crushHediff &&
                    diedOrCrushedByRoof)
                {
                    continue;
                }

                total += missing.Part.def.GetMaxHealth(auditor);
            }
        }
        return total;
    }
}

public sealed class QuestNode_WinterTax : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float wealth = map?.wealthWatcher?.WealthTotal ?? 100000f;
        int expectedCoal = WinterTax.CalculateExpectedCoal(wealth);

        slate.Set("resolvedQuestName", "LastAutumn_WinterTaxName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WinterTaxDescription".Translate(
            wealth.ToStringMoney(), expectedCoal, WinterTax.CoalOverdueGoodwillPenalty).RawText);

        var part = quest.AddPart<QuestPart_WinterTax>();
        part.inSignalEnable = quest.InitiateSignal;
        part.mapParent = map?.Parent;
        part.kingdom = kingdom;
        part.wealthSnapshot = wealth;
        part.expectedCoal = expectedCoal;
        part.declaredCoal = expectedCoal;
    }
}

public sealed class QuestPart_WinterTax : QuestPartActivable
{
    internal MapParent mapParent;
    internal Faction kingdom;
    internal float wealthSnapshot;
    internal int expectedCoal = WinterTax.MinExpectedCoal;
    internal int declaredCoal = WinterTax.MinExpectedCoal;
    internal WinterTaxStage stage = WinterTaxStage.AwaitingDeclaration;
    internal Pawn auditor;
    internal bool bribed;
    internal bool hostileActionTaken;
    private bool auditorWasImprisoned;
    private int responseDeadlineTick = -1;
    internal bool tookRoofCollapseDamage;
    internal ActualDeathCause actualDeathCause = ActualDeathCause.Unknown;

    internal WinterTaxStage Stage => stage;
    internal Pawn Auditor => auditor;
    internal int ExpectedCoal => expectedCoal;
    internal int DeclaredCoal => declaredCoal;
    internal int BribeCost => WinterTax.CalculateBribeCost(expectedCoal, declaredCoal);
    internal int ResponseTicksRemaining => responseDeadlineTick < 0
        ? WinterTax.ResponseDeadlineTicks
        : Math.Max(0, responseDeadlineTick - Find.TickManager.TicksGame);

    internal bool ShouldShowRadioExplanationOption =>
        quest?.State == QuestState.Ongoing && stage == WinterTaxStage.AwaitingDeathExplanation &&
        ResponseTicksRemaining > 0 && (auditor?.Dead == true || WinterTax.HasAuditorInCustody(auditor));

    public override string ExpiryInfoPart => stage switch
    {
        WinterTaxStage.AwaitingDeclaration => "LastAutumn_WinterTaxDeclarationTimeLeft".Translate(
            ResponseTicksRemaining.ToStringTicksToPeriod()),
        WinterTaxStage.AwaitingDeathExplanation => "LastAutumn_WinterTaxExplanationTimeLeft".Translate(
            ResponseTicksRemaining.ToStringTicksToPeriod()),
        _ => null
    };

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (auditor != null && auditor.SpawnedOrAnyParentSpawned)
                yield return auditor;
            else if (auditor?.Corpse != null && auditor.Corpse.SpawnedOrAnyParentSpawned)
                yield return auditor.Corpse;
        }
    }

    internal Map ResolveMap() =>
        mapParent?.Map
        ?? auditor?.MapHeld
        ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map
        ?? Find.AnyPlayerHomeMap
        ?? Find.CurrentMap;

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        Map map = ResolveMap();
        if (wealthSnapshot <= 0f && map != null)
        {
            wealthSnapshot = map.wealthWatcher.WealthTotal;
            expectedCoal = WinterTax.CalculateExpectedCoal(wealthSnapshot);
            declaredCoal = expectedCoal;
        }

        StartDeclarationDeadline();
        OpenDeclarationDialog();
    }

    private void StartDeclarationDeadline()
    {
        responseDeadlineTick = Find.TickManager.TicksGame + WinterTax.ResponseDeadlineTicks;
        quest.description = "LastAutumn_WinterTaxDescription".Translate(
            wealthSnapshot.ToStringMoney(), expectedCoal, WinterTax.CoalOverdueGoodwillPenalty).RawText;
    }

    internal void OpenDeclarationDialog()
    {
        if (quest?.State != QuestState.Ongoing || stage != WinterTaxStage.AwaitingDeclaration)
            return;

        if (TryExpireDeclaration())
            return;

        if (Find.WindowStack != null && !Find.WindowStack.IsOpen<Dialog_WinterTaxDeclaration>())
            Find.WindowStack.Add(new Dialog_WinterTaxDeclaration(this));
    }

    internal bool SubmitDeclaration(int value, out string lowballReply)
    {
        lowballReply = null;
        if (quest?.State != QuestState.Ongoing || stage != WinterTaxStage.AwaitingDeclaration || TryExpireDeclaration())
            return true;

        int clamped = Math.Max(0, value);
        int minAudit = WinterTax.CalculateMinAuditCoal(expectedCoal);
        int minNormal = WinterTax.CalculateMinNormalCoal(expectedCoal);
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();

        if (clamped < minAudit)
        {
            int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                resolvedKingdom, -WinterTax.LowballGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_WinterTaxLowball));

            if (LastAutumnCampaign.KingdomIsHostile)
            {
                stage = WinterTaxStage.Resolved;
                quest.End(QuestEndOutcome.Fail, sendLetter: false);
                return true;
            }

            lowballReply = "LastAutumn_WinterTaxLowballReply".Translate(
                clamped, expectedCoal, actualDrop).Resolve();
            return false;
        }

        declaredCoal = clamped;
        if (clamped >= minNormal)
        {
            stage = WinterTaxStage.Resolved;
            WinterTax.GiveCoalDeliveryQuest(ResolveMap(), declaredCoal, expectedCoal);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
            return true;
        }

        stage = WinterTaxStage.AuditorInspecting;
        SpawnAuditor();
        return true;
    }

    private bool TryExpireDeclaration()
    {
        // Saves made before the deadline was introduced receive a full day to respond.
        if (responseDeadlineTick < 0)
            StartDeclarationDeadline();
        if (ResponseTicksRemaining > 0)
            return false;

        stage = WinterTaxStage.Resolved;
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom, -WinterTax.CoalOverdueGoodwillPenalty,
            reason: LastAutumnDefs.LastAutumn_WinterTaxDeclarationOverdue));

        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WinterTaxDeclarationOverdueLetterLabel".Translate(),
            "LastAutumn_WinterTaxDeclarationOverdueLetterText".Translate(actualDrop),
            LetterDefOf.NegativeEvent, LookTargets.Invalid, relatedFaction: resolvedKingdom, quest: quest);
        quest.End(QuestEndOutcome.Fail, sendLetter: false);
        return true;
    }

    private void SpawnAuditor()
    {
        Map map = ResolveMap();
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        if (map == null)
        {
            stage = WinterTaxStage.Resolved;
            WinterTax.GiveCoalDeliveryQuest(null, expectedCoal, expectedCoal);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return;
        }

        if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, 0.5f) &&
            !CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map), map,
                CellFinder.EdgeRoadChance_Neutral, out entry))
        {
            entry = map.Center;
        }

        PawnKindDef kind = WinterTax.ResolveAuditorPawnKind();
        var request = new PawnGenerationRequest(
            kind,
            faction: resolvedKingdom,
            tile: map.Tile,
            forceGenerateNewPawn: true,
            mustBeCapableOfViolence: true,
            allowAddictions: false,
            developmentalStages: DevelopmentalStage.Adult);

        auditor = PawnGenerator.GeneratePawn(request);
        WinterTax.CleanInitialInjuries(auditor);
        GenSpawn.Spawn(auditor, entry, map);

        int duration = Rand.RangeInclusive(WinterTax.MinAuditDurationTicks, WinterTax.MaxAuditDurationTicks);
        var lordJob = new LordJob_WinterTaxAuditor(resolvedKingdom, auditor, duration, this);
        LordMaker.MakeNewLord(resolvedKingdom, lordJob, map, new List<Pawn> { auditor });

        string auditorName = auditor.Name?.ToStringShort ?? auditor.LabelShort ?? "auditor";
        quest.description = "LastAutumn_WinterTaxDescription_Auditing".Translate(
            auditorName, declaredCoal, expectedCoal, BribeCost).RawText;

        TaggedString letterLabel = "LastAutumn_WinterTaxAuditorLetterLabel".Translate();
        TaggedString letterText = "LastAutumn_WinterTaxAuditorLetterText".Translate(
            auditorName, declaredCoal, expectedCoal, BribeCost);

        Find.LetterStack?.ReceiveLetter(
            letterLabel,
            letterText,
            LetterDefOf.ThreatSmall,
            new LookTargets(auditor),
            relatedFaction: resolvedKingdom,
            quest: quest);

        var popupNode = new DiaNode(letterText);
        popupNode.options.Add(new DiaOption("OK".Translate()) { resolveTree = true });
        Find.WindowStack?.Add(new Dialog_NodeTree(popupNode, title: letterLabel)
        {
            closeOnCancel = true
        });
    }

    public override void QuestPartTick()
    {
        if (quest?.State != QuestState.Ongoing || stage == WinterTaxStage.Resolved)
            return;

        if (stage == WinterTaxStage.AwaitingDeclaration)
        {
            TryExpireDeclaration();
            return;
        }

        if (stage == WinterTaxStage.AwaitingDeathExplanation)
        {
            CheckExplanationDeadlineAndCustody();
            return;
        }

        if (auditor?.Dead == true)
        {
            NotifyAuditorDied(null, null);
            return;
        }

        if (WinterTax.HasAuditorInCustody(auditor))
        {
            NotifyAuditorImprisoned();
            return;
        }

        if (auditorWasImprisoned)
        {
            ResolveUnansweredAudit(null, "LastAutumn_WinterTaxAuditorLostLetterText");
            return;
        }

        if (LastAutumnCampaign.KingdomIsHostile)
        {
            stage = WinterTaxStage.Resolved;
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return;
        }

        if (auditor == null || (!auditor.Spawned && auditor.ParentHolder is not Pawn_CarryTracker))
        {
            NotifyAuditorExitedMapAlive();
            return;
        }

        // Prevent accidental hypothermia while the auditor is freely wandering outdoors in Chapter 3.
        if (auditor.Spawned && !auditor.IsPrisoner && !auditor.Downed &&
            auditor.apparel?.WornApparelCount > 0 &&
            auditor.GetLord()?.LordJob is LordJob_WinterTaxAuditor &&
            auditor.CanReachMapEdge())
        {
            Hediff hypo = auditor.health?.hediffSet?.GetFirstHediffOfDef(HediffDefOf.Hypothermia);
            if (hypo != null && hypo.Severity > 0.05f)
                hypo.Severity = 0.05f;
        }
    }

    internal void NotifyAuditorBribed()
    {
        if (stage != WinterTaxStage.AuditorInspecting || bribed)
            return;

        bribed = true;
        stage = WinterTaxStage.Resolved;
        Map map = ResolveMap();
        if (!LastAutumnCampaign.KingdomIsHostile)
            WinterTax.GiveCoalDeliveryQuest(map, declaredCoal, expectedCoal);
        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal void NotifyAuditorExitedMapAlive()
    {
        if (quest?.State != QuestState.Ongoing || stage != WinterTaxStage.AuditorInspecting ||
            bribed || auditor?.Dead == true)
            return;

        if (auditorWasImprisoned)
        {
            if (!WinterTax.HasAuditorInCustody(auditor))
                ResolveUnansweredAudit(null, "LastAutumn_WinterTaxAuditorLostLetterText");
            return;
        }

        stage = WinterTaxStage.Resolved;
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        int goodwillPenalty = hostileActionTaken
            ? WinterTax.ThreatenedAuditorEscapedGoodwillPenalty
            : WinterTax.UnderreportExposedGoodwillPenalty;
        int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom, -goodwillPenalty,
            reason: hostileActionTaken
                ? LastAutumnDefs.LastAutumn_WinterTaxThreatenedAuditorEscaped
                : LastAutumnDefs.LastAutumn_WinterTaxUnderreportExposed));

        string letterTextKey = hostileActionTaken
            ? "LastAutumn_WinterTaxThreatenedAuditorEscapedLetterText"
            : "LastAutumn_WinterTaxExposedLetterText";
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WinterTaxExposedLetterLabel".Translate(),
            letterTextKey.Translate(WinterTax.AuditorName(auditor), declaredCoal, expectedCoal, actualDrop),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: resolvedKingdom,
            quest: quest);

        WinterTax.GiveCoalDeliveryQuest(ResolveMap(), expectedCoal, expectedCoal, enforceAfterHostility: hostileActionTaken);

        if (quest?.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal void NotifyAuditorImprisoned()
    {
        if (quest?.State != QuestState.Ongoing || stage != WinterTaxStage.AuditorInspecting)
            return;

        auditorWasImprisoned = true;
        hostileActionTaken = true;
        StartExplanationDeadline();
        UpdateExplanationDescription(alive: true);
        Messages.Message("LastAutumn_WinterTaxAuditorImprisonedMsg".Translate(WinterTax.AuditorName(auditor)),
            auditor, MessageTypeDefOf.NeutralEvent);
    }

    internal void NotifyAuditorDied(DamageInfo? dinfo, Hediff exactCulprit)
    {
        if (quest?.State != QuestState.Ongoing ||
            stage is not (WinterTaxStage.AuditorInspecting or WinterTaxStage.AwaitingDeathExplanation))
            return;

        if (actualDeathCause == ActualDeathCause.Unknown)
            actualDeathCause = WinterTax.IdentifyDeathCause(auditor, dinfo, exactCulprit, tookRoofCollapseDamage);

        if (stage == WinterTaxStage.AuditorInspecting)
            StartExplanationDeadline();
        UpdateExplanationDescription(alive: false);
        Messages.Message("LastAutumn_WinterTaxAuditorDeadRadioHint".Translate(WinterTax.AuditorName(auditor)),
            auditor?.Corpse != null ? new LookTargets(auditor.Corpse) : LookTargets.Invalid,
            MessageTypeDefOf.NeutralEvent);
    }

    private void StartExplanationDeadline()
    {
        stage = WinterTaxStage.AwaitingDeathExplanation;
        responseDeadlineTick = Find.TickManager.TicksGame + WinterTax.ResponseDeadlineTicks;
    }

    private void UpdateExplanationDescription(bool alive)
    {
        string descriptionKey = alive
            ? "LastAutumn_WinterTaxDescription_Imprisoned"
            : "LastAutumn_WinterTaxDescription_AuditorDead";
        quest.description = descriptionKey.Translate(WinterTax.AuditorName(auditor), declaredCoal, expectedCoal,
            WinterTax.RefusedExplanationGoodwillPenalty).RawText;
    }

    private bool CheckExplanationDeadlineAndCustody()
    {
        if (quest?.State != QuestState.Ongoing || stage != WinterTaxStage.AwaitingDeathExplanation)
            return false;

        bool alive = auditor?.Dead != true;
        if (responseDeadlineTick < 0)
        {
            StartExplanationDeadline();
            UpdateExplanationDescription(alive);
        }

        if (alive && !WinterTax.HasAuditorInCustody(auditor))
        {
            ResolveUnansweredAudit(null, "LastAutumn_WinterTaxAuditorLostLetterText");
            return false;
        }

        if (ResponseTicksRemaining > 0)
            return true;

        ResolveUnansweredAudit(null, "LastAutumn_WinterTaxExplanationOverdueLetterText");
        return false;
    }

    private void ResolveUnansweredAudit(Map map, string letterTextKey)
    {
        stage = WinterTaxStage.Resolved;
        WinterTax.ResolveUnansweredAudit(quest, map ?? ResolveMap(), auditor, kingdom, declaredCoal, expectedCoal, letterTextKey);
    }

    internal void RefuseToExplainDeath(Map map)
    {
        if (CheckExplanationDeadlineAndCustody())
            ResolveUnansweredAudit(map, "LastAutumn_WinterTaxRefusedExplainLetterText");
    }

    internal void FabricateDeathCause(Map map, ClaimedDeathCause claimedCause)
    {
        if (!CheckExplanationDeadlineAndCustody())
            return;

        if (WinterTax.GiveCorpseDeliveryQuest(map ?? ResolveMap(), auditor, claimedCause,
                declaredCoal, expectedCoal, actualDeathCause, tookRoofCollapseDamage) == null)
            return;

        stage = WinterTaxStage.Resolved;
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref wealthSnapshot, "wealthSnapshot");
        Scribe_Values.Look(ref expectedCoal, "expectedCoal", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref declaredCoal, "declaredCoal", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref stage, "stage", WinterTaxStage.AwaitingDeclaration);
        Scribe_References.Look(ref auditor, "auditor", saveDestroyedThings: true);
        Scribe_Values.Look(ref bribed, "bribed");
        Scribe_Values.Look(ref hostileActionTaken, "hostileActionTaken");
        Scribe_Values.Look(ref auditorWasImprisoned, "auditorImprisonedNotified");
        Scribe_Values.Look(ref responseDeadlineTick, "responseDeadlineTick", -1);
        Scribe_Values.Look(ref tookRoofCollapseDamage, "tookRoofCollapseDamage");
        Scribe_Values.Look(ref actualDeathCause, "actualDeathCause", ActualDeathCause.Unknown);
    }
}

public sealed class Dialog_WinterTaxDeclaration : Window
{
    private readonly QuestPart_WinterTax taxPart;
    private int inputValue;
    private string inputBuffer;
    private string errorReply;
    private Vector2 scrollPosition;

    public Dialog_WinterTaxDeclaration(QuestPart_WinterTax taxPart)
    {
        this.taxPart = taxPart;
        inputValue = taxPart.ExpectedCoal;
        inputBuffer = inputValue.ToString();
        forcePause = true;
        absorbInputAroundWindow = true;
        closeOnAccept = false;
        closeOnCancel = true;
        doCloseX = true;
    }

    public override Vector2 InitialSize => new Vector2(Math.Min(540f, UI.screenWidth), Math.Min(440f, UI.screenHeight));

    public override void DoWindowContents(Rect inRect)
    {
        if (taxPart == null || taxPart.quest?.State != QuestState.Ongoing ||
            taxPart.Stage != WinterTaxStage.AwaitingDeclaration)
        {
            Close();
            return;
        }

        bool acceptPressed = Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
        if (acceptPressed)
            Event.current.Use();

        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 34f), "LastAutumn_WinterTaxName".Translate());

        Text.Font = GameFont.Small;
        Rect submitRect = new Rect(inRect.center.x - 90f, inRect.yMax - 34f, 180f, 34f);
        Rect inputRow = new Rect(inRect.x, submitRect.y - 54f, inRect.width, 44f);
        Rect sliderRect = new Rect(inRect.x, inputRow.y - 32f, inRect.width, 28f);
        float infoTop = inRect.y + 38f;
        DrawDeclarationInfo(new Rect(inRect.x, infoTop, inRect.width, sliderRect.y - infoTop - 6f));

        int maxSlider = Math.Max(taxPart.ExpectedCoal * 2, 2000);
        int sliderVal = Mathf.Clamp(inputValue, 0, maxSlider);
        int slid = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, sliderVal, 0f, maxSlider,
            middleAlignment: true, leftAlignedLabel: "0", rightAlignedLabel: maxSlider.ToString(), roundTo: 1f));
        if (slid != sliderVal)
        {
            inputValue = slid;
            inputBuffer = inputValue.ToString();
        }

        Rect labelRect = new Rect(inputRow.x, inputRow.y, inputRow.width * 0.58f, inputRow.height);
        Rect fieldRect = new Rect(labelRect.xMax + 8f, inputRow.center.y - 14f, inputRow.width * 0.42f - 8f, 28f);
        Text.Anchor = TextAnchor.MiddleLeft;
        float ratio = taxPart.ExpectedCoal > 0 ? (float)inputValue / taxPart.ExpectedCoal : 0f;
        Widgets.Label(labelRect, "LastAutumn_WinterTaxInputLabel".Translate(ratio.ToStringPercent("F0")));
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.TextFieldNumeric(fieldRect, ref inputValue, ref inputBuffer, 0f, 1000000f);

        if (Widgets.ButtonText(submitRect, "LastAutumn_WinterTaxConfirmButton".Translate()) || acceptPressed)
            TrySubmit();
    }

    private void DrawDeclarationInfo(Rect rect)
    {
        Map map = taxPart.ResolveMap();
        int availableCoal = 0;
        if (map?.resourceCounter != null && LastAutumnDefs.LastAutumn_Coal != null)
            availableCoal = map.resourceCounter.GetCount(LastAutumnDefs.LastAutumn_Coal);

        string bodyText = "LastAutumn_WinterTaxDialogBody".Translate(
            taxPart.wealthSnapshot.ToStringMoney(),
            taxPart.ExpectedCoal,
            availableCoal,
            taxPart.ResponseTicksRemaining.ToStringTicksToPeriod()).Resolve();
        float width = rect.width - 18f;
        float bodyHeight = Text.CalcHeight(bodyText, width);
        float replyHeight = errorReply.NullOrEmpty() ? 0f : Text.CalcHeight(errorReply, width);
        float replyTop = bodyHeight + 8f;
        Widgets.BeginScrollView(rect, ref scrollPosition, new Rect(0f, 0f, width, replyTop + replyHeight));
        Widgets.Label(new Rect(0f, 0f, width, bodyHeight), bodyText);

        if (replyHeight > 0f)
        {
            GUI.color = ColorLibrary.RedReadable;
            Widgets.Label(new Rect(0f, replyTop, width, replyHeight), errorReply);
            GUI.color = Color.white;
        }
        Widgets.EndScrollView();
    }

    private void TrySubmit()
    {
        if (taxPart.SubmitDeclaration(inputValue, out string reply))
        {
            Close();
        }
        else
        {
            errorReply = reply;
            scrollPosition.y = float.MaxValue;
        }
    }
}

public sealed class LordJob_WinterTaxAuditor : LordJob
{
    internal const string LeaveMemo = "LastAutumn_WinterTaxAuditorLeave";
    internal const string FleeMemo = "LastAutumn_WinterTaxAuditorFlee";

    private Faction faction;
    private Pawn auditor;
    private int auditDurationTicks = WinterTax.MinAuditDurationTicks;
    private QuestPart_WinterTax taxPart;
    private bool fleeing;

    public LordJob_WinterTaxAuditor()
    {
    }

    public LordJob_WinterTaxAuditor(Faction faction, Pawn auditor, int auditDurationTicks, QuestPart_WinterTax taxPart)
    {
        this.faction = faction;
        this.auditor = auditor;
        this.auditDurationTicks = auditDurationTicks > 0 ? auditDurationTicks : WinterTax.MinAuditDurationTicks;
        this.taxPart = taxPart;
    }

    internal Pawn Auditor => auditor;
    internal QuestPart_WinterTax TaxPart => taxPart ??= WinterTax.FindQuestPartForAuditor(auditor);
    internal bool Fleeing => fleeing;

    public override StateGraph CreateGraph()
    {
        var graph = new StateGraph();
        var auditToil = new LordToil_AuditWinterTax();
        graph.StartingToil = auditToil;

        var exitToil = new LordToil_ExitMap(LocomotionUrgency.Jog, canDig: true, interruptCurrentJob: true);
        graph.AddToil(exitToil);

        var fleeToil = new LordToil_ExitMap(LocomotionUrgency.Sprint, canDig: true, interruptCurrentJob: true);
        graph.AddToil(fleeToil);

        var leave = new Transition(auditToil, exitToil);
        leave.AddTrigger(new Trigger_Memo(LeaveMemo));
        leave.AddPostAction(new TransitionAction_WakeAll());
        leave.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(leave);

        var flee = new Transition(auditToil, fleeToil);
        flee.AddSource(exitToil);
        flee.AddTrigger(new Trigger_Memo(FleeMemo));
        flee.AddPostAction(new TransitionAction_WakeAll());
        flee.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(flee);

        var timeout = new Transition(auditToil, exitToil);
        timeout.AddTrigger(new Trigger_TicksPassed(auditDurationTicks > 0 ? auditDurationTicks : WinterTax.MinAuditDurationTicks));
        timeout.AddPreAction(new TransitionAction_Custom(NotifyAuditTimedOut));
        timeout.AddPostAction(new TransitionAction_WakeAll());
        timeout.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(timeout);

        var anomalousWeather = new Transition(auditToil, exitToil);
        anomalousWeather.AddTrigger(new Trigger_PawnExperiencingAnomalousWeather());
        anomalousWeather.AddPostAction(new TransitionAction_WakeAll());
        anomalousWeather.AddPostAction(new TransitionAction_EndAllJobs());
        graph.AddTransition(anomalousWeather);

        return graph;
    }

    private void NotifyAuditTimedOut()
    {
        if (TaxPart?.bribed == true || fleeing)
            return;

        string auditorName = auditor?.Name?.ToStringShort ?? auditor?.LabelShort ?? "";
        Messages.Message("LastAutumn_WinterTaxAuditorFinishedLeaving".Translate(auditorName),
            auditor, MessageTypeDefOf.NegativeEvent);
    }

    internal void NotifyFlee()
    {
        if (TaxPart != null)
            TaxPart.hostileActionTaken = true;

        if (fleeing || auditor == null || auditor.Dead)
            return;

        fleeing = true;
        if (auditor.mindState != null)
            auditor.mindState.meleeThreat = null;
        if (auditor.InMentalState)
            auditor.mindState?.mentalStateHandler?.Reset();

        string auditorName = auditor.Name?.ToStringShort ?? auditor.LabelShort ?? "";
        Messages.Message("LastAutumn_WinterTaxAuditorFleeing".Translate(auditorName),
            auditor, MessageTypeDefOf.ThreatSmall);
        lord?.ReceiveMemo(FleeMemo);
    }

    internal bool CanTalkTo(Pawn target) =>
        target != null && target == auditor && target.Spawned && !target.Downed && !target.Dead &&
        !target.InMentalState && !fleeing && TaxPart != null && !TaxPart.bribed &&
        TaxPart.Stage == WinterTaxStage.AuditorInspecting &&
        (faction == null || !faction.HostileTo(Faction.OfPlayer)) &&
        lord?.CurLordToil is LordToil_AuditWinterTax;

    internal static bool CanTalk(Pawn colonist) =>
        colonist != null && colonist.Spawned && colonist.IsFreeColonist && !colonist.Downed &&
        !colonist.InMentalState && colonist.health?.capacities?.CapableOf(PawnCapacityDefOf.Talking) == true;

    internal void OpenDialogue(Pawn colonist)
    {
        if (auditor == null || TaxPart == null)
            return;

        int bribeCost = TaxPart.BribeCost;
        string auditorName = auditor.Name?.ToStringShort ?? auditor.LabelShort ?? "";
        var node = new DiaNode("LastAutumn_WinterTaxAuditorDialogue".Translate(
            auditorName, TaxPart.DeclaredCoal, TaxPart.ExpectedCoal, bribeCost));

        var bribeOption = new DiaOption("LastAutumn_WinterTaxAuditorBribe".Translate(bribeCost))
        {
            action = () => TryPayBribe(colonist),
            resolveTree = true
        };
        if (!TryFindBribeSilver(colonist, bribeCost, out _))
            bribeOption.Disable("LastAutumn_DeserterSearcherInsufficientSilver".Translate());
        node.options.Add(bribeOption);
        node.options.Add(new DiaOption("LastAutumn_DeserterSearcherCancel".Translate())
        {
            resolveTree = true
        });
        Find.WindowStack.Add(new Dialog_NodeTree(node, title: "LastAutumn_WinterTaxAuditorLetterLabel".Translate())
        {
            closeOnCancel = true
        });
    }

    internal static bool TryFindBribeSilver(Pawn colonist, int requiredSilver, out List<Thing> silver)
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
            if (total >= requiredSilver)
                return true;
        }
        return false;
    }

    internal bool TryPayBribe(Pawn colonist)
    {
        if (!CanTalk(colonist) || !CanTalkTo(auditor) || colonist.Map != Map || TaxPart == null)
            return false;

        int bribeCost = TaxPart.BribeCost;
        if (!TryFindBribeSilver(colonist, bribeCost, out List<Thing> silver))
        {
            Messages.Message("LastAutumn_DeserterSearcherInsufficientSilver".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }

        OrbitalQuestDelivery.TransferCargo(silver, bribeCost);
        string auditorName = auditor.Name?.ToStringShort ?? auditor.LabelShort ?? "";
        Messages.Message("LastAutumn_WinterTaxAuditorBribed".Translate(auditorName),
            auditor, MessageTypeDefOf.PositiveEvent);
        TaxPart.NotifyAuditorBribed();
        lord?.ReceiveMemo(LeaveMemo);
        return true;
    }

    public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
    {
        base.Notify_PawnLost(p, condition);
        if (p != auditor || TaxPart == null)
            return;

        if (condition == PawnLostCondition.ExitedMap && !p.Dead)
        {
            if (TaxPart.bribed)
                return;
            TaxPart.NotifyAuditorExitedMapAlive();
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref faction, "faction");
        Scribe_References.Look(ref auditor, "auditor");
        Scribe_Values.Look(ref auditDurationTicks, "auditDurationTicks", WinterTax.MinAuditDurationTicks);
        Scribe_Values.Look(ref fleeing, "fleeing");
    }
}

public sealed class LordToil_AuditWinterTax : LordToil
{
    public override void UpdateAllDuties()
    {
        DutyDef dutyDef = LastAutumnDefs.LastAutumn_AuditWinterTax
            ?? DefDatabase<DutyDef>.GetNamedSilentFail("LastAutumn_AuditWinterTax")
            ?? LastAutumnDefs.LastAutumn_SearchForDeserter
            ?? DutyDefOf.WanderClose;
        for (int i = 0; i < lord.ownedPawns.Count; i++)
        {
            Pawn pawn = lord.ownedPawns[i];
            if (pawn?.mindState != null)
                pawn.mindState.duty = new PawnDuty(dutyDef);
        }
    }
}

public sealed class FloatMenuOptionProvider_TalkToWinterTaxAuditor : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        if (clickedPawn.GetLord()?.LordJob is not LordJob_WinterTaxAuditor audit || !audit.CanTalkTo(clickedPawn))
            return null;

        Pawn colonist = context.FirstSelectedPawn;
        TaggedString label = "LastAutumn_DeserterSearcherTalk".Translate(clickedPawn.LabelShort);
        if (!LordJob_WinterTaxAuditor.CanTalk(colonist))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate(), null);

        if (!colonist.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption("LastAutumn_DeserterSearcherCannotTalk".Translate() + ": " + "NoPath".Translate(), null);

        JobDef talkJobDef = LastAutumnDefs.LastAutumn_TalkToWinterTaxAuditor
            ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_TalkToWinterTaxAuditor");
        var option = new FloatMenuOption(label, () =>
        {
            Job job = JobMaker.MakeJob(talkJobDef, clickedPawn);
            colonist.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }, MenuOptionPriority.InitiateSocial);
        return FloatMenuUtility.DecoratePrioritizedTask(option, colonist, clickedPawn);
    }
}

public sealed class JobDriver_TalkToWinterTaxAuditor : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var target = (Pawn)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !LordJob_WinterTaxAuditor.CanTalk(pawn) ||
            target.GetLord()?.LordJob is not LordJob_WinterTaxAuditor audit || !audit.CanTalkTo(target));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (target.GetLord()?.LordJob is LordJob_WinterTaxAuditor audit && audit.CanTalkTo(target))
                audit.OpenDialogue(pawn);
        });
    }
}

public sealed class QuestNode_WinterTaxCoalDelivery : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float wealth = map?.wealthWatcher?.WealthTotal ?? 100000f;
        int defaultExpected = WinterTax.CalculateExpectedCoal(wealth);
        int expectedCoal = slate.Get("expectedCoal", defaultExpected);
        int coalRequired = slate.Get("coalRequired", expectedCoal);
        int contribution = WinterTax.CalculateCoalContributionReward(coalRequired, expectedCoal);
        bool overSubmitted = coalRequired > expectedCoal;

        slate.Set("resolvedQuestName", "LastAutumn_WinterTaxCoalDeliveryName".Translate().RawText);
        TaggedString desc = overSubmitted
            ? "LastAutumn_WinterTaxCoalDeliveryDescOver".Translate(
                coalRequired, WinterTax.CoalDeliveryDays, contribution, WinterTax.CoalOverdueGoodwillPenalty)
            : "LastAutumn_WinterTaxCoalDeliveryDesc".Translate(
                coalRequired, WinterTax.CoalDeliveryDays, contribution, WinterTax.CoalOverdueGoodwillPenalty);
        slate.Set("resolvedQuestDescription", desc.RawText);

        var objective = quest.AddPart<QuestPart_WinterTaxCoalDelivery>();
        objective.kingdom = kingdom;
        objective.coalRequired = coalRequired;
        objective.expectedCoal = expectedCoal;
        objective.contributionReward = contribution;
        objective.AddRewardChoice();

        QuestPart_Delay deadline = quest.Delay(QuestPart_WinterTaxCoalDelivery.DeadlineTicks, inner: null,
            isQuestTimeout: true);
        quest.End(QuestEndOutcome.Fail, inSignal: deadline.OutSignalCompleted, sendStandardLetter: true,
            playSound: true);
    }
}

public sealed class QuestPart_WinterTaxCoalDelivery : QuestPart_SingleOrbitalCountDelivery
{
    internal const int DeadlineTicks = WinterTax.CoalDeliveryDays * GenDate.TicksPerDay;

    internal int coalRequired = WinterTax.MinExpectedCoal;
    internal int expectedCoal = WinterTax.MinExpectedCoal;
    internal int contributionReward = 10;

    internal int CoalRequired => coalRequired;
    internal int ContributionReward => contributionReward;

    protected override int TargetCount => coalRequired;
    protected override int DeliveryDeadlineTicks => DeadlineTicks;
    protected override string ItemLabel => LastAutumnDefs.LastAutumn_Coal?.label ?? string.Empty;
    public override string SubmitButtonLabel => "LastAutumn_WinterTaxCoalSubmit".Translate(RemainingCount);
    public override string DialogTitle => "LastAutumn_WinterTaxCoalDeliveryName".Translate();

    protected override bool MatchesItem(Thing item) => item.def == LastAutumnDefs.LastAutumn_Coal;

    internal void AddRewardChoice()
    {
        var choice = new QuestPart_Choice.Choice();
        choice.rewards.Add(new Reward_KingdomContribution { amount = contributionReward });
        var choices = new QuestPart_Choice();
        choices.choices.Add(choice);
        quest.AddPart(choices);
    }

    protected override void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map)
    {
        Current.Game.GetComponent<LastAutumnCampaign>()?.AddKingdomContribution(contributionReward);
        Messages.Message("LastAutumn_WinterTaxCoalSubmittedMsg".Translate(coalRequired, contributionReward),
            MessageTypeDefOf.PositiveEvent, historical: false);
        quest.End(QuestEndOutcome.Success);
    }

    public override void Cleanup()
    {
        if (kingdom != null && (quest.State == QuestState.EndedOfferExpired ||
            (quest.State == QuestState.EndedFailed && quest.TicksSinceAccepted >= DeadlineTicks)))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(kingdom, -WinterTax.CoalOverdueGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_OverdueWinterTaxCoal);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref coalRequired, "coalRequired", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref expectedCoal, "expectedCoal", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref contributionReward, "contributionReward", 10);
    }
}

public sealed class QuestNode_WinterTaxCorpseDelivery : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float wealth = map?.wealthWatcher?.WealthTotal ?? 100000f;
        int defaultExpected = WinterTax.CalculateExpectedCoal(wealth);
        int expectedCoal = slate.Get("expectedCoal", defaultExpected);
        int declaredCoal = slate.Get("declaredCoal", Mathf.RoundToInt(expectedCoal * 0.6f));
        var claimedCause = (ClaimedDeathCause)slate.Get("claimedCause", (int)ClaimedDeathCause.RoofCollapse);
        if (claimedCause == ClaimedDeathCause.None)
            claimedCause = ClaimedDeathCause.RoofCollapse;
        var actualDeathCause = (ActualDeathCause)slate.Get("actualDeathCause", (int)ActualDeathCause.Unknown);
        bool tookRoofCollapseDamage = slate.Get("tookRoofCollapseDamage", false);

        Pawn auditor = slate.Get<Pawn>("auditor");
        if (auditor == null && map != null)
        {
            // Fallback for Dev Mode triggering LastAutumn_WinterTaxCorpseDelivery directly.
            PawnKindDef kind = WinterTax.ResolveAuditorPawnKind();
            auditor = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                kind, faction: kingdom, tile: map.Tile, forceGenerateNewPawn: true,
                mustBeCapableOfViolence: true, allowAddictions: false,
                developmentalStages: DevelopmentalStage.Adult));
            WinterTax.CleanInitialInjuries(auditor);
            IntVec3 dropCell = DropCellFinder.TradeDropSpot(map);
            GenSpawn.Spawn(auditor, dropCell, map);
            var collapseDinfo = new DamageInfo(DamageDefOf.Crush, 999f, 999f, -1f, null,
                auditor.health.hediffSet.GetBrain(), null, DamageInfo.SourceCategory.Collapse);
            auditor.Kill(collapseDinfo);
            actualDeathCause = ActualDeathCause.RoofCollapse;
            tookRoofCollapseDamage = true;
        }

        PlanetTile homeTile = map?.Tile ?? PlanetTile.Invalid;
        if (!TileFinder.TryFindNewSiteTile(out PlanetTile rendezvousTile, homeTile, 2, 8,
            selectLandmarkChance: 0f,
            validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                            (!homeTile.Valid || Find.WorldReachability.CanReach(homeTile, t))))
        {
            if (!TileFinder.TryFindNewSiteTile(out rendezvousTile, homeTile, 1, 20, selectLandmarkChance: 0f))
                rendezvousTile = TileFinder.RandomSettlementTileFor(null);
        }

        var rendezvous = (WorldObject_KingdomRendezvous)WorldObjectMaker.MakeWorldObject(
            LastAutumnDefs.LastAutumn_KingdomRendezvous);
        rendezvous.Tile = rendezvousTile;
        rendezvous.SetFaction(kingdom);
        Find.WorldObjects.Add(rendezvous);

        string auditorName = auditor?.Name?.ToStringShort ?? auditor?.LabelShort ?? "auditor";
        TaggedString causeLabel = (claimedCause == ClaimedDeathCause.Hypothermia
            ? "LastAutumn_WinterTaxDeathCauseHypothermia"
            : "LastAutumn_WinterTaxDeathCauseRoofCollapse").Translate();

        slate.Set("resolvedQuestName", "LastAutumn_WinterTaxCorpseDeliveryName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WinterTaxCorpseDeliveryDesc".Translate(
            auditorName, causeLabel, WinterTax.CorpseDeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_WinterTaxCorpseDelivery>();
        objective.mapParent = map?.Parent;
        objective.kingdom = kingdom;
        objective.auditor = auditor;
        objective.auditorAliveWhenReported = auditor is { Dead: false };
        objective.rendezvous = rendezvous;
        objective.claimedCause = claimedCause;
        objective.actualDeathCause = actualDeathCause;
        objective.tookRoofCollapseDamage = tookRoofCollapseDamage;
        objective.declaredCoal = declaredCoal;
        objective.expectedCoal = expectedCoal;
        rendezvous.objective = objective;

        // The inner action runs during quest generation. Resolve the audit from the runtime signal.
        QuestPart_Delay deadline = quest.Delay(QuestPart_WinterTaxCorpseDelivery.DeadlineTicks, inner: null,
            isQuestTimeout: true);
        objective.deadlineSignal = deadline.OutSignalCompleted;
    }
}

public sealed class QuestPart_WinterTaxCorpseDelivery : QuestPart
{
    internal const int DeadlineTicks = WinterTax.CorpseDeliveryDays * GenDate.TicksPerDay;

    internal MapParent mapParent;
    internal Faction kingdom;
    internal Pawn auditor;
    internal bool auditorAliveWhenReported;
    internal WorldObject_KingdomRendezvous rendezvous;
    internal ClaimedDeathCause claimedCause = ClaimedDeathCause.RoofCollapse;
    internal ActualDeathCause actualDeathCause = ActualDeathCause.Unknown;
    internal bool tookRoofCollapseDamage;
    internal int declaredCoal = WinterTax.MinExpectedCoal;
    internal int expectedCoal = WinterTax.MinExpectedCoal;
    internal string deadlineSignal;
    private bool resolved;

    internal Pawn Auditor => auditor;
    internal bool IsResolved => resolved;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (rendezvous?.Spawned == true)
                yield return rendezvous;
            if (auditor?.Corpse != null && auditor.Corpse.SpawnedOrAnyParentSpawned)
                yield return auditor.Corpse;
        }
    }

    internal Map ResolveMap() =>
        mapParent?.Map
        ?? Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Map
        ?? Find.AnyPlayerHomeMap
        ?? Find.CurrentMap;

    internal bool IsAuditorCorpse(Thing thing)
    {
        if (thing is not Corpse corpse || corpse.InnerPawn == null)
            return false;

        if (auditor != null)
            return corpse.InnerPawn == auditor;

        return corpse.InnerPawn.kindDef == LastAutumnDefs.LastAutumn_RatkinAuditor;
    }

    internal bool CheckLostAuditor()
    {
        if (resolved || quest.State != QuestState.Ongoing || !auditorAliveWhenReported ||
            auditor?.Dead == true || WinterTax.HasAuditorInCustody(auditor))
            return false;

        resolved = true;
        QuestPart_DestroyWorldObject.TryRemove(rendezvous);
        WinterTax.ResolveUnansweredAudit(quest, ResolveMap(), auditor, kingdom, declaredCoal, expectedCoal,
            "LastAutumn_WinterTaxAuditorLostLetterText");
        return true;
    }

    internal void NotifyCorpseDelivered(Corpse corpse)
    {
        if (resolved || quest.State != QuestState.Ongoing)
            return;

        resolved = true;
        Pawn targetPawn = corpse?.InnerPawn ?? auditor;
        corpse?.Destroy();

        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        string auditorName = targetPawn?.Name?.ToStringShort ?? targetPawn?.LabelShort ?? "";

        if (WinterTax.HasMissingVitalOrgan(targetPawn))
        {
            int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                resolvedKingdom, -WinterTax.CorpseOrganMissingGoodwillPenalty,
                reason: LastAutumnDefs.LastAutumn_WinterTaxCorpseOrganMissing));

            string easterEggKey = claimedCause == ClaimedDeathCause.Hypothermia
                ? "LastAutumn_WinterTaxForensicOrganMissingColdText"
                : "LastAutumn_WinterTaxForensicOrganMissingRoofText";
            TaggedString label = "LastAutumn_WinterTaxForensicOrganMissingLabel".Translate();
            TaggedString text = easterEggKey.Translate(auditorName, actualDrop);

            Find.LetterStack?.ReceiveLetter(label, text, LetterDefOf.NegativeEvent,
                LookTargets.Invalid, relatedFaction: resolvedKingdom, quest: quest);
            Find.WindowStack?.Add(new Dialog_MessageBox(text, "OK".Translate(), title: label));
        }
        else
        {
            bool causeMatches = WinterTax.DoesDeathCauseMatch(
                targetPawn, claimedCause, actualDeathCause, tookRoofCollapseDamage);
            bool diedOrCrushedByRoof = actualDeathCause == ActualDeathCause.RoofCollapse || tookRoofCollapseDamage;
            float mismatchWounds = WinterTax.GetNonMatchingWoundSeverity(
                targetPawn, claimedCause, diedOrCrushedByRoof);

            if (!causeMatches || mismatchWounds >= WinterTax.MaxAllowedMismatchWoundSeverity)
            {
                int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                    resolvedKingdom, -WinterTax.CorpseSuspiciousGoodwillPenalty,
                    reason: LastAutumnDefs.LastAutumn_WinterTaxCorpseSuspicious));

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_WinterTaxForensicSuspiciousLabel".Translate(),
                    "LastAutumn_WinterTaxForensicSuspiciousText".Translate(
                        auditorName, actualDrop),
                    LetterDefOf.NegativeEvent,
                    LookTargets.Invalid,
                    relatedFaction: resolvedKingdom,
                    quest: quest);
            }
            else
            {
                int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
                    resolvedKingdom, -WinterTax.CorpseAcceptedGoodwillPenalty,
                    reason: LastAutumnDefs.LastAutumn_WinterTaxCorpseAccepted));

                Find.LetterStack?.ReceiveLetter(
                    "LastAutumn_WinterTaxForensicAcceptedLabel".Translate(),
                    "LastAutumn_WinterTaxForensicAcceptedText".Translate(
                        auditorName, actualDrop),
                    LetterDefOf.NeutralEvent,
                    LookTargets.Invalid,
                    relatedFaction: resolvedKingdom,
                    quest: quest);
            }
        }

        QuestPart_DestroyWorldObject.TryRemove(rendezvous);
        if (!LastAutumnCampaign.KingdomIsHostile)
            WinterTax.GiveCoalDeliveryQuest(ResolveMap(), declaredCoal, expectedCoal);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag == deadlineSignal && quest.State == QuestState.Ongoing)
            NotifyDeadlineExpired();
    }

    private void NotifyDeadlineExpired()
    {
        if (resolved || CheckLostAuditor())
            return;

        resolved = true;
        Faction resolvedKingdom = kingdom ?? LastAutumnCampaign.GetOrCreateKingdom();
        int actualDrop = Math.Max(0, -LastAutumnCampaign.TryAffectFactionGoodwill(
            resolvedKingdom, -WinterTax.CorpseOverdueGoodwillPenalty,
            reason: LastAutumnDefs.LastAutumn_WinterTaxCorpseOverdue));

        string auditorName = auditor?.Name?.ToStringShort ?? auditor?.LabelShort ?? "";
        Find.LetterStack?.ReceiveLetter(
            "LastAutumn_WinterTaxForensicOverdueLabel".Translate(),
            "LastAutumn_WinterTaxForensicOverdueText".Translate(
                auditorName, actualDrop),
            LetterDefOf.NegativeEvent,
            LookTargets.Invalid,
            relatedFaction: resolvedKingdom,
            quest: quest);

        QuestPart_DestroyWorldObject.TryRemove(rendezvous);
        if (!LastAutumnCampaign.KingdomIsHostile)
            WinterTax.GiveCoalDeliveryQuest(ResolveMap(), declaredCoal, expectedCoal);
        if (quest.State == QuestState.Ongoing)
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    public override void Cleanup()
    {
        QuestPart_DestroyWorldObject.TryRemove(rendezvous);
        if (!resolved && (quest.State == QuestState.EndedOfferExpired ||
            (quest.State == QuestState.EndedFailed && quest.TicksSinceAccepted >= DeadlineTicks)))
        {
            NotifyDeadlineExpired();
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref auditor, "auditor", saveDestroyedThings: true);
        Scribe_Values.Look(ref auditorAliveWhenReported, "auditorAliveWhenReported");
        Scribe_References.Look(ref rendezvous, "rendezvous");
        Scribe_Values.Look(ref claimedCause, "claimedCause", ClaimedDeathCause.RoofCollapse);
        Scribe_Values.Look(ref actualDeathCause, "actualDeathCause", ActualDeathCause.Unknown);
        Scribe_Values.Look(ref tookRoofCollapseDamage, "tookRoofCollapseDamage");
        Scribe_Values.Look(ref declaredCoal, "declaredCoal", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref expectedCoal, "expectedCoal", WinterTax.MinExpectedCoal);
        Scribe_Values.Look(ref deadlineSignal, "deadlineSignal");
        Scribe_Values.Look(ref resolved, "resolved");
        if (Scribe.mode == LoadSaveMode.PostLoadInit && rendezvous != null)
            rendezvous.objective = this;
    }
}

public sealed class WorldObject_KingdomRendezvous : WorldObject
{
    internal QuestPart_WinterTaxCorpseDelivery objective;

    internal QuestPart_WinterTaxCorpseDelivery Objective
    {
        get
        {
            if (objective != null)
                return objective;

            List<Quest> quests = Find.QuestManager?.QuestsListForReading;
            if (quests != null)
            {
                for (int i = 0; i < quests.Count; i++)
                {
                    if (quests[i].TryGetFirstPartOfType(out QuestPart_WinterTaxCorpseDelivery part) &&
                        part.rendezvous == this)
                    {
                        objective = part;
                        return objective;
                    }
                }
            }
            return null;
        }
    }

    internal bool IsAuditorCorpse(Thing thing) =>
        Objective?.IsAuditorCorpse(thing) == true;

    internal static Corpse FindAuditorCorpseInCaravan(Caravan caravan, WorldObject_KingdomRendezvous rendezvous)
    {
        if (caravan == null || rendezvous == null)
            return null;

        foreach (Thing item in CaravanInventoryUtility.AllInventoryItems(caravan))
        {
            if (rendezvous.IsAuditorCorpse(item))
                return (Corpse)item;
        }

        List<Pawn> pawns = caravan.PawnsListForReading;
        for (int i = 0; i < pawns.Count; i++)
        {
            Thing carried = pawns[i]?.carryTracker?.CarriedThing;
            if (rendezvous.IsAuditorCorpse(carried))
                return (Corpse)carried;
        }
        return null;
    }

    internal static bool AnyPodHasAuditorCorpse(IEnumerable<IThingHolder> pods, WorldObject_KingdomRendezvous rendezvous)
    {
        if (pods == null || rendezvous == null)
            return false;

        foreach (IThingHolder pod in pods)
        {
            ThingOwner things = pod?.GetDirectlyHeldThings();
            if (things == null)
                continue;

            for (int i = 0; i < things.Count; i++)
            {
                if (rendezvous.IsAuditorCorpse(things[i]))
                    return true;
            }
        }
        return false;
    }

    internal void DeliverFromCaravan(Caravan caravan)
    {
        if (Objective == null || Objective.IsResolved)
            return;

        Corpse corpse = FindAuditorCorpseInCaravan(caravan, this);
        if (corpse == null)
        {
            Messages.Message("LastAutumn_WinterTaxCaravanMissingCorpse".Translate(),
                caravan, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        corpse.holdingOwner?.Remove(corpse);
        Objective.NotifyCorpseDelivered(corpse);
    }

    protected override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (!Spawned)
            return;

        QuestPart_WinterTaxCorpseDelivery activeObjective = Objective;
        if (activeObjective == null || activeObjective.IsResolved || activeObjective.CheckLostAuditor())
            return;

        List<Caravan> caravans = Find.WorldObjects?.Caravans;
        if (caravans == null)
            return;

        for (int i = 0; i < caravans.Count; i++)
        {
            Caravan caravan = caravans[i];
            if (caravan != null && caravan.IsPlayerControlled && caravan.Tile == Tile &&
                !caravan.pather.MovingNow && FindAuditorCorpseInCaravan(caravan, this) != null)
            {
                DeliverFromCaravan(caravan);
                break;
            }
        }
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
    {
        foreach (FloatMenuOption option in base.GetFloatMenuOptions(caravan))
            yield return option;

        foreach (FloatMenuOption option in CaravanArrivalAction_DeliverAuditorCorpse.GetFloatMenuOptions(caravan, this))
            yield return option;
    }

    public override IEnumerable<FloatMenuOption> GetTransportersFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction)
    {
        foreach (FloatMenuOption option in base.GetTransportersFloatMenuOptions(pods, launchAction))
            yield return option;

        foreach (FloatMenuOption option in TransportersArrivalAction_DeliverAuditorCorpse.GetFloatMenuOptions(launchAction, pods, this))
            yield return option;
    }

    public override IEnumerable<FloatMenuOption> GetShuttleFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction)
    {
        foreach (FloatMenuOption option in base.GetShuttleFloatMenuOptions(pods, launchAction))
            yield return option;

        foreach (FloatMenuOption option in TransportersArrivalAction_DeliverAuditorCorpse.GetFloatMenuOptions(launchAction, pods, this))
            yield return option;
    }
}

public sealed class CaravanArrivalAction_DeliverAuditorCorpse : CaravanArrivalAction
{
    private WorldObject_KingdomRendezvous rendezvous;

    public CaravanArrivalAction_DeliverAuditorCorpse()
    {
    }

    public CaravanArrivalAction_DeliverAuditorCorpse(WorldObject_KingdomRendezvous rendezvous)
    {
        this.rendezvous = rendezvous;
    }

    public override string Label => "LastAutumn_WinterTaxDeliverCorpseOption".Translate(rendezvous?.Label ?? "");
    public override string ReportString => "LastAutumn_WinterTaxDeliverCorpseReport".Translate(rendezvous?.Label ?? "");

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(caravan, destinationTile);
        if (!report)
            return report;
        if (rendezvous != null && rendezvous.Tile != destinationTile)
            return false;
        return CanDeliver(caravan, rendezvous);
    }

    public override void Arrived(Caravan caravan)
    {
        rendezvous?.DeliverFromCaravan(caravan);
    }

    public static FloatMenuAcceptanceReport CanDeliver(Caravan caravan, WorldObject_KingdomRendezvous rendezvous)
    {
        if (caravan == null || rendezvous == null || !rendezvous.Spawned ||
            rendezvous.Objective == null || rendezvous.Objective.IsResolved)
        {
            return false;
        }

        if (WorldObject_KingdomRendezvous.FindAuditorCorpseInCaravan(caravan, rendezvous) == null)
            return FloatMenuAcceptanceReport.WithFailMessage("LastAutumn_WinterTaxCaravanMissingCorpse".Translate());

        return true;
    }

    public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan, WorldObject_KingdomRendezvous rendezvous)
    {
        return CaravanArrivalActionUtility.GetFloatMenuOptions(
            () => CanDeliver(caravan, rendezvous),
            () => new CaravanArrivalAction_DeliverAuditorCorpse(rendezvous),
            "LastAutumn_WinterTaxDeliverCorpseOption".Translate(rendezvous.Label),
            caravan,
            rendezvous.Tile,
            rendezvous);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref rendezvous, "rendezvous");
    }
}

public sealed class TransportersArrivalAction_DeliverAuditorCorpse : TransportersArrivalAction
{
    private WorldObject_KingdomRendezvous rendezvous;

    public override bool GeneratesMap => false;

    public TransportersArrivalAction_DeliverAuditorCorpse()
    {
    }

    public TransportersArrivalAction_DeliverAuditorCorpse(WorldObject_KingdomRendezvous rendezvous)
    {
        this.rendezvous = rendezvous;
    }

    public override FloatMenuAcceptanceReport StillValid(IEnumerable<IThingHolder> pods, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(pods, destinationTile);
        if (!report)
            return report;
        if (rendezvous != null && rendezvous.Tile != destinationTile)
            return false;
        return CanDeliver(pods, rendezvous);
    }

    public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
    {
        Corpse deliveredCorpse = null;
        for (int i = 0; i < transporters.Count; i++)
        {
            ThingOwner container = transporters[i].innerContainer;
            for (int j = container.Count - 1; j >= 0; j--)
            {
                if (deliveredCorpse == null && rendezvous != null && rendezvous.IsAuditorCorpse(container[j]))
                {
                    deliveredCorpse = (Corpse)container[j];
                    container.Remove(deliveredCorpse);
                }
            }
        }

        if (deliveredCorpse != null && rendezvous?.Objective != null)
            rendezvous.Objective.NotifyCorpseDelivered(deliveredCorpse);

        if (TransportersArrivalAction_FormCaravan.CanFormCaravanAt(transporters, tile))
        {
            new TransportersArrivalAction_FormCaravan().Arrived(transporters, tile);
            return;
        }

        for (int i = 0; i < transporters.Count; i++)
            transporters[i].innerContainer.ClearAndDestroyContentsOrPassToWorld();
    }

    public static FloatMenuAcceptanceReport CanDeliver(IEnumerable<IThingHolder> pods, WorldObject_KingdomRendezvous rendezvous)
    {
        if (rendezvous == null || !rendezvous.Spawned || rendezvous.Objective == null || rendezvous.Objective.IsResolved)
            return false;

        if (!WorldObject_KingdomRendezvous.AnyPodHasAuditorCorpse(pods, rendezvous))
            return FloatMenuAcceptanceReport.WithFailMessage("LastAutumn_WinterTaxPodMissingCorpse".Translate());

        return true;
    }

    public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(
        Action<PlanetTile, TransportersArrivalAction> launchAction,
        IEnumerable<IThingHolder> pods,
        WorldObject_KingdomRendezvous rendezvous)
    {
        return TransportersArrivalActionUtility.GetFloatMenuOptions(
            () => CanDeliver(pods, rendezvous),
            () => new TransportersArrivalAction_DeliverAuditorCorpse(rendezvous),
            "LastAutumn_WinterTaxDeliverCorpseOption".Translate(rendezvous.Label),
            launchAction,
            rendezvous.Tile);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref rendezvous, "rendezvous");
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class WinterTaxPatches
{
    static WinterTaxPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(WinterTaxPatches)).Patch();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_DraftedAttack), "CanTarget")]
    private static void AllowDraftedAttack(Thing clickedThing, ref bool __result)
    {
        if (!__result && clickedThing is Pawn pawn && WinterTax.IsAuditor(pawn))
            __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(FloatMenuOptionProvider_Arrest), "GetSingleOptionFor")]
    private static void AllowUndraftedArrestAuditor(Pawn clickedPawn, FloatMenuContext context, ref FloatMenuOption __result)
    {
        if (__result != null || clickedPawn == null || !WinterTax.IsAuditor(clickedPawn) || clickedPawn.IsPrisonerOfColony)
            return;

        Pawn arrester = context?.FirstSelectedPawn;
        if (arrester == null || !clickedPawn.CanBeArrestedBy(arrester))
            return;

        if (!arrester.CanReach(clickedPawn, PathEndMode.OnCell, Danger.Deadly))
        {
            __result = new FloatMenuOption("CannotArrest".Translate() + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            return;
        }

        string acceptPct = clickedPawn.GetAcceptArrestChance(arrester).ToStringPercent();
        var option = new FloatMenuOption(
            "TryToArrest".Translate(clickedPawn.LabelCap, clickedPawn, acceptPct),
            () =>
            {
                Building_Bed bed = RestUtility.FindBedFor(clickedPawn, arrester, checkSocialProperness: false,
                    ignoreOtherReservations: false, GuestStatus.Prisoner)
                    ?? RestUtility.FindBedFor(clickedPawn, arrester, checkSocialProperness: false,
                        ignoreOtherReservations: true, GuestStatus.Prisoner);
                if (bed == null)
                {
                    Messages.Message("CannotArrest".Translate() + ": " + "NoPrisonerBed".Translate(),
                        clickedPawn, MessageTypeDefOf.RejectInput, historical: false);
                }
                else
                {
                    Job job = JobMaker.MakeJob(JobDefOf.Arrest, clickedPawn, bed);
                    job.count = 1;
                    arrester.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                }
            },
            MenuOptionPriority.High,
            null,
            clickedPawn);
        __result = FloatMenuUtility.DecoratePrioritizedTask(option, arrester, clickedPawn);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(JobGiver_ReactToCloseMeleeThreat), "TryGiveJob")]
    private static bool PreventAuditorMeleeRetaliation(Pawn pawn, ref Job __result)
    {
        if (pawn?.GetLord()?.LordJob is LordJob_WinterTaxAuditor)
        {
            __result = null;
            return false;
        }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    private static bool SuppressAuditorDamageGoodwill(Pawn member) =>
        !WinterTax.IsAuditor(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    private static bool SuppressAuditorCaptureGoodwill(Pawn member) =>
        !WinterTax.IsAuditor(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberStripped))]
    private static bool SuppressAuditorStripGoodwill(Pawn member) =>
        !WinterTax.IsAuditor(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberDied))]
    private static bool SuppressAuditorDeathGoodwill(Pawn member) =>
        !WinterTax.IsAuditor(member);

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberExitedMap))]
    private static bool SuppressAuditorExitGoodwill(Pawn member) =>
        !WinterTax.IsAuditor(member);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(RecipeWorker), nameof(RecipeWorker.IsViolationOnPawn))]
    private static void SuppressAuditorRecipeViolation(Pawn pawn, ref bool __result)
    {
        if (__result && WinterTax.IsAuditor(pawn))
            __result = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Recipe_RemoveBodyPart), nameof(Recipe_RemoveBodyPart.IsViolationOnPawn))]
    private static void SuppressAuditorOrganHarvestViolation(Pawn pawn, ref bool __result)
    {
        if (__result && WinterTax.IsAuditor(pawn))
            __result = false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RecipeWorker), "ReportViolation")]
    private static bool SuppressAuditorViolationReport(Pawn pawn) =>
        !WinterTax.IsAuditor(pawn);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn_GuestTracker), nameof(Pawn_GuestTracker.SetGuestStatus))]
    private static void TrackAuditorImprisonment(Pawn ___pawn)
    {
        if (___pawn.IsPrisonerOfColony && !___pawn.Dead && !___pawn.guest.Released && WinterTax.IsAuditor(___pawn))
            WinterTax.FindQuestPartForAuditor(___pawn)?.NotifyAuditorImprisoned();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.CheckAcceptArrest))]
    private static bool HandleAuditorArrestAttempt(Pawn __instance, Pawn arrester, ref bool __result)
    {
        if (!WinterTax.IsAuditor(__instance))
            return true;

        QuestPart_WinterTax taxPart = WinterTax.FindQuestPartForAuditor(__instance);
        if (taxPart != null)
            taxPart.hostileActionTaken = true;

        float chance = __instance.GetAcceptArrestChance(arrester);
        List<ThingComp> allComps = __instance.AllComps;
        if (__instance.Downed || __instance.WorkTagIsDisabled(WorkTags.Violent) || Rand.Value < chance)
        {
            for (int i = 0; i < allComps.Count; i++)
                allComps[i].Notify_Arrested(succeeded: true);
            __result = true;
            return false;
        }

        Messages.Message("MessageRefusedArrest".Translate(__instance.LabelShort, __instance),
            __instance, MessageTypeDefOf.ThreatSmall);
        for (int i = 0; i < allComps.Count; i++)
            allComps[i].Notify_Arrested(succeeded: false);

        if (__instance.GetLord()?.LordJob is LordJob_WinterTaxAuditor audit)
            audit.NotifyFlee();

        __result = false;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
    private static void HandleAuditorPreApplyDamage(Pawn __instance, ref DamageInfo dinfo)
    {
        if (!WinterTax.IsAuditor(__instance))
            return;

        QuestPart_WinterTax taxPart = WinterTax.FindQuestPartForAuditor(__instance);
        bool isCollapse = dinfo.Category == DamageInfo.SourceCategory.Collapse ||
                          (dinfo.Def == DamageDefOf.Crush && dinfo.Instigator == null && dinfo.Weapon == null);
        if (isCollapse)
        {
            if (taxPart != null)
                taxPart.tookRoofCollapseDamage = true;

            BodyPartRecord brainOrHead = __instance.health?.hediffSet?.GetBrain();
            if (brainOrHead != null)
                dinfo.SetHitPart(brainOrHead);
            if (dinfo.Amount < 999f)
                dinfo.SetAmount(999f);
        }
        else if (dinfo.Instigator?.Faction == Faction.OfPlayer && dinfo.Def.ExternalViolenceFor(__instance))
        {
            if (taxPart != null)
                taxPart.hostileActionTaken = true;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    private static void HandleAuditorPostApplyDamage(Pawn __instance, DamageInfo dinfo)
    {
        if (!WinterTax.IsAuditor(__instance) || __instance.Dead)
            return;

        if (dinfo.Def != null && dinfo.Def.ExternalViolenceFor(__instance) &&
            __instance.GetLord()?.LordJob is LordJob_WinterTaxAuditor audit)
        {
            audit.NotifyFlee();
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    private static bool ProtectAuditorCorpseFromRoofCollapse(Thing __instance, DamageInfo dinfo, ref DamageWorker.DamageResult __result)
    {
        if (__instance is Corpse corpse && WinterTax.IsAuditor(corpse.InnerPawn) &&
            (dinfo.Category == DamageInfo.SourceCategory.Collapse ||
             (dinfo.Def == DamageDefOf.Crush && dinfo.Instigator == null)))
        {
            __result = new DamageWorker.DamageResult();
            return false;
        }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Thing), nameof(Thing.Kill))]
    private static bool PreventAuditorCorpseDestructionOnCollapse(Thing __instance, DamageInfo? dinfo)
    {
        if (__instance is Corpse corpse && WinterTax.IsAuditor(corpse.InnerPawn) &&
            dinfo.HasValue &&
            (dinfo.Value.Category == DamageInfo.SourceCategory.Collapse ||
             (dinfo.Value.Def == DamageDefOf.Crush && dinfo.Value.Instigator == null)))
        {
            return false;
        }
        return true;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    private static void RecordAuditorDeathCause(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit)
    {
        if (!WinterTax.IsAuditor(__instance))
            return;

        QuestPart_WinterTax taxPart = WinterTax.FindQuestPartForAuditor(__instance);
        taxPart?.NotifyAuditorDied(dinfo, exactCulprit);

        QuestPart_WinterTaxCorpseDelivery delivery = WinterTax.FindActiveCorpseDelivery(__instance);
        if (delivery?.actualDeathCause == ActualDeathCause.Unknown)
        {
            delivery.actualDeathCause = WinterTax.IdentifyDeathCause(
                __instance, dinfo, exactCulprit, delivery.tookRoofCollapseDamage);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ExitMap))]
    private static void TrackAuditorMapExit(Pawn __instance)
    {
        if (!WinterTax.IsAuditor(__instance) || __instance.Dead)
            return;

        QuestPart_WinterTax taxPart = WinterTax.FindQuestPartForAuditor(__instance);
        if (taxPart != null && !taxPart.bribed && taxPart.Stage == WinterTaxStage.AuditorInspecting)
            taxPart.NotifyAuditorExitedMapAlive();
    }
}
