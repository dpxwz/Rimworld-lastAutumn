using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

public sealed class GameCondition_IceAge : GameCondition
{
    internal static bool IsActiveOn(Map map) =>
        map?.gameConditionManager?.GetActiveCondition<GameCondition_IceAge>()?.CanApplyOnMap(map) == true;

    // The condition is global, but only a local probe can supply readings.
    public override string Description => base.Description.Formatted(new WeatherReadings(Find.CurrentMap).Summary);
}

internal readonly struct WeatherReadings
{
    internal readonly bool Available;
    internal readonly string TemperatureOffset;
    internal readonly string SkyLightLoss;
    internal readonly string PowerLoss;

    internal WeatherReadings(Map map)
    {
        Available = CompWeatherProbe.HasPoweredProbe(map);
        if (!Available)
            return;

        bool active = GameCondition_IceAge.IsActiveOn(map);
        TemperatureOffset = (active ? Current.Game.GetComponent<IceAgeClimate>().TemperatureOffset : 0f)
            .ToStringTemperatureOffset("F0");
        SkyLightLoss = (active ? 1f - IceAgeClimate.SkyGlowMultiplier : 0f).ToStringPercent("F1");
        PowerLoss = (active ? 1f - IceAgeClimate.PowerOutputMultiplier : 0f).ToStringPercent("F1");
    }

    internal string Summary => Available
        ? "LastAutumn_WeatherReadings".Translate(TemperatureOffset, SkyLightLoss, PowerLoss)
        : "LastAutumn_WeatherProbeRequired".Translate();
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(SkyManager), "CurrentSkyTarget")]
internal static class IceAgeSkyGlow
{
    static IceAgeSkyGlow()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(IceAgeSkyGlow)).Patch();
    }

    private static void Postfix(Map ___map, ref SkyTarget __result)
    {
        if (___map?.Parent is Site_Project144)
            ___map.GetComponent<MapComponent_Project144Raid>()?.TintSky(ref __result);
        if (!GameCondition_IceAge.IsActiveOn(___map))
            return;

        float multiplier = IceAgeClimate.SkyGlowMultiplier;
        __result.glow *= multiplier;

        // SkyManager renders the light overlay from sky RGB independently of gameplay glow.
        __result.colors.sky.r *= multiplier;
        __result.colors.sky.g *= multiplier;
        __result.colors.sky.b *= multiplier;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(CompPowerTrader), nameof(CompPowerTrader.PowerOutput), MethodType.Getter)]
internal static class IceAgePowerOutput
{
    static IceAgePowerOutput()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(IceAgePowerOutput)).Patch();
    }

    private static void Postfix(CompPowerTrader __instance, ref float __result)
    {
        if (__result > 0f &&
            __instance is not (CompPowerPlantSteamGenerator or CompTowerGenerator) &&
            GameCondition_IceAge.IsActiveOn(__instance.parent?.Map))
        {
            __result *= IceAgeClimate.PowerOutputMultiplier;
        }
    }
}

public sealed class IceAgeClimate : GameComponent
{
    private const int TicksPerClimateStep = 2 * GenDate.TicksPerDay;
    private const int MaximumCooling = 100;
    private const float SkyGlowLossPerStep = 0.008f;
    private const float MinimumSkyGlowMultiplier = 0.2f;
    private const float PowerOutputLossPerStep = 0.008f;
    private const float MinimumPowerOutputMultiplier = 0.2f;

    // RimWorld caches these values on the tile without a public invalidation method.
    private static readonly AccessTools.FieldRef<Tile, float?> MinTemperature =
        AccessTools.FieldRefAccess<Tile, float?>("cachedMinTemp");
    private static readonly AccessTools.FieldRef<Tile, float?> MaxTemperature =
        AccessTools.FieldRefAccess<Tile, float?>("cachedMaxTemp");
    private static readonly AccessTools.FieldRef<Tile, bool?> HasSecondaryBiome =
        AccessTools.FieldRefAccess<Tile, bool?>("tmpHasSecondaryBiome");

    private bool enabled;
    private int appliedCooling;
    private int debugStepOffset;

    public IceAgeClimate(Game game)
    {
    }

    internal int TemperatureOffset => -appliedCooling;

    internal int ProgressPercent => appliedCooling * 100 / MaximumCooling;

    private static int CurrentSteps => Current.Game.GetComponent<IceAgeClimate>().appliedCooling;

