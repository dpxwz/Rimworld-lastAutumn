using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class RebelQuest : DefModExtension
{
    public bool requiresNonHostileRebels = true;
    public bool warnKingdomSuspicionOnSuccess = true;

    internal static bool BlockedByHostility(QuestScriptDef def) =>
        def?.GetModExtension<RebelQuest>()?.requiresNonHostileRebels == true &&
        LastAutumnCampaign.RebelsAreHostile;

    internal static bool ShouldWarnKingdomSuspicionOnSuccess(QuestScriptDef def) =>
        def?.GetModExtension<RebelQuest>()?.warnKingdomSuspicionOnSuccess == true;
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

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Quest), nameof(Quest.End), typeof(QuestEndOutcome), typeof(bool), typeof(bool))]
    private static void EndPrefix(Quest __instance, out bool __state)
    {
        __state = __instance != null && !__instance.Historical;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Quest), nameof(Quest.End), typeof(QuestEndOutcome), typeof(bool), typeof(bool))]
    private static void EndPostfix(Quest __instance, QuestEndOutcome outcome, bool __state)
    {
        if (!__state || outcome != QuestEndOutcome.Success || __instance?.State != QuestState.EndedSuccess)
            return;

        if (!RebelQuest.ShouldWarnKingdomSuspicionOnSuccess(__instance.root))
            return;

        string kingdomName = LastAutumnCampaign.FindKingdom()?.Name
            ?? LastAutumnDefs.Rakinia?.LabelCap.ToString()
            ?? "LastAutumn_KingdomFallbackName".Translate().ToString();

        Messages.Message(
            "LastAutumn_RebelQuestKingdomSuspicionWarning".Translate(kingdomName),
            MessageTypeDefOf.NegativeEvent);
    }
}
