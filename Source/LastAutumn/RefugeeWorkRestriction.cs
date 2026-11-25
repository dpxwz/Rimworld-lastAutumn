using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace LastAutumn;

public sealed class RefugeeWorkRestriction : DefModExtension
{
    public List<WorkTypeDef> allowedWorkTypes;
    public WorkTags allowedWorkTags;
    public WorkTags disallowedWorkTags;

    internal bool Allows(WorkTypeDef workType)
    {
        if (workType == null)
            return true;

        // Work types without work tags (e.g. Patient, PatientBedRest) are never disabled by WorkTags restrictions.
        if (workType.workTags == WorkTags.None)
            return true;

        if (allowedWorkTypes != null && allowedWorkTypes.Contains(workType))
            return true;

        if (allowedWorkTags == WorkTags.None)
            return false;

        if ((workType.workTags & disallowedWorkTags) != WorkTags.None)
            return false;

        return (workType.workTags & allowedWorkTags) != WorkTags.None;
    }
}

public sealed class Hediff_RefugeeStatus : Hediff
{
    internal bool Disables(WorkTypeDef workType)
    {
        var restriction = def.GetModExtension<RefugeeWorkRestriction>();
        return restriction != null && !restriction.Allows(workType);
    }

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        pawn?.Notify_DisabledWorkTypesChanged();
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        pawn?.Notify_DisabledWorkTypesChanged();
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
