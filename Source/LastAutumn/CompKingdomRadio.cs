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

    internal static readonly int[] ContributionTiers = { 1, 5, 10, 50 };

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
        if (LastAutumnCampaign.KingdomIsHostile)
            command.Disable("LastAutumn_RequiresNonHostileKingdom".Translate());
        yield return command;
    }

    internal void OpenComms()
    {
        if (!parent.Spawned || !CheckCanContactKingdom())
            return;

        Find.WindowStack.Add(new Dialog_KingdomRadio(this));
    }

    internal static string BuildStatusText(Map map)
    {
        bool iceAgeActive = GameCondition_IceAge.IsActiveOn(map);
        float temperatureOffset = iceAgeActive ? Current.Game.GetComponent<IceAgeClimate>().TemperatureOffset : 0f;
        float skyLightLoss = iceAgeActive ? 1f - IceAgeClimate.SkyGlowMultiplier : 0f;
        Faction kingdom = LastAutumnCampaign.FindKingdom();
        string goodwill = kingdom?.PlayerGoodwill.ToString()
            ?? (string)"LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
        LastAutumnCampaign campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        LastAutumnConcealment concealment = Current.Game.GetComponent<LastAutumnConcealment>();
        string concealmentText = concealment?.Enabled == true
            ? concealment.Concealment.ToStringPercent("F1")
            : "-";

        return "LastAutumn_KingdomRadioStatus".Translate(
            temperatureOffset.ToStringTemperatureOffset("F0"),
            skyLightLoss.ToStringPercent("F1"),
            goodwill,
            campaign.KingdomContribution,
            concealmentText);
    }

    internal static bool TryExchangeSupplies(Map map, LastAutumnCampaign campaign, ThingDef supply, int amount, int cost,
        out string feedbackMessage)
    {
        if (!CheckCanContactKingdom())
        {
            feedbackMessage = "LastAutumn_RequiresNonHostileKingdom".Translate();
            return false;
        }

        if (campaign.KingdomContribution < cost)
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
        campaign.AddKingdomContribution(-cost);
        feedbackMessage = "LastAutumn_KingdomRadioExchangeDispatched".Translate(amount, supply.label);
        Messages.Message(feedbackMessage, new TargetInfo(landingCell, map), MessageTypeDefOf.PositiveEvent);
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

    internal static bool CheckCanContactKingdom()
    {
        if (!LastAutumnCampaign.KingdomIsHostile)
            return true;

        Messages.Message("LastAutumn_RequiresNonHostileKingdom".Translate(),
            MessageTypeDefOf.RejectInput, historical: false);
        return false;
    }
}
