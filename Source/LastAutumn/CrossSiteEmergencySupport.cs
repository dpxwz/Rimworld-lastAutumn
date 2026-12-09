using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.Grammar;

namespace LastAutumn;

public sealed class QuestNode_CrossSiteEmergencySupport : QuestNode
{
    internal const int ContributionMultiplier = 2;
    private static readonly string[] SiblingSites = { "142", "145", "147" };

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true } map &&
        map.mapPawns.FreeAdultColonistsSpawnedCount >= 2;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int days = Rand.RangeInclusive(5, 8);
        int variant = Rand.RangeInclusive(0, 2);

        SkillDef targetSkill;
        string incidentText;
        string destinationText;

        switch (variant)
        {
            case 0:
            {
                string siteCode = SiblingSites.RandomElement();
                targetSkill = SkillDefOf.Medicine;
                incidentText = "LastAutumn_CrossSiteEmergencySupportIncidentFlu".Translate(siteCode).RawText;
                destinationText = "LastAutumn_CrossSiteEmergencySupportDestSite".Translate(siteCode).RawText;
                break;
            }
            case 1:
            {
                targetSkill = SkillDefOf.Shooting;
                incidentText = "LastAutumn_CrossSiteEmergencySupportIncidentAmbush".Translate().RawText;
                destinationText = "LastAutumn_CrossSiteEmergencySupportDestConvoy".Translate().RawText;
                break;
            }
            default:
            {
                string siteCode = SiblingSites.RandomElement();
                targetSkill = SkillDefOf.Intellectual;
                incidentText = "LastAutumn_CrossSiteEmergencySupportIncidentBoiler".Translate(siteCode).RawText;
                destinationText = "LastAutumn_CrossSiteEmergencySupportDestSite".Translate(siteCode).RawText;
                break;
            }
        }

        slate.Set("kingdom", kingdom);
        slate.Set("targetSkill", targetSkill);
        slate.Set("lendDays", days);
        slate.Set("lendTicks", days * GenDate.TicksPerDay);
        slate.Set("minAge", ModsConfig.BiotechActive ? 13f : 0f);

        slate.Set("resolvedQuestName", "LastAutumn_CrossSiteEmergencySupportName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CrossSiteEmergencySupportDescription".Translate(
            incidentText, targetSkill.label, days, ContributionMultiplier).RawText);
        slate.Set("shuttleLabel", "LastAutumn_CrossSiteEmergencySupportShuttleLabel".Translate().RawText);
        slate.Set("shuttleText", "LastAutumn_CrossSiteEmergencySupportShuttleText".Translate(
            destinationText, targetSkill.label, days).RawText);
        slate.Set("returnLabel", "LastAutumn_CrossSiteEmergencySupportReturnLabel".Translate().RawText);
        slate.Set("returnText", "LastAutumn_CrossSiteEmergencySupportReturnText".Translate(destinationText).RawText);
    }
}

public sealed class QuestNode_CrossSiteEmergencySupportLink : QuestNode
{
    protected override bool TestRunInt(Slate slate) => true;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = slate.Get<Faction>("kingdom") ?? LastAutumnCampaign.GetOrCreateKingdom();
        SkillDef targetSkill = slate.Get<SkillDef>("targetSkill") ?? SkillDefOf.Medicine;
        Thing shuttle = slate.Get<Thing>("pickupShipThing");
        int days = slate.Get("lendDays", 6);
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

        var rewardTracker = new QuestPart_CrossSiteEmergencySupportReward
        {
            kingdom = kingdom,
            shuttle = shuttle,
            targetSkill = targetSkill,
            inSignalShuttleSent = sentSatisfiedSignal,
            inSignalComplete = returnedSignal
        };
        quest.AddPart(rewardTracker);

        int adultColonists = map?.mapPawns?.FreeAdultColonistsSpawnedCount ?? 2;
        int estimatedColonists = Mathf.Clamp(Mathf.RoundToInt(adultColonists * 0.40f), 1, 5);
        float rewardValue = KingdomQuestRewards.CalculatePawnLendRewardValue(estimatedColonists, days);

        KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom,
            contribution: 0,
            rewardValue: rewardValue,
            useDifficultyFactor: true,
            extraFixedRewardFactory: () => new Reward_CrossSiteSupportContribution { targetSkill = targetSkill },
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

public sealed class QuestPart_CrossSiteEmergencySupportReward : QuestPart
{
    internal Faction kingdom;
    internal Thing shuttle;
    internal SkillDef targetSkill;
    internal string inSignalShuttleSent;
    internal string inSignalComplete;

    private bool contributionComputed;
    private bool contributionAwarded;
    private int totalSkillLevel;
    private int computedContribution;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public override string DescriptionPart => contributionComputed && quest.State == QuestState.Ongoing
        ? "LastAutumn_CrossSiteEmergencySupportPendingContribution".Translate(
            targetSkill?.label ?? "", totalSkillLevel, computedContribution).RawText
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

        SkillDef skillDef = targetSkill ?? SkillDefOf.Medicine;
        if (sent != null)
        {
            foreach (Thing thing in sent)
            {
                if (thing is not Pawn { IsFreeColonist: true } pawn)
                    continue;
                SkillRecord record = pawn.skills?.GetSkill(skillDef);
                if (record != null && !record.TotallyDisabled)
                    sum += Math.Max(0, record.Level);
            }
        }

        totalSkillLevel = sum;
        computedContribution = sum * QuestNode_CrossSiteEmergencySupport.ContributionMultiplier;
        contributionComputed = true;

        QuestPart_Choice choicePart = quest?.GetFirstPartOfType<QuestPart_Choice>();
        if (choicePart == null)
            return;

        foreach (QuestPart_Choice.Choice choice in choicePart.choices)
        {
            foreach (Reward reward in choice.rewards)
            {
                if (reward is Reward_CrossSiteSupportContribution dynamicReward)
                    dynamicReward.SetResolvedAmount(computedContribution);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_References.Look(ref shuttle, "shuttle");
        Scribe_Defs.Look(ref targetSkill, "targetSkill");
        Scribe_Values.Look(ref inSignalShuttleSent, "inSignalShuttleSent");
        Scribe_Values.Look(ref inSignalComplete, "inSignalComplete");
        Scribe_Values.Look(ref contributionComputed, "contributionComputed");
        Scribe_Values.Look(ref contributionAwarded, "contributionAwarded");
        Scribe_Values.Look(ref totalSkillLevel, "totalSkillLevel");
        Scribe_Values.Look(ref computedContribution, "computedContribution");
    }
}

public sealed class Reward_CrossSiteSupportContribution : Reward, IKingdomContributionReward
{
    public SkillDef targetSkill;
    private bool resolved;
    private int resolvedAmount;

    private string Label => resolved
        ? "LastAutumn_KingdomContributionReward".Translate(resolvedAmount).RawText
        : "LastAutumn_CrossSiteEmergencySupportRewardFormula".Translate(
            targetSkill?.label ?? "", QuestNode_CrossSiteEmergencySupport.ContributionMultiplier).RawText;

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
        Scribe_Defs.Look(ref targetSkill, "targetSkill");
        Scribe_Values.Look(ref resolved, "resolved");
        Scribe_Values.Look(ref resolvedAmount, "resolvedAmount");
    }
}
