using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace LastAutumn;

public sealed class QuestNode_MineralProspecting : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ScenPart_LastAutumn.IsEnabled;

    protected override void RunInt()
    {
        FactionDef kingdomDef = LastAutumnDefs.Rakinia;
        Faction kingdom = kingdomDef == null ? null : Find.FactionManager.FirstFactionOfDef(kingdomDef);
        if (kingdom == null && kingdomDef != null)
        {
            kingdom = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(kingdomDef));
            Find.FactionManager.Add(kingdom);
        }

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

        var samples = new List<Thing>();
        int available = 0;
        foreach (Thing stack in TradeUtility.AllLaunchableThingsForTrade(map))
        {
            if (stack.def != LastAutumnDefs.LastAutumn_Coal)
                continue;

            samples.Add(stack);
            available += stack.stackCount;
            if (available >= CoalRequired)
                break;
        }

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

        int remaining = CoalRequired;
        foreach (Thing stack in samples)
        {
            int used = System.Math.Min(remaining, stack.stackCount);
            stack.SplitOff(used).Destroy();
            remaining -= used;
        }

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
        "LastAutumn_MineralProspectingContributionReward".Translate(QuestPart_MineralProspecting.ContributionReward);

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

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(MainTabWindow_Quests), "DoDescription")]
internal static class MineralProspectingQuestButton
{
    static MineralProspectingQuestButton()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(MineralProspectingQuestButton)).Patch();
    }

    private static void Postfix(Quest ___selected, Rect innerRect, ref float curY)
    {
        if (___selected.State != QuestState.Ongoing ||
            ___selected.GetFirstPartOfType<QuestPart_MineralProspecting>() is not QuestPart_MineralProspecting objective)
        {
            return;
        }

        var button = new Rect(innerRect.x, curY, 260f, 36f);
        if (Widgets.ButtonText(button, "LastAutumn_MineralProspectingSubmit".Translate(QuestPart_MineralProspecting.CoalRequired)))
            objective.SubmitSamples(Find.CurrentMap);
        curY += button.height + 10f;
    }
}
