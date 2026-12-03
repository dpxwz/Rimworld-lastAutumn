using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace LastAutumn;

public sealed class QuestNode_MineralProspecting : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ScenPart_LastAutumn.IsEnabled;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        slate.Set("resolvedQuestName", "LastAutumn_MineralProspectingName".Translate().RawText);
        slate.Set("resolvedQuestDescription", QuestPart_MineralProspecting.TaskDescription.RawText);
        var objective = new QuestPart_MineralProspecting { kingdom = kingdom };
        quest.AddPart(objective);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, LastAutumnDefs.LastAutumn_Coal, QuestPart_MineralProspecting.CoalRequired, 1.4f, 1.8f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, QuestPart_MineralProspecting.ContributionReward, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { LastAutumnDefs.LastAutumn_Coal },
            extraFixedRewardFactory: () => new Reward_EnergyTowerBlueprint());
    }
}

public sealed class QuestPart_MineralProspecting : QuestPart_SingleOrbitalCountDelivery
{
    internal const int CoalRequired = 200;
    internal const int ContributionReward = 10;
    internal const int GoodwillReward = 10;

    internal string completedSignal;

    internal static TaggedString TaskDescription => "LastAutumn_MineralProspectingDescription".Translate(CoalRequired);

    public override bool PreventsAutoAccept => true;
    protected override int TargetCount => CoalRequired;
    protected override string ItemLabel => LastAutumnDefs.LastAutumn_Coal?.label ?? string.Empty;
    public override string SubmitButtonLabel => "LastAutumn_MineralProspectingSubmit".Translate(RemainingCount);
    public override string DialogTitle => "LastAutumn_MineralProspectingName".Translate();

    protected override bool MatchesItem(Thing item) => item.def == LastAutumnDefs.LastAutumn_Coal;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }

    internal void AddRewardChoice()
    {
        var choice = new QuestPart_Choice.Choice();
        choice.rewards.Add(new Reward_MineralProspecting());
        if (kingdom != null)
            choice.rewards.Add(new Reward_Goodwill { amount = GoodwillReward, faction = kingdom });

        var choices = new QuestPart_Choice();
        choices.choices.Add(choice);
        quest.AddPart(choices);
    }

    protected override void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map)
    {
        Thing blueprint = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintFrame);
        IntVec3 anchor = lastDonatedCell.IsValid ? lastDonatedCell : DropCellFinder.TradeDropSpot(map);
        if (!GenPlace.TryPlaceThing(blueprint, anchor, map, ThingPlaceMode.Near))
        {
            IntVec3 tradeSpot = DropCellFinder.TradeDropSpot(map);
            if (!tradeSpot.IsValid || !GenPlace.TryPlaceThing(blueprint, tradeSpot, map, ThingPlaceMode.Near))
            {
                IntVec3 randomSpot = DropCellFinder.RandomDropSpot(map);
                if (!randomSpot.IsValid || !GenPlace.TryPlaceThing(blueprint, randomSpot, map, ThingPlaceMode.Near))
                    blueprint.Destroy();
            }
        }

        if (!string.IsNullOrEmpty(completedSignal))
        {
            Find.SignalManager.SendSignal(new Signal(completedSignal));
        }
        else
        {
            Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(ContributionReward);
            if (kingdom != null)
                Faction.OfPlayer.TryAffectGoodwillWith(kingdom, GoodwillReward, reason: HistoryEventDefOf.QuestGoodwillReward);
        }

        OrbitalCountDonationUtility.NotifyCompleted(DestinationLabel, batchCount);
        quest.End(QuestEndOutcome.Success);
    }
}

public sealed class Reward_EnergyTowerBlueprint : Reward
{
    private static ThingDef Blueprint => LastAutumnDefs.LastAutumn_EnergyTowerBlueprintFrame;

    public override float TotalMarketValue => Blueprint.BaseMarketValue;

    public override IEnumerable<GenUI.AnonymousStackElement> StackElements
    {
        get
        {
            var blueprint = new Reward_Items.RememberedItem(
                new ThingStuffPairWithQuality(Blueprint, null, QualityCategory.Normal), 1, Blueprint.label);
            foreach (GenUI.AnonymousStackElement element in QuestPartUtility.GetRewardStackElementsForThings(new[] { blueprint }))
                yield return element;
        }
    }

    public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed) =>
        valueActuallyUsed = TotalMarketValue;

    // SubmitSamples places the blueprint near the submitted coal so delivery never fails for lack of open sky.
    public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms,
        string customLetterLabel, string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules) =>
        System.Array.Empty<QuestPart>();

    public override string GetDescription(RewardsGeneratorParams parms) => Blueprint.LabelCap;
}

public sealed class Reward_MineralProspecting : Reward
{
    private static ThingDef Blueprint => LastAutumnDefs.LastAutumn_EnergyTowerBlueprintFrame;

    private static string ContributionLabel =>
        "LastAutumn_KingdomContributionReward".Translate(QuestPart_MineralProspecting.ContributionReward);

    public override float TotalMarketValue => Blueprint.BaseMarketValue;

    public override IEnumerable<GenUI.AnonymousStackElement> StackElements
    {
        get
        {
            var blueprint = new Reward_Items.RememberedItem(
                new ThingStuffPairWithQuality(Blueprint, null, QualityCategory.Normal), 1, Blueprint.label);
            foreach (GenUI.AnonymousStackElement element in QuestPartUtility.GetRewardStackElementsForThings(new[] { blueprint }))
                yield return element;

            yield return QuestPartUtility.GetStandardRewardStackElement(ContributionLabel,
                LastAutumnDefs.Rakinia?.FactionIcon ?? TexButton.Info, null);
        }
    }

    public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed) =>
        valueActuallyUsed = TotalMarketValue;

    // SubmitSamples grants the fixed reward when the coal is delivered.
    public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms,
        string customLetterLabel, string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules) =>
        System.Array.Empty<QuestPart>();

    public override string GetDescription(RewardsGeneratorParams parms) => $"{Blueprint.LabelCap}\n{ContributionLabel}";
}
