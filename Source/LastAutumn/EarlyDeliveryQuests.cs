using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_WinterGearRequisition : QuestNode
{
    private const int DeliveryDays = 12;
    private const int Contribution = 8;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.RK_Muffler != null || LastAutumnDefs.RK_WoolenHat != null);

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        var candidates = new List<ThingDef>(2);
        if (LastAutumnDefs.RK_Muffler != null)
            candidates.Add(LastAutumnDefs.RK_Muffler);
        if (LastAutumnDefs.RK_WoolenHat != null)
            candidates.Add(LastAutumnDefs.RK_WoolenHat);

        ThingDef requiredDef = candidates.RandomElement();
        int requiredCount = Rand.RangeInclusive(2, 4);
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_WinterGearRequisitionName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WinterGearRequisitionDescription".Translate(
            requiredDef.label, requiredCount, DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = requiredDef;
        objective.requiredCount = requiredCount;
        objective.deadlineTicks = deadlineTicks;
        objective.excludeTaintedApparel = true;
        objective.submitButtonKey = "LastAutumn_WinterGearRequisitionSubmit";
        objective.insufficientMessageKey = "LastAutumn_WinterGearRequisitionInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, requiredDef, requiredCount, 1.8f, 2.3f, minRewardValue: 400f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { requiredDef },
            requireThreeChoices: true);
    }
}

public sealed class QuestNode_FuelCalorificSampling : QuestNode
{
    private const int DeliveryDays = 10;
    private const int Contribution = 8;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null && ThingDefOf.WoodLog != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        ThingDef wood = ThingDefOf.WoodLog;
        int requiredCount = Rand.RangeInclusive(7, 10) * 50; // 350 - 500
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_FuelCalorificSamplingName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_FuelCalorificSamplingDescription".Translate(
            requiredCount, DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = wood;
        objective.requiredCount = requiredCount;
        objective.deadlineTicks = deadlineTicks;
        objective.submitButtonKey = "LastAutumn_FuelCalorificSamplingSubmit";
        objective.insufficientMessageKey = "LastAutumn_FuelCalorificSamplingInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, wood, requiredCount, 1.25f, 1.65f, minRewardValue: 450f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { wood },
            requireThreeChoices: true);
    }
}

public sealed class QuestNode_RationSampling : QuestNode
{
    private const int DeliveryDays = 10;
    private const int Contribution = 6;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null && LastAutumnDefs.MealSimple != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        ThingDef meal = LastAutumnDefs.MealSimple;
        int requiredCount = Rand.RangeInclusive(10, 15);
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_RationSamplingName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RationSamplingDescription".Translate(
            requiredCount, DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = meal;
        objective.requiredCount = requiredCount;
        objective.deadlineTicks = deadlineTicks;
        objective.excludeRotten = true;
        objective.submitButtonKey = "LastAutumn_RationSamplingSubmit";
        objective.insufficientMessageKey = "LastAutumn_RationSamplingInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, meal, requiredCount, 2.0f, 2.6f, minRewardValue: 360f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { meal },
            requireThreeChoices: true);
    }
}

public sealed class QuestPart_BeaconItemDelivery : QuestPart_SingleOrbitalCountDelivery
{
    internal ThingDef requiredDef;
    internal int requiredCount;
    internal int deadlineTicks;
    internal bool excludeTaintedApparel;
    internal bool excludeRotten;
    internal string completedSignal;
    internal string submitButtonKey;
    internal string insufficientMessageKey;

    public override bool PreventsAutoAccept => true;
    protected override int TargetCount => requiredCount;
    protected override int DeliveryDeadlineTicks => deadlineTicks;
    protected override string ItemLabel => requiredDef?.label ?? string.Empty;

    public override string SubmitButtonLabel => submitButtonKey.Translate(ItemLabel, RemainingCount);
    public override string DialogTitle => quest?.name ?? ItemLabel;

    public override string RequirementHint
    {
        get
        {
            if (excludeTaintedApparel)
                return "LastAutumn_OrbitalCountDonationHintUntainted".Translate(ItemLabel);
            if (excludeRotten)
                return "LastAutumn_OrbitalCountDonationHintFresh".Translate(ItemLabel);
            return base.RequirementHint;
        }
    }

    public override string NoMatchingItemsHint
    {
        get
        {
            if (excludeTaintedApparel)
                return "LastAutumn_OrbitalCountDonationNoMatchingUntainted".Translate(ItemLabel);
            if (excludeRotten)
                return "LastAutumn_OrbitalCountDonationNoMatchingFresh".Translate(ItemLabel);
            return base.NoMatchingItemsHint;
        }
    }

    protected override bool MatchesItem(Thing item)
    {
        if (requiredDef == null || item.def != requiredDef)
            return false;
        if (excludeTaintedApparel && item is Apparel { WornByCorpse: true })
            return false;
        if (excludeRotten && item.GetRotStage() != RotStage.Fresh)
            return false;
        return true;
    }

    protected override void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map)
    {
        if (!string.IsNullOrEmpty(completedSignal))
            Find.SignalManager.SendSignal(new Signal(completedSignal));

        OrbitalCountDonationUtility.NotifyCompleted(DestinationLabel, batchCount);
        quest.End(QuestEndOutcome.Success);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Defs.Look(ref requiredDef, "requiredDef");
        Scribe_Values.Look(ref requiredCount, "requiredCount");
        Scribe_Values.Look(ref deadlineTicks, "deadlineTicks");
        Scribe_Values.Look(ref excludeTaintedApparel, "excludeTaintedApparel");
        Scribe_Values.Look(ref excludeRotten, "excludeRotten");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
        Scribe_Values.Look(ref submitButtonKey, "submitButtonKey");
        Scribe_Values.Look(ref insufficientMessageKey, "insufficientMessageKey");
    }
}
