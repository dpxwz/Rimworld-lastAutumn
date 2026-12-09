using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace LastAutumn;

internal static class KingdomQuestRewards
{
    private const int DefaultChoiceCount = 3;
    internal const float ContributionQuestRewardValueFactor = 0.225f;
    internal const float ContributionQuestMinGeneratedRewardValue = 50f;
    private const float EffectiveResearchTicksPerDay = 30000f;
    private const float ResearcherDayMarketValue = 180f;
    private const float PaperworkPointsRewardScale = 0.35f;
    private const float PenaltyRiskMultiplier = 1.2f;

    // Matches vanilla Script_TradeRequest.xml wealthRewardValueFactor.
    private static readonly SimpleCurve WealthRewardValueFactorCurve = new()
    {
        new CurvePoint(0f, 1.15f),
        new CurvePoint(50000f, 1f),
        new CurvePoint(300000f, 0.85f)
    };

    // Matches vanilla QuestNode_TradeRequest_GetRequestedThing.ValueWantedFactorFromWealthCurve.
    private static readonly SimpleCurve ValueWantedFactorFromWealthCurve = new()
    {
        new CurvePoint(0f, 0.3f),
        new CurvePoint(50000f, 1f),
        new CurvePoint(300000f, 2f)
    };

    // Matches vanilla Util_GetDefaultRewardValueFromPoints.
    private static readonly SimpleCurve PointsToRewardValueCurve = new()
    {
        new CurvePoint(200f, 550f),
        new CurvePoint(400f, 1100f),
        new CurvePoint(800f, 1600f),
        new CurvePoint(1600f, 2600f),
        new CurvePoint(3200f, 3600f),
        new CurvePoint(20000f, 20000f)
    };

    // Grounded in vanilla Hospitality ($25-$45/lodger-day) for permanently joining nobles who only do art/research,
    // with diminishing returns modeled on vanilla PawnLend.
    private static readonly SimpleCurve RefugeeNobleCountToRewardCurve = new()
    {
        new CurvePoint(1f, 600f),
        new CurvePoint(2f, 950f),
        new CurvePoint(4f, 1500f),
        new CurvePoint(8f, 2200f)
    };

    // Matches vanilla Script_PawnLend.xml colonist-days to reward value curve.
    private static readonly SimpleCurve PawnLendDaysToRewardCurve = new()
    {
        new CurvePoint(5f, 500f),
        new CurvePoint(50f, 1500f),
        new CurvePoint(200f, 4000f)
    };

    internal static int CalculateWealthScaledItemCount(Map map, ThingDef itemDef,
        float minBaseValue, float maxBaseValue, int minCount, int maxCount, int step = 1)
    {
        float unitValue = itemDef.MadeFromStuff
            ? StatDefOf.MarketValue.Worker.GetValue(StatRequest.For(itemDef, GenStuff.DefaultStuffFor(itemDef)))
            : itemDef.BaseMarketValue;
        float wealth = map?.wealthWatcher?.WealthTotal ?? 0f;
        float targetValue = Rand.Range(minBaseValue, maxBaseValue) * ValueWantedFactorFromWealthCurve.Evaluate(wealth);
        int raw = Mathf.RoundToInt(targetValue / Mathf.Max(1f, unitValue));
        if (step > 1)
            raw = Mathf.RoundToInt(raw / (float)step) * step;
        return Mathf.Clamp(raw, minCount, maxCount);
    }

    internal static float CalculateDeliveryRewardValue(Map map, ThingDef deliveredDef, int count,
        float minFactor, float maxFactor, float riskMultiplier = 1f, float minRewardValue = 0f)
    {
        float unitValue = deliveredDef.MadeFromStuff
            ? StatDefOf.MarketValue.Worker.GetValue(StatRequest.For(deliveredDef, GenStuff.DefaultStuffFor(deliveredDef)))
            : deliveredDef.BaseMarketValue;
        float marketValue = count * unitValue;
        float wealth = map?.wealthWatcher?.WealthTotal ?? 0f;
        float wealthFactor = WealthRewardValueFactorCurve.Evaluate(wealth);
        float value = marketValue * wealthFactor * Rand.Range(minFactor, maxFactor) * riskMultiplier;
        return Math.Max(value, minRewardValue);
    }

    internal static float CalculatePawnLendRewardValue(int estimatedColonistCount, int days)
    {
        float colonistDays = Math.Max(1, estimatedColonistCount) * Math.Max(1, days);
        return PawnLendDaysToRewardCurve.Evaluate(colonistDays) * Rand.Range(0.9f, 1.1f);
    }

