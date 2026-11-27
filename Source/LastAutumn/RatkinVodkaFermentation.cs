using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public class CompProperties_FermentingBarrelContent : CompProperties
{
    public CompProperties_FermentingBarrelContent()
    {
        compClass = typeof(CompFermentingBarrelContent);
    }
}

public class CompFermentingBarrelContent : ThingComp
{
    public bool isRatkinVodka;

    public void Reset()
    {
        isRatkinVodka = false;
    }

    public override void PostExposeData()
    {
        base.PostExposeData();
        Scribe_Values.Look(ref isRatkinVodka, "isRatkinVodka", false);
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
public static class RatkinVodkaFermentationPatches
{
    private static readonly AccessTools.FieldRef<Building_FermentingBarrel, int> WortCountField =
        AccessTools.FieldRefAccess<Building_FermentingBarrel, int>("wortCount");

    private static readonly MethodInfo ResetMethod =
        AccessTools.Method(typeof(Building_FermentingBarrel), "Reset");

    static RatkinVodkaFermentationPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RatkinVodkaFermentationPatches)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Building_FermentingBarrel), nameof(Building_FermentingBarrel.AddWort), new[] { typeof(Thing) })]
    private static bool AddWort_Prefix(Building_FermentingBarrel __instance, Thing wort)
    {
        if (wort == null)
        {
            return true;
        }

        CompFermentingBarrelContent comp = __instance.GetComp<CompFermentingBarrelContent>();
        if (comp == null)
        {
            return true;
        }

        bool isVodkaWort = wort.def == LastAutumnDefs.LastAutumn_RatkinVodkaWort;
        int currentCount = WortCountField(__instance);
        if (currentCount <= 0)
        {
            comp.isRatkinVodka = isVodkaWort;
        }
        else if (comp.isRatkinVodka != isVodkaWort)
        {
            return false;
        }

        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Building_FermentingBarrel), "ProgressPerTickAtCurrentTemp", MethodType.Getter)]
    private static void ProgressPerTickAtCurrentTemp_Postfix(Building_FermentingBarrel __instance, ref float __result)
    {
        CompFermentingBarrelContent comp = __instance.GetComp<CompFermentingBarrelContent>();
        if (comp != null && comp.isRatkinVodka)
        {
            // 3 game days (180,000 ticks) vs vanilla 6 game days (360,000 ticks).
            __result *= 2f;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Building_FermentingBarrel), nameof(Building_FermentingBarrel.TakeOutBeer))]
    private static bool TakeOutBeer_Prefix(Building_FermentingBarrel __instance, ref Thing __result)
    {
        CompFermentingBarrelContent comp = __instance.GetComp<CompFermentingBarrelContent>();
        if (comp == null || !comp.isRatkinVodka || !__instance.Fermented)
        {
            return true;
        }

        int currentCount = WortCountField(__instance);
        Thing vodka = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_RatkinVodka);
        vodka.stackCount = currentCount;
        ResetMethod.Invoke(__instance, null);
        comp.Reset();
        __result = vodka;
        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Building_FermentingBarrel), "Reset")]
    private static void Reset_Postfix(Building_FermentingBarrel __instance)
    {
        __instance.GetComp<CompFermentingBarrelContent>()?.Reset();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Building_FermentingBarrel), nameof(Building_FermentingBarrel.GetInspectString))]
    private static void GetInspectString_Postfix(Building_FermentingBarrel __instance, ref string __result)
    {
        CompFermentingBarrelContent comp = __instance.GetComp<CompFermentingBarrelContent>();
        if (comp == null || !comp.isRatkinVodka)
        {
            return;
        }

        int currentCount = WortCountField(__instance);
        if (currentCount <= 0)
        {
            return;
        }

        if (__instance.Fermented)
        {
            string oldLine = "ContainsBeer".Translate(currentCount, Building_FermentingBarrel.MaxCapacity);
            string newLine = "LastAutumn_ContainsRatkinVodka".Translate(currentCount, Building_FermentingBarrel.MaxCapacity);
            __result = __result.Replace(oldLine, newLine);
        }
        else
        {
            string oldLine = "ContainsWort".Translate(currentCount, Building_FermentingBarrel.MaxCapacity);
            string newLine = "LastAutumn_ContainsRatkinVodkaWort".Translate(currentCount, Building_FermentingBarrel.MaxCapacity);
            __result = __result.Replace(oldLine, newLine);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorkGiver_FillFermentingBarrel), "FindWort")]
    private static bool FindWort_Prefix(Pawn pawn, Building_FermentingBarrel barrel, ref Thing __result)
    {
        CompFermentingBarrelContent comp = barrel.GetComp<CompFermentingBarrelContent>();
        if (comp == null)
        {
            return true;
        }

        Predicate<Thing> validator = x => !x.IsForbidden(pawn) && pawn.CanReserve(x);
        int currentCount = WortCountField(barrel);

        if (currentCount > 0)
        {
            if (!comp.isRatkinVodka)
            {
                return true;
            }

            __result = GenClosest.ClosestThingReachable(
                pawn.Position,
                pawn.Map,
                ThingRequest.ForDef(LastAutumnDefs.LastAutumn_RatkinVodkaWort),
                PathEndMode.ClosestTouch,
                TraverseParms.For(pawn),
                9999f,
                validator);
            return false;
        }

        Thing vanillaWort = GenClosest.ClosestThingReachable(
            pawn.Position,
            pawn.Map,
            ThingRequest.ForDef(ThingDefOf.Wort),
            PathEndMode.ClosestTouch,
            TraverseParms.For(pawn),
            9999f,
            validator);

        Thing vodkaWort = GenClosest.ClosestThingReachable(
            pawn.Position,
            pawn.Map,
            ThingRequest.ForDef(LastAutumnDefs.LastAutumn_RatkinVodkaWort),
            PathEndMode.ClosestTouch,
            TraverseParms.For(pawn),
            9999f,
            validator);

        if (vanillaWort == null)
        {
            __result = vodkaWort;
        }
        else if (vodkaWort == null)
        {
            __result = vanillaWort;
        }
        else
        {
            __result = pawn.Position.DistanceToSquared(vodkaWort.Position) < pawn.Position.DistanceToSquared(vanillaWort.Position)
                ? vodkaWort
                : vanillaWort;
        }

        return false;
    }
}
