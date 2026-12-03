using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class RebelQuest : DefModExtension
{
    public bool requiresNonHostileRebels = true;

    internal static bool BlockedByHostility(QuestScriptDef def) =>
        def?.GetModExtension<RebelQuest>()?.requiresNonHostileRebels == true &&
        LastAutumnCampaign.RebelsAreHostile;
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class RebelQuestPatches
{
    static RebelQuestPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(RebelQuestPatches)).Patch();
    }

    // Check relationship changes outside CanRun's per-tick cache.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(QuestScriptDef), nameof(QuestScriptDef.CanRun), typeof(Slate), typeof(IIncidentTarget))]
    private static bool CanRun(QuestScriptDef __instance, ref bool __result)
    {
        if (!RebelQuest.BlockedByHostility(__instance))
            return true;

        __result = false;
        return false;
    }
}
