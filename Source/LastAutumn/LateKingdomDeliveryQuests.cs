using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_ColdWeatherRequisition : QuestNode
{
    private const int DeliveryDays = 12;
    private const int Contribution = 14;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null &&
        (LastAutumnDefs.LastAutumn_HandWarmer != null || LastAutumnDefs.LastAutumn_RatkinVodka != null);

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        var candidates = new List<ThingDef>(2);
        if (LastAutumnDefs.LastAutumn_HandWarmer != null)
            candidates.Add(LastAutumnDefs.LastAutumn_HandWarmer);
        if (LastAutumnDefs.LastAutumn_RatkinVodka != null)
            candidates.Add(LastAutumnDefs.LastAutumn_RatkinVodka);

        ThingDef requiredDef = candidates.RandomElement();
        int requiredCount = requiredDef == LastAutumnDefs.LastAutumn_HandWarmer
            ? KingdomQuestRewards.CalculateWealthScaledItemCount(
                map, requiredDef, minBaseValue: 480f, maxBaseValue: 800f, minCount: 5, maxCount: 18, step: 1)
            : KingdomQuestRewards.CalculateWealthScaledItemCount(
                map, requiredDef, minBaseValue: 480f, maxBaseValue: 800f, minCount: 25, maxCount: 100, step: 5);
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_ColdWeatherRequisitionName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_ColdWeatherRequisitionDescription".Translate(
            requiredDef.label, requiredCount, DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = requiredDef;
        objective.requiredCount = requiredCount;
        objective.deadlineTicks = deadlineTicks;
        objective.submitButtonKey = "LastAutumn_ColdWeatherRequisitionSubmit";
        objective.insufficientMessageKey = "LastAutumn_ColdWeatherRequisitionInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, requiredDef, requiredCount, 1.5f, 2.1f, minRewardValue: 650f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { requiredDef },
            requireThreeChoices: true);
    }
}

public sealed class QuestNode_WarReserveInspection : QuestNode
{
    private const int DeliveryDays = 12;
    private const int Contribution = 16;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null &&
        (ThingDefOf.MealSurvivalPack != null || ThingDefOf.MedicineIndustrial != null);

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        var candidates = new List<ThingDef>(2);
        if (ThingDefOf.MealSurvivalPack != null)
            candidates.Add(ThingDefOf.MealSurvivalPack);
        if (ThingDefOf.MedicineIndustrial != null)
            candidates.Add(ThingDefOf.MedicineIndustrial);

        ThingDef requiredDef = candidates.RandomElement();
        int requiredCount = requiredDef == ThingDefOf.MealSurvivalPack
            ? KingdomQuestRewards.CalculateWealthScaledItemCount(
                map, requiredDef, minBaseValue: 540f, maxBaseValue: 900f, minCount: 15, maxCount: 60, step: 5)
            : KingdomQuestRewards.CalculateWealthScaledItemCount(
                map, requiredDef, minBaseValue: 540f, maxBaseValue: 900f, minCount: 20, maxCount: 75, step: 5);
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_WarReserveInspectionName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WarReserveInspectionDescription".Translate(
            requiredDef.label, requiredCount, DeliveryDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = requiredDef;
        objective.requiredCount = requiredCount;
        objective.deadlineTicks = deadlineTicks;
        objective.submitButtonKey = "LastAutumn_WarReserveInspectionSubmit";
        objective.insufficientMessageKey = "LastAutumn_WarReserveInspectionInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, requiredDef, requiredCount, 1.5f, 2.1f, minRewardValue: 750f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { requiredDef },
            requireThreeChoices: true);
    }
}

public sealed class QuestNode_BoilerSparesTransfer : QuestNode
{
    internal const int RequiredComponents = 80;
    internal const int DeliveryDays = 12;
    internal const int ReturnDelayDays = 15;
    private const int Contribution = 25;

    protected override bool TestRunInt(Slate slate) =>
        LastAutumnDefs.Rakinia != null && ThingDefOf.ComponentIndustrial != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();

        ThingDef componentDef = ThingDefOf.ComponentIndustrial;
        int deadlineTicks = DeliveryDays * GenDate.TicksPerDay;

        slate.Set("resolvedQuestName", "LastAutumn_BoilerSparesTransferName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_BoilerSparesTransferDescription".Translate(
            RequiredComponents, DeliveryDays, ReturnDelayDays).RawText);

        var objective = quest.AddPart<QuestPart_BeaconItemDelivery>();
        objective.kingdom = kingdom;
        objective.requiredDef = componentDef;
        objective.requiredCount = RequiredComponents;
        objective.deadlineTicks = deadlineTicks;
        objective.submitButtonKey = "LastAutumn_BoilerSparesTransferSubmit";
        objective.insufficientMessageKey = "LastAutumn_BoilerSparesTransferInsufficient";

