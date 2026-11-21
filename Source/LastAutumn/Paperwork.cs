using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_Paperwork : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null &&
        Current.Game.GetComponent<LastAutumnCampaign>().CurrentChapter?.number is null or < 4;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        slate.Set("resolvedQuestName", "LastAutumn_PaperworkName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_PaperworkDescription".Translate(
            QuestPart_Paperwork.FileCount, QuestPart_Paperwork.WorkDays, QuestPart_Paperwork.GoodwillPenalty).RawText);

        var objective = quest.AddPart<QuestPart_Paperwork>();
        objective.kingdom = kingdom;
        quest.DropPods(map.Parent, objective.CreateBatch(), useTradeDropSpot: true, dropAllInSamePod: true);
        quest.Delay(QuestPart_Paperwork.WorkDays * GenDate.TicksPerDay,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculatePaperworkRewardValue(
            map, slate, QuestPart_Paperwork.FileCount, ReportFile.WorkRequired);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, QuestPart_Paperwork.Contribution, rewardValue,
            useDifficultyFactor: true);
    }
}

public sealed class QuestPart_Paperwork : QuestPart
{
    internal const int FileCount = 10;
    internal const int WorkDays = 14;
    internal const int GoodwillPenalty = 15;
    internal const int Contribution = 10;

    internal Faction kingdom;
    internal string completedSignal;
    private List<ReportFile> pending = new List<ReportFile>();
    private int filed;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    internal bool AcceptsWork => quest.State == QuestState.Ongoing && quest.TicksSinceAccepted < WorkDays * GenDate.TicksPerDay;

    public override string DescriptionPart => quest.EverAccepted
        ? "LastAutumn_PaperworkProgress".Translate(filed, FileCount).RawText : null;

    internal IEnumerable<ReportFile> CreateBatch()
    {
        for (int i = 0; i < FileCount; i++)
        {
            var report = (ReportFile)ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_ReportFile);
            report.objective = this;
            pending.Add(report);
        }
        return pending;
    }

    internal void Forget(ReportFile report) => pending.Remove(report);

    internal void FileReport(ReportFile report)
    {
        if (!AcceptsWork || !pending.Contains(report))
            return;
        report.Destroy();
        if (++filed == FileCount)
        {
            if (!string.IsNullOrEmpty(completedSignal))
                Find.SignalManager.SendSignal(new Signal(completedSignal));
            else
                Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(Contribution);
            quest.End(QuestEndOutcome.Success);
        }
    }

    public override void Cleanup()
    {
        if (quest.State == QuestState.EndedOfferExpired ||
            (quest.State == QuestState.EndedFailed && quest.TicksSinceAccepted >= WorkDays * GenDate.TicksPerDay))
        {
            Faction.OfPlayer.TryAffectGoodwillWith(kingdom, -GoodwillPenalty, reason: LastAutumnDefs.LastAutumn_OverduePaperwork);
        }
        foreach (ReportFile report in pending)
        {
            report.objective = null;
            report.Destroy();
        }
        pending.Clear();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
        Scribe_Values.Look(ref filed, "filed");
        Scribe_Collections.Look(ref pending, "pending", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            pending.RemoveAll(report => report == null);
            foreach (ReportFile report in pending)
                report.objective = this;
        }
    }
}

public sealed class Reward_Paperwork : Reward_KingdomContribution
{
    protected override int Amount => QuestPart_Paperwork.Contribution;
}
