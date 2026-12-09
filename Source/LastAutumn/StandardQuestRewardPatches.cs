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

    [ThreadStatic]
    private static float? minGeneratedRewardValueOverride;

    internal static float? SetMinGeneratedRewardValueOverride(float? minValue)
    {
        float? previous = minGeneratedRewardValueOverride;
        minGeneratedRewardValueOverride = minValue;
        return previous;
    }

    internal static void RestoreMinGeneratedRewardValueOverride(float? previous)
    {
        minGeneratedRewardValueOverride = previous;
    }

    static StandardQuestRewardPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(StandardQuestRewardPatches)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RewardsGenerator), nameof(RewardsGenerator.Generate),
        new[] { typeof(RewardsGeneratorParams), typeof(float) },
        new[] { ArgumentType.Normal, ArgumentType.Out })]
    private static void ApplyMinGeneratedRewardValueOverride(ref RewardsGeneratorParams parms)
    {
        if (minGeneratedRewardValueOverride.HasValue)
            parms.minGeneratedRewardValue = Math.Min(parms.minGeneratedRewardValue, minGeneratedRewardValueOverride.Value);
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
        ResearchProjectDef prefabProject = generatingStandardRewards
            ? LastAutumnDefs.ResolvePrefabricatedMaterialResearch()
            : null;
        ResearchProjectDef experimentalUniformsProject =
            LastAutumnDefs.ResolveGuerrillaExperimentalUniformsResearch();

        if (prefabProject != null || experimentalUniformsProject != null)
            __result = ExcludeProjects(__result, prefabProject, experimentalUniformsProject);
    }

    private static IEnumerable<ResearchProjectDef> ExcludeProjects(
        IEnumerable<ResearchProjectDef> projects,
        ResearchProjectDef excludedProjectA,
        ResearchProjectDef excludedProjectB)
    {
        foreach (ResearchProjectDef project in projects)
        {
            if (project != excludedProjectA && project != excludedProjectB)
                yield return project;
        }
    }
}
