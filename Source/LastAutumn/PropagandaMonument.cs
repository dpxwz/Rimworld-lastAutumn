using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_PropagandaMonument : QuestNode
{
    private const int ConstructionDays = 12;
    private const int Contribution = 12;

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        IntVec2 size = slate.Get<IntVec2>("monumentSize");
        string requiredResources = slate.Get<string>("monumentRequiredResources") ?? string.Empty;
        float requiredMarketValue = slate.Get("monumentRequiredResourcesMarketValue", 0f);
        int timeoutTicks = ConstructionDays * GenDate.TicksPerDay;

        slate.Set("kingdom", kingdom);
        slate.Set("constructionTimeoutTicks", timeoutTicks);
        slate.Set("resolvedQuestName", "LastAutumn_PropagandaMonumentName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_PropagandaMonumentDescription".Translate(
            $"{size.x}×{size.z}", requiredMarketValue.ToStringMoney(), requiredResources, ConstructionDays).RawText);
        slate.Set("markerCopyLabel", "LastAutumn_PropagandaMonumentMarkerCopyLabel".Translate().RawText);
        slate.Set("markerCopyText", "LastAutumn_PropagandaMonumentMarkerCopyText".Translate().RawText);
        slate.Set("timeoutLabel", "LastAutumn_PropagandaMonumentTimeoutLabel".Translate().RawText);
        slate.Set("timeoutText", "LastAutumn_PropagandaMonumentTimeoutText".Translate().RawText);

        var factionPart = quest.AddPart<QuestPart_KingdomMonumentFaction>();
        factionPart.kingdom = kingdom;

        float rewardValue = KingdomQuestRewards.CalculateMonumentRewardValue(requiredMarketValue, minRewardValue: 450f);
        string completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            requireThreeChoices: true,
            rewardSignal: "monumentMarker.MonumentCompleted");

        quest.End(QuestEndOutcome.Success, inSignal: completedSignal, sendStandardLetter: true);
    }
}

public sealed class QuestPart_KingdomMonumentFaction : QuestPart
{
    internal Faction kingdom;

    public override bool PreventsAutoAccept => true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
    }
}
