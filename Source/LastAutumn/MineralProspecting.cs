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
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        QuestGen.slate.Set("resolvedQuestName", "LastAutumn_MineralProspectingName".Translate().RawText);
        QuestGen.slate.Set("resolvedQuestDescription", QuestPart_MineralProspecting.TaskDescription.RawText);
        var objective = new QuestPart_MineralProspecting { kingdom = kingdom };
        QuestGen.quest.AddPart(objective);
        objective.AddRewardChoice();
    }
}

public sealed class QuestPart_MineralProspecting : QuestPart
{
    internal const int CoalRequired = 200;
    internal const int ContributionReward = 10;
    internal const int GoodwillReward = 10;

    internal Faction kingdom;

    internal static TaggedString TaskDescription => "LastAutumn_MineralProspectingDescription".Translate(CoalRequired);

    public override IEnumerable<Faction> InvolvedFactions
    {
        get
        {
            if (kingdom != null)
                yield return kingdom;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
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

    internal void SubmitSamples(Map map)
    {
        if (quest.State != QuestState.Ongoing)
            return;

        if (map == null)
        {
            Messages.Message("LastAutumn_MineralProspectingMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var samples = OrbitalQuestDelivery.FindCargo(map, LastAutumnDefs.LastAutumn_Coal, CoalRequired, out int available);
        if (available < CoalRequired)
        {
            Messages.Message("LastAutumn_MineralProspectingInsufficientCoal".Translate(available, CoalRequired),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Thing blueprint = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintFrame);
        if (!GenPlace.TryPlaceThing(blueprint, samples[0].Position, map, ThingPlaceMode.Near))
        {
            blueprint.Destroy();
            Messages.Message("LastAutumn_MineralProspectingNoDeliverySpace".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        OrbitalQuestDelivery.TransferCargo(samples, CoalRequired);
        Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(ContributionReward);
        if (kingdom != null)
            Faction.OfPlayer.TryAffectGoodwillWith(kingdom, GoodwillReward, reason: HistoryEventDefOf.QuestGoodwillReward);
        quest.End(QuestEndOutcome.Success);
    }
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
