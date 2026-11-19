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

public abstract class Building_HeatSource : Building_HeatingNode
{
    public abstract float HeatOutputPerSecond { get; }

    protected string HeatOutputDescription => "LastAutumn_HeatOutput".Translate(HeatOutputPerSecond.ToString("0.#"));
}

public sealed class HeatingNetwork : MapComponent
{
    private sealed class PipeNetwork
    {
        public readonly List<Building_HeatSource> Sources = new List<Building_HeatSource>();
        public readonly HashSet<Building_Radiator> Radiators = new HashSet<Building_Radiator>();
        public float Supply;
    }

    private readonly HashSet<Building_SteamHub> steamHubs = new HashSet<Building_SteamHub>();
    private readonly HashSet<Building_HeatSource> connectedSources = new HashSet<Building_HeatSource>();
    private readonly HashSet<IntVec3> connectedPipes = new HashSet<IntVec3>();
    private readonly HashSet<Building_Radiator> connectedRadiators = new HashSet<Building_Radiator>();
    private readonly List<PipeNetwork> networks = new List<PipeNetwork>();
    private readonly Queue<IntVec3> pipeFrontier = new Queue<IntVec3>();
    private readonly Dictionary<Building_Radiator, (float availableSupply, float suppliedFraction)> requests =
        new Dictionary<Building_Radiator, (float availableSupply, float suppliedFraction)>();
    private Building_EnergyTower tower;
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
        if (node is Building_SteamHub hub)
        {
            if (hub.Spawned)
                steamHubs.Add(hub);
            else
                steamHubs.Remove(hub);
        }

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
        if (connectedRadiators.Count == 0)
            return;

        foreach (Building_Radiator radiator in connectedRadiators)
        {
            if (radiator.NeedsHeat())
                requests.Add(radiator, default);
        }

        foreach (PipeNetwork network in networks)
        {
            network.Supply = 0f;
            foreach (Building_HeatSource source in network.Sources)
                network.Supply += Mathf.Max(0f, source.HeatOutputPerSecond);

            if (network.Supply <= 0f)
                continue;

            foreach (Building_Radiator radiator in network.Radiators)
            {
                if (requests.TryGetValue(radiator, out var request))
                    requests[radiator] = (request.availableSupply + network.Supply, 0f);
            }
        }

        foreach (PipeNetwork network in networks)
        {
            if (network.Supply <= 0f)
                continue;

            // A radiator on separate pipe networks divides its demand between them without joining their pipes.
            float demand = 0f;
            foreach (Building_Radiator radiator in network.Radiators)
            {
                if (requests.TryGetValue(radiator, out var request))
                    demand += radiator.HeatRequiredPerSecond * (network.Supply / request.availableSupply);
            }

            if (demand <= 0f)
                continue;

            float networkFraction = Mathf.Min(1f, network.Supply / demand);
            foreach (Building_Radiator radiator in network.Radiators)
            {
                if (requests.TryGetValue(radiator, out var request))
                {
                    float contribution = networkFraction * (network.Supply / request.availableSupply);
                    requests[radiator] = (request.availableSupply, request.suppliedFraction + contribution);
                }
            }
        }

        foreach (var entry in requests)
        {
            if (entry.Value.suppliedFraction > 0f)
                entry.Key.HeatRoom(Mathf.Min(1f, entry.Value.suppliedFraction));
        }

        requests.Clear();
    }

    private void RebuildIfNeeded()
    {
        Building_EnergyTower currentTower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (currentTower?.Map != map)
            currentTower = null;

        if (!topologyDirty && tower == currentTower)
            return;

        topologyDirty = false;
        tower = currentTower;
        connectedSources.Clear();
        connectedPipes.Clear();
        connectedRadiators.Clear();
        networks.Clear();

        if (tower != null)
            DiscoverNetwork(tower);

        foreach (Building_SteamHub hub in steamHubs)
        {
            if (!connectedSources.Contains(hub))
                DiscoverNetwork(hub);
        }
    }

    private void DiscoverNetwork(Building_HeatSource source)
    {
        var network = new PipeNetwork();
        VisitSource(source, network);

        while (pipeFrontier.TryDequeue(out IntVec3 cell))
        {
            VisitCell(cell, network, fromPipe: true);
            foreach (IntVec3 direction in GenAdj.CardinalDirections)
                VisitCell(cell + direction, network, fromPipe: true);
        }

        if (network.Radiators.Count > 0)
            networks.Add(network);
    }

    private void VisitSource(Building_HeatSource source, PipeNetwork network)
    {
        if (!connectedSources.Add(source))
            return;

        network.Sources.Add(source);
        foreach (IntVec3 cell in source.OccupiedRect())
            VisitCell(cell, network, fromPipe: false);

        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(source))
            VisitCell(cell, network, fromPipe: false);
    }

    private void VisitCell(IntVec3 cell, PipeNetwork network, bool fromPipe)
    {
        if (!cell.InBounds(map))
            return;

        foreach (Thing thing in cell.GetThingList(map))
        {
            if (thing is Building_HeatingPipe && connectedPipes.Add(cell))
                pipeFrontier.Enqueue(cell);
            else if (fromPipe && thing is Building_Radiator radiator)
            {
                network.Radiators.Add(radiator);
                connectedRadiators.Add(radiator);
            }
            else if (fromPipe && thing is Building_HeatSource source && (source is Building_SteamHub || source == tower))
                VisitSource(source, network);
        }
    }
}
