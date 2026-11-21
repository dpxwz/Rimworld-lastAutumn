using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class EnergyTowerDeliveries
{
    static EnergyTowerDeliveries()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(EnergyTowerDeliveries)).Patch();
    }

    // The vanilla scanner otherwise requires the entire outstanding bill to be on the map.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(GenConstruct), nameof(GenConstruct.CanGetResources_NewTemp))]
    private static bool CheckAvailableMaterial(Thing thing, Pawn pawn, ref bool __result)
    {
        if (thing is not IConstructible site || !EnergyTowerConstruction.UsesPartialDeliveries(thing.def.entityDefToBuild))
            return true;

        __result = false;
        if (!thing.Spawned || thing.Map != pawn.Map)
            return false;
        foreach (ThingDefCountClass cost in site.TotalMaterialCost())
        {
            if (Remaining(site, cost.thingDef, pawn) > 0 &&
                (pawn.carryTracker.CarriedThing?.def == cost.thingDef ||
                 pawn.Map.listerThings.ThingsOfDef(cost.thingDef).Count > 0))
            {
                __result = true;
                break;
            }
        }
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorkGiver_ConstructDeliverResources), "ResourceDeliverJobFor")]
    private static bool GivePartialDelivery(Pawn pawn, IConstructible c, bool forced, ref Job __result)
    {
        if (c is not Thing site || !EnergyTowerConstruction.UsesPartialDeliveries(site.def.entityDefToBuild))
            return true;

        __result = null;
        foreach (ThingDefCountClass cost in c.TotalMaterialCost())
        {
            int needed = Remaining(c, cost.thingDef, pawn);
            if (needed <= 0)
                continue;
            Thing stack = pawn.carryTracker.CarriedThing;
            if (stack?.def != cost.thingDef || KeyBindingDefOf.QueueOrder.IsDownEvent)
            {
                if (pawn.Map.listerThings.ThingsOfDef(cost.thingDef).Count == 0)
                    continue;
                stack = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(cost.thingDef),
                    PathEndMode.ClosestTouch, TraverseParms.For(pawn, forced ? Danger.Deadly : pawn.NormalMaxDanger()),
                    9999f, item => !item.IsForbidden(pawn) &&
                        HaulAIUtility.PawnCanAutomaticallyHaulFast_NewTemp(pawn, item, forced, checkReachability: false));
            }
            if (stack == null)
                continue;
            int count = System.Math.Min(needed, System.Math.Min(stack.stackCount,
                pawn.carryTracker.MaxStackSpaceEver(cost.thingDef)));
            if (count <= 0)
                continue;
            __result = JobMaker.MakeJob(JobDefOf.HaulToContainer, stack, site, site);
            __result.count = count;
            __result.haulMode = HaulMode.ToContainer;
            break;
        }
        return false;
    }

    private static int Remaining(IConstructible site, ThingDef material, Pawn pawn) =>
        site is IHaulEnroute destination ? destination.GetSpaceRemainingWithEnroute(material, pawn) :
        site.ThingCountNeeded(material);
}
