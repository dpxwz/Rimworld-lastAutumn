using System;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class RebelQuest : DefModExtension
{
    public bool requiresNonHostileRebels = true;
    public bool warnKingdomSuspicionOnSuccess = true;
    public int kingdomSuspicionGoodwillPenalty = 20;

    internal static bool BlockedByHostility(QuestScriptDef def) =>
        def?.GetModExtension<RebelQuest>()?.requiresNonHostileRebels == true &&
        LastAutumnCampaign.RebelsAreHostile;

    internal static int GetKingdomSuspicionGoodwillPenalty(QuestScriptDef def)
    {
        RebelQuest ext = def?.GetModExtension<RebelQuest>();
        if (ext == null || !ext.warnKingdomSuspicionOnSuccess || ext.kingdomSuspicionGoodwillPenalty <= 0)
            return 0;

        return ext.kingdomSuspicionGoodwillPenalty;
    }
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

        int basePenalty = RebelQuest.GetKingdomSuspicionGoodwillPenalty(__instance.root);
        if (basePenalty <= 0)
            return;

        Faction kingdom = LastAutumnCampaign.FindKingdom();
        if (kingdom == null || kingdom.IsPlayer || Faction.OfPlayer == null)
            return;

        int beforeGoodwill = Faction.OfPlayer.GoodwillWith(kingdom);
        HistoryEventDef reason = LastAutumnDefs.LastAutumn_RebelQuestKingdomSuspicion
            ?? DefDatabase<HistoryEventDef>.GetNamedSilentFail("LastAutumn_RebelQuestKingdomSuspicion");
        Faction.OfPlayer.TryAffectGoodwillWith(
            kingdom,
            -basePenalty,
            canSendMessage: false,
            canSendHostilityLetter: true,
            reason: reason);
        int afterGoodwill = Faction.OfPlayer.GoodwillWith(kingdom);
        int actualDrop = Math.Max(0, beforeGoodwill - afterGoodwill);

        Messages.Message(
            "LastAutumn_RebelQuestKingdomSuspicionWarning".Translate(kingdom.Name, actualDrop),
            MessageTypeDefOf.NegativeEvent);
    }
}