        quest.Delay(deadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        // The 80 components are repaid in full after 15 days, so reward covers the emergency loan opportunity cost.
        float rewardValue = KingdomQuestRewards.CalculateDeliveryRewardValue(
            map, componentDef, RequiredComponents, 0.45f, 0.65f, minRewardValue: 950f);
        objective.completedSignal = KingdomQuestRewards.AddChoices(
            quest, slate, map, kingdom, Contribution, rewardValue,
            useDifficultyFactor: false,
            disallowedThingDefs: new List<ThingDef> { componentDef },
            requireThreeChoices: true);

        var returnScheduler = quest.AddPart<QuestPart_ScheduleBoilerSparesReturn>();
        returnScheduler.inSignal = objective.completedSignal;
        returnScheduler.mapParent = map?.Parent;
        returnScheduler.componentCount = RequiredComponents;
        returnScheduler.delayTicks = ReturnDelayDays * GenDate.TicksPerDay;
    }
}

public sealed class QuestPart_ScheduleBoilerSparesReturn : QuestPart
{
    internal string inSignal;
    internal MapParent mapParent;
    internal int componentCount = QuestNode_BoilerSparesTransfer.RequiredComponents;
    internal int delayTicks = QuestNode_BoilerSparesTransfer.ReturnDelayDays * GenDate.TicksPerDay;
    private bool scheduled;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (scheduled || signal.tag != inSignal)
            return;

        scheduled = true;
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;

        campaign.AddPendingBoilerSparesReturn(new PendingBoilerSparesReturn
        {
            deliverTick = Find.TickManager.TicksGame + delayTicks,
            targetMapParent = mapParent,
            componentCount = componentCount
        });
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref componentCount, "componentCount", QuestNode_BoilerSparesTransfer.RequiredComponents);
        Scribe_Values.Look(ref delayTicks, "delayTicks", QuestNode_BoilerSparesTransfer.ReturnDelayDays * GenDate.TicksPerDay);
        Scribe_Values.Look(ref scheduled, "scheduled");
    }
}

public sealed class PendingBoilerSparesReturn : IExposable
{
    public int deliverTick;
    public MapParent targetMapParent;
    public int componentCount = QuestNode_BoilerSparesTransfer.RequiredComponents;

    public void ExposeData()
    {
        Scribe_Values.Look(ref deliverTick, "deliverTick");
        Scribe_References.Look(ref targetMapParent, "targetMapParent");
        Scribe_Values.Look(ref componentCount, "componentCount", QuestNode_BoilerSparesTransfer.RequiredComponents);
    }
}

internal static class BoilerSparesReturnUtility
{
    internal static void ProcessPendingReturns(LastAutumnCampaign campaign)
    {
        List<PendingBoilerSparesReturn> pending = campaign?.PendingBoilerSparesReturns;
        if (pending == null || pending.Count == 0)
            return;

        int now = Find.TickManager.TicksGame;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            PendingBoilerSparesReturn entry = pending[i];
            if (entry == null)
            {
                pending.RemoveAt(i);
                continue;
            }

            if (now < entry.deliverTick)
                continue;

            Map map = entry.targetMapParent?.Map ?? campaign.Tower?.Map ?? Find.AnyPlayerHomeMap;
            if (map == null || ThingDefOf.ComponentIndustrial == null)
                continue;

            IntVec3 landingCell = DropCellFinder.TradeDropSpot(map);
            if (!DropCellFinder.IsGoodDropSpot(landingCell, map, allowFogged: false, canRoofPunch: false))
                landingCell = DropCellFinder.RandomDropSpot(map);
            if (!landingCell.IsValid)
                continue;

            int count = Math.Max(1, entry.componentCount);
            ThingDef componentDef = ThingDefOf.ComponentIndustrial;
            var pod = new ActiveTransporterInfo();
            for (int remaining = count; remaining > 0; remaining -= componentDef.stackLimit)
            {
                Thing stack = ThingMaker.MakeThing(componentDef);
                stack.stackCount = Math.Min(remaining, componentDef.stackLimit);
                pod.innerContainer.TryAdd(stack, canMergeWithExistingStacks: false);
            }

            DropPodUtility.MakeDropPodAt(landingCell, map, pod);
            Find.LetterStack.ReceiveLetter(
                "LastAutumn_BoilerSparesTransferReturnLabel".Translate(),
                "LastAutumn_BoilerSparesTransferReturnText".Translate(count),
                LetterDefOf.PositiveEvent,
                new TargetInfo(landingCell, map));

            pending.RemoveAt(i);
        }
    }
}
