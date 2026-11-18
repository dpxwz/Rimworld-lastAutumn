using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public abstract class Building_HeatingNode : Building
{
    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        map.GetComponent<HeatingNetwork>().NotifyTopologyChanged(this);
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map map = Map;
        base.DeSpawn(mode);
        map.GetComponent<HeatingNetwork>().NotifyTopologyChanged(this);
    }
}

public sealed class HeatingNetwork : MapComponent
{
    private readonly HashSet<IntVec3> connectedPipes = new HashSet<IntVec3>();
    private readonly HashSet<Building_Radiator> connectedRadiators = new HashSet<Building_Radiator>();
    private readonly Queue<IntVec3> pipeFrontier = new Queue<IntVec3>();
    private readonly List<Building_Radiator> requestingRadiators = new List<Building_Radiator>();
    private Building_EnergyTower source;
    private bool topologyDirty = true;

    public HeatingNetwork(Map map) : base(map)
    {
    }

    public bool IsConnected(Building_Radiator radiator)
    {
        RebuildIfNeeded();
        return connectedRadiators.Contains(radiator);
    }

    public bool IsConnected(Building_HeatingPipe pipe)
    {
        RebuildIfNeeded();
        return pipe.Map == map && connectedPipes.Contains(pipe.Position);
    }

    internal void NotifyTopologyChanged(Building_HeatingNode node)
    {
        topologyDirty = true;
        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(node))
        {
            if (cell.InBounds(map) && cell.GetFirstThing<Building_HeatingPipe>(map) != null)
                map.mapDrawer.MapMeshDirty(cell, MapMeshFlagDefOf.Things);
        }
    }

    public override void MapComponentTick()
    {
        if ((GenTicks.TicksGame + map.uniqueID) % GenTicks.TicksPerRealSecond != 0)
            return;

        RebuildIfNeeded();
        float supply = source?.HeatOutputPerSecond ?? 0f;
        if (supply <= 0f || connectedRadiators.Count == 0)
            return;

        float demand = 0f;
        foreach (Building_Radiator radiator in connectedRadiators)
        {
            if (radiator.NeedsHeat())
            {
                requestingRadiators.Add(radiator);
                demand += radiator.HeatRequiredPerSecond;
            }
        }

        if (demand > 0f)
        {
            float supplyFraction = Mathf.Min(1f, supply / demand);
            foreach (Building_Radiator radiator in requestingRadiators)
                radiator.HeatRoom(supplyFraction);
        }

        requestingRadiators.Clear();
    }

    private void RebuildIfNeeded()
    {
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower?.Map != map)
            tower = null;

        if (!topologyDirty && source == tower)
            return;

        topologyDirty = false;
        source = tower;
        connectedPipes.Clear();
        connectedRadiators.Clear();
        if (source == null)
            return;

        foreach (IntVec3 cell in source.OccupiedRect())
            VisitCell(cell, collectRadiators: false);

        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(source))
            VisitCell(cell, collectRadiators: false);

        while (pipeFrontier.TryDequeue(out IntVec3 cell))
        {
            VisitCell(cell, collectRadiators: true);
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
                VisitCell(cell + direction, collectRadiators: true);
        }
    }

    private void VisitCell(IntVec3 cell, bool collectRadiators)
    {
        if (!cell.InBounds(map))
            return;

        foreach (Thing thing in cell.GetThingList(map))
        {
            if (thing is Building_HeatingPipe && connectedPipes.Add(cell))
                pipeFrontier.Enqueue(cell);
            else if (collectRadiators && thing is Building_Radiator radiator)
                connectedRadiators.Add(radiator);
        }
    }
}
