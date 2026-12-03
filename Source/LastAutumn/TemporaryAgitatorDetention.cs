using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_TemporaryAgitatorDetention : QuestNode
{
    private const int Contribution = 20;
    private const int MinPrisoners = 2;
    private const int MaxPrisoners = 8;

    // Grounded in vanilla Hospitality_Prisoners 1-star no-condition scaling, capped for Ice Age prison capacity.
    private static readonly SimpleCurve PrisonerCountFromPointsCurve = new()
    {
        new CurvePoint(0f, 1.5f),
        new CurvePoint(1000f, 3f),
        new CurvePoint(2500f, 6f),
        new CurvePoint(4000f, 8.5f)
    };

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.LastAutumn_RatkinAgitator ?? LastAutumnDefs.RatkinColonist) != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true } map &&
        Population(slate, map) > 0;

    private static int Population(Slate slate, Map map) =>
        slate.Exists("population") ? slate.Get<int>("population") : map.mapPawns.FreeAdultColonistsSpawnedCount;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        float points = KingdomQuestRewards.ResolveThreatPoints(map, slate);
        int population = Mathf.Max(1, Population(slate, map));
        int rawCount = Mathf.RoundToInt(PrisonerCountFromPointsCurve.Evaluate(points) * Rand.Range(0.8f, 1.15f));
        int populationCap = Mathf.Clamp(population, MinPrisoners, MaxPrisoners);
        int count = Mathf.Clamp(rawCount, MinPrisoners, populationCap);
        int days = Rand.RangeInclusive(6, 10);

        PawnKindDef kind = LastAutumnDefs.LastAutumn_RatkinAgitator ?? LastAutumnDefs.RatkinColonist;
        var prisoners = new List<Pawn>(count);
        for (int i = 0; i < count; i++)
        {
            // Match vanilla Hospitality_Prisoners: null faction + HostFaction extra faction avoids unintended
            // faction hostility on prison breaks while QuestPart_DropPods(makePrisoners=true) anesthetizes on arrival.
            Pawn prisoner = quest.GeneratePawn_NewTemp(kind, faction: null, map.Tile,
                allowAddictions: false, mustBeCapableOfViolence: false, forceGenerateNewPawn: true, allowPregnant: false);
            prisoner.equipment?.DestroyAllEquipment();
            prisoner.inventory?.DestroyAll();
            prisoners.Add(prisoner);
        }

        quest.ExtraFaction(kingdom, prisoners, ExtraFactionType.HostFaction);

        slate.Set("prisoners", prisoners);
        slate.Set("kingdom", kingdom);
        slate.Set("stayTicks", days * GenDate.TicksPerDay);

        slate.Set("resolvedQuestName", "LastAutumn_TemporaryAgitatorDetentionName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_TemporaryAgitatorDetentionDescription".Translate(count, days).RawText);
        slate.Set("arrivalLabel", "LastAutumn_TemporaryAgitatorDetentionArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_TemporaryAgitatorDetentionArrivalText".Translate(count, days).RawText);
        slate.Set("pickupLabel", "LastAutumn_TemporaryAgitatorDetentionPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_TemporaryAgitatorDetentionPickupText".Translate().RawText);
        slate.Set("inspectDepart", "LastAutumn_TemporaryAgitatorDetentionInspectDepart".Translate().RawText);

        // Awake prisoners require heated cells, warden feeding, and break suppression (~40/prisoner-day + 0.25x points).
        float rewardValue = KingdomQuestRewards.CalculateHospitalityRewardValue(
            map, slate, guestCount: count, days: days, perGuestDayValue: 40f, pointsScale: 0.25f, minRewardValue: 750f);
        string success = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");

        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);
        foreach (string failure in new[]
        {
            "prisoners.Destroyed",
            "prisoners.Recruited",
            "prisoners.Enslaved",
            "prisoners.SurgeryViolation",
            "prisoners.XenogermAbsorbed",
            "prisoners.LeftMap",
            "prisoners.LeftBehind",
            "prisoners.RanWild",
            "pickupShipThing.Destroyed",
            "pickupShipThing.SentUnsatisfied",
            "pickupShipThing.LeftBehind"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }
}
