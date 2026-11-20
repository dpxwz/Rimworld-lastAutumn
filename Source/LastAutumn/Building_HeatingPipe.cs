using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class HeatingPipeGraphic : DefModExtension
{
    public string verticalTexture;

    private Material vertical;

    internal Material Vertical => vertical ??= MaterialPool.MatFrom(verticalTexture, ShaderDatabase.Cutout);
}

public sealed class Building_HeatingPipe : Building_HeatingNode
{
    // UV rectangles for the north, east, south and west halves of the straight pipe textures.
    private static readonly Vector2[][] SegmentUvs =
    {
        QuadUvs(0f, 0.5f, 1f, 1f),
        QuadUvs(0.5f, 0f, 1f, 1f),
        QuadUvs(0f, 0f, 1f, 0.5f),
        QuadUvs(0f, 0f, 0.5f, 1f)
    };

    public override void Print(SectionLayer layer)
    {
        HeatingPipeGraphic graphics = def.GetModExtension<HeatingPipeGraphic>();
        if (graphics == null)
        {
            base.Print(layer);
            return;
        }

        Vector3 center = this.TrueCenter();
        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        bool hasLink = false;
        for (int side = 0; side < GenAdj.CardinalDirections.Length; side++)
        {
            IntVec3 step = GenAdj.CardinalDirections[side];
            IntVec3 neighbour = Position + step;
            if (!network.HasPipeCell(neighbour))
                continue;

            bool vertical = step.x == 0;
            Vector3 segmentCenter = center + new Vector3(step.x * 0.25f, vertical ? 0.0005f : 0f, step.z * 0.25f);
            Vector2 size = vertical ? new Vector2(1f, 0.5f) : new Vector2(0.5f, 1f);
            Material material = vertical ? graphics.Vertical : Graphic.MatSingle;
            Printer_Plane.PrintPlane(layer, segmentCenter, size, material, uvs: SegmentUvs[side], topVerticesAltitudeBias: 0f);
            hasLink = true;
        }

        if (!hasLink)
            base.Print(layer);
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        string status = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this);
        return string.IsNullOrEmpty(details) ? status : details + "\n" + status;
    }

    private static Vector2[] QuadUvs(float left, float bottom, float right, float top) => new Vector2[]
    {
        new Vector2(left, bottom), new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom)
    };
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

            if (thingClass == typeof(Building_HeatingPipe))
                return new AcceptanceReport("LastAutumn_PipeAlreadyPresent".Translate());

            if (typeof(Building_HeatingNode).IsAssignableFrom(thingClass))
                return new AcceptanceReport("LastAutumn_HeatingNodeAlreadyPresent".Translate());
        }

        return AcceptanceReport.WasAccepted;
    }
}
