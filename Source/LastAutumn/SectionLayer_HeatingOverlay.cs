using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class SectionLayer_HeatingOverlay : SectionLayer
{
    private static readonly Material PipeSurplusMat;
    private static readonly Material PipeDeficitMat;
    private static readonly Material PipeOutageMat;
    private static readonly Material PipeInactiveMat;

    private static readonly Material DeviceSourceActiveMat;
    private static readonly Material DeviceSourceOfflineMat;
    private static readonly Material DeviceSuppliedMat;
    private static readonly Material DeviceInsufficientMat;
    private static readonly Material DeviceCutOffMat;
    private static readonly Material DeviceInactiveMat;
    private static readonly Material DeviceStorageChargingMat;
    private static readonly Material DeviceStorageDischargingMat;
    private static readonly Material DeviceStorageIdleMat;

    static SectionLayer_HeatingOverlay()
    {
        PipeSurplusMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.22f, 0.85f, 1f));
        PipeDeficitMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(1f, 0.62f, 0.14f));
        PipeOutageMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.95f, 0.22f, 0.20f));
        PipeInactiveMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.55f, 0.58f, 0.64f));

        DeviceSourceActiveMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(1f, 0.80f, 0.22f));
        DeviceSourceOfflineMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.76f, 0.22f, 0.20f));
        DeviceSuppliedMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.26f, 0.90f, 0.42f));
        DeviceInsufficientMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(1f, 0.64f, 0.15f));
        DeviceCutOffMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.98f, 0.22f, 0.22f));
        DeviceInactiveMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.58f, 0.60f, 0.66f));
        DeviceStorageChargingMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.24f, 0.78f, 0.96f));
        DeviceStorageDischargingMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(1f, 0.56f, 0.16f));
        DeviceStorageIdleMat = MaterialPool.MatFrom(BaseContent.WhiteTex, ShaderDatabase.Cutout, new Color(0.46f, 0.56f, 0.64f));
    }

    public SectionLayer_HeatingOverlay(Section section) : base(section)
    {
        relevantChangeTypes = (ulong)MapMeshFlagDefOf.Buildings | MapMeshFlagDefOf.FogOfWar;
    }

    public override void DrawLayer()
    {
        if (ShouldShowOverlay(Map))
            base.DrawLayer();
    }

    internal static bool ShouldShowOverlay(Map map)
    {
        if (map == null)
            return false;

        Designator designator = Find.DesignatorManager.SelectedDesignator;
        return map.GetComponent<HeatingNetwork>().ShowOverlay ||
            designator is Designator_DeconstructHeatingPipe ||
            (designator is Designator_Place { PlacingDef: ThingDef def } &&
             typeof(Building_HeatingNode).IsAssignableFrom(def.thingClass));
    }

    public override void Regenerate()
    {
        ClearSubMeshes(MeshParts.All);
        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        foreach (IntVec3 cell in section.CellRect)
        {
            if (!network.HasHeatingNodeAt(cell) || cell.Fogged(Map))
                continue;

            network.GetCellOverlayTones(cell, out OverlayPipeTone pipeTone, out OverlayDeviceTone deviceTone);
            Material pipeMat = MaterialForPipe(pipeTone);

            Vector3 center = cell.ToVector3ShiftedWithAltitude(AltitudeLayer.MapDataOverlay);
            foreach (IntVec3 step in GenAdj.CardinalDirections)
            {
                IntVec3 neighbor = cell + step;
                if (!network.HasHeatingNodeAt(neighbor) || neighbor.Fogged(Map))
                    continue;

                Vector3 midpoint = center + new Vector3(step.x * 0.25f, 0f, step.z * 0.25f);
                Vector2 size = step.x == 0 ? new Vector2(0.13f, 0.5f) : new Vector2(0.5f, 0.13f);
                Printer_Plane.PrintPlane(this, midpoint, size, pipeMat, topVerticesAltitudeBias: 0f);
            }

            bool device = deviceTone != OverlayDeviceTone.None;
            Vector3 marker = center + new Vector3(0f, 0.001f, 0f);
            float width = device ? 0.34f : 0.23f;
            Material markerMat = device ? MaterialForDevice(deviceTone) : pipeMat;
            Printer_Plane.PrintPlane(this, marker, new Vector2(width, width), markerMat,
                topVerticesAltitudeBias: 0f);
        }
        FinalizeMesh(MeshParts.All);
    }

    private static Material MaterialForPipe(OverlayPipeTone tone) => tone switch
    {
        OverlayPipeTone.Surplus => PipeSurplusMat,
        OverlayPipeTone.Deficit => PipeDeficitMat,
        OverlayPipeTone.Outage => PipeOutageMat,
        _ => PipeInactiveMat
    };

    private static Material MaterialForDevice(OverlayDeviceTone tone) => tone switch
    {
        OverlayDeviceTone.SourceActive => DeviceSourceActiveMat,
        OverlayDeviceTone.SourceOffline => DeviceSourceOfflineMat,
        OverlayDeviceTone.ConsumerSupplied => DeviceSuppliedMat,
        OverlayDeviceTone.ConsumerInsufficient => DeviceInsufficientMat,
        OverlayDeviceTone.ConsumerCutOff => DeviceCutOffMat,
        OverlayDeviceTone.StorageCharging => DeviceStorageChargingMat,
        OverlayDeviceTone.StorageDischarging => DeviceStorageDischargingMat,
        OverlayDeviceTone.StorageIdle => DeviceStorageIdleMat,
        _ => DeviceInactiveMat
    };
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
        thing is Building_HeatingNode { IsPipe: true } ? base.CanDesignateThing(thing) : AcceptanceReport.WasRejected;
}
