using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class KingdomQuest : DefModExtension
{
    public bool requiresNonHostileKingdom = false;
    public IntRange activeCampaignChapters;

    internal bool CanOfferInCampaign()
    {
        if (activeCampaignChapters.max <= 0)
            return true;

        int chapter = Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number ?? 0;
        return ScenPart_LastAutumn.IsEnabled && chapter >= activeCampaignChapters.min && chapter <= activeCampaignChapters.max;
    }

    internal static bool BlockedByHostility(QuestScriptDef def) =>
        def?.GetModExtension<KingdomQuest>()?.requiresNonHostileKingdom == true && LastAutumnCampaign.KingdomIsHostile;
}

internal static class KingdomQuestSelector
{
    internal const int RecentHistoryCapacity = 12;

    // Indexed by distance from the most recent radio quest (0 = immediately previous).
    private static readonly float[] RecencyWeightFactors = { 0.05f, 0.15f, 0.40f, 0.70f };
    private const float ExcessCountDecayBase = 0.35f;
    private const int MaxExcessCount = 4;
    private const float ActiveQuestWeightFactor = 0.15f;
    private const int MaxActivePenaltyCount = 4;
    private const float MinPositiveWeight = 1e-5f;

    internal static QuestScriptDef SelectQuestDef(
        IReadOnlyList<QuestScriptDef> candidates,
        IReadOnlyList<QuestScriptDef> recentRadioQuests,
        Func<QuestScriptDef, float> baseWeightGetter,
        Func<QuestScriptDef, int> activeCountGetter)
    {
        if (candidates == null || candidates.Count == 0 || baseWeightGetter == null)
            return null;

        var eligible = new List<(QuestScriptDef def, float baseWeight)>(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            QuestScriptDef def = candidates[i];
            if (def == null)
                continue;

            float baseWeight = baseWeightGetter(def);
            if (baseWeight > 0f)
                eligible.Add((def, baseWeight));
        }

        if (eligible.Count == 0)
            return null;
        if (eligible.Count == 1)
            return eligible[0].def;

        // Avoid immediate back-to-back repeats whenever another eligible quest exists.
        QuestScriptDef lastIssued = recentRadioQuests != null && recentRadioQuests.Count > 0
            ? recentRadioQuests[0]
            : null;
        List<(QuestScriptDef def, float baseWeight)> pool = eligible;
        if (lastIssued != null)
        {
            var withoutLast = eligible.FindAll(entry => entry.def != lastIssued);
            if (withoutLast.Count > 0)
                pool = withoutLast;
        }

        int minRecentCount = int.MaxValue;
        var recentCounts = new int[pool.Count];
        for (int i = 0; i < pool.Count; i++)
        {
            int count = CountOccurrences(recentRadioQuests, pool[i].def);
            recentCounts[i] = count;
            if (count < minRecentCount)
                minRecentCount = count;
        }

        var weighted = new List<(QuestScriptDef def, float weight)>(pool.Count);
        for (int i = 0; i < pool.Count; i++)
        {
            QuestScriptDef def = pool[i].def;
            float weight = pool[i].baseWeight;

            int lastIndex = FindMostRecentIndex(recentRadioQuests, def);
            if (lastIndex >= 0 && lastIndex < RecencyWeightFactors.Length)
                weight *= RecencyWeightFactors[lastIndex];

            int excess = Math.Min(recentCounts[i] - minRecentCount, MaxExcessCount);
            if (excess > 0)
                weight *= Mathf.Pow(ExcessCountDecayBase, excess);

            int activeCount = activeCountGetter?.Invoke(def) ?? 0;
            if (activeCount > 0)
                weight *= Mathf.Pow(ActiveQuestWeightFactor, Math.Min(activeCount, MaxActivePenaltyCount));

            weighted.Add((def, Mathf.Max(weight, MinPositiveWeight)));
        }

        return weighted.TryRandomElementByWeight(entry => entry.weight, out var chosen)
            ? chosen.def
            : pool[0].def;
    }

    internal static int CountActiveOrPendingQuests(QuestScriptDef def)
    {
        if (def == null || Find.QuestManager == null)
            return 0;

        int count = 0;
        List<Quest> quests = Find.QuestManager.QuestsListForReading;
        for (int i = 0; i < quests.Count; i++)
        {
            Quest quest = quests[i];
            if (quest != null && quest.root == def &&
                (quest.State == QuestState.NotYetAccepted || quest.State == QuestState.Ongoing))
            {
                count++;
            }
        }
        return count;
    }

    private static int CountOccurrences(IReadOnlyList<QuestScriptDef> history, QuestScriptDef target)
    {
        if (history == null || target == null)
            return 0;

        int count = 0;
        for (int i = 0; i < history.Count; i++)
        {
            if (history[i] == target)
                count++;
        }
        return count;
    }

    private static int FindMostRecentIndex(IReadOnlyList<QuestScriptDef> history, QuestScriptDef target)
    {
        if (history == null || target == null)
            return -1;

        for (int i = 0; i < history.Count; i++)
        {
            if (history[i] == target)
                return i;
        }
        return -1;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class KingdomQuestPatches
{
    static KingdomQuestPatches()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(KingdomQuestPatches)).Patch();
    }

    // Check chapter and relationship changes outside CanRun's per-tick cache.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(QuestScriptDef), nameof(QuestScriptDef.CanRun), typeof(Slate), typeof(IIncidentTarget))]
    private static bool CanRun(QuestScriptDef __instance, ref bool __result)
    {
        if (__instance.GetModExtension<KingdomQuest>()?.CanOfferInCampaign() != false &&
            !KingdomQuest.BlockedByHostility(__instance))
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
