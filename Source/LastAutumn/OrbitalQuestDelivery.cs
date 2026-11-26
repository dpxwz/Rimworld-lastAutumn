using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal interface IOrbitalQuestDelivery
{
    string SubmitButtonLabel { get; }
    void Submit(Map map);
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(MainTabWindow_Quests), "DoDescription")]
internal static class OrbitalQuestDelivery
{
    static OrbitalQuestDelivery()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(OrbitalQuestDelivery)).Patch();
    }

    internal static List<Thing> FindCargo(Map map, ThingDef cargoDef, int required, out int available) =>
        FindCargo(TradeUtility.AllLaunchableThingsForTrade(map), stack => stack.def == cargoDef, required, out available);

    internal static List<Thing> FindCargo(Map map, ThingDef cargoDef, int required, out int available, Predicate<Thing> extraFilter) =>
        FindCargo(ThingsInPoweredBeaconRange(map),
            stack => stack.def == cargoDef && (extraFilter == null || extraFilter(stack)), required, out available);

    internal static List<Thing> FindCargo(Map map, ThingCategoryDef category, int required, out int available) =>
        FindCargo(ThingsInPoweredBeaconRange(map), stack => stack.def.category == ThingCategory.Item &&
            category.ContainedInThisOrDescendant(stack.def), required, out available);

    private static IEnumerable<Thing> ThingsInPoweredBeaconRange(Map map)
    {
        // Quest cargo can include goods that orbital traders won't buy, such as vanilla stone blocks.
        var visitedCells = new HashSet<IntVec3>();
        foreach (Building_OrbitalTradeBeacon beacon in Building_OrbitalTradeBeacon.AllPowered(map))
        {
            foreach (IntVec3 cell in beacon.TradeableCells)
            {
                if (!visitedCells.Add(cell))
                    continue;

                foreach (Thing thing in cell.GetThingList(map))
                    yield return thing;
            }
        }
    }

    private static List<Thing> FindCargo(IEnumerable<Thing> stacks, Predicate<Thing> matches, int required, out int available)
    {
        var cargo = new List<Thing>();
        available = 0;
        foreach (Thing stack in stacks)
        {
            if (!matches(stack))
                continue;

            cargo.Add(stack);
            available += stack.stackCount;
            if (available >= required)
                break;
        }
        return cargo;
    }

    internal static void TransferCargo(List<Thing> cargo, int required)
    {
        int remaining = required;
        foreach (Thing stack in cargo)
        {
            int used = Math.Min(remaining, stack.stackCount);
            stack.SplitOff(used).Destroy();
            remaining -= used;
        }
    }

    private static void Postfix(Quest ___selected, Rect innerRect, ref float curY)
    {
        if (___selected.State != QuestState.Ongoing)
            return;

        var button = new Rect(innerRect.x, curY, 260f, 36f);
        if (___selected.TryGetFirstPartOfType(out QuestPart_MineralProspecting prospecting))
        {
            if (Widgets.ButtonText(button, "LastAutumn_MineralProspectingSubmit".Translate(QuestPart_MineralProspecting.CoalRequired)))
                prospecting.SubmitSamples(Find.CurrentMap);
        }
        else if (___selected.TryGetFirstPartOfType(out QuestPart_CoverProject coverProject))
        {
            if (Widgets.ButtonText(button, "LastAutumn_CoverProjectSubmit".Translate(QuestPart_CoverProject.RiceRequired)))
                coverProject.SubmitRice(Find.CurrentMap);
        }
        else if (___selected.TryGetFirstPartOfType(out QuestPart_LocalStoneQualification stoneQualification))
        {
            if (Widgets.ButtonText(button, "LastAutumn_LocalStoneQualificationSubmit".Translate(QuestPart_LocalStoneQualification.BlocksRequired)))
                stoneQualification.SubmitBlocks(Find.CurrentMap);
        }
        else if (___selected.TryGetFirstPartOfType(out QuestPart_WinterTax winterTax) &&
                 winterTax.Stage == WinterTaxStage.AwaitingDeclaration)
        {
            if (Widgets.ButtonText(button, "LastAutumn_WinterTaxOpenDialogButton".Translate()))
                winterTax.OpenDeclarationDialog();
        }
        else if (___selected.TryGetFirstPartOfType(out QuestPart_WinterTaxCoalDelivery winterTaxCoal))
        {
            if (Widgets.ButtonText(button, "LastAutumn_WinterTaxCoalSubmit".Translate(winterTaxCoal.CoalRequired)))
                winterTaxCoal.SubmitCoal(Find.CurrentMap);
        }
        else if (___selected.TryGetFirstPartOfType(out QuestPart_SupplyRecovery recovery) && recovery.HasManifest)
        {
            string manifest = recovery.ManifestText;
            float manifestHeight = Text.CalcHeight(manifest, innerRect.width);
            Widgets.Label(new Rect(innerRect.x, curY, innerRect.width, manifestHeight), manifest);
            curY += manifestHeight + 10f;
            button.y = curY;
            if (Widgets.ButtonText(button, "LastAutumn_SupplyRecoverySubmit".Translate()))
                recovery.SubmitCargo(Find.CurrentMap);
        }
        else if (FindGenericDeliveryPart(___selected) is IOrbitalQuestDelivery genericDelivery)
        {
            if (Widgets.ButtonText(button, genericDelivery.SubmitButtonLabel))
                genericDelivery.Submit(Find.CurrentMap);
        }
        else
        {
            return;
        }
        curY += button.height + 10f;
    }

    private static IOrbitalQuestDelivery FindGenericDeliveryPart(Quest quest)
    {
        List<QuestPart> parts = quest.PartsListForReading;
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i] is IOrbitalQuestDelivery delivery)
                return delivery;
        }
        return null;
    }
}
