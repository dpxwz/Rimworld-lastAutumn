using System;
using System.Collections.Generic;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public enum DeepSnowTier : byte
{
    None = 0,
    Heavy = 1,   // 100% - 150% total snow depth (extraDepth 0.03 - 0.50)
    Extreme = 2  // 150% - 200% total snow depth (extraDepth 0.50 - 1.00)
}

public sealed class MapComponent_DeepSnow : MapComponent
{
    public const float MaxExtraDepth = 1f;
    public const float HeavySnowThreshold = 0.03f;
    public const float ExtremeSnowThreshold = 0.50f;

    // Vanilla GenPath.SpeedPercentString(ticks) = 13 / (ticks + 13):
    // Vanilla Thick = 12 (52%), Heavy (100-150%) = 26 (33%), Extreme (150-200%) = 52 (20%).
    public const int HeavySnowMovementTicks = 26;
    public const int ExtremeSnowMovementTicks = 52;

    // Compacted snow above 100% accumulates more slowly than loose surface snow,
    // creating a multi-day buildup curve during a 14-21 day whiteout.
    public const float WhiteoutExtraAccumulationFactor = 0.40f;

    private float[] extraDepth;
    private int activeCellCount;

    public MapComponent_DeepSnow(Map map) : base(map)
    {
        extraDepth = new float[map.cellIndices.NumGridCells];
    }

    public bool HasAnyExtraSnow => activeCellCount > 0;

    internal float[] RawGrid => extraDepth;

    public static DeepSnowTier GetTierForExtraDepth(float extra)
    {
        if (extra >= ExtremeSnowThreshold)
            return DeepSnowTier.Extreme;
        if (extra >= HeavySnowThreshold)
            return DeepSnowTier.Heavy;
        return DeepSnowTier.None;
    }

    public static int MovementTicksForTier(DeepSnowTier tier) => tier switch
    {
        DeepSnowTier.Heavy => HeavySnowMovementTicks,
        DeepSnowTier.Extreme => ExtremeSnowMovementTicks,
        _ => 0
    };

    public float GetExtraDepth(IntVec3 c)
    {
        if (!c.InBounds(map))
            return 0f;
        return extraDepth[map.cellIndices.CellToIndex(c)];
    }

    public float GetExtraDepthFast(int index) => extraDepth[index];

    public float GetTotalDepth(IntVec3 c) => map.snowGrid.GetDepth(c) + GetExtraDepth(c);

    public DeepSnowTier GetTier(IntVec3 c) => GetTierForExtraDepth(GetExtraDepth(c));

    public int GetMovementTicksAddOn(IntVec3 c) => MovementTicksForTier(GetTier(c));

    public void AddExtraDepth(IntVec3 c, float delta)
    {
        if (!c.InBounds(map) || Mathf.Abs(delta) < 0.00001f)
            return;

        int index = map.cellIndices.CellToIndex(c);
        SetExtraDepthInternal(index, c, extraDepth[index] + delta);
    }

    public void SetExtraDepth(IntVec3 c, float value)
    {
        if (!c.InBounds(map))
            return;

        int index = map.cellIndices.CellToIndex(c);
        SetExtraDepthInternal(index, c, value);
    }

    public void ClearAll()
    {
        if (activeCellCount == 0)
            return;

        CellIndices indices = map.cellIndices;
        for (int i = 0; i < extraDepth.Length; i++)
        {
            if (extraDepth[i] <= 0f)
                continue;

            IntVec3 c = indices.IndexToCell(i);
            SetExtraDepthInternal(i, c, 0f);
        }
    }

