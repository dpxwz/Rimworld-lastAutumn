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
    public readonly float HalfAngleDegrees;

    public SearchSightSource(
        Pawn pawn,
        float radius,
        float halfAngleDegrees = SearchVisionOverlayUtility.DefaultVisionHalfAngleDegrees)
    {
        Pawn = pawn;
        Radius = radius;
        HalfAngleDegrees = halfAngleDegrees;
    }
}

internal interface ISearchVisionProvider
{
    void CollectActiveSightSources(Map map, List<SearchSightSource> results);
}

internal static class SearchVisionOverlayUtility
{
    // Forward 120-degree vision cone (±60 degrees around pawn.Rotation).
    internal const float DefaultVisionHalfAngleDegrees = 60f;
    internal const float StealthCoatSpotRadius = 6f;
    private const float AngleCosEpsilon = 1e-5f;

    internal static bool IsWearingStealthCoat(Pawn pawn)
    {
        ThingDef stealthCoatDef = LastAutumnDefs.LastAutumn_RatkinGuerrillaStealthCoat;
        List<Apparel> worn = pawn?.apparel?.WornApparel;
        if (stealthCoatDef == null || worn == null)
            return false;

        for (int i = 0; i < worn.Count; i++)
        {
            if (worn[i]?.def == stealthCoatDef)
                return true;
        }

        return false;
    }

    internal static float ResolveSpotRadiusForPawn(Pawn targetPawn, float defaultRadius)
    {
        if (defaultRadius <= 0f)
            return 0f;

        return IsWearingStealthCoat(targetPawn)
            ? Mathf.Min(defaultRadius, StealthCoatSpotRadius)
            : defaultRadius;
    }

    internal static bool CanPawnSeePawn(
        Pawn viewer,
        Map map,
        Pawn target,
        float defaultRadius,
        float halfAngleDegrees = DefaultVisionHalfAngleDegrees)
    {
        if (target == null || !target.Spawned || target.Map != map || target.IsPsychologicallyInvisible())
            return false;

        float effectiveRadius = ResolveSpotRadiusForPawn(target, defaultRadius);
        return CanPawnSeeCell(viewer, map, target.Position, effectiveRadius, halfAngleDegrees);
    }

    internal static bool CanPawnSee(Pawn pawn, Map map) =>
        pawn != null &&
        pawn.Spawned &&
        pawn.Map == map &&
        !pawn.Downed &&
        !pawn.Dead &&
        !pawn.InMentalState &&
        pawn.Awake();

    internal static Rot4 ResolveFacing(Pawn pawn)
    {
        Rot4 rot = pawn?.Rotation ?? Rot4.South;
        return rot.IsValid ? rot : Rot4.South;
    }

    internal static float ComputeCosHalfAngle(float halfAngleDegrees)
    {
        if (halfAngleDegrees >= 180f)
            return -1f;
        if (halfAngleDegrees <= 0f)
            return 1f;
        if (Mathf.Approximately(halfAngleDegrees, 90f))
            return 0f;
        return Mathf.Cos(halfAngleDegrees * Mathf.Deg2Rad);
    }

    internal static bool IsOffsetInVisionCone(int dx, int dz, int distSq, IntVec3 facingDir, float cosHalfAngle)
    {
        if (dx == 0 && dz == 0)
            return true;

        if (cosHalfAngle <= -1f + AngleCosEpsilon)
            return true;

        int forward = dx * facingDir.x + dz * facingDir.z;
        float forwardSq = (float)forward * forward;
        float rhs = cosHalfAngle * cosHalfAngle * distSq;

        if (cosHalfAngle >= 0f)
        {
            if (forward < 0)
                return false;
            if (cosHalfAngle > AngleCosEpsilon && forward == 0)
                return false;
            return forwardSq >= rhs - AngleCosEpsilon;
        }

        if (forward >= 0)
            return true;

        return forwardSq <= rhs + AngleCosEpsilon;
    }

    internal static bool CanPawnSeeCell(
        Pawn pawn,
        Map map,
        IntVec3 targetCell,
        float radius,
        float halfAngleDegrees = DefaultVisionHalfAngleDegrees)
    {
        if (!CanPawnSee(pawn, map) || radius <= 0f || !targetCell.InBounds(map))
            return false;

        IntVec3 origin = pawn.Position;
        if (!origin.InBounds(map))
            return false;

        int dx = targetCell.x - origin.x;
        int dz = targetCell.z - origin.z;
        int distSq = dx * dx + dz * dz;
        if (distSq > radius * radius)
            return false;

        IntVec3 facingDir = ResolveFacing(pawn).FacingCell;
        float cosHalfAngle = ComputeCosHalfAngle(halfAngleDegrees);
        if (!IsOffsetInVisionCone(dx, dz, distSq, facingDir, cosHalfAngle))
            return false;

        return GenSight.LineOfSight(origin, targetCell, map, skipFirstCell: true);
    }

    internal static void CollectLordPawns(
        Lord lord,
        Map map,
        float radius,
        List<SearchSightSource> results,
        float halfAngleDegrees = DefaultVisionHalfAngleDegrees)
    {
        if (lord?.ownedPawns == null || map == null || radius <= 0f || results == null)
            return;

        List<Pawn> pawns = lord.ownedPawns;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (CanPawnSee(pawn, map))
                results.Add(new SearchSightSource(pawn, radius, halfAngleDegrees));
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

            IntVec3 facingDir = SearchVisionOverlayUtility.ResolveFacing(source.Pawn).FacingCell;
            float cosHalfAngle = SearchVisionOverlayUtility.ComputeCosHalfAngle(source.HalfAngleDegrees);

            int minX = Mathf.Max(0, origin.x - intRadius);
            int maxX = Mathf.Min(mapSizeX - 1, origin.x + intRadius);
            int minZ = Mathf.Max(0, origin.z - intRadius);
            int maxZ = Mathf.Min(mapSizeZ - 1, origin.z + intRadius);

            if (cosHalfAngle >= 0f)
            {
                if (facingDir.x > 0)
                    minX = Mathf.Max(minX, origin.x);
                else if (facingDir.x < 0)
                    maxX = Mathf.Min(maxX, origin.x);

                if (facingDir.z > 0)
                    minZ = Mathf.Max(minZ, origin.z);
                else if (facingDir.z < 0)
                    maxZ = Mathf.Min(maxZ, origin.z);
            }

            for (int z = minZ; z <= maxZ; z++)
            {
                int dz = z - origin.z;
                int dzSq = dz * dz;
                for (int x = minX; x <= maxX; x++)
                {
                    int dx = x - origin.x;
                    int distSq = dx * dx + dzSq;
                    if (distSq > radiusSq)
                        continue;

                    if (!SearchVisionOverlayUtility.IsOffsetInVisionCone(dx, dz, distSq, facingDir, cosHalfAngle))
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
