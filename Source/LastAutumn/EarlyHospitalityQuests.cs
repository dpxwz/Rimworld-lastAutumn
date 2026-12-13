using System.Collections.Generic;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_SafetyInspector : QuestNode
{
    private const int Contribution = 12;
    private const float MoodThreshold = 0.30f;

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.LastAutumn_SafetyInspector ?? LastAutumnDefs.RatkinColonist) != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int days = Rand.RangeInclusive(4, 6);

        PawnKindDef kind = LastAutumnDefs.LastAutumn_SafetyInspector ?? LastAutumnDefs.RatkinColonist;
        Pawn inspector = quest.GeneratePawn_NewTemp(kind, kingdom, map.Tile,
            mustBeCapableOfViolence: false, forceGenerateNewPawn: true, allowAddictions: false, allowPregnant: false);
        var lodgers = new List<Pawn> { inspector };

        quest.ExtraFaction(kingdom, lodgers, ExtraFactionType.HomeFaction);

        slate.Set("lodgers", lodgers);
        slate.Set("kingdom", kingdom);
        slate.Set("stayTicks", days * GenDate.TicksPerDay);
        slate.Set("moodThreshold", MoodThreshold);

        slate.Set("resolvedQuestName", "LastAutumn_SafetyInspectorName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_SafetyInspectorDescription".Translate(
            inspector.Name.ToStringFull, days, Mathf.RoundToInt(MoodThreshold * 100f)).RawText);
        slate.Set("arrivalLabel", "LastAutumn_SafetyInspectorArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_SafetyInspectorArrivalText".Translate(
            inspector.Name.ToStringFull, days, Mathf.RoundToInt(MoodThreshold * 100f)).RawText);
        slate.Set("pickupLabel", "LastAutumn_SafetyInspectorPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_SafetyInspectorPickupText".Translate(inspector.Name.ToStringFull).RawText);
        slate.Set("moodFailLabel", "LastAutumn_SafetyInspectorMoodFailLabel".Translate(inspector.LabelShort).RawText);
        slate.Set("moodFailText", "LastAutumn_SafetyInspectorMoodFailText".Translate(
            inspector.Name.ToStringFull, Mathf.RoundToInt(MoodThreshold * 100f)).RawText);

        // Vanilla Hospitality: non-working guest (45/day) + 30% mood threshold (~33/day) = ~78/day.
        float rewardValue = KingdomQuestRewards.CalculateHospitalityRewardValue(
            map, slate, guestCount: 1, days: days, perGuestDayValue: 78f, pointsScale: 0.20f, minRewardValue: 450f);
        string success = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");

        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);
        foreach (string failure in new[]
        {
            "lodgers.Destroyed",
            "lodgers.Arrested",
            "lodgers.LeftMap",
            "lodgers.LeftBehind",
            "lodgers.SurgeryViolation",
            "lodgers.RanWild",
            "pickupShipThing.Destroyed",
            "pickupShipThing.SentUnsatisfied",
            "pickupShipThing.LeftBehind"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }
}

public sealed class QuestNode_AcademyInterns : QuestNode
{
    private const int Contribution = 12;

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.LastAutumn_AcademyIntern ?? LastAutumnDefs.RatkinColonist) != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        int count = Rand.RangeInclusive(2, 3);
        int days = Rand.RangeInclusive(5, 7);

        PawnKindDef kind = LastAutumnDefs.LastAutumn_AcademyIntern ?? LastAutumnDefs.RatkinColonist;
        var lodgers = new List<Pawn>(count);
        for (int i = 0; i < count; i++)
        {
            Pawn intern = quest.GeneratePawn_NewTemp(kind, kingdom, map.Tile,
                mustBeCapableOfViolence: false, forceGenerateNewPawn: true, allowAddictions: false, allowPregnant: false);
            ClampInternSkills(intern);
            lodgers.Add(intern);
        }

        quest.ExtraFaction(kingdom, lodgers, ExtraFactionType.HomeFaction);

        slate.Set("lodgers", lodgers);
        slate.Set("kingdom", kingdom);
        slate.Set("stayTicks", days * GenDate.TicksPerDay);

        slate.Set("resolvedQuestName", "LastAutumn_AcademyInternsName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_AcademyInternsDescription".Translate(count, days).RawText);
        slate.Set("arrivalLabel", "LastAutumn_AcademyInternsArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_AcademyInternsArrivalText".Translate(count, days).RawText);
        slate.Set("pickupLabel", "LastAutumn_AcademyInternsPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_AcademyInternsPickupText".Translate().RawText);

        // Vanilla Hospitality: working guest with no conditions pays 25/guest-day.
        float rewardValue = KingdomQuestRewards.CalculateHospitalityRewardValue(
            map, slate, guestCount: count, days: days, perGuestDayValue: 25f, pointsScale: 0.20f, minRewardValue: 420f);
        string success = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");

        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);
        foreach (string failure in new[]
        {
            "lodgers.Destroyed",
            "lodgers.Arrested",
            "lodgers.LeftMap",
            "lodgers.LeftBehind",
            "lodgers.SurgeryViolation",
            "lodgers.RanWild",
            "pickupShipThing.Destroyed",
            "pickupShipThing.SentUnsatisfied",
            "pickupShipThing.LeftBehind"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }

    internal static void ClampInternSkills(Pawn pawn)
    {
        if (pawn?.skills?.skills == null)
            return;

        foreach (SkillRecord skill in pawn.skills.skills)
        {
            if (skill.TotallyDisabled)
                continue;

            int cap = Rand.RangeInclusive(0, 4);
            if (skill.Level > cap)
            {
                skill.Level = cap;
                skill.xpSinceLastLevel = 0f;
            }
        }
    }
}

