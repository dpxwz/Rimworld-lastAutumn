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

public sealed class QuestPart_BeaconItemDelivery : QuestPart, IOrbitalQuestDelivery
{
    internal Faction kingdom;
    internal ThingDef requiredDef;
    internal int requiredCount;
    internal int deadlineTicks;
    internal bool excludeTaintedApparel;
    internal bool excludeRotten;
    internal string completedSignal;
    internal string submitButtonKey;
    internal string insufficientMessageKey;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public string SubmitButtonLabel => submitButtonKey.Translate(requiredDef?.label ?? "", requiredCount);

    public void Submit(Map map)
    {
        if (quest.State != QuestState.Ongoing || (deadlineTicks > 0 && quest.TicksSinceAccepted >= deadlineTicks))
            return;

        if (map == null)
        {
            Messages.Message("LastAutumn_BeaconDeliveryMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (requiredDef == null)
            return;

        List<Thing> cargo = OrbitalQuestDelivery.FindCargo(map, requiredDef, requiredCount, out int available, Matches);
        if (available < requiredCount)
        {
            Messages.Message(insufficientMessageKey.Translate(requiredDef.label, available, requiredCount),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        OrbitalQuestDelivery.TransferCargo(cargo, requiredCount);
        if (!string.IsNullOrEmpty(completedSignal))
            Find.SignalManager.SendSignal(new Signal(completedSignal));
        quest.End(QuestEndOutcome.Success);
    }

    private bool Matches(Thing item)
    {
        if (excludeTaintedApparel && item is Apparel { WornByCorpse: true })
            return false;
        if (excludeRotten && item.GetRotStage() != RotStage.Fresh)
            return false;
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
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
