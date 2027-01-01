using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using static LastAutumn.TowerBlueprint;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class TowerModuleResearch
{
    private const string Prefix = "LastAutumn_ModuleResearch_";
    private static ResearchProjectDef completing;

    static TowerModuleResearch() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(TowerModuleResearch)).Patch();

    internal static ResearchProjectDef Project(string key) =>
        DefDatabase<ResearchProjectDef>.GetNamed(Prefix + key);

    private static bool IsModule(ResearchProjectDef project) =>
        project?.defName?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static Slot SlotFor(ResearchProjectDef project)
    {
        if (!IsModule(project))
            return null;
        string key = project.defName.Substring(Prefix.Length);
        return Array.Find(Slots, slot => slot.Tier > 0 && slot.Find(key) != null);
    }

    internal static Building_EnergyTower FindTower(Map map = null)
    {
        var tower = Current.Game.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower is { Spawned: true } && tower.Faction == Faction.OfPlayer && (map == null || tower.Map == map))
            return tower;
        Building_EnergyTower best = null;
        foreach (Map candidate in Find.Maps)
            if (map == null || map == candidate)
                foreach (Building building in candidate.listerBuildings.allBuildingsColonist)
                    if (building is Building_EnergyTower other &&
                        (best == null || other.Chapter?.number > best.Chapter?.number))
                        best = other;
        return best;
    }

    // The tree should show the actual point cost even for a low-tech faction.
    [HarmonyPostfix, HarmonyPatch(typeof(ResearchProjectDef), nameof(ResearchProjectDef.CostFactor))]
    private static void PointCost(ResearchProjectDef __instance, ref float __result)
    {
        if (IsModule(__instance))
            __result = 1f;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ResearchProjectDef), nameof(ResearchProjectDef.CanStartNow), MethodType.Getter)]
    private static void ShowLockedProjects(ResearchProjectDef __instance, ref bool __result)
    {
        if (!__result || SlotFor(__instance) is not Slot slot)
            return;
        var tower = FindTower();
        __result = tower != null && tower.TierAvailable(slot) && tower.ModulePoints >= __instance.baseCost;
    }

    // Never queue these on a bench, accept book progress, or grant a free random discovery.
    [HarmonyPrefix, HarmonyPatch(typeof(ResearchProjectDef), nameof(ResearchProjectDef.CanBeResearchedAt))]
    private static bool AllowBench(ResearchProjectDef __instance) => !IsModule(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.SetCurrentProject))]
    private static bool AllowQueue(ResearchProjectDef proj) => !IsModule(proj);

    [HarmonyPrefix, HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.AddProgress))]
    private static bool AllowProgress(ResearchProjectDef proj) => !IsModule(proj);

    [HarmonyPrefix, HarmonyPatch(typeof(ResearchManager), nameof(ResearchManager.FinishProject))]
    private static bool AllowCompletion(ResearchProjectDef proj) => proj == completing || !IsModule(proj);

    internal static void Complete(ResearchProjectDef project)
    {
        if (project.IsFinished)
            return;
        completing = project;
        try { Find.ResearchManager.FinishProject(project, doCompletionLetter: false); }
        finally { completing = null; }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(MainTabWindow_Research), "DrawStartButton")]
    private static bool DrawModuleResearch(Rect startButRect, ResearchProjectDef ___selectedProject)
    {
        var project = ___selectedProject;
        Slot slot = SlotFor(project);
        if (slot == null)
            return true;

        var tower = FindTower();
        Rect area = startButRect;
        area.xMin -= 50f;
        area.xMax += 50f;
        var balance = new Rect(area.x, area.y, area.width, 23f);
        var button = new Rect(area.x, area.y + 24f, area.width, 31f);
        string status = project.IsFinished ? "Finished".Translate().ToString()
            : tower == null || (tower.Chapter?.number ?? 0) < slot.Chapter ? "LA_Plan_Locked".Translate(slot.Chapter).ToString()
            : !tower.TierAvailable(slot) ? Label(slot.Tier switch
                { 4 => "NeedRadiator", 3 => "NeedCore", _ => "NeedPrevious" })
            : tower.ModulePoints < project.baseCost ? "LA_Plan_Short".Translate(project.baseCost).ToString()
            : null;
        using (new TextBlock(TextAnchor.MiddleCenter))
        {
            Widgets.Label(balance, "LA_Plan_Points".Translate(Math.Floor(tower?.ModulePoints ?? 0).ToString("0"),
                (tower?.PointsPerDay ?? 0).ToString("0.#")));
            if (status != null)
                Widgets.Label(button, status);
            else if (Widgets.ButtonText(button, "LA_Plan_Cost".Translate(project.baseCost)) && tower.Research(project))
                Messages.Message("LA_Plan_Unlock".Translate(project.LabelCap), MessageTypeDefOf.TaskCompletion, historical: false);
        }
        TooltipHandler.TipRegion(area, Label("PointHelp"));
        return false;
    }
}