    private void SetExtraDepthInternal(int index, IntVec3 c, float newDepth)
    {
        newDepth = Mathf.Clamp(newDepth, 0f, MaxExtraDepth);
        if (newDepth < 0.0001f)
            newDepth = 0f;

        float oldDepth = extraDepth[index];
        if (Mathf.Approximately(oldDepth, newDepth))
            return;

        bool wasActive = oldDepth > 0f;
        bool isActive = newDepth > 0f;
        if (!wasActive && isActive)
            activeCellCount++;
        else if (wasActive && !isActive)
            activeCellCount = Math.Max(0, activeCellCount - 1);

        DeepSnowTier oldTier = GetTierForExtraDepth(oldDepth);
        DeepSnowTier newTier = GetTierForExtraDepth(newDepth);

        extraDepth[index] = newDepth;

        if (oldTier != newTier || wasActive != isActive || Mathf.Abs(oldDepth - newDepth) > 0.08f || Rand.Value < 0.025f)
        {
            map.mapDrawer.MapMeshDirty(c, MapMeshFlagDefOf.Snow, regenAdjacentCells: true, regenAdjacentSections: false);
        }

        if (oldTier != newTier)
        {
            map.pathing.RecalculatePerceivedPathCostAt(c);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        if (extraDepth == null || extraDepth.Length != map.cellIndices.NumGridCells)
            extraDepth = new float[map.cellIndices.NumGridCells];

        if (Scribe.mode == LoadSaveMode.LoadingVars)
            activeCellCount = 0;

        MapExposeUtility.ExposeUshort(
            map,
            c => DepthToShort(GetExtraDepth(c)),
            (c, val) =>
            {
                float loaded = ShortToDepth(val);
                int idx = map.cellIndices.CellToIndex(c);
                extraDepth[idx] = loaded;
                if (loaded > 0f)
                    activeCellCount++;
            },
            "lastAutumnExtraSnowDepth");
    }

    public override void FinalizeInit()
    {
        base.FinalizeInit();
        if (activeCellCount <= 0)
            return;

        CellIndices indices = map.cellIndices;
        for (int i = 0; i < extraDepth.Length; i++)
        {
            if (extraDepth[i] <= 0f)
                continue;

            IntVec3 c = indices.IndexToCell(i);
            // Keep invariant: extra snow only exists on cells with full vanilla snow and snow-capable terrain.
            if (map.snowGrid.GetDepth(c) < 0.99f || !DeepSnowUtility.CanCellHoldSnow(map, c))
            {
                extraDepth[i] = 0f;
                activeCellCount = Math.Max(0, activeCellCount - 1);
                continue;
            }

            map.mapDrawer.MapMeshDirty(c, MapMeshFlagDefOf.Snow, regenAdjacentCells: true, regenAdjacentSections: false);
            if (extraDepth[i] >= HeavySnowThreshold)
                map.pathing.RecalculatePerceivedPathCostAt(c);
        }
    }

    private static ushort DepthToShort(float depth) =>
        (ushort)Mathf.RoundToInt(Mathf.Clamp01(depth) * 65535f);

    private static float ShortToDepth(ushort val) =>
        val / 65535f;
}

internal static class DeepSnowUtility
{
    public static bool IsWhiteoutSnowUnlocked(Map map)
    {
        if (map == null)
            return false;

        if (map.weatherManager?.curWeather == LastAutumnDefs.LastAutumn_Whiteout)
            return true;

        GameCondition_Whiteout condition = map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>();
        return condition != null && condition.CanApplyOnMap(map);
    }

    public static bool CanCellHoldSnow(Map map, IntVec3 c)
    {
        if (!c.InBounds(map))
            return false;

        int index = map.cellIndices.CellToIndex(c);
        Building building = map.edificeGrid[index];
        if (building != null && !SnowGrid.CanCoexistWithSnow(building.def))
            return false;

        TerrainDef terrain = map.terrainGrid.TerrainAt(index);
        if (terrain != null && !terrain.holdSnowOrSand)
            return false;

        return true;
    }

    public static bool IsWalkingInExtremeSnow(Pawn pawn, out float extraDepth)
    {
        extraDepth = 0f;
        if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Flying)
            return false;

        if (pawn.pather == null || !pawn.pather.MovingNow)
            return false;

        Map map = pawn.Map;
        MapComponent_DeepSnow deepSnow = map?.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow == null || !deepSnow.HasAnyExtraSnow)
            return false;

