using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class SectionLayer_DeepSnow : SectionLayer
{
    private static readonly Material DeepSnowMat;

    private readonly float[] adjDepthTmp = new float[9];
    private readonly float[] adjExtremeTmp = new float[9];

    static SectionLayer_DeepSnow()
    {
        Shader shader = ShaderDatabase.LoadShader("LastAutumn_DeepSnow") ?? ShaderDatabase.Transparent;
        DeepSnowMat = new Material(shader) { color = Color.white };
    }

    public override bool Visible => DebugViewSettings.drawSnow;

    public SectionLayer_DeepSnow(Section section) : base(section)
    {
        relevantChangeTypes = MapMeshFlagDefOf.Snow;
    }

    public override void Regenerate()
    {
        MapComponent_DeepSnow deepSnow = Map.GetComponent<MapComponent_DeepSnow>();
        LayerSubMesh subMesh = GetSubMesh(DeepSnowMat);

        if (deepSnow == null || !deepSnow.HasAnyExtraSnow)
        {
            subMesh.disabled = true;
            return;
        }

        CellRect cellRect = section.CellRect;
        float[] rawGrid = deepSnow.RawGrid;
        CellIndices cellIndices = Map.cellIndices;

        // Fast-skip sections with no extra snow inside or adjacent to their bounds.
        CellRect checkRect = cellRect.ExpandedBy(1);
        checkRect.ClipInsideMap(Map);
        bool anyInSection = false;
        for (int x = checkRect.minX; x <= checkRect.maxX && !anyInSection; x++)
        {
            for (int z = checkRect.minZ; z <= checkRect.maxZ; z++)
            {
                if (rawGrid[cellIndices.CellToIndex(x, z)] > 0.001f)
                {
                    anyInSection = true;
                    break;
                }
            }
        }

        if (!anyInSection)
        {
            subMesh.disabled = true;
            return;
        }

        if (subMesh.mesh.vertexCount == 0)
        {
            SectionLayerGeometryMaker_Solid.MakeBaseGeometry(section, subMesh, AltitudeLayer.Terrain);
        }

        subMesh.Clear(MeshParts.Colors);

        List<List<int>> vertexWeights = SectionLayer_Snow.vertexWeights;
        bool hasVisibleVertex = false;

        for (int x = cellRect.minX; x <= cellRect.maxX; x++)
        {
            for (int z = cellRect.minZ; z <= cellRect.maxZ; z++)
            {
                float centerDepth = rawGrid[cellIndices.CellToIndex(x, z)];
                for (int k = 0; k < 9; k++)
                {
                    IntVec3 c = new IntVec3(x, 0, z) + GenAdj.AdjacentCellsAndInsideForUV[k];
                    float d = c.InBounds(Map) ? rawGrid[cellIndices.CellToIndex(c)] : centerDepth;
                    adjDepthTmp[k] = d;
                    adjExtremeTmp[k] = Mathf.InverseLerp(
                        MapComponent_DeepSnow.ExtremeSnowThreshold - 0.05f,
                        MapComponent_DeepSnow.ExtremeSnowThreshold + 0.06f,
                        d);
                }

                // Directional snowbank slope: NW top-left light -> SE shadow drop-off.
                // AdjacentCellsAndInsideForUV: 0=S, 1=SW, 2=W, 3=NW, 4=N, 5=NE, 6=E, 7=SE, 8=Center.
                float nw = adjDepthTmp[3] * 0.40f + adjDepthTmp[4] * 0.30f + adjDepthTmp[2] * 0.30f;
                float se = adjDepthTmp[7] * 0.40f + adjDepthTmp[0] * 0.30f + adjDepthTmp[6] * 0.30f;
                byte slopeByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + (se - nw) * 0.72f) * 255f);

                for (int v = 0; v < 9; v++)
                {
                    List<int> weights = vertexWeights[v];
                    int count = weights.Count;
                    float avgDepth = 0f;
                    float avgExtreme = 0f;
                    float avgCoverage = 0f;

                    for (int m = 0; m < count; m++)
                    {
                        int idx = weights[m];
                        float d = adjDepthTmp[idx];
                        avgDepth += d;
                        avgExtreme += adjExtremeTmp[idx];
                        if (d >= MapComponent_DeepSnow.HeavySnowThreshold * 0.5f)
                            avgCoverage += Mathf.InverseLerp(0.01f, MapComponent_DeepSnow.HeavySnowThreshold + 0.08f, d);
                    }

                    float invCount = 1f / count;
                    avgDepth *= invCount;
                    avgExtreme *= invCount;
                    avgCoverage *= invCount;

                    if (avgCoverage > 0.01f)
                        hasVisibleVertex = true;

                    subMesh.colors.Add(new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(avgDepth) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(avgExtreme) * 255f),
                        slopeByte,
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(avgCoverage) * 255f)));
                }
            }
        }

        if (hasVisibleVertex)
        {
            subMesh.disabled = false;
            subMesh.FinalizeMesh(MeshParts.Colors);
        }
        else
        {
            subMesh.disabled = true;
        }
    }
}
