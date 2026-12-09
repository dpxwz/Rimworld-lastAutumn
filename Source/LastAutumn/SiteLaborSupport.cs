using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace LastAutumn;

public sealed class QuestNode_SiteLaborSupport : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true } map &&
        map.mapPawns.FreeAdultColonistsSpawnedCount >= 2;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int days = Rand.RangeInclusive(4, 6);
        bool craneScenario = Rand.Bool;
        string siteCode = craneScenario ? "142" : "145";
        string incidentKey = craneScenario
            ? "LastAutumn_SiteLaborSupportIncidentCrane"
            : "LastAutumn_SiteLaborSupportIncidentLedger";

        slate.Set("kingdom", kingdom);
        slate.Set("lendDays", days);
        slate.Set("lendTicks", days * GenDate.TicksPerDay);
        slate.Set("minAge", ModsConfig.BiotechActive ? 13f : 0f);
        slate.Set("siteCode", siteCode);

        slate.Set("resolvedQuestName", "LastAutumn_SiteLaborSupportName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_SiteLaborSupportDescription".Translate(
            siteCode, incidentKey.Translate().RawText, days).RawText);
        slate.Set("shuttleLabel", "LastAutumn_SiteLaborSupportShuttleLabel".Translate().RawText);
        slate.Set("shuttleText", "LastAutumn_SiteLaborSupportShuttleText".Translate(siteCode, days).RawText);
        slate.Set("returnLabel", "LastAutumn_SiteLaborSupportReturnLabel".Translate().RawText);
        slate.Set("returnText", "LastAutumn_SiteLaborSupportReturnText".Translate(siteCode).RawText);
    }
}

public sealed class QuestNode_SiteLaborSupportLink : QuestNode
{
    protected override bool TestRunInt(Slate slate) => true;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = slate.Get<Faction>("kingdom") ?? LastAutumnCampaign.GetOrCreateKingdom();
        Thing shuttle = slate.Get<Thing>("pickupShipThing");
        int days = slate.Get("lendDays", 5);
        int lendTicks = slate.Get("lendTicks", days * GenDate.TicksPerDay);

        string sentSatisfiedSignal = QuestGenUtility.HardcodedSignalWithQuestID("pickupShipThing.SentSatisfied");
        string returnedSignal = QuestGenUtility.HardcodedSignalWithQuestID("ColonistsReturned");
        string diedSignal = QuestGenUtility.HardcodedSignalWithQuestID("ColonistsDied");

        var lendPart = new QuestPart_LendColonistsToFaction
        {
            inSignalEnable = sentSatisfiedSignal,
            shuttle = shuttle,
            lendColonistsToFaction = kingdom,
            returnLentColonistsInTicks = lendTicks,
            returnMap = map?.Parent,
            outSignalColonistsDied = diedSignal
        };
        lendPart.outSignalsCompleted.Add(returnedSignal);
        quest.AddPart(lendPart);
        if (shuttle != null)
            quest.TendPawnsWithMedicine(ThingDefOf.MedicineIndustrial, allowSelfTend: true, null, shuttle, sentSatisfiedSignal);

        var rewardTracker = new QuestPart_SiteLaborSupportReward
        {
            kingdom = kingdom,
            shuttle = shuttle,
            inSignalShuttleSent = sentSatisfiedSignal,
            inSignalComplete = returnedSignal
        };
        quest.AddPart(rewardTracker);

        int adultColonists = map?.mapPawns?.FreeAdultColonistsSpawnedCount ?? 2;
        int estimatedColonists = Mathf.Clamp(Mathf.RoundToInt(adultColonists * 0.35f), 1, 3);
        float rewardValue = KingdomQuestRewards.CalculatePawnLendRewardValue(estimatedColonists, days);

        KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom,
            contribution: 0,
            rewardValue: rewardValue,
            useDifficultyFactor: true,
            extraFixedRewardFactory: () => new Reward_SiteLaborContribution(),
            requireThreeChoices: true,
            rewardSignal: "ColonistsReturned");

        quest.End(QuestEndOutcome.Success, inSignal: returnedSignal, sendStandardLetter: false);
        foreach (string failure in new[]
        {
            "pickupShipThing.Destroyed",
            "pickupShipThing.LeftBehind",
            "pickupShipThing.SentUnsatisfied",
            "ColonistsDied"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }
}

public sealed class QuestPart_SiteLaborSupportReward : QuestPart
{
    internal Faction kingdom;
    internal Thing shuttle;
    internal string inSignalShuttleSent;
    internal string inSignalComplete;

    private bool contributionComputed;
    private bool contributionAwarded;
    private int totalConstructionLevel;
    private int computedContribution;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public override string DescriptionPart => contributionComputed && quest.State == QuestState.Ongoing
        ? "LastAutumn_SiteLaborSupportPendingContribution".Translate(totalConstructionLevel, computedContribution).RawText
        : null;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);

        if (signal.tag == inSignalShuttleSent && !contributionComputed)
        {
            ComputeContributionFromShuttle(signal);
        }
        else if (signal.tag == inSignalComplete && !contributionAwarded)
        {
            contributionAwarded = true;
            if (computedContribution > 0)
                Current.Game?.GetComponent<LastAutumnCampaign>()?.AddKingdomContribution(computedContribution);
        }
    }

    private void ComputeContributionFromShuttle(Signal signal)
    {
        int sum = 0;
        IEnumerable<Thing> sent = null;
        if (signal.args.TryGetArg("SENT", out List<Thing> sentList) && sentList != null)
            sent = sentList;
        else if (shuttle?.TryGetComp<CompTransporter>() is CompTransporter transporter)
            sent = transporter.innerContainer;

        if (sent != null)
        {
            foreach (Thing thing in sent)
            {
                if (thing is not Pawn { IsFreeColonist: true } pawn)
                    continue;
                SkillRecord construction = pawn.skills?.GetSkill(SkillDefOf.Construction);
                if (construction != null && !construction.TotallyDisabled)
                    sum += Math.Max(0, construction.Level);
            }
        }

        totalConstructionLevel = sum;
        computedContribution = Mathf.RoundToInt(sum * 1.5f);
        contributionComputed = true;

        QuestPart_Choice choicePart = quest?.GetFirstPartOfType<QuestPart_Choice>();
        if (choicePart == null)
            return;

        foreach (QuestPart_Choice.Choice choice in choicePart.choices)
        {
            foreach (Reward reward in choice.rewards)
            {
                if (reward is Reward_SiteLaborContribution dynamicReward)
                    dynamicReward.SetResolvedAmount(computedContribution);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref shuttle, "shuttle");
        Scribe_Values.Look(ref inSignalShuttleSent, "inSignalShuttleSent");
        Scribe_Values.Look(ref inSignalComplete, "inSignalComplete");
        Scribe_Values.Look(ref contributionComputed, "contributionComputed");
        Scribe_Values.Look(ref contributionAwarded, "contributionAwarded");
        Scribe_Values.Look(ref totalConstructionLevel, "totalConstructionLevel");
        Scribe_Values.Look(ref computedContribution, "computedContribution");
    }
}

public sealed class Reward_SiteLaborContribution : Reward, IKingdomContributionReward
{
    private bool resolved;
    private int resolvedAmount;

    private string Label => resolved
        ? "LastAutumn_KingdomContributionReward".Translate(resolvedAmount).RawText
        : "LastAutumn_SiteLaborContributionRewardFormula".Translate().RawText;

    internal void SetResolvedAmount(int amount)
    {
        resolved = true;
        resolvedAmount = amount;
    }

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
        yield break;
    }

    public override string GetDescription(RewardsGeneratorParams parms) => Label;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref resolved, "resolved");
        Scribe_Values.Look(ref resolvedAmount, "resolvedAmount");
    }
}
