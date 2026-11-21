using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class KingdomQuest : DefModExtension
{
    public bool requiresNonHostileKingdom = false;

    internal static bool BlockedByHostility(QuestScriptDef def) =>
        def?.GetModExtension<KingdomQuest>()?.requiresNonHostileKingdom == true && LastAutumnCampaign.KingdomIsHostile;
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class KingdomQuestPatches
{
    static KingdomQuestPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(KingdomQuestPatches)).Patch();
    }

    // Check the relationship outside CanRun's per-tick cache so changes apply even while paused.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(QuestScriptDef), nameof(QuestScriptDef.CanRun), typeof(Slate), typeof(IIncidentTarget))]
    private static bool CanRun(QuestScriptDef __instance, ref bool __result)
    {
        if (!KingdomQuest.BlockedByHostility(__instance))
            return true;

        __result = false;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(QuestUtility), nameof(QuestUtility.CanAcceptQuest))]
    private static bool CanAccept(Quest quest, ref AcceptanceReport __result)
    {
        if (!KingdomQuest.BlockedByHostility(quest.root) || quest.State != QuestState.NotYetAccepted ||
            Current.Game?.GetComponent<LastAutumnCampaign>()?.IsDebugTriggeredQuest(quest) == true)
            return true;

        __result = "LastAutumn_RequiresNonHostileKingdom".Translate();
        return false;
    }
}
