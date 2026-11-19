using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class WorldClimateRendering
{
    private static readonly List<PlanetTile> Neighbors = new List<PlanetTile>(8);

    static WorldClimateRendering()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(WorldClimateRendering)).Patch();
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorldDrawLayer_Terrain), "GetLandmarkRotationIncrements")]
    private static bool RotateCoastalLandmark(Tile tile, PlanetLayer layer, Landmark landmark, ref int __result)
    {
        if (layer is not SurfaceLayer)
            return true;

        layer.GetTileNeighbors(tile.tile, Neighbors);
        foreach (PlanetTile neighbor in Neighbors)
        {
            if (LandmarkDef.IsValidRotatableNeighbour(layer[neighbor].PrimaryBiome, landmark.def.coastRotateMode))
                return true;
        }

        // A biome change can remove the coastline. Keep the landmark at its default rotation.
        __result = 0;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorldDrawLayer), "RegenerateWorldMeshColliders")]
    private static void ClearUnusedTerrainMeshes(WorldDrawLayer __instance, List<LayerSubMesh> ___subMeshes)
    {
        if (__instance is not WorldDrawLayer_Terrain)
            return;

        // The game reuses submeshes and only uploads those with new geometry. Remove any old
        // triangles from the unused meshes before they become colliders with no tile mapping.
        foreach (LayerSubMesh subMesh in ___subMeshes)
        {
            if (!subMesh.finalized && subMesh.mesh.vertexCount > 0)
                subMesh.mesh.Clear();
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorldRenderer), nameof(WorldRenderer.RegenerateLayersIfDirtyInLongEvent))]
    private static bool QueueRegeneration(bool ___asynchronousRegenerationActive, ref bool __result)
    {
        if (!___asynchronousRegenerationActive)
            return true;

        __result = true;
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorldRenderer), nameof(WorldRenderer.DrawWorldLayers))]
    private static bool DrawRebuiltLayers(bool ___asynchronousRegenerationActive) => !___asynchronousRegenerationActive;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorldRenderer), nameof(WorldRenderer.GetTileFromRayHit))]
    private static bool RaycastRebuiltLayers(bool ___asynchronousRegenerationActive, ref PlanetTile __result)
    {
        if (!___asynchronousRegenerationActive)
            return true;

        __result = PlanetTile.Invalid;
        return false;
    }
}
