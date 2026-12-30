using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class TowerFuel
{
    // Index 0 preserves coal as the default; the selection is saved per tower.
    private static readonly int[,] Orders = { {0,1,2}, {0,2,1}, {1,0,2}, {1,2,0}, {2,0,1}, {2,1,0} };
    private static ThingDef Fuel(int order, int index) => Orders[order, index] switch
    {
        1 => ThingDefOf.WoodLog,
        2 => ThingDefOf.Chemfuel,
        _ => LastAutumnDefs.LastAutumn_Coal
    };

    static TowerFuel() => new Harmony("alan.lastautumn").CreateClassProcessor(typeof(TowerFuel)).Patch();

    internal static string OrderLabel(int order) =>
        $"{Fuel(order, 0).LabelCap} > {Fuel(order, 1).LabelCap} > {Fuel(order, 2).LabelCap}";

    // Keep the vanilla reservation, hauling, target level and automatic refuelling settings.
    [HarmonyPrefix, HarmonyPatch(typeof(RefuelWorkGiverUtility), "FindBestFuel")]
    private static bool ChooseFuel(Pawn pawn, Thing refuelable, ref Thing __result)
    {
        if (refuelable is not Building_EnergyTower { Boiler: "Mixed" } tower)
            return true;

        for (int i = 0; i < 3; i++)
        {
            __result = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map,
                ThingRequest.ForDef(Fuel(tower.FuelOrder, i)), PathEndMode.ClosestTouch,
                TraverseParms.For(pawn), 9999f, item => !item.IsForbidden(pawn) && pawn.CanReserve(item));
            if (__result != null)
                break;
        }
        return false;
    }

    // Do not mutate the shared ThingFilter or multiplier. Recheck at delivery in
    // case the player removed the firebox while the pawn was carrying a stack.
    [HarmonyPrefix, HarmonyPatch(typeof(CompRefuelable), nameof(CompRefuelable.Refuel), typeof(List<Thing>))]
    private static bool Deliver(CompRefuelable __instance, List<Thing> fuelThings)
    {
        if (__instance is not CompTowerCoal coal || coal.parent is not Building_EnergyTower tower)
            return true;
        foreach (Thing stack in fuelThings)
        {
            if (stack == null || stack.Destroyed || coal.Fuel >= coal.TargetFuelLevel)
                continue;
            float units = stack.def == LastAutumnDefs.LastAutumn_Coal ? 1f :
                tower.Boiler != "Mixed" ? 0f :
                stack.def == ThingDefOf.WoodLog ? .5f : stack.def == ThingDefOf.Chemfuel ? .8f : 0f;
            if (units <= 0)
                continue;
            int count = Mathf.Min(stack.stackCount, Mathf.CeilToInt((coal.TargetFuelLevel - coal.Fuel) / units));
            coal.Refuel(count * units);
            stack.SplitOff(count).Destroy();
        }
        return false;
    }
}
