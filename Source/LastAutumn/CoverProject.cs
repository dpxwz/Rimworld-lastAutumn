using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_CoverProject : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null &&
        Current.Game.GetComponent<LastAutumnCampaign>().CurrentChapter?.number is null or < 3;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        slate.Set("resolvedQuestName", "LastAutumn_CoverProjectName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CoverProjectDescription".Translate(
            QuestPart_CoverProject.RiceRequired, QuestPart_CoverProject.DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_CoverProject>();
        objective.kingdom = kingdom;
        quest.Delay(QuestPart_CoverProject.DeadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, LastAutumnDefs.RawRice, QuestPart_CoverProject.RiceRequired, 1.5f, 2.1f, riskMultiplier: 1.2f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, QuestPart_CoverProject.Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { LastAutumnDefs.RawRice });
    }
}

public sealed class QuestPart_CoverProject : QuestPart_SingleOrbitalCountDelivery
{
    internal const int RiceRequired = 500;
    internal const int DeliveryDays = 20;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal const int Contribution = 10;
    private const int GoodwillPenalty = 15;

    internal string completedSignal;

    public override bool PreventsAutoAccept => true;
    protected override int TargetCount => RiceRequired;
    protected override int DeliveryDeadlineTicks => DeadlineTicks;
    protected override string ItemLabel => LastAutumnDefs.RawRice?.label ?? string.Empty;
    public override string SubmitButtonLabel => "LastAutumn_CoverProjectSubmit".Translate(RemainingCount);
    public override string DialogTitle => "LastAutumn_CoverProjectName".Translate();

    protected override bool MatchesItem(Thing item) => item.def == LastAutumnDefs.RawRice;

    protected override void CompleteDelivery(int batchCount, IntVec3 lastDonatedCell, Map map)
    {
        if (!string.IsNullOrEmpty(completedSignal))
            Find.SignalManager.SendSignal(new Signal(completedSignal));
        else
            Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(Contribution);

        OrbitalCountDonationUtility.NotifyCompleted(DestinationLabel, batchCount);
        quest.End(QuestEndOutcome.Success);
    }

    public override void Cleanup()
    {
        if (kingdom != null && (quest.State == QuestState.EndedOfferExpired ||
            (quest.State == QuestState.EndedFailed && quest.TicksSinceAccepted >= DeadlineTicks)))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(kingdom, -GoodwillPenalty, reason: LastAutumnDefs.LastAutumn_OverdueCoverProject);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }
}

public sealed class Reward_CoverProject : Reward_KingdomContribution
{
    protected override int Amount => QuestPart_CoverProject.Contribution;
}
