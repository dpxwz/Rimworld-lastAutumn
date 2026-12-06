using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class HeatingPipeGraphic : DefModExtension
{
    public string verticalTexture;
    public string junctionTexturePrefix;

    private Material vertical;
    private readonly Material[] junctions = new Material[16];
    // Mask bits, from low to high, are north, east, south and west.
    private static readonly string[] JunctionSuffix =
    {
        null, null, null, "NE", null, null, "ES", "NES",
        null, "NW", null, "NEW", "SW", "NSW", "ESW", "NESW"
    };

    private static readonly IntVec3[] Directions = { IntVec3.North, IntVec3.East, IntVec3.South, IntVec3.West };
    // UV rectangles for the north, east, south and west halves of the straight pipe textures.
    private static readonly Vector2[][] SegmentUvs =
    {
        QuadUvs(0f, 0.5f, 1f, 1f),
        QuadUvs(0.5f, 0f, 1f, 1f),
        QuadUvs(0f, 0f, 1f, 0.5f),
        QuadUvs(0f, 0f, 0.5f, 1f)
    };

    internal Material Vertical => vertical ??= MaterialPool.MatFrom(verticalTexture, ShaderDatabase.Cutout);

    internal Material Junction(int mask) => junctions[mask] ??=
        MaterialPool.MatFrom(junctionTexturePrefix + JunctionSuffix[mask], ShaderDatabase.Cutout);

    internal static bool TryPrintPipe(Building_HeatingNode pipe, SectionLayer layer)
    {
        HeatingPipeGraphic graphics = pipe.def.GetModExtension<HeatingPipeGraphic>();
        if (graphics == null)
            return false;

        Vector3 center = pipe.TrueCenter();
        HeatingNetwork network = pipe.Map.GetComponent<HeatingNetwork>();
        int mask = 0;
        int lastSide = 0;
        for (int side = 0; side < Directions.Length; side++)
        {
            if (network.HasPipeAt(pipe.Position + Directions[side]))
            {
                mask |= 1 << side;
                lastSide = side;
            }
        }

        if (mask == 0)
            return false;

        if (mask == (1 << lastSide))
        {
            IntVec3 step = Directions[lastSide];
            bool vertical = step.x == 0;
            Vector3 segmentCenter = center + new Vector3(step.x * 0.25f, 0f, step.z * 0.25f);
            Vector2 size = vertical ? new Vector2(1f, 0.5f) : new Vector2(0.5f, 1f);
            Printer_Plane.PrintPlane(layer, segmentCenter, size, vertical ? graphics.Vertical : pipe.Graphic.MatSingle,
                uvs: SegmentUvs[lastSide], topVerticesAltitudeBias: 0f);
            return true;
        }

        Material material = mask switch
        {
            0b0101 => graphics.Vertical,
            0b1010 => pipe.Graphic.MatSingle,
            _ => graphics.Junction(mask)
        };
        Printer_Plane.PrintPlane(layer, center, Vector2.one, material, topVerticesAltitudeBias: 0f);
        return true;
    }

    private static Vector2[] QuadUvs(float left, float bottom, float right, float top) => new Vector2[]
    {
        new Vector2(left, bottom), new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom)
    };
}

public sealed class Building_HeatingPipe : Building_HeatingNode, IHeatingPipe
{
    public override void Print(SectionLayer layer)
    {
        if (!HeatingPipeGraphic.TryPrintPipe(this, layer))
            base.Print(layer);
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        string status = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this, includeComposition: true);
        return string.IsNullOrEmpty(details) ? status : details + "\n" + status;
    }
}

public sealed class PlaceWorker_HeatingPipe : PlaceWorker
{
    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        foreach (Thing existing in loc.GetThingList(map))
        {
            if (existing == thingToIgnore || existing == thing)
                continue;

            if (GenConstruct.BuiltDefOf(existing.def) is not ThingDef { thingClass: var thingClass })
                continue;

            if (typeof(IHeatingPipe).IsAssignableFrom(thingClass))
                return new AcceptanceReport("LastAutumn_PipeAlreadyPresent".Translate());

            if (typeof(Building_HeatingNode).IsAssignableFrom(thingClass))
                return new AcceptanceReport("LastAutumn_HeatingNodeAlreadyPresent".Translate());
        }

        return AcceptanceReport.WasAccepted;
    }
}
