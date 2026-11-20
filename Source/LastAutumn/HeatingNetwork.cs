using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class HeatingNetwork : MapComponent
{
    private sealed class PipeNetwork
    {
        public readonly List<IntVec3> Cells = new();
        public readonly HashSet<Building_HeatingNode> Nodes = new();
        public readonly List<Building_HeatSource> Sources = new();
        public readonly List<Building_HeatConsumer> Consumers = new();
        public Building_EnergyTower Tower;
        public int PipeCount;
        public float FixedSupply;
        public float ActualSupply;
        public float Demand;

        public float ReadFixedSupply()
        {
            float supply = 0f;
            foreach (Building_HeatSource source in Sources)
            {
                if (source is not Building_EnergyTower)
                    supply += Mathf.Max(0f, source.HeatOutputPerSecond);
            }
            return supply;
        }

        public float ReadCurrentSupply() =>
            ReadFixedSupply() + Mathf.Max(0f, Tower?.CurrentHeatOutputPerSecond ?? 0f);

        public float ReadMaxCapacity() =>
            ReadFixedSupply() + Mathf.Max(0f, Tower?.MaxHeatOutputPerSecond ?? 0f);
    }

    private readonly List<Building_HeatingNode>[] cellNodes;
    private readonly PipeNetwork[] cellNetworks;
    private readonly HashSet<Building_HeatingNode> registeredNodes = new();
    private readonly Dictionary<Building_HeatingNode, PipeNetwork> nodeNetworks = new();
    private readonly HashSet<PipeNetwork> networks = new();
    private readonly HashSet<PipeNetwork> affectedNetworks = new();
    private readonly HashSet<Building_HeatingNode> pendingNodes = new();
    private readonly Queue<IntVec3> frontier = new();
    private readonly List<Building_HeatConsumer> activeConsumers = new();
    private Building_EnergyTower tower;

    public HeatingNetwork(Map map) : base(map)
    {
        int cellCount = map.cellIndices.NumGridCells;
        cellNodes = new List<Building_HeatingNode>[cellCount];
        cellNetworks = new PipeNetwork[cellCount];
    }

    internal int PipeCount { get; private set; }
    internal bool ShowOverlay { get; set; }

    internal bool HasHeatingNodeAt(IntVec3 cell) =>
        cell.InBounds(map) && cellNodes[map.cellIndices.CellToIndex(cell)] is { Count: > 0 };

    internal bool HasPipeAt(IntVec3 cell) =>
        cell.InBounds(map) && cellNodes[map.cellIndices.CellToIndex(cell)] is { } nodes &&
        nodes.Exists(static node => node is Building_HeatingPipe);

    internal bool HasDeviceAt(IntVec3 cell)
    {
        if (!cell.InBounds(map))
            return false;

        List<Building_HeatingNode> nodes = cellNodes[map.cellIndices.CellToIndex(cell)];
        if (nodes == null)
            return false;

        foreach (Building_HeatingNode node in nodes)
        {
            if (node is not Building_HeatingPipe)
                return true;
        }
        return false;
    }

    public bool IsConnected(Building_HeatingPipe pipe) => IsConnected((Building_HeatingNode)pipe);

    public bool IsConnected(Building_Radiator radiator) => IsConnected((Building_HeatingNode)radiator);

    public bool IsConnected(Building_HeatingNode node)
    {
        RebuildChangedNetworks();
        return nodeNetworks.TryGetValue(node, out PipeNetwork network) && network.Sources.Count > 0;
    }

    internal string ConsumerStatus(Building_HeatConsumer consumer)
    {
        RebuildChangedNetworks();
        if (!nodeNetworks.TryGetValue(consumer, out PipeNetwork network))
            return "LastAutumn_HeatNoPipe".Translate();
        if (network.Sources.Count > 0)
            return "LastAutumn_HeatConnected".Translate();
        return (network.Nodes.Count > 1 ? "LastAutumn_HeatDisconnected" : "LastAutumn_HeatNoPipe").Translate();
    }

    internal string DescribeNetwork(Building_HeatingNode node)
    {
        RebuildChangedNetworks();
        if (!nodeNetworks.TryGetValue(node, out PipeNetwork network) ||
            (node is not Building_HeatingPipe && network.Nodes.Count <= 1))
        {
            return "LastAutumn_HeatNoPipe".Translate();
        }

        string summary = "LastAutumn_HeatNetworkSummary".Translate(
            network.PipeCount,
            network.Consumers.Count,
            network.ReadCurrentSupply().ToString("0.#"),
            network.ReadMaxCapacity().ToString("0.#"));
        return network.Sources.Count > 0 ? summary : summary + "\n" + "LastAutumn_HeatDisconnected".Translate();
    }

    internal bool Register(Building_HeatingNode node)
    {
        if (!registeredNodes.Add(node))
            return false;

        foreach (IntVec3 cell in node.OccupiedRect())
        {
            if (!cell.InBounds(map))
                continue;

            int index = map.cellIndices.CellToIndex(cell);
            List<Building_HeatingNode> nodes = cellNodes[index];
            if (nodes == null)
                cellNodes[index] = nodes = new List<Building_HeatingNode>(1);
            nodes.Add(node);
        }

        if (node is Building_HeatingPipe)
            PipeCount++;
        pendingNodes.Add(node);
        MarkAffectedNetworks(node);
        return true;
    }

    internal bool Deregister(Building_HeatingNode node)
    {
        if (!registeredNodes.Remove(node))
            return false;

        MarkAffectedNetworks(node);
        pendingNodes.Remove(node);

        foreach (IntVec3 cell in node.OccupiedRect())
        {
            if (!cell.InBounds(map))
                continue;

            int index = map.cellIndices.CellToIndex(cell);
            List<Building_HeatingNode> nodes = cellNodes[index];
            if (nodes != null && nodes.Remove(node) && nodes.Count == 0)
                cellNodes[index] = null;
        }

        if (node is Building_HeatingPipe)
            PipeCount--;
        return true;
    }

    public override void MapComponentTick()
    {
        if ((GenTicks.TicksGame + map.uniqueID) % GenTicks.TicksPerRealSecond != 0)
            return;

        RebuildChangedNetworks();
        tower?.ResetCurrentOutput();

        foreach (PipeNetwork network in networks)
        {
            network.FixedSupply = network.ReadFixedSupply();
            network.Demand = 0f;
            network.Tower?.ResetCurrentOutput();

            if (network.Consumers.Count == 0)
            {
                network.ActualSupply = network.FixedSupply;
                continue;
            }

            activeConsumers.Clear();
            foreach (Building_HeatConsumer consumer in network.Consumers)
            {
                float demand = consumer.CurrentHeatDemand;
                if (demand <= 0f)
                    continue;
                network.Demand += demand;
                activeConsumers.Add(consumer);
            }

            float towerOutput = 0f;
            if (network.Tower != null)
            {
                float needed = Mathf.Max(0f, network.Demand - network.FixedSupply);
                towerOutput = network.Tower.ConsumeCoalForHeatDemand(needed);
            }
            network.ActualSupply = network.FixedSupply + towerOutput;

            if (network.Demand > 0f && network.ActualSupply > 0f)
            {
                float fraction = Mathf.Min(1f, network.ActualSupply / network.Demand);
                foreach (Building_HeatConsumer consumer in activeConsumers)
                    consumer.ReceiveHeat(fraction);
            }
        }

        activeConsumers.Clear();
    }

    private void MarkAffectedNetworks(Building_HeatingNode node)
    {
        if (nodeNetworks.TryGetValue(node, out PipeNetwork previous))
            affectedNetworks.Add(previous);

        foreach (IntVec3 cell in node.OccupiedRect())
            MarkCellNetworkAffected(cell);

        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(node))
            MarkCellNetworkAffected(cell);
    }

    private void MarkCellNetworkAffected(IntVec3 cell)
    {
        if (!cell.InBounds(map))
            return;

        PipeNetwork network = cellNetworks[map.cellIndices.CellToIndex(cell)];
        if (network != null)
            affectedNetworks.Add(network);
    }

    private void RebuildChangedNetworks()
    {
        Building_EnergyTower current = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (current?.Map != map)
            current = null;

        if (current != tower)
        {
            if (tower != null && registeredNodes.Contains(tower))
            {
                tower.ResetCurrentOutput();
                MarkAffectedNetworks(tower);
                pendingNodes.Add(tower);
            }
            tower = current;
            if (tower != null && registeredNodes.Contains(tower))
            {
                MarkAffectedNetworks(tower);
                pendingNodes.Add(tower);
            }
        }

        if (affectedNetworks.Count == 0 && pendingNodes.Count == 0)
            return;

        // Drop the old memberships as a batch before flooding any pieces of a split or merged network.
        foreach (PipeNetwork network in affectedNetworks)
        {
            networks.Remove(network);
            foreach (IntVec3 cell in network.Cells)
            {
                int index = map.cellIndices.CellToIndex(cell);
                if (cellNetworks[index] == network)
                    cellNetworks[index] = null;
            }
            foreach (Building_HeatingNode node in network.Nodes)
            {
                nodeNetworks.Remove(node);
                if (registeredNodes.Contains(node))
                    pendingNodes.Add(node);
            }
        }
        affectedNetworks.Clear();

        foreach (Building_HeatingNode root in pendingNodes)
        {
            if (!registeredNodes.Contains(root))
                continue;

            foreach (IntVec3 cell in root.OccupiedRect())
            {
                if (cell.InBounds(map))
                {
                    FloodNetwork(cell);
                    break;
                }
            }
        }
        pendingNodes.Clear();
    }

    private void FloodNetwork(IntVec3 rootCell)
    {
        int rootIndex = map.cellIndices.CellToIndex(rootCell);
        if (cellNetworks[rootIndex] != null || cellNodes[rootIndex] is not { Count: > 0 })
            return;

        var network = new PipeNetwork();
        networks.Add(network);
        cellNetworks[rootIndex] = network;
        frontier.Enqueue(rootCell);

        while (frontier.TryDequeue(out IntVec3 cell))
        {
            network.Cells.Add(cell);
            List<Building_HeatingNode> nodes = cellNodes[map.cellIndices.CellToIndex(cell)];
            if (nodes != null)
            {
                foreach (Building_HeatingNode node in nodes)
                {
                    if (!network.Nodes.Add(node))
                        continue;

                    nodeNetworks[node] = network;
                    if (node is Building_HeatSource source)
                    {
                        if (source is Building_EnergyTower energyTower)
                        {
                            if (energyTower == tower)
                            {
                                network.Sources.Add(energyTower);
                                network.Tower = energyTower;
                            }
                        }
                        else
                        {
                            network.Sources.Add(source);
                        }
                    }
                    else if (node is Building_HeatConsumer consumer)
                    {
                        network.Consumers.Add(consumer);
                    }
                    else if (node is Building_HeatingPipe)
                    {
                        network.PipeCount++;
                    }
                }
            }

            for (int i = 0; i < GenAdj.CardinalDirections.Length; i++)
            {
                IntVec3 neighbor = cell + GenAdj.CardinalDirections[i];
                if (!neighbor.InBounds(map))
                    continue;

                int neighborIndex = map.cellIndices.CellToIndex(neighbor);
                if (cellNetworks[neighborIndex] == null && cellNodes[neighborIndex] is { Count: > 0 })
                {
                    cellNetworks[neighborIndex] = network;
                    frontier.Enqueue(neighbor);
                }
            }
        }
    }
}
