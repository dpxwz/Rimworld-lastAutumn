using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public abstract class Building_HeatingNode : Building
{
    protected virtual bool ConnectsToHeatingNetwork => true;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        UpdateHeatingConnection(map);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        base.DeSpawn(mode);
        if (map.GetComponent<HeatingNetwork>().Deregister(this))
            DirtyHeatingMeshes(map);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;

        if (!Spawned || !ConnectsToHeatingNetwork)
            yield break;

        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        yield return new Command_Toggle
        {
            defaultLabel = "LastAutumn_HeatingOverlay".Translate(),
            defaultDesc = "LastAutumn_HeatingOverlayDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("Things/Building/LastAutumn/Pipes/HeatingPipe_Horizontal"),
            isActive = () => network.ShowOverlay,
            toggleAction = () => network.ShowOverlay = !network.ShowOverlay
        };
    }

    protected void UpdateHeatingConnection(Map map)
    {
        HeatingNetwork network = map.GetComponent<HeatingNetwork>();
        bool changed = ConnectsToHeatingNetwork ? network.Register(this) : network.Deregister(this);
        if (changed)
            DirtyHeatingMeshes(map);
    }

    private void DirtyHeatingMeshes(Map map)
    {
        ulong flags = (ulong)MapMeshFlagDefOf.Things | MapMeshFlagDefOf.Buildings;
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (cell.InBounds(map))
                map.mapDrawer.MapMeshDirty(cell, flags);
        }
        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(this))
        {
            if (cell.InBounds(map))
                map.mapDrawer.MapMeshDirty(cell, flags);
        }
    }
}

public abstract class Building_HeatConsumer : Building_HeatingNode
{
    internal abstract float CurrentHeatDemand { get; }
    internal abstract void ReceiveHeat(float supplyFraction);
}

public abstract class Building_HeatSource : Building_HeatingNode
{
    public abstract float HeatOutputPerSecond { get; }
    protected string HeatOutputDescription => "LastAutumn_HeatOutput".Translate(HeatOutputPerSecond.ToString("0.#"));

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned || !ConnectsToHeatingNetwork)
            return details;

        string network = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this);
        return string.IsNullOrEmpty(details) ? network : details + "\n" + network;
    }
}
