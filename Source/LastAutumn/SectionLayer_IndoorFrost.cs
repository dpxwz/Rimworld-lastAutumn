using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class SectionLayer_IndoorFrost : SectionLayer
{
    private static readonly Material Floor = new(ShaderDatabase.LoadShader("LastAutumn_IndoorFrost"))
        { color = Color.white };
    private static readonly Material Ice = new(ShaderDatabase.LoadShader("LastAutumn_IndoorIcicles"))
        { color = Color.white };
    private const int Side = Section.Size + 1;
    private readonly int sx, sz;
    private MapComponent_IndoorFrost frost;
    private byte[] distances;
    private Color32[] corners;

    public SectionLayer_IndoorFrost(Section section) : base(section)
    {
        sx = section.botLeft.x / Section.Size;
        sz = section.botLeft.z / Section.Size;
        relevantChangeTypes = (ulong)MapMeshFlagDefOf.Buildings | MapMeshFlagDefOf.FogOfWar;
    }

    // Only rebuild visible sections. Geometry changes invalidate the wall field,
    // temperature changes reuse it.
    public override void Regenerate()
    {
        frost = Map.GetComponent<MapComponent_IndoorFrost>();
        // A wall up to four tiles outside our section can change the edge samples.
        for (int x = Mathf.Max(0, sx - 1); x <= Mathf.Min(sx + 1, frost.Changed.GetLength(0) - 1); x++)
        for (int z = Mathf.Max(0, sz - 1); z <= Mathf.Min(sz + 1, frost.Changed.GetLength(1) - 1); z++)
        {
            frost.WallsChanged[x, z] = true;
            frost.Changed[x, z] = true;
        }
    }

    public override void DrawLayer()
    {
        frost ??= Map.GetComponent<MapComponent_IndoorFrost>();
        if (frost.Changed[sx, sz])
        {
            frost.Changed[sx, sz] = false;
            if (frost.WallsChanged[sx, sz])
            {
                frost.WallsChanged[sx, sz] = false;
                distances = null;
            }
            if (frost.FrozenCells[sx, sz] != 0) Rebuild();
            else ClearSubMeshes(MeshParts.All);
        }
        base.DrawLayer();
    }

    private bool Wall(IntVec3 c) => c.InBounds(Map) &&
        c.GetEdifice(Map)?.def.building?.supportsWallAttachments == true;

    private int Index(int x, int z) => x - section.botLeft.x + (z - section.botLeft.z) * Side;

    private void CacheWalls()
    {
        distances = new byte[Side * Side];
        System.Array.Fill(distances, (byte)255);
        CellRect rect = section.CellRect;
        CellRect search = rect.ExpandedBy(4);
        search.ClipInsideMap(Map);
        foreach (IntVec3 w in search)
        {
            if (!Wall(w)) continue;
            // Distance to the wall footprint, capped at four tiles.
            for (int z = Mathf.Max(rect.minZ, w.z - 3); z <= Mathf.Min(rect.maxZ + 1, w.z + 4); z++)
            for (int x = Mathf.Max(rect.minX, w.x - 3); x <= Mathf.Min(rect.maxX + 1, w.x + 4); x++)
            {
                int dx = Mathf.Max(0, Mathf.Abs(2 * (x - w.x) - 1) - 1);
                int dz = Mathf.Max(0, Mathf.Abs(2 * (z - w.z) - 1) - 1);
                int i = Index(x, z);
                distances[i] = (byte)Mathf.Min(distances[i], Mathf.RoundToInt(31.875f * Mathf.Sqrt(dx * dx + dz * dz)));
            }
        }
    }

    private Color32 Corner(int x, int z)
    {
        int i = Index(x, z);
        if (corners[i].a != 0) return corners[i];
        int sum = 0, count = 0;
        for (int dx = -1; dx <= 0; dx++)
        for (int dz = -1; dz <= 0; dz++)
        {
            IntVec3 c = new(x + dx, 0, z + dz);
            if (!c.InBounds(Map)) continue;
            int value = frost.Amount(c);
            if (value == 0) continue;
            sum += value;
            count++;
        }
        return corners[i] = new Color32((byte)(sum * 255 / (count * MapComponent_IndoorFrost.Full)), distances[i], 0, 255);
    }

    private void Rebuild()
    {
        ClearSubMeshes(MeshParts.All);
        LayerSubMesh floor = null, ice = null;
        float y = AltitudeLayer.FloorCoverings.AltitudeFor() + 0.002f;
        foreach (IntVec3 c in section.CellRect)
        {
            int value = frost.Amount(c);
            if (value == 0 || c.Fogged(Map) || !c.Roofed(Map)) continue;
            if (floor == null)
            {
                floor = GetSubMesh(Floor);
                if (distances == null) CacheWalls();
                corners ??= new Color32[Side * Side];
                System.Array.Clear(corners, 0, corners.Length);
            }

            int x = c.x, z = c.z;
            Color32 sw = Corner(x, z), nw = Corner(x, z + 1);
            Color32 ne = Corner(x + 1, z + 1), se = Corner(x + 1, z);
            int middle = (sw.g + nw.g + ne.g + se.g) / 4;
            // A center sample keeps narrow corridors from becoming solid white.
            int start = floor.verts.Count;
            floor.verts.Add(new Vector3(x, y, z));
            floor.verts.Add(new Vector3(x, y, z + 1));
            floor.verts.Add(new Vector3(x + 1, y, z + 1));
            floor.verts.Add(new Vector3(x + 1, y, z));
            floor.verts.Add(new Vector3(x + .5f, y, z + .5f));
            floor.colors.Add(sw);
            floor.colors.Add(nw);
            floor.colors.Add(ne);
            floor.colors.Add(se);
            floor.colors.Add(new Color32((byte)(value * 255 / MapComponent_IndoorFrost.Full),
                (byte)Mathf.Max(32, middle), 0, 255));
            for (int k = 0; k < 4; k++)
            {
                floor.tris.Add(start + k);
                floor.tris.Add(start + (k + 1) % 4);
                floor.tris.Add(start + 4);
            }

            if ((nw.r > 115 || ne.r > 115) && Wall(c + IntVec3.North))
                HangIce(ice ??= GetSubMesh(Ice), c, nw.r, ne.r);
        }
        FinalizeMesh(MeshParts.All);
        RefreshSubMeshBounds();
    }

    // One quad per wall segment. Shared end samples keep the ice lip continuous
    // when a radiator clears just part of a wall, even across section boundaries.
    private static void HangIce(LayerSubMesh mesh, IntVec3 c, byte left, byte right)
    {
        int start = mesh.verts.Count;
        float y = AltitudeLayer.BuildingOnTop.AltitudeFor();
        float top = c.z + 1.055f;
        mesh.verts.Add(new Vector3(c.x, y, top - .75f));
        mesh.verts.Add(new Vector3(c.x, y, top));
        mesh.verts.Add(new Vector3(c.x + 1, y, top));
        mesh.verts.Add(new Vector3(c.x + 1, y, top - .75f));
        mesh.colors.Add(new Color32(left, 255, 0, 255));
        mesh.colors.Add(new Color32(left, 0, 0, 255));
        mesh.colors.Add(new Color32(right, 0, 0, 255));
        mesh.colors.Add(new Color32(right, 255, 0, 255));
        mesh.tris.Add(start);
        mesh.tris.Add(start + 1);
        mesh.tris.Add(start + 2);
        mesh.tris.Add(start);
        mesh.tris.Add(start + 2);
        mesh.tris.Add(start + 3);
    }
}