        extraDepth = deepSnow.GetExtraDepth(pawn.Position);
        return extraDepth >= MapComponent_DeepSnow.ExtremeSnowThreshold;
    }

    public static bool IsImmuneToExtremeSnowHypothermia(Pawn pawn)
    {
        if (pawn?.health?.hediffSet == null)
            return false;

        HediffDef travelWarmth = LastAutumnDefs.LastAutumn_TravelWarmth;
        if (travelWarmth != null && pawn.health.hediffSet.HasHediff(travelWarmth))
            return true;

        HediffDef pervitinHighDef = LastAutumnDefs.LastAutumn_PervitinHigh;
        if (pervitinHighDef == null)
            return false;

        Hediff pervitinHigh = pawn.health.hediffSet.GetFirstHediffOfDef(pervitinHighDef);
        return pervitinHigh != null && pervitinHigh.CurStageIndex >= 1;
    }
}

internal static class DeepSnowReadoutContext
{
    internal static Map ActiveMap;
    internal static IntVec3 ActiveCell;
    internal static int PendingSnowTicksOverride;
}

[StaticConstructorOnStartup]
internal static class DeepSnowPatches
{
    static DeepSnowPatches()
    {
        var harmony = new Harmony("alan.lastautumn");
        harmony.CreateClassProcessor(typeof(SnowGrid_AddDepth_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(SnowGrid_SetDepth_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(PathGrid_CalculatedCostAt_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(JobDriver_ClearSnowAndSand_TotalNeededWork_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(HediffGiver_Hypothermia_OnIntervalPassed_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(MouseoverReadout_OnGUI_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(WeatherBuildupUtility_GetSnowDescription_Patch)).Patch();
        harmony.CreateClassProcessor(typeof(WeatherBuildupUtility_MovementTicksAddOn_Patch)).Patch();
    }
}

[HarmonyPatch(typeof(SnowGrid), nameof(SnowGrid.AddDepth))]
internal static class SnowGrid_AddDepth_Patch
{
    private static bool Prefix(SnowGrid __instance, Map ___map, IntVec3 c, ref float depthToAdd)
    {
        if (___map == null || !c.InBounds(___map) || Mathf.Abs(depthToAdd) < 0.00001f)
            return true;

        MapComponent_DeepSnow deepSnow = ___map.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow == null)
            return true;

        if (depthToAdd > 0f)
        {
            if (!DeepSnowUtility.CanCellHoldSnow(___map, c))
            {
                if (deepSnow.HasAnyExtraSnow)
                    deepSnow.SetExtraDepth(c, 0f);
                return true;
            }

            if (!DeepSnowUtility.IsWhiteoutSnowUnlocked(___map))
                return true;

            float currentVanilla = __instance.GetDepth(c);
            float overflow = currentVanilla + depthToAdd - 1f;
            if (overflow > 0f)
            {
                deepSnow.AddExtraDepth(c, overflow * MapComponent_DeepSnow.WhiteoutExtraAccumulationFactor);
            }
            return true;
        }

        // Negative delta (melting, terrain heat, trampling): consume extra depth above 100% first.
        if (!deepSnow.HasAnyExtraSnow)
            return true;

        float extra = deepSnow.GetExtraDepth(c);
        if (extra <= 0f)
            return true;

        float deduct = Mathf.Min(extra, -depthToAdd);
        deepSnow.AddExtraDepth(c, -deduct);
        depthToAdd += deduct;
        return depthToAdd < -0.00001f;
    }
}

[HarmonyPatch(typeof(SnowGrid), nameof(SnowGrid.SetDepth))]
internal static class SnowGrid_SetDepth_Patch
{
    private static void Postfix(Map ___map, IntVec3 c, float newDepth)
    {
        if (___map == null || newDepth >= 0.999f || !c.InBounds(___map))
            return;

        MapComponent_DeepSnow deepSnow = ___map.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow != null && deepSnow.HasAnyExtraSnow)
            deepSnow.SetExtraDepth(c, 0f);
    }
}

[HarmonyPatch(typeof(PathGrid), nameof(PathGrid.CalculatedCostAt))]
internal static class PathGrid_CalculatedCostAt_Patch
{
    private static void Postfix(Map ___map, PathGridDef ___def, IntVec3 c, bool perceivedStatic, ref int __result)
    {
        if (__result >= 10000 || ___map == null || (___def != null && ___def.flying))
            return;

        MapComponent_DeepSnow deepSnow = ___map.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow == null || !deepSnow.HasAnyExtraSnow)
            return;

        int deepCost = deepSnow.GetMovementTicksAddOn(c);
        if (!perceivedStatic && BlizzardSniperPatches.SnowDiscount > 0f)
            deepCost = Mathf.RoundToInt(deepCost * (1f - BlizzardSniperPatches.SnowDiscount));
        if (deepCost > __result)
            __result = deepCost;
    }
}

[HarmonyPatch(typeof(JobDriver_ClearSnowAndSand), "TotalNeededWork", MethodType.Getter)]
internal static class JobDriver_ClearSnowAndSand_TotalNeededWork_Patch
{
    private static void Postfix(JobDriver_ClearSnowAndSand __instance, ref float __result)
    {
        Map map = __instance.pawn?.Map;
        if (map == null || __instance.job == null)
            return;

        MapComponent_DeepSnow deepSnow = map.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow == null || !deepSnow.HasAnyExtraSnow)
            return;

        IntVec3 cell = __instance.job.targetA.Cell;
        if (cell.InBounds(map))
            __result += 50f * deepSnow.GetExtraDepth(cell);
    }
}

[HarmonyPatch(typeof(HediffGiver_Hypothermia), nameof(HediffGiver_Hypothermia.OnIntervalPassed))]
internal static class HediffGiver_Hypothermia_OnIntervalPassed_Patch
{
    // Per 60-tick interval (~41.7 intervals / in-game hour):
    // 150% snow -> ~10.0%/hr, 200% snow -> ~17.5%/hr even when warmly insulated.
    private const float MinExtremeSnowHypothermiaPerInterval = 0.0024f;
    private const float MaxExtremeSnowHypothermiaPerInterval = 0.0042f;

    private struct WalkState
    {
        public bool Active;
        public HediffDef HediffDef;
        public float PrevSeverity;
        public float ExtraDepth;
    }

    private static void Prefix(HediffGiver_Hypothermia __instance, Pawn pawn, out WalkState __state)
    {
        __state = default;
        if (!DeepSnowUtility.IsWalkingInExtremeSnow(pawn, out float extraDepth))
            return;
        if (DeepSnowUtility.IsImmuneToExtremeSnowHypothermia(pawn))
            return;

        HediffDef targetDef = pawn.RaceProps.FleshType == FleshTypeDefOf.Insectoid
            ? __instance.hediffInsectoid
            : __instance.hediff;
        if (targetDef == null)
            return;

        Hediff existing = pawn.health?.hediffSet?.GetFirstHediffOfDef(targetDef);
        __state = new WalkState
        {
            Active = true,
            HediffDef = targetDef,
            PrevSeverity = existing?.Severity ?? 0f,
            ExtraDepth = extraDepth
        };
    }

    private static void Postfix(Pawn pawn, WalkState __state)
    {
        if (!__state.Active || pawn == null || pawn.Dead || __state.HediffDef == null)
            return;

        // Suppress vanilla warmth recovery while actively wading through extreme snow.
        if (__state.PrevSeverity > 0f)
        {
            Hediff current = pawn.health.hediffSet.GetFirstHediffOfDef(__state.HediffDef);
            if (current == null)
            {
                HealthUtility.AdjustSeverity(pawn, __state.HediffDef, __state.PrevSeverity);
                if (pawn.Dead)
                    return;
            }
            else if (current.Severity < __state.PrevSeverity)
            {
                current.Severity = __state.PrevSeverity;
            }
        }

        float t = Mathf.InverseLerp(
            MapComponent_DeepSnow.ExtremeSnowThreshold,
            MapComponent_DeepSnow.MaxExtraDepth,
            __state.ExtraDepth);
        float gain = Mathf.Lerp(MinExtremeSnowHypothermiaPerInterval, MaxExtremeSnowHypothermiaPerInterval, t);
        HealthUtility.AdjustSeverity(pawn, __state.HediffDef, gain);
    }
}

[HarmonyPatch(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI))]
internal static class MouseoverReadout_OnGUI_Patch
{
    private static void Prefix()
    {
        DeepSnowReadoutContext.ActiveMap = Find.CurrentMap;
        DeepSnowReadoutContext.ActiveCell = UI.MouseCell();
        DeepSnowReadoutContext.PendingSnowTicksOverride = 0;
    }

