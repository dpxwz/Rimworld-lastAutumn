using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_CasualtyTransfer : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null && LastAutumnDefs.RatkinColonist != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true } map && Population(slate, map) > 0;

    // Use the same population source and rounding rule as vanilla Hospitality_Refugee.
    private static int Population(Slate slate, Map map) =>
        slate.Exists("population") ? slate.Get<int>("population") : map.mapPawns.FreeAdultColonistsSpawnedCount;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map");
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int count = Mathf.Max(1, Mathf.RoundToInt(Population(slate, map) * Rand.Range(0.2f, 0.4f)));
        int days = Rand.RangeInclusive(5, 7);
        var patients = new List<Pawn>(count);
        for (int i = 0; i < count; i++)
        {
            patients.Add(quest.GeneratePawn_NewTemp(LastAutumnDefs.RatkinColonist, kingdom, map.Tile,
                mustBeCapableOfViolence: false, forceGenerateNewPawn: true));
        }
        quest.ExtraFaction(kingdom, patients, ExtraFactionType.HomeFaction);
        slate.Set("patients", patients);
        slate.Set("kingdom", kingdom);
        slate.Set("recoveryTicks", days * GenDate.TicksPerDay);
        slate.Set("resolvedQuestName", "LastAutumn_CasualtyTransferName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CasualtyTransferDescription".Translate(count, days).RawText);
        slate.Set("arrivalLabel", "LastAutumn_CasualtyTransferArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_CasualtyTransferArrivalText".Translate().RawText);
        slate.Set("pickupLabel", "LastAutumn_CasualtyTransferPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_CasualtyTransferPickupText".Translate().RawText);

        string success = KingdomQuestRewards.AddChoices(quest, slate, map, kingdom, 20,
            KingdomQuestRewards.CalculateCasualtyTransferRewardValue(map, slate, count, days),
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");
        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);
        foreach (string failure in new[] { "patients.Destroyed", "pickupShipThing.Destroyed",
                     "pickupShipThing.SentUnsatisfied", "pickupShipThing.LeftBehind" })
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
    }
}
