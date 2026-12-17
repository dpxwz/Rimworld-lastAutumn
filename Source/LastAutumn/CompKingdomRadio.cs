using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompKingdomRadio : ThingComp
{
    internal const int SilverUnitsPerPoint = 100;
    internal const int MealSurvivalPackUnitsPerPoint = 3;
    internal const int HardtackUnitsPerPoint = 40;
    internal const int CallCaravanCost = 5;
    internal static int EffectiveCallCaravanCost => KingdomGoodwillPenalties.AdjustContributionCost(CallCaravanCost);
    internal const int GoodwillExchangeBaseCost = 10;
    internal const int GoodwillExchangeBaseGain = 10;
    internal static int EffectiveGoodwillExchangeCost =>
        KingdomGoodwillPenalties.AdjustContributionCost(GoodwillExchangeBaseCost);
    internal const int CallCaravanFreeCooldownTicks = 7 * GenDate.TicksPerDay;
    internal const int CallCaravanArrivalDelayTicks = 120000;
    internal const int CallCaravanRetryDurationTicks = 240000;

    internal static readonly int[] ContributionTiers = { 1, 5, 10, 50 };

    private static readonly string[] DailyGreetingKeys =
    {
        "LastAutumn_KingdomRadioGreeting1",
        "LastAutumn_KingdomRadioGreeting2",
        "LastAutumn_KingdomRadioGreeting3",
        "LastAutumn_KingdomRadioGreeting4",
        "LastAutumn_KingdomRadioGreeting5",
        "LastAutumn_KingdomRadioGreeting6"
    };

    internal static string PickDailyGreeting()
    {
        int index = UnityEngine.Random.Range(0, DailyGreetingKeys.Length);
        return DailyGreetingKeys[index].Translate();
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned)
            yield break;

        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_KingdomRadioOpen".Translate(),
            defaultDesc = "LastAutumn_KingdomRadioOpenDesc".Translate(),
            icon = parent.def.uiIcon,
            alsoClickIfOtherInGroupClicked = false,
            action = OpenComms
        };
        if (LastAutumnCampaign.KingdomIsHostile || KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
            command.Disable("LastAutumn_RequiresNonHostileKingdom".Translate());
        yield return command;
    }

    public override string CompInspectStringExtra()
    {
        return KingdomGoodwillPenalties.BuildInspectSummary(KingdomGoodwillPenalties.GetCurrentTier());
    }

    internal void OpenComms()
    {
        if (!parent.Spawned || !CheckCanContactKingdom())
            return;

        Find.WindowStack.Add(new Dialog_KingdomRadio(this));
    }

    internal readonly struct KingdomRadioTelemetry
    {
        public readonly float TemperatureOffset;
        public readonly float SkyLightLoss;
        public readonly int? Goodwill;
        public readonly int Contribution;
        public readonly bool ConcealmentEnabled;
        public readonly float Concealment;

        public KingdomRadioTelemetry(
            float temperatureOffset,
            float skyLightLoss,
            int? goodwill,
            int contribution,
            bool concealmentEnabled,
            float concealment)
        {
            TemperatureOffset = temperatureOffset;
            SkyLightLoss = skyLightLoss;
            Goodwill = goodwill;
            Contribution = contribution;
            ConcealmentEnabled = concealmentEnabled;
            Concealment = concealment;
        }
    }

    internal static KingdomRadioTelemetry CollectTelemetry(Map map)
    {
        bool iceAgeActive = GameCondition_IceAge.IsActiveOn(map);
        float temperatureOffset = iceAgeActive ? Current.Game.GetComponent<IceAgeClimate>().TemperatureOffset : 0f;
        float skyLightLoss = iceAgeActive ? 1f - IceAgeClimate.SkyGlowMultiplier : 0f;
        Faction kingdom = LastAutumnCampaign.FindKingdom();
        LastAutumnCampaign campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        LastAutumnConcealment concealment = Current.Game.GetComponent<LastAutumnConcealment>();

        return new KingdomRadioTelemetry(
            temperatureOffset,
            skyLightLoss,
            kingdom?.PlayerGoodwill,
            campaign?.KingdomContribution ?? 0,
            concealment?.Enabled == true,
            concealment?.Concealment ?? 0f);
    }

    internal static string BuildStatusText(Map map)
    {
        KingdomRadioTelemetry telemetry = CollectTelemetry(map);
        string goodwill = telemetry.Goodwill.HasValue
            ? telemetry.Goodwill.Value.ToString()
            : (string)"LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
        string concealmentText = telemetry.ConcealmentEnabled
            ? telemetry.Concealment.ToStringPercent("F1")
            : "-";

        return "LastAutumn_KingdomRadioStatus".Translate(
            telemetry.TemperatureOffset.ToStringTemperatureOffset("F0"),
            telemetry.SkyLightLoss.ToStringPercent("F1"),
            goodwill,
            telemetry.Contribution,
            concealmentText);
    }

    internal static bool TryExchangeSupplies(Map map, LastAutumnCampaign campaign, ThingDef supply, int amount, int baseCost,
        out string feedbackMessage, bool requireAlly = false)
    {
        if (!CheckCanContactKingdom())
        {
            feedbackMessage = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }

        if (requireAlly && !LastAutumnCampaign.KingdomIsAlly)
        {
            feedbackMessage = "LastAutumn_RequiresAllyKingdom".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (KingdomGoodwillPenalties.IsSupplyExchangeBlocked(supply, out string blockedReason))
        {
            feedbackMessage = blockedReason;
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        int effectiveCost = KingdomGoodwillPenalties.AdjustContributionCost(baseCost);
        if (campaign.KingdomContribution < effectiveCost)
        {
            feedbackMessage = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        IntVec3 landingCell = DropCellFinder.TradeDropSpot(map);
        if (!DropCellFinder.IsGoodDropSpot(landingCell, map, allowFogged: false, canRoofPunch: false))
        {
            feedbackMessage = "LastAutumn_KingdomRadioNoDropSpot".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        var pod = new ActiveTransporterInfo();
        for (int remaining = amount; remaining > 0; remaining -= supply.stackLimit)
        {
            Thing stack = ThingMaker.MakeThing(supply);
            stack.stackCount = Math.Min(remaining, supply.stackLimit);
            pod.innerContainer.TryAdd(stack, canMergeWithExistingStacks: false);
        }

        DropPodUtility.MakeDropPodAt(landingCell, map, pod);
        campaign.AddKingdomContribution(-effectiveCost);
        feedbackMessage = "LastAutumn_KingdomRadioExchangeDispatched".Translate(amount, supply.label);
        Messages.Message(feedbackMessage, new TargetInfo(landingCell, map), MessageTypeDefOf.PositiveEvent);
        return true;
    }

    internal static int GetMaxKingdomGoodwill(Faction kingdom)
    {
        if (kingdom == null)
            return 100;

        return Find.GoodwillSituationManager != null
            ? Find.GoodwillSituationManager.GetMaxGoodwill(kingdom)
            : 100;
    }

    internal static int EstimateGoodwillExchangeGain(Faction kingdom)
    {
        if (kingdom == null || Faction.OfPlayer == null ||
            !Faction.OfPlayer.CanChangeGoodwillFor(kingdom, GoodwillExchangeBaseGain))
        {
            return 0;
        }

        int currentGoodwill = Faction.OfPlayer.GoodwillWith(kingdom);
        int maxGoodwill = GetMaxKingdomGoodwill(kingdom);
        if (currentGoodwill >= maxGoodwill)
            return 0;

        int adjustedGain = Faction.OfPlayer.CalculateAdjustedGoodwillChange(kingdom, GoodwillExchangeBaseGain);
        int newBaseGoodwill = Math.Max(-100, Math.Min(100, kingdom.BaseGoodwillWith(Faction.OfPlayer) + adjustedGain));
        int newGoodwill = Math.Min(newBaseGoodwill, maxGoodwill);
        return Math.Max(0, newGoodwill - currentGoodwill);
    }

    internal static bool TryExchangeGoodwill(LastAutumnCampaign campaign, out string feedbackMessage)
    {
        if (campaign == null)
        {
            feedbackMessage = "LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (!CheckCanContactKingdom())
        {
            feedbackMessage = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }

        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null || Faction.OfPlayer == null)
        {
            feedbackMessage = "LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (!Faction.OfPlayer.CanChangeGoodwillFor(kingdom, GoodwillExchangeBaseGain))
        {
            feedbackMessage = "LastAutumn_KingdomRadioExchangeGoodwillLocked".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        int beforeGoodwill = Faction.OfPlayer.GoodwillWith(kingdom);
        int maxGoodwill = GetMaxKingdomGoodwill(kingdom);
        if (beforeGoodwill >= maxGoodwill)
        {
            feedbackMessage = "LastAutumn_KingdomRadioExchangeGoodwillAtMax".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        int effectiveCost = EffectiveGoodwillExchangeCost;
        if (campaign.KingdomContribution < effectiveCost)
        {
            feedbackMessage = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        bool affected = Faction.OfPlayer.TryAffectGoodwillWith(
            kingdom,
            GoodwillExchangeBaseGain,
            canSendMessage: true,
            canSendHostilityLetter: true,
            reason: LastAutumnDefs.LastAutumn_KingdomRadioExchangedGoodwill);

        int afterGoodwill = Faction.OfPlayer.GoodwillWith(kingdom);
        int actualDelta = afterGoodwill - beforeGoodwill;
        if (!affected || actualDelta <= 0)
        {
            feedbackMessage = "LastAutumn_KingdomRadioExchangeGoodwillLocked".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        campaign.AddKingdomContribution(-effectiveCost);
        feedbackMessage = "LastAutumn_KingdomRadioExchangeGoodwillSucceeded".Translate(
            effectiveCost, actualDelta, afterGoodwill);
        return true;
    }

    internal static bool TrySubmitSupplies(Map map, ThingDef supply, int amount, int points, out string feedbackMessage)
    {
        if (!CheckCanContactKingdom())
        {
            feedbackMessage = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }

        var cargo = OrbitalQuestDelivery.FindCargo(map, supply, amount, out int available);
        if (available < amount)
        {
            feedbackMessage = "LastAutumn_KingdomRadioInsufficientSupply".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        OrbitalQuestDelivery.TransferCargo(cargo, amount);
        Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(points);
        feedbackMessage = "LastAutumn_KingdomRadioSupplyReceived".Translate(supply.label, amount, points);
        Messages.Message(feedbackMessage, MessageTypeDefOf.PositiveEvent, historical: false);
        return true;
    }

    internal static List<TraderKindDef> GetRequestableCaravanTraderKinds(Faction kingdom)
    {
        var result = new List<TraderKindDef>();
        List<TraderKindDef> kinds = kingdom?.def?.caravanTraderKinds;
        if (kinds == null)
            return result;

        for (int i = 0; i < kinds.Count; i++)
        {
            TraderKindDef kind = kinds[i];
            if (kind != null && kind.requestable)
                result.Add(kind);
        }

        return result;
    }

    internal static bool TryRequestKingdomCaravan(Map map, LastAutumnCampaign campaign, TraderKindDef traderKind,
        out string feedbackMessage)
    {
        if (campaign == null || map == null || !map.IsPlayerHome)
        {
            feedbackMessage = "LastAutumn_KingdomRadioNoMap".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (!CheckCanContactKingdom())
        {
            feedbackMessage = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }

        if (campaign.IsKingdomCaravanDisabledByChapter)
        {
            feedbackMessage = "LastAutumn_KingdomRadioCallCaravanDisabledAfterChapter3".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            feedbackMessage = "LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (traderKind == null || kingdom.def?.caravanTraderKinds == null ||
            !kingdom.def.caravanTraderKinds.Contains(traderKind) || !traderKind.requestable)
        {
            feedbackMessage = "LastAutumn_KingdomRadioNoCaravanKinds".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        bool isFree = campaign.IsKingdomCaravanFree;
        int caravanCost = EffectiveCallCaravanCost;
        if (!isFree && campaign.KingdomContribution < caravanCost)
        {
            feedbackMessage = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            Messages.Message(feedbackMessage, MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        var parms = new IncidentParms
        {
            target = map,
            faction = kingdom,
            traderKind = traderKind,
            forced = true
        };
        Find.Storyteller.incidentQueue.Add(
            IncidentDefOf.TraderCaravanArrival,
            Find.TickManager.TicksGame + CallCaravanArrivalDelayTicks,
            parms,
            CallCaravanRetryDurationTicks);

        if (isFree)
            campaign.ResetFreeKingdomCaravanCooldown();
        else
            campaign.AddKingdomContribution(-caravanCost);

        string delayText = CallCaravanArrivalDelayTicks.ToStringTicksToPeriod();
        feedbackMessage = isFree
            ? "LastAutumn_KingdomRadioCallCaravanDispatchedFree".Translate(traderKind.label, delayText)
            : "LastAutumn_KingdomRadioCallCaravanDispatchedPaid".Translate(traderKind.label, caravanCost, delayText);
        Messages.Message(feedbackMessage, MessageTypeDefOf.PositiveEvent, historical: false);
        return true;
    }

    internal static bool CheckCanContactKingdom()
    {
        if (!LastAutumnCampaign.KingdomIsHostile && !KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
            return true;

        Messages.Message("LastAutumn_RequiresNonHostileKingdom".Translate(),
            MessageTypeDefOf.RejectInput, historical: false);
        return false;
    }
}