    internal static float CalculateHospitalityRewardValue(Map map, Slate slate, int guestCount, int days,
        float perGuestDayValue, float pointsScale = 0.2f, float minRewardValue = 400f)
    {
        float careValue = perGuestDayValue * guestCount * days;
        float progressionValue = pointsScale * PointsToRewardValueCurve.Evaluate(ResolveThreatPoints(map, slate));
        float value = (careValue + progressionValue) * Rand.Range(0.85f, 1.15f);
        return Math.Max(value, minRewardValue);
    }

    internal static float CalculateMonumentRewardValue(float requiredResourcesMarketValue, float minRewardValue = 450f)
    {
        // Matches vanilla BuildMonumentWorker (1.8-1.9x required resource market value).
        float value = requiredResourcesMarketValue * Rand.Range(1.8f, 1.9f);
        return Math.Max(value, minRewardValue);
    }

    internal static float CalculatePaperworkRewardValue(Map map, Slate slate, int fileCount, float workPerFile)
    {
        float workDays = fileCount * workPerFile / EffectiveResearchTicksPerDay;
        float laborValue = workDays * ResearcherDayMarketValue;
        float points = ResolveThreatPoints(map, slate);
        float progressionValue = PaperworkPointsRewardScale * PointsToRewardValueCurve.Evaluate(points);
        return (laborValue + progressionValue) * PenaltyRiskMultiplier * Rand.Range(0.85f, 1.15f);
    }

    internal static float CalculateRefugeeNoblesRewardValue(int nobleCount) =>
        RefugeeNobleCountToRewardCurve.Evaluate(nobleCount) * Rand.Range(0.85f, 1.15f);

    internal static float CalculateCasualtyTransferRewardValue(Map map, Slate slate, int patients, int days)
    {
        // Vanilla Hospitality pays 45 per nonworking guest-day and 60 for a paralyzed guest.
        float careValue = 50f * patients * days;
        float progressionValue = 0.15f * PointsToRewardValueCurve.Evaluate(ResolveThreatPoints(map, slate));
        return (careValue + progressionValue) * Rand.Range(0.85f, 1.15f);
    }

    internal static float CalculateSupplyRecoveryRewardValue(Map map, Slate slate, List<ThingDefCount> cargo)
    {
        float shipmentValue = 0f;
        foreach (ThingDefCount line in cargo)
            shipmentValue += line.Count * line.ThingDef.BaseMarketValue;

        float deliveryValue = shipmentValue * WealthRewardValueFactorCurve.Evaluate(map.wealthWatcher.WealthTotal);
        // The convoy supplies the goods. Pay for a short expedition and its possible ambush.
        float expeditionValue = 0.35f * PointsToRewardValueCurve.Evaluate(ResolveThreatPoints(map, slate));
        return (deliveryValue + expeditionValue) * Rand.Range(0.85f, 1.15f);
    }