    private static void Finalizer()
    {
        DeepSnowReadoutContext.ActiveMap = null;
        DeepSnowReadoutContext.PendingSnowTicksOverride = 0;
    }
}

[HarmonyPatch(typeof(WeatherBuildupUtility), nameof(WeatherBuildupUtility.GetSnowDescription))]
internal static class WeatherBuildupUtility_GetSnowDescription_Patch
{
    private static void Postfix(WeatherBuildupCategory category, ref string __result)
    {
        Map map = DeepSnowReadoutContext.ActiveMap;
        if (map == null || category != WeatherBuildupCategory.Thick)
            return;

        MapComponent_DeepSnow deepSnow = map.GetComponent<MapComponent_DeepSnow>();
        if (deepSnow == null || !deepSnow.HasAnyExtraSnow)
            return;

        DeepSnowTier tier = deepSnow.GetTier(DeepSnowReadoutContext.ActiveCell);
        if (tier == DeepSnowTier.Heavy)
        {
            __result = "LastAutumn_SnowDeep".Translate();
            DeepSnowReadoutContext.PendingSnowTicksOverride = MapComponent_DeepSnow.HeavySnowMovementTicks;
        }
        else if (tier == DeepSnowTier.Extreme)
        {
            __result = "LastAutumn_SnowExtreme".Translate();
            DeepSnowReadoutContext.PendingSnowTicksOverride = MapComponent_DeepSnow.ExtremeSnowMovementTicks;
        }
    }
}

[HarmonyPatch(typeof(WeatherBuildupUtility), nameof(WeatherBuildupUtility.MovementTicksAddOn))]
internal static class WeatherBuildupUtility_MovementTicksAddOn_Patch
{
    private static void Postfix(ref int __result)
    {
        if (DeepSnowReadoutContext.PendingSnowTicksOverride <= 0)
            return;

        __result = DeepSnowReadoutContext.PendingSnowTicksOverride;
        DeepSnowReadoutContext.PendingSnowTicksOverride = 0;
    }
}

public static class DeepSnowDebugActions
{
    private const string Category = "The Last Autumn";