public sealed class QuestNode_StrandedPackAnimals : QuestNode
{
    private const int Contribution = 10;

    protected override bool TestRunInt(Slate slate) =>
        ModsConfig.RoyaltyActive && LastAutumnDefs.Rakinia != null &&
        HediffDefOf.Abasia != null &&
        slate.Get<Map>("map") is { IsPlayerHome: true } &&
        ChoosePackAnimalKind() != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        PawnKindDef animalKind = ChoosePackAnimalKind();
        int count = Rand.RangeInclusive(2, 4);
        int days = Rand.RangeInclusive(5, 6);

        var animals = new List<Pawn>(count);
        float totalMass = 0f;
        for (int i = 0; i < count; i++)
        {
            Pawn animal = quest.GeneratePawn_NewTemp(animalKind, kingdom, map.Tile,
                ensureNonNumericName: true, forceGenerateNewPawn: true, allowPregnant: false);
            animals.Add(animal);
            totalMass += animal.GetStatValue(StatDefOf.Mass);
        }

        quest.ExtraFaction(kingdom, animals, ExtraFactionType.HomeFaction);

        slate.Set("animals", animals);
        slate.Set("kingdom", kingdom);
        slate.Set("stayTicks", days * GenDate.TicksPerDay);
        slate.Set("shuttleMass", Mathf.Max(1000f, totalMass * 1.5f));

        slate.Set("resolvedQuestName", "LastAutumn_StrandedPackAnimalsName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_StrandedPackAnimalsDescription".Translate(
            count, animalKind.label, days).RawText);
        slate.Set("arrivalLabel", "LastAutumn_StrandedPackAnimalsArrivalLabel".Translate().RawText);
        slate.Set("arrivalText", "LastAutumn_StrandedPackAnimalsArrivalText".Translate(
            count, animalKind.label, days).RawText);
        slate.Set("pickupLabel", "LastAutumn_StrandedPackAnimalsPickupLabel".Translate().RawText);
        slate.Set("pickupText", "LastAutumn_StrandedPackAnimalsPickupText".Translate(animalKind.label).RawText);

        // Matches vanilla Hospitality_Worker paralyzed animal factor: (0.5 + 0.1 * bodySize) * 60 per animal-day.
        float bodySize = animalKind.RaceProps?.baseBodySize ?? 1.5f;
        float perAnimalDay = (0.5f + 0.1f * bodySize) * 60f;
        float rewardValue = KingdomQuestRewards.CalculateHospitalityRewardValue(
            map, slate, guestCount: count, days: days, perGuestDayValue: perAnimalDay, pointsScale: 0.20f, minRewardValue: 400f);
        string success = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: true, requireThreeChoices: true, rewardSignal: "pickupShipThing.SentSatisfied");

        quest.End(QuestEndOutcome.Success, inSignal: success, sendStandardLetter: true);
        foreach (string failure in new[]
        {
            "animals.Destroyed",
            "animals.LeftMap",
            "animals.LeftBehind",
            "animals.RanWild",
            "animals.SurgeryViolation",
            "pickupShipThing.Destroyed",
            "pickupShipThing.SentUnsatisfied",
            "pickupShipThing.LeftBehind"
        })
        {
            quest.End(QuestEndOutcome.Fail, inSignal: failure, sendStandardLetter: true);
        }
    }

    private static PawnKindDef ChoosePackAnimalKind()
    {
        var weighted = new List<(PawnKindDef kind, float weight)>();
        TryAdd(LastAutumnDefs.Ratkin_KingHamster, 2.0f);
        TryAdd(DefDatabase<PawnKindDef>.GetNamedSilentFail("Muffalo"), 1.5f);
        TryAdd(DefDatabase<PawnKindDef>.GetNamedSilentFail("Yak"), 1.0f);

        int chapter = Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number ?? 1;
        if (chapter <= 1)
            TryAdd(DefDatabase<PawnKindDef>.GetNamedSilentFail("Horse"), 0.5f);

        if (weighted.TryRandomElementByWeight(entry => entry.weight, out var chosen))
            return chosen.kind;

        foreach (PawnKindDef candidate in DefDatabase<PawnKindDef>.AllDefsListForReading)
        {
            if (candidate.RaceProps is { Animal: true, packAnimal: true } race &&
                race.FleshType == FleshTypeDefOf.Normal)
            {
                return candidate;
            }
        }
        return null;

        void TryAdd(PawnKindDef def, float weight)
        {
            if (def?.RaceProps is { Animal: true, packAnimal: true })
                weighted.Add((def, weight));
        }
    }
}