    internal static float SkyGlowMultiplier =>
        Math.Max(MinimumSkyGlowMultiplier, 1f - CurrentSteps * SkyGlowLossPerStep);

    internal static float PowerOutputMultiplier =>
        Math.Max(MinimumPowerOutputMultiplier, 1f - CurrentSteps * PowerOutputLossPerStep);

    private static int ElapsedClimateSteps => Find.TickManager.TicksGame / TicksPerClimateStep;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref appliedCooling, "appliedCooling", 0);
        Scribe_Values.Look(ref debugStepOffset, "debugStepOffset", 0);
    }

    public override void FinalizeInit()
    {
        foreach (ScenPart part in Find.Scenario.AllParts)
        {
            if (part is ScenPart_LastAutumn)
            {
                enabled = true;
                GameConditionManager manager = Find.World.gameConditionManager;
                if (!manager.ConditionIsActive(LastAutumnDefs.LastAutumn_IceAge))
                    manager.RegisterCondition(GameConditionMaker.MakeConditionPermanent(LastAutumnDefs.LastAutumn_IceAge));

                UpdateClimate();
                break;
            }
        }
    }

    public override void GameComponentTick()
    {
        if (enabled && appliedCooling < MaximumCooling)
            UpdateClimate();
    }

    private void UpdateClimate()
    {
        int targetCooling = Math.Min(ElapsedClimateSteps + debugStepOffset, MaximumCooling);
        if (targetCooling > appliedCooling)
            ApplyClimate(targetCooling);
    }

    internal void AdjustProgressForDebug(int percent)
    {
        int targetCooling = Math.Clamp(appliedCooling + percent * MaximumCooling / 100, 0, MaximumCooling);
        if (targetCooling == appliedCooling)
            return;

        // Anchor to the current day even when rewinding long after reaching maximum cooling.
        debugStepOffset = targetCooling - ElapsedClimateSteps;
        ApplyClimate(targetCooling);
    }

    private void ApplyClimate(int targetCooling)
    {
        int change = appliedCooling - targetCooling;
        SurfaceLayer surface = Find.WorldGrid.Surface;
        foreach (Tile tile in surface.Tiles)
        {
            tile.temperature += change;
            MinTemperature(tile) = null;
            MaxTemperature(tile) = null;
        }
        // The game serializes tile temperatures. Only apply the difference from the saved cooling.
        appliedCooling = targetCooling;
        Find.World.tileTemperatures.ClearCaches();

        List<BiomeDef> candidates = DefDatabase<BiomeDef>.AllDefsListForReading.FindAll(biome =>
            biome.implemented && biome.generatesNaturally && biome.Worker.CanPlaceOnLayer(biome, surface));
        bool biomesChanged = false;
        foreach (Tile tile in surface.Tiles)
        {
            BiomeDef biome = ClimateBiome(tile, candidates);
            if (biome != tile.PrimaryBiome)
            {
                tile.PrimaryBiome = biome;
                biomesChanged = true;
            }
        }

        Find.WorldPathGrid.RecalculateLayerPerceivedPathCosts(surface);
        if (biomesChanged)
        {
            RefreshMixedBiomes(surface);
            surface.FastTileFinder.DirtyCache();
            surface.SetAllLayersDirty();
        }
    }

    private static BiomeDef ClimateBiome(Tile tile, List<BiomeDef> candidates)
    {
        BiomeDef best = tile.PrimaryBiome;
        if (!best.generatesNaturally)
            return best;

        float bestScore = float.NegativeInfinity;
        foreach (BiomeDef candidate in candidates)
        {
            float score = candidate.Worker.GetScore(candidate, tile, tile.tile);
            // Lakes and oceans have the same worker. Retain the current biome on a tie.
            if (score > bestScore || (score == bestScore && candidate == tile.PrimaryBiome))
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    private static void RefreshMixedBiomes(SurfaceLayer surface)
    {
        // Check boundaries after both sides have their new primary biome.
        foreach (Tile tile in surface.Tiles)
        {
            IList<TileMutatorDef> mutators = tile.Mutators;
            for (int i = mutators.Count - 1; i >= 0; i--)
            {
                TileMutatorDef mutator = mutators[i];
                if (mutator.Worker is TileMutatorWorker_MixedBiome mixed)
                {
                    HasSecondaryBiome(tile) = null;
                    if (!mixed.IsValidTile(tile.tile, surface))
                        tile.RemoveMutator(mutator);
                }
            }
        }
    }
}
