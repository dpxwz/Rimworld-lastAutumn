using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_RefugeeNobles : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        Current.Game.GetComponent<LastAutumnCampaign>().CurrentChapter?.number is >= 2 and < 4 &&
        LastAutumnDefs.Rakinia != null && LastAutumnDefs.RatkinRefugeeNoble != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap ?? Find.CurrentMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int population = map.mapPawns.FreeAdultColonistsSpawnedCount;
        int count = Mathf.Max(1, Mathf.RoundToInt(population * Rand.Range(0.10f, 0.25f)));

        var arrival = quest.AddPart<QuestPart_RefugeeNoblesArrive>();
        arrival.inSignal = slate.Get<string>("inSignal");
        arrival.mapParent = map.Parent;
        arrival.kingdom = kingdom;
        arrival.joinPlayer = true;
        for (int i = 0; i < count; i++)
        {
            Pawn pawn = quest.GeneratePawn_NewTemp(LastAutumnDefs.RatkinRefugeeNoble, kingdom, map.Tile,
                mustBeCapableOfViolence: false, forceGenerateNewPawn: true);
            arrival.pawns.Add(RefugeeApparel.FinishGeneration(pawn));
        }

        slate.Set("resolvedQuestName", "LastAutumn_RefugeeNoblesName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_RefugeeNoblesDescription".Translate(
            arrival.pawns[0].Name.ToStringFull, count).RawText);

        float rewardValue = KingdomQuestRewards.CalculateRefugeeNoblesRewardValue(count);
        arrival.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, QuestPart_RefugeeNoblesArrive.Contribution, rewardValue,
            useDifficultyFactor: true,
            thingRewardItemsOnly: true);
    }
}

public sealed class QuestPart_RefugeeNoblesArrive : QuestPart_PawnsArrive
{
    internal const int Contribution = 10;
    internal Faction kingdom;
    internal string completedSignal;

    public override bool PreventsAutoAccept => true;
    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        if (signal.tag != inSignal || quest.State != QuestState.Ongoing)
            return;

        base.Notify_QuestSignalReceived(signal);
        if (pawns.Count == 0 || !pawns.TrueForAll(pawn => pawn.SpawnedOrAnyParentSpawned && pawn.Faction == Faction.OfPlayer))
        {
            quest.End(QuestEndOutcome.Fail);
            return;
        }

        if (!string.IsNullOrEmpty(completedSignal))
            Find.SignalManager.SendSignal(new Signal(completedSignal));
        else
            Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(Contribution);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
    }
}

public sealed class Reward_RefugeeNobles : Reward_KingdomContribution
{
    protected override int Amount => QuestPart_RefugeeNoblesArrive.Contribution;
}
