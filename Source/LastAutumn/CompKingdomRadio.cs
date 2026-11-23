using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompKingdomRadio : ThingComp
{
    private const int SilverUnitsPerPoint = 100;
    private const int MealSurvivalPackUnitsPerPoint = 3;
    private const int HardtackUnitsPerPoint = 40;

    private static readonly int[] ContributionTiers = { 1, 5, 10, 50 };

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

    private void OpenComms()
    {
        if (!parent.Spawned || !CheckCanContactKingdom())
            return;

        Find.WindowStack.Add(new Dialog_NodeTree(CreateCommsNode(parent.Map), radioMode: true,
            title: "LastAutumn_KingdomRadioTitle".Translate())
        {
            closeOnCancel = true
        });
    }

    private DiaNode CreateCommsNode(Map map)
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

        var node = new DiaNode("LastAutumn_KingdomRadioStatus".Translate(
            temperatureOffset.ToStringTemperatureOffset("F0"), skyLightLoss.ToStringPercent("F1"), goodwill,
            campaign.KingdomContribution, concealmentText));
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioExchangeSupplies".Translate())
        {
            linkLateBind = () => CreateExchangeNode(map, campaign)
        });
        var request = new DiaOption("LastAutumn_KingdomRadioAcceptQuest".Translate())
        {
            action = () =>
            {
                if (CheckCanContactKingdom())
                    campaign.RequestKingdomQuest(map, parent.def.modContentPack);
            },
            resolveTree = true
        };
        if (campaign.KingdomQuestCooldownRemaining > 0)
            request.Disable("LastAutumn_KingdomRadioCooldown".Translate(campaign.KingdomQuestCooldownRemaining.ToStringTicksToPeriod()));
        node.options.Add(request);
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioSubmitSupplies".Translate())
        {
            linkLateBind = () => CreateSupplyNode(map)
        });
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioRecruitTalent".Translate())
        {
            action = () =>
            {
                if (CheckCanContactKingdom())
                    Find.WindowStack.Add(new Dialog_KingdomRecruitment(map, OpenComms));
            },
            resolveTree = true
        });
        QuestPart_WinterTax activeAudit = WinterTax.FindAuditorAwaitingExplanation();
        if (activeAudit != null)
        {
            node.options.Add(new DiaOption("LastAutumn_KingdomRadioExplainAuditorDeath".Translate())
            {
                linkLateBind = () => CreateExplainAuditorDeathNode(map, activeAudit)
            });
        }
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioEnd".Translate()) { resolveTree = true });
        return node;
    }

    private DiaNode CreateExplainAuditorDeathNode(Map map, QuestPart_WinterTax audit)
    {
        if (!audit.ShouldShowRadioExplanationOption)
            return CreateCommsNode(map);

        var node = new DiaNode("LastAutumn_WinterTaxRadioExplainPrompt".Translate(
            WinterTax.AuditorName(audit.Auditor), audit.ResponseTicksRemaining.ToStringTicksToPeriod()));
        node.options.Add(new DiaOption("LastAutumn_WinterTaxRadioRefuseExplain".Translate())
        {
            action = () =>
            {
                if (CheckCanContactKingdom())
                    audit.RefuseToExplainDeath(map);
            },
            resolveTree = true
        });
        node.options.Add(new DiaOption("LastAutumn_WinterTaxRadioFakeDeath".Translate())
        {
            linkLateBind = () => CreateFakeAuditorDeathNode(map, audit)
        });
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioBack".Translate())
        {
            linkLateBind = () => CreateCommsNode(map)
        });
        return node;
    }

    private DiaNode CreateFakeAuditorDeathNode(Map map, QuestPart_WinterTax audit)
    {
        if (!audit.ShouldShowRadioExplanationOption)
            return CreateCommsNode(map);

        var node = new DiaNode("LastAutumn_WinterTaxRadioFakePrompt".Translate(
            WinterTax.AuditorName(audit.Auditor), audit.ResponseTicksRemaining.ToStringTicksToPeriod()));
        node.options.Add(new DiaOption("LastAutumn_WinterTaxRadioClaimRoofCollapse".Translate())
        {
            action = () =>
            {
                if (CheckCanContactKingdom())
                    audit.FabricateDeathCause(map, ClaimedDeathCause.RoofCollapse);
            },
            resolveTree = true
        });
        node.options.Add(new DiaOption("LastAutumn_WinterTaxRadioClaimHypothermia".Translate())
        {
            action = () =>
            {
                if (CheckCanContactKingdom())
                    audit.FabricateDeathCause(map, ClaimedDeathCause.Hypothermia);
            },
            resolveTree = true
        });
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioBack".Translate())
        {
            linkLateBind = () => CreateExplainAuditorDeathNode(map, audit)
        });
        return node;
    }

    private DiaNode CreateExchangeNode(Map map, LastAutumnCampaign campaign)
    {
        var node = new DiaNode("LastAutumn_KingdomRadioExchangeBalance".Translate(campaign.KingdomContribution));
        AddOffer(LastAutumnDefs.LastAutumn_PrefabricatedMaterial, amount: 100, cost: 10);
        AddOffer(LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef(), amount: 1, cost: 200);
        AddOffer(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler, amount: 1, cost: 100);
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioBack".Translate())
        {
            linkLateBind = () => CreateCommsNode(map)
        });
        return node;

        void AddOffer(ThingDef supply, int amount, int cost)
        {
            if (supply == null)
                return;

            var option = new DiaOption("LastAutumn_KingdomRadioExchangeOffer".Translate(cost, amount, supply.label))
            {
                action = () => ExchangeSupplies(map, campaign, supply, amount, cost),
                linkLateBind = () => CreateExchangeNode(map, campaign)
            };
            if (campaign.KingdomContribution < cost)
                option.Disable("LastAutumn_KingdomRadioInsufficientContribution".Translate());
            node.options.Add(option);
        }
    }

    private static void ExchangeSupplies(Map map, LastAutumnCampaign campaign, ThingDef supply, int amount, int cost)
    {
        if (!CheckCanContactKingdom())
            return;

        if (campaign.KingdomContribution < cost)
        {
            Messages.Message("LastAutumn_KingdomRadioInsufficientContribution".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        IntVec3 landingCell = DropCellFinder.TradeDropSpot(map);
        if (!DropCellFinder.IsGoodDropSpot(landingCell, map, allowFogged: false, canRoofPunch: false))
        {
            Messages.Message("LastAutumn_KingdomRadioNoDropSpot".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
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
        Messages.Message("LastAutumn_KingdomRadioExchangeDispatched".Translate(amount, supply.label),
            new TargetInfo(landingCell, map), MessageTypeDefOf.PositiveEvent);
    }

    private DiaNode CreateSupplyNode(Map map)
    {
        var node = new DiaNode("LastAutumn_KingdomRadioChooseSupply".Translate());
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioSubmitSilver".Translate())
        {
            linkLateBind = () => CreateAmountNode(map, ThingDefOf.Silver, SilverUnitsPerPoint)
        });
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioSubmitMeals".Translate())
        {
            linkLateBind = () => CreateAmountNode(map, ThingDefOf.MealSurvivalPack, MealSurvivalPackUnitsPerPoint)
        });
        if (LastAutumnDefs.RK_Food_Hardtack != null)
        {
            node.options.Add(new DiaOption("LastAutumn_KingdomRadioSubmitHardtack".Translate())
            {
                linkLateBind = () => CreateAmountNode(map, LastAutumnDefs.RK_Food_Hardtack, HardtackUnitsPerPoint)
            });
        }
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioBack".Translate())
        {
            linkLateBind = () => CreateCommsNode(map)
        });
        return node;
    }

    private DiaNode CreateAmountNode(Map map, ThingDef supply, int unitsPerPoint)
    {
        OrbitalQuestDelivery.FindCargo(map, supply, int.MaxValue, out int available);
        var node = new DiaNode("LastAutumn_KingdomRadioChooseAmount".Translate(supply.label, available));
        foreach (int points in ContributionTiers)
        {
            int amount = points * unitsPerPoint;
            var option = new DiaOption("LastAutumn_KingdomRadioSupplyOffer".Translate(amount, points))
            {
                action = () => SubmitSupplies(map, supply, amount, points),
                linkLateBind = () => CreateAmountNode(map, supply, unitsPerPoint)
            };
            if (available < amount)
                option.Disable("LastAutumn_KingdomRadioInsufficientSupply".Translate());
            node.options.Add(option);
        }
        node.options.Add(new DiaOption("LastAutumn_KingdomRadioBack".Translate())
        {
            linkLateBind = () => CreateSupplyNode(map)
        });
        return node;
    }

    private static void SubmitSupplies(Map map, ThingDef supply, int amount, int points)
    {
        if (!CheckCanContactKingdom())
            return;

        var cargo = OrbitalQuestDelivery.FindCargo(map, supply, amount, out int available);
        if (available < amount)
        {
            Messages.Message("LastAutumn_KingdomRadioInsufficientSupply".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        OrbitalQuestDelivery.TransferCargo(cargo, amount);
        Current.Game.GetComponent<LastAutumnCampaign>().AddKingdomContribution(points);
        Messages.Message("LastAutumn_KingdomRadioSupplyReceived".Translate(supply.label, amount, points),
            MessageTypeDefOf.PositiveEvent, historical: false);
    }

    private static bool CheckCanContactKingdom()
    {
        if (!LastAutumnCampaign.KingdomIsHostile)
            return true;

        Messages.Message("LastAutumn_RequiresNonHostileKingdom".Translate(),
            MessageTypeDefOf.RejectInput, historical: false);
        return false;
    }
}
