using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace LastAutumn;

internal readonly struct SearchSightSource
{
    public readonly Pawn Pawn;
    public readonly float Radius;

    public SearchSightSource(Pawn pawn, float radius)
    {
        Pawn = pawn;
        Radius = radius;
    }
}

internal interface ISearchVisionProvider
{
    void CollectActiveSightSources(Map map, List<SearchSightSource> results);
}

internal static class SearchVisionOverlayUtility
{
    internal static bool CanPawnSee(Pawn pawn, Map map) =>
        pawn != null &&
        pawn.Spawned &&
        pawn.Map == map &&
        !pawn.Downed &&
        !pawn.Dead &&
        !pawn.InMentalState &&
        pawn.Awake();

    internal static void CollectLordPawns(Lord lord, Map map, float radius, List<SearchSightSource> results)
    {
        if (lord?.ownedPawns == null || map == null || radius <= 0f || results == null)
            return;

        List<Pawn> pawns = lord.ownedPawns;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (CanPawnSee(pawn, map))
                results.Add(new SearchSightSource(pawn, radius));
        }
    }
}

public sealed class MapComponent_SearchVisionOverlay : MapComponent
{
    private const int MaxCellsPerMesh = 16000;
    private const int FillRenderQueue = 3600;
    private const int EdgeRenderQueue = 3605;
    private const int PausedRecomputeFrameInterval = 15;

    private static readonly Color FillColor = new Color(0.95f, 0.24f, 0.18f, 0.16f);
    private static readonly Color EdgeColor = new Color(1.00f, 0.34f, 0.24f, 0.72f);
    private static Material fillMaterial;

    private readonly List<SearchSightSource> activeSources = new();
    private readonly List<IntVec3> visibleCells = new();
    private readonly List<Mesh> meshes = new();
    private readonly List<Vector3> verts = new();
    private readonly List<int> tris = new();

    private int[] seenStamp;
    private int currentStamp;
    private int lastComputedTick = -1;
    private int lastComputedFrame = -1;
    private ulong lastGeometryHash;
    private int lastMeshCellCount = -1;
    private int activeMeshCount;

    public MapComponent_SearchVisionOverlay(Map map) : base(map)
    {
    }

    public override void MapComponentDraw()
    {
        if (map == null || Find.CurrentMap != map || map.lordManager?.lords == null)
            return;

        int ticksGame = Find.TickManager?.TicksGame ?? 0;
        int frameCount = Time.frameCount;

        bool needsRecompute =
            lastComputedTick != ticksGame ||
            lastComputedFrame < 0 ||
            frameCount - lastComputedFrame >= PausedRecomputeFrameInterval;

        if (needsRecompute)
        {
            lastComputedTick = ticksGame;
            lastComputedFrame = frameCount;
            RecomputeVisibleCells();
        }

        if (visibleCells.Count == 0)
            return;

        Material mat = EnsureFillMaterial();
        if (mat != null)
        {
            for (int i = 0; i < activeMeshCount; i++)
                GenDraw.DrawMeshNowOrLater(meshes[i], Vector3.zero, Quaternion.identity, mat, drawNow: false);
        }

        GenDraw.DrawFieldEdges(visibleCells, EdgeColor, renderQueue: EdgeRenderQueue);
    }

    public override void MapRemoved()
    {
        base.MapRemoved();
        for (int i = 0; i < meshes.Count; i++)
        {
            if (meshes[i] != null)
                UnityEngine.Object.Destroy(meshes[i]);
        }

        meshes.Clear();
        visibleCells.Clear();
        activeSources.Clear();
        activeMeshCount = 0;
    }

