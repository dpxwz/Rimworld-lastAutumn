using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace LastAutumn;

public sealed class RefugeeWorkRestriction : DefModExtension
{
    public List<WorkTypeDef> allowedWorkTypes;
}

public sealed class Hediff_RefugeeStatus : Hediff
{
    internal bool Disables(WorkTypeDef workType) =>
        !def.GetModExtension<RefugeeWorkRestriction>().allowedWorkTypes.Contains(workType);

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        pawn.Notify_DisabledWorkTypesChanged();
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        pawn.Notify_DisabledWorkTypesChanged();
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class RefugeeWorkPatches
{
    static RefugeeWorkPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RefugeeWorkPatches)).Patch();
    }

    // Apply the status once per vanilla cache rebuild, including the permanent-only cache.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetDisabledWorkTypes))]
    private static void BeforeGetDisabledWorkTypes(bool permanentOnly, List<WorkTypeDef> ___cachedDisabledWorkTypes,
        List<WorkTypeDef> ___cachedDisabledWorkTypesPermanent, out bool __state)
    {
        __state = Scribe.mode != LoadSaveMode.Inactive ||
            (permanentOnly ? ___cachedDisabledWorkTypesPermanent : ___cachedDisabledWorkTypes) == null;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetDisabledWorkTypes))]
    private static void AfterGetDisabledWorkTypes(Pawn __instance, bool __state, List<WorkTypeDef> __result)
    {
        if (!__state || __instance.health?.hediffSet == null)
            return;

        foreach (var hediff in __instance.health.hediffSet.hediffs)
        {
            if (hediff is Hediff_RefugeeStatus status)
                foreach (var work in DefDatabase<WorkTypeDef>.AllDefsListForReading)
                    if (status.Disables(work) && !__result.Contains(work))
                        __result.Add(work);
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetReasonsForDisabledWorkType))]
    private static void AddStatusReason(Pawn __instance, WorkTypeDef workType, List<string> __result)
    {
        if (__instance.health?.hediffSet == null)
            return;

        foreach (var hediff in __instance.health.hediffSet.hediffs)
            if (hediff is Hediff_RefugeeStatus status && status.Disables(workType) && !__result.Contains(status.LabelCap))
                __result.Add(status.LabelCap);
    }
}
