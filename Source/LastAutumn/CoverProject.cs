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

public sealed class QuestPart_CoverProject : QuestPart
{
    internal const int RiceRequired = 500;
    internal const int DeliveryDays = 20;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal const int Contribution = 10;
    private const int GoodwillPenalty = 15;

    internal Faction kingdom;
    internal string completedSignal;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    internal void SubmitRice(Map map)
    {
        if (quest.State != QuestState.Ongoing || quest.TicksSinceAccepted >= DeadlineTicks)
            return;

        if (map == null)
        {
            Messages.Message("LastAutumn_CoverProjectMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var rice = OrbitalQuestDelivery.FindCargo(map, LastAutumnDefs.RawRice, RiceRequired, out int available);
        if (available < RiceRequired)
        {
            Messages.Message("LastAutumn_CoverProjectInsufficientRice".Translate(available, RiceRequired),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        OrbitalQuestDelivery.TransferCargo(rice, RiceRequired);
        if (!string.IsNullOrEmpty(completedSignal))
            Find.SignalManager.SendSignal(new Signal(completedSignal));
        else
            Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(Contribution);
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
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }
}

public sealed class Reward_CoverProject : Reward_KingdomContribution
{
    protected override int Amount => QuestPart_CoverProject.Contribution;
}