    [DebugAction(Category, "Paint deep snow (130%)", actionType = DebugActionType.ToolMap, allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void PaintDeepSnow()
    {
        PaintSnowRadius(UI.MouseCell(), 4.5f, 0.30f);
    }

    [DebugAction(Category, "Paint extreme snow (185%)", actionType = DebugActionType.ToolMap, allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void PaintExtremeSnow()
    {
        PaintSnowRadius(UI.MouseCell(), 4.5f, 0.85f);
    }

    [DebugAction(Category, "Fill outdoor snow to 180%", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void FillOutdoorExtremeSnow()
    {
        Map map = Find.CurrentMap;
        MapComponent_DeepSnow deepSnow = map?.GetComponent<MapComponent_DeepSnow>();
        if (map == null || deepSnow == null)
            return;

        foreach (IntVec3 c in map.AllCells)
        {
            if (c.Roofed(map) || !DeepSnowUtility.CanCellHoldSnow(map, c))
                continue;

            map.snowGrid.SetDepth(c, 1f);
            deepSnow.SetExtraDepth(c, 0.80f);
        }
    }

    [DebugAction(Category, "Clear deep snow layer", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static void ClearDeepSnow()
    {
        Find.CurrentMap?.GetComponent<MapComponent_DeepSnow>()?.ClearAll();
    }

    private static void PaintSnowRadius(IntVec3 center, float radius, float targetExtraDepth)
    {
        Map map = Find.CurrentMap;
        MapComponent_DeepSnow deepSnow = map?.GetComponent<MapComponent_DeepSnow>();
        if (map == null || deepSnow == null)
            return;

        foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, useCenter: true))
        {
            if (!c.InBounds(map) || !DeepSnowUtility.CanCellHoldSnow(map, c))
                continue;

            map.snowGrid.SetDepth(c, 1f);
            deepSnow.SetExtraDepth(c, targetExtraDepth);
        }
    }
}
