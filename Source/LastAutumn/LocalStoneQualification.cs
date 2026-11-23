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

public sealed class QuestPart_LocalStoneQualification : QuestPart
{
    internal const int BlocksRequired = 200;
    internal const int DeliveryDays = 10;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal const int Contribution = 10;

    internal Faction kingdom;
    internal string completedSignal;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    internal void SubmitBlocks(Map map)
    {
        if (quest.State != QuestState.Ongoing || quest.TicksSinceAccepted >= DeadlineTicks)
            return;

        if (map == null)
        {
            Messages.Message("LastAutumn_LocalStoneQualificationMapRequired".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var blocks = OrbitalQuestDelivery.FindCargo(map, ThingCategoryDefOf.StoneBlocks, BlocksRequired, out int available);
        if (available < BlocksRequired)
        {
            Messages.Message("LastAutumn_LocalStoneQualificationInsufficientBlocks".Translate(available, BlocksRequired),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        OrbitalQuestDelivery.TransferCargo(blocks, BlocksRequired);
        Find.SignalManager.SendSignal(new Signal(completedSignal));
        quest.End(QuestEndOutcome.Success);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }
}