    private void RecomputeVisibleCells()
    {
        activeSources.Clear();
        List<Lord> lords = map.lordManager.lords;
        for (int i = 0; i < lords.Count; i++)
        {
            if (lords[i]?.LordJob is ISearchVisionProvider provider)
                provider.CollectActiveSightSources(map, activeSources);
        }

        if (activeSources.Count == 0)
        {
            visibleCells.Clear();
            activeMeshCount = 0;
            lastMeshCellCount = 0;
            lastGeometryHash = 0;
            return;
        }

        CellIndices indices = map.cellIndices;
        int numCells = indices.NumGridCells;
        if (seenStamp == null || seenStamp.Length != numCells)
        {
            seenStamp = new int[numCells];
            currentStamp = 0;
        }

        currentStamp++;
        if (currentStamp == int.MaxValue)
        {
            Array.Clear(seenStamp, 0, seenStamp.Length);
            currentStamp = 1;
        }

        visibleCells.Clear();
        ulong hash = 14695981039346656037UL;
        int mapSizeX = map.Size.x;
        int mapSizeZ = map.Size.z;

        for (int s = 0; s < activeSources.Count; s++)
        {
            SearchSightSource source = activeSources[s];
            IntVec3 origin = source.Pawn.Position;
            if (!origin.InBounds(map))
                continue;

            float radius = source.Radius;
            float radiusSq = radius * radius;
            int intRadius = Mathf.FloorToInt(radius);

            int minX = Mathf.Max(0, origin.x - intRadius);
            int maxX = Mathf.Min(mapSizeX - 1, origin.x + intRadius);
            int minZ = Mathf.Max(0, origin.z - intRadius);
            int maxZ = Mathf.Min(mapSizeZ - 1, origin.z + intRadius);

            for (int z = minZ; z <= maxZ; z++)
            {
                int dz = z - origin.z;
                int dzSq = dz * dz;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - origin.x;
                    if (dx * dx + dzSq > radiusSq)
                        continue;

                    int idx = indices.CellToIndex(x, z);
                    if (seenStamp[idx] == currentStamp)
                        continue;

                    var cell = new IntVec3(x, 0, z);
                    if (cell.Fogged(map))
                        continue;

                    if (cell != origin && !cell.CanBeSeenOverFast(map))
                        continue;

                    if (!GenSight.LineOfSight(origin, cell, map, skipFirstCell: true))
                        continue;

                    seenStamp[idx] = currentStamp;
                    visibleCells.Add(cell);
                    hash ^= (ulong)(uint)idx;
                    hash *= 1099511628211UL;
                }
            }
        }

        if (visibleCells.Count == 0)
        {
            activeMeshCount = 0;
            lastMeshCellCount = 0;
            lastGeometryHash = 0;
            return;
        }

        if (visibleCells.Count != lastMeshCellCount || hash != lastGeometryHash)
        {
            lastMeshCellCount = visibleCells.Count;
            lastGeometryHash = hash;
            RebuildFillMeshes();
        }
    }

    private void RebuildFillMeshes()
    {
        float y = AltitudeLayer.MapDataOverlay.AltitudeFor();
        int total = visibleCells.Count;
        int meshIndex = 0;
        int offset = 0;

        while (offset < total)
        {
            int batchCount = Mathf.Min(MaxCellsPerMesh, total - offset);
            Mesh mesh = GetOrCreateMesh(meshIndex);
            mesh.Clear();
            verts.Clear();
            tris.Clear();

            int neededVerts = batchCount * 4;
            if (verts.Capacity < neededVerts)
                verts.Capacity = neededVerts;
            int neededTris = batchCount * 6;
            if (tris.Capacity < neededTris)
                tris.Capacity = neededTris;

            for (int i = 0; i < batchCount; i++)
            {
                IntVec3 cell = visibleCells[offset + i];
                int baseVert = i * 4;
                verts.Add(new Vector3(cell.x, y, cell.z));
                verts.Add(new Vector3(cell.x, y, cell.z + 1));
                verts.Add(new Vector3(cell.x + 1, y, cell.z + 1));
                verts.Add(new Vector3(cell.x + 1, y, cell.z));

                tris.Add(baseVert);
                tris.Add(baseVert + 1);
                tris.Add(baseVert + 2);
                tris.Add(baseVert);
                tris.Add(baseVert + 2);
                tris.Add(baseVert + 3);
            }

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            meshIndex++;
            offset += batchCount;
        }

        activeMeshCount = meshIndex;
        for (int i = activeMeshCount; i < meshes.Count; i++)
            meshes[i].Clear();
    }

    private Mesh GetOrCreateMesh(int index)
    {
        while (meshes.Count <= index)
        {
            meshes.Add(new Mesh { name = "LastAutumn_SearchVisionOverlay" });
        }
        return meshes[index];
    }

    private static Material EnsureFillMaterial()
    {
        if (fillMaterial == null)
        {
            fillMaterial = SolidColorMaterials.NewSolidColorMaterial(FillColor, ShaderDatabase.SolidColor);
            if (fillMaterial != null)
                fillMaterial.renderQueue = FillRenderQueue;
        }
        return fillMaterial;
    }
}
