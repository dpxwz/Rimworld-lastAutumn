using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

public sealed class GameCondition_IceAge : GameCondition
{
    public override string Description => base.Description.Formatted(
        (-(float)Current.Game.GetComponent<IceAgeClimate>().AppliedCooling).ToStringTemperatureOffset("F0"));
}

public sealed class IceAgeClimate : GameComponent
{
    private const int TicksPerDegree = 2 * GenDate.TicksPerDay;
    private const int MaximumCooling = 100;

    // RimWorld caches these values on the tile without a public invalidation method.
    private static readonly AccessTools.FieldRef<Tile, float?> MinTemperature =
        AccessTools.FieldRefAccess<Tile, float?>("cachedMinTemp");
    private static readonly AccessTools.FieldRef<Tile, float?> MaxTemperature =
        AccessTools.FieldRefAccess<Tile, float?>("cachedMaxTemp");
    private static readonly AccessTools.FieldRef<Tile, bool?> HasSecondaryBiome =
        AccessTools.FieldRefAccess<Tile, bool?>("tmpHasSecondaryBiome");

    private bool enabled;
    private int appliedCooling;

    public IceAgeClimate(Game game)
    {
    }

    internal int AppliedCooling => appliedCooling;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref appliedCooling, "appliedCooling", 0);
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
        int targetCooling = Math.Min(Find.TickManager.TicksGame / TicksPerDegree, MaximumCooling);
        int decrease = targetCooling - appliedCooling;
        if (decrease <= 0)
            return;

        SurfaceLayer surface = Find.WorldGrid.Surface;
        foreach (Tile tile in surface.Tiles)
        {
            tile.temperature -= decrease;
            MinTemperature(tile) = null;
            MaxTemperature(tile) = null;
        }
        // The game serializes tile temperatures. Only apply the missing degrees after loading.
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