    internal static string AddChoices(Quest quest, Slate slate, Map map, Faction kingdom, int contribution,
        float rewardValue, bool useDifficultyFactor, bool thingRewardItemsOnly = false,
        List<ThingDef> disallowedThingDefs = null, Func<Reward> extraFixedRewardFactory = null,
        bool requireThreeChoices = false, string rewardSignal = "Completed")
    {
        string completedSignal = QuestGenUtility.HardcodedSignalWithQuestID(rewardSignal);
        Map resolvedMap = map ?? slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        if (resolvedMap != null && slate.Get<Map>("map") == null)
            slate.Set("map", resolvedMap);

        Pawn asker = kingdom?.leader;
        if (asker == null && kingdom != null)
        {
            kingdom.TryGenerateNewLeader();
            asker = kingdom.leader;
        }

        // Vanilla QuestGen_Rewards.GiveRewards accesses asker.royalty whenever giverFaction != null.
        Faction giverFaction = asker != null ? kingdom : null;
        bool providesKingdomContribution = contribution > 0 ||
            (extraFixedRewardFactory != null && extraFixedRewardFactory() is IKingdomContributionReward);
        float effectiveRewardValue = providesKingdomContribution
            ? Mathf.Max(1f, rewardValue * ContributionQuestRewardValueFactor)
            : rewardValue;
        var parms = new RewardsGeneratorParams
        {
            rewardValue = effectiveRewardValue,
            giverFaction = giverFaction,
            allowGoodwill = giverFaction != null && (!requireThreeChoices || !giverFaction.HostileTo(Faction.OfPlayer)),
            allowRoyalFavor = false,
            allowDevelopmentPoints = true,
            thingRewardItemsOnly = thingRewardItemsOnly,
            disallowedThingDefs = disallowedThingDefs
        };

        float? previousMinRewardFloor = StandardQuestRewardPatches.SetMinGeneratedRewardValueOverride(
            providesKingdomContribution ? ContributionQuestMinGeneratedRewardValue : null);
        QuestPart_Choice choicePart;
        try
        {
            choicePart = quest.GiveRewards(parms, inSignal: completedSignal,
                useDifficultyFactor: useDifficultyFactor, variants: DefaultChoiceCount, asker: asker);
            if (choicePart == null)
                return completedSignal;

            // Vanilla can discard a duplicate roll. Roll a standalone item bundle for each missing slot.
            if (requireThreeChoices && choicePart.choices.Count < DefaultChoiceCount)
            {
                parms.allowGoodwill = false;
                parms.thingRewardItemsOnly = true;
                parms.thingRewardRequired = true;
                for (int i = choicePart.choices.Count; i < DefaultChoiceCount; i++)
                {
                    QuestPart_Choice extra = quest.GiveRewards(parms, inSignal: completedSignal,
                        useDifficultyFactor: useDifficultyFactor, variants: 1, asker: asker);
                    choicePart.choices.AddRange(extra.choices);
                    quest.RemovePart(extra);
                }
            }
        }
        finally
        {
            StandardQuestRewardPatches.RestoreMinGeneratedRewardValueOverride(previousMinRewardFloor);
        }

        if (choicePart.choices.Count == 0)
            choicePart.choices.Add(new QuestPart_Choice.Choice());

        foreach (QuestPart_Choice.Choice choice in choicePart.choices)
        {
            foreach (QuestPart part in choice.questParts)
            {
                if (part is QuestPart_DropPods dropPods)
                    dropPods.canRetargetAnyMap = true;
            }

            int insertIndex = 0;
            if (extraFixedRewardFactory != null)
                choice.rewards.Insert(insertIndex++, extraFixedRewardFactory());

            if (contribution > 0)
            {
                var contributionReward = new Reward_KingdomContribution { amount = contribution };
                choice.rewards.Insert(insertIndex, contributionReward);

                var givePart = new QuestPart_GiveKingdomContribution
                {
                    inSignal = completedSignal,
                    amount = contribution
                };
                quest.AddPart(givePart);
                choice.questParts.Add(givePart);
            }
        }

        return completedSignal;
    }

    internal static float ResolveThreatPoints(Map map, Slate slate)
    {
        float points = slate?.Get("points", 0f) ?? 0f;
        if (points > 0f)
            return points;
        return map != null ? StorytellerUtility.DefaultThreatPointsNow(map) : 200f;
    }
}

public sealed class QuestPart_GiveKingdomContribution : QuestPart
{
    public string inSignal;
    public int amount;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag == inSignal && amount != 0)
            Current.Game.GetComponent<LastAutumnCampaign>()?.AddKingdomContribution(amount);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_Values.Look(ref amount, "amount");
    }
}

internal interface IKingdomContributionReward
{
}

public class Reward_KingdomContribution : Reward, IKingdomContributionReward
{
    public int amount;

    protected virtual int Amount => amount;
    private string Label => "LastAutumn_KingdomContributionReward".Translate(Amount);

    public override float TotalMarketValue => 0f;

    public override IEnumerable<GenUI.AnonymousStackElement> StackElements
    {
        get
        {
            yield return QuestPartUtility.GetStandardRewardStackElement(Label,
                LastAutumnDefs.Rakinia?.FactionIcon ?? TexButton.Info, null);
        }
    }

    public override void InitFromValue(float rewardValue, RewardsGeneratorParams parms, out float valueActuallyUsed) =>
        valueActuallyUsed = 0f;

    public override IEnumerable<QuestPart> GenerateQuestParts(int index, RewardsGeneratorParams parms,
        string customLetterLabel, string customLetterText, RulePack customLetterLabelRules, RulePack customLetterTextRules)
    {
        yield return new QuestPart_GiveKingdomContribution
        {
            inSignal = QuestGen.slate.Get<string>("inSignal"),
            amount = Amount
        };
    }

    public override string GetDescription(RewardsGeneratorParams parms) => Label;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref amount, "amount");
    }
}
