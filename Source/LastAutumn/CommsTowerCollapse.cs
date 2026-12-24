using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class IncidentWorker_CommsTowerCollapse : IncidentWorker_MakeGameCondition, IDebugForceExecutableIncident
{
    protected override bool CanFireNowSub(IncidentParms parms)
    {
        var campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        return campaign.HasRandomIncident(def) && parms.target is Map map && map.IsPlayerHome &&
               !GameCondition.MapExcludedByFilter(def.gameCondition, map) && base.CanFireNowSub(parms);
    }

    protected override bool TryExecuteWorker(IncidentParms parms)
    {
        if (!CanFireNowSub(parms))
            return false;

        return ExecuteCollapse((Map)parms.target, parms, replaceExisting: false);
    }

    public bool ForceExecuteForDebug(IncidentParms parms)
    {
        if (parms?.target is not Map map)
            return false;

        return ExecuteCollapse(map, parms, replaceExisting: true);
    }

    private bool ExecuteCollapse(Map map, IncidentParms parms, bool replaceExisting)
    {
        if (replaceExisting)
        {
            GameCondition existing = map.gameConditionManager.GetActiveCondition(def.gameCondition);
            if (existing != null)
            {
                existing.suppressEndMessage = true;
                existing.End();
            }
        }

        GameCondition condition = GameConditionMaker.MakeConditionPermanent(def.gameCondition);
        map.gameConditionManager.RegisterCondition(condition);
        SendStandardLetter(def.letterLabel, condition.LetterText, def.letterDef, parms, LookTargets.Invalid);
        return true;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class CommsTowerCollapsePatches
{
    static CommsTowerCollapsePatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(CommsTowerCollapsePatches)).Patch();
    }

    private static bool HasCollapse(Map map) =>
        map != null && map.gameConditionManager.ConditionIsActive(LastAutumnDefs.LastAutumn_CommsTowerCollapse);

    private static bool CommsBlocked(Map map) =>
        HasCollapse(map) && !map.listerBuildings.ColonistsHaveBuildingWithPowerOn(LastAutumnDefs.LastAutumn_HighPowerCommsTower);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Building_CommsConsole), nameof(Building_CommsConsole.CanUseCommsNow), MethodType.Getter)]
    private static void CanUseComms(Building_CommsConsole __instance, ref bool __result)
    {
        __result = __result && !CommsBlocked(__instance.Map);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Building_CommsConsole), "GetFailureReason")]
    private static bool CommsFailureReason(Building_CommsConsole __instance, ref FloatMenuOption __result)
    {
        if (!CommsBlocked(__instance.Map))
            return true;

        __result = new FloatMenuOption("LastAutumn_CannotUseCommsTowerCollapse".Translate(), null);
        return false;
    }

    // Check the target before the storyteller consults its per-tick, per-incident cache.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(IncidentWorker), nameof(IncidentWorker.CanFireNow))]
    private static bool CanFireIncident(IncidentWorker __instance, IncidentParms parms, ref bool __result)
    {
        // A powered replacement restores service without allowing another collapse.
        if (__instance is IncidentWorker_CommsTowerCollapse && HasCollapse(parms.target as Map))
        {
            __result = false;
            return false;
        }

        return __instance is not IncidentWorker_OrbitalTraderArrival || ProceedIfCommsIntact(parms, ref __result);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(IncidentWorker_OrbitalTraderArrival), "TryExecuteWorker")]
    private static bool ExecuteOrbitalTrader(IncidentParms parms, ref bool __result) =>
        ProceedIfCommsIntact(parms, ref __result);

    private static bool ProceedIfCommsIntact(IncidentParms parms, ref bool result)
    {
        if (!CommsBlocked(parms.target as Map))
            return true;

        result = false;
        return false;
    }
}
