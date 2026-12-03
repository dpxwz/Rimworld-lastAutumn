using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_LocalStoneQualification : QuestNode
{
    protected override bool TestRunInt(Slate slate) => LastAutumnDefs.Rakinia != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        slate.Set("resolvedQuestName", "LastAutumn_LocalStoneQualificationName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_LocalStoneQualificationDescription".Translate(
            QuestPart_LocalStoneQualification.BlocksRequired, QuestPart_LocalStoneQualification.DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_LocalStoneQualification>();
        objective.kingdom = kingdom;
        quest.Delay(QuestPart_LocalStoneQualification.DeadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        // Vanilla stone types share granite's base market value. Price the order before the mix is known.
        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, ThingDefOf.BlocksGranite, QuestPart_LocalStoneQualification.BlocksRequired, 1.5f, 2.1f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, QuestPart_LocalStoneQualification.Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef>(ThingCategoryDefOf.StoneBlocks.DescendantThingDefs),
            requireThreeChoices: true);
    }
}

public sealed class QuestPart_LocalStoneQualification : QuestPart_SingleOrbitalCountDelivery
{
    internal const int BlocksRequired = 200;
    internal const int DeliveryDays = 10;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal const int Contribution = 10;

    internal string completedSignal;

    public override bool PreventsAutoAccept => true;
    protected override int TargetCount => BlocksRequired;
    protected override int DeliveryDeadlineTicks => DeadlineTicks;
    protected override string ItemLabel => ThingCategoryDefOf.StoneBlocks?.label ?? string.Empty;
    public override string SubmitButtonLabel => "LastAutumn_LocalStoneQualificationSubmit".Translate(RemainingCount);
    public override string DialogTitle => "LastAutumn_LocalStoneQualificationName".Translate();
    public override string RequirementHint => "LastAutumn_LocalStoneQualificationDialogHint".Translate();
    public override string NoMatchingItemsHint => "LastAutumn_LocalStoneQualificationNoMatchingItems".Translate();

    protected override bool MatchesItem(Thing item) =>
        ThingCategoryDefOf.StoneBlocks != null &&
        ThingCategoryDefOf.StoneBlocks.ContainedInThisOrDescendant(item.def);

    protected override void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map)
    {
        Find.SignalManager.SendSignal(new Signal(completedSignal));
        OrbitalCountDonationUtility.NotifyCompleted(DestinationLabel, batchCount);
        quest.End(QuestEndOutcome.Success);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }
}
