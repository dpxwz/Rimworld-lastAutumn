using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class SectionLayer_HeatingOverlay : SectionLayer
{
    private static readonly Material PipeMaterial;
    private static readonly Material PortMaterial;

    static SectionLayer_HeatingOverlay()
    {
        PipeMaterial = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.25f, 0.85f, 1f));
        PortMaterial = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(1f, 0.75f, 0.32f));
    }

    public SectionLayer_HeatingOverlay(Section section) : base(section)
    {
        relevantChangeTypes = (ulong)MapMeshFlagDefOf.Buildings | MapMeshFlagDefOf.FogOfWar;
    }

    public override void DrawLayer()
    {
        Designator designator = Find.DesignatorManager.SelectedDesignator;
        if (Map.GetComponent<HeatingNetwork>().ShowOverlay || designator is Designator_DeconstructHeatingPipe ||
            designator is Designator_Build { PlacingDef: ThingDef def } && typeof(Building_HeatingNode).IsAssignableFrom(def.thingClass))
        {
            base.DrawLayer();
        }
    }

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        foreach (IntVec3 cell in section.CellRect)
        {
            if (!network.HasPortAt(cell) || cell.Fogged(Map))
                continue;

            bool pipe = network.HasPipeAt(cell);
            Vector3 center = cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MapDataOverlay);
            bool linked = false;
            foreach (IntVec3 step in GenAdj.CardinalDirections)
            {
                IntVec3 neighbor = cell + step;
                bool hasLink = pipe ? network.HasPortAt(neighbor) : network.HasPipeAt(neighbor);
                if (!hasLink || neighbor.Fogged(Map))
                    continue;

                Vector3 midpoint = center + new Vector3(step.x * 0.25f, 0f, step.z * 0.25f);
                Vector2 size = step.x == 0 ? new Vector2(0.13f, 0.5f) : new Vector2(0.5f, 0.13f);
                Printer_Plane.PrintPlane(this, midpoint, size, PipeMaterial, topVerticesAltitudeBias: 0f);
                linked = true;
            }

            if (pipe || linked)
            {
                bool device = network.HasDeviceAt(cell);
                Vector3 marker = center + new Vector3(0f, 0.001f, 0f);
                float width = device ? 0.31f : 0.23f;
                Printer_Plane.PrintPlane(this, marker, new Vector2(width, width), device ? PortMaterial : PipeMaterial,
                    topVerticesAltitudeBias: 0f);
            }
        }
        FinalizeMesh(MeshParts.All);
    }
}

public sealed class Designator_DeconstructHeatingPipe : Designator_Deconstruct
{
    public Designator_DeconstructHeatingPipe()
    {
        defaultLabel = "LastAutumn_RemoveHeatingPipe".Translate();
        defaultDesc = "LastAutumn_RemoveHeatingPipeDesc".Translate();
        hotKey = null;
    }

    public override bool Visible => Find.CurrentMap?.GetComponent<HeatingNetwork>().PipeCount > 0;

    public override AcceptanceReport CanDesignateThing(Thing thing) =>
        thing is Building_HeatingPipe ? base.CanDesignateThing(thing) : AcceptanceReport.WasRejected;
}
