using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class StandardQuestRewardPatches
{
    [ThreadStatic]
    private static bool generatingStandardRewards;

    static StandardQuestRewardPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(StandardQuestRewardPatches)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ThingSetMaker), nameof(ThingSetMaker.Generate), typeof(ThingSetMakerParams))]
    private static void EnterRewardPool(ThingSetMaker __instance, out bool __state)
    {
        __state = generatingStandardRewards;
        generatingStandardRewards |= __instance == ThingSetMakerDefOf.Reward_ItemsStandard?.root;
    }

    [HarmonyFinalizer]
    [HarmonyPatch(typeof(ThingSetMaker), nameof(ThingSetMaker.Generate), typeof(ThingSetMakerParams))]
    private static void ExitRewardPool(bool __state)
    {
        generatingStandardRewards = __state;
    }

    // The vanilla techprint maker does not apply the standard reward item validator.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(TechprintUtility), nameof(TechprintUtility.GetResearchProjectsNeedingTechprintsNow))]
    private static void FilterRewardTechprints(ref IEnumerable<ResearchProjectDef> __result)
    {
        if (generatingStandardRewards && LastAutumnDefs.ResolvePrefabricatedMaterialResearch() is ResearchProjectDef project)
            __result = ExcludeProject(__result, project);
    }

    private static IEnumerable<ResearchProjectDef> ExcludeProject(IEnumerable<ResearchProjectDef> projects,
        ResearchProjectDef excludedProject)
    {
        foreach (ResearchProjectDef project in projects)
        {
            if (project != excludedProject)
                yield return project;
        }
    }
}
