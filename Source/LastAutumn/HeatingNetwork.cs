using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class HeatingNetwork : MapComponent
{
    private sealed class PipeNetwork
    {
        public readonly List<Building_HeatingNode> Conductors = new();
        public readonly List<Building_HeatSource> Sources = new();
        public readonly HashSet<Building_HeatConsumer> Consumers = new();
        public Building_EnergyTower Tower;
        public int PipeCount;
        public float FixedSupply;
        public float ActualSupply;
        public float Demand;

        public float MaxSupply => FixedSupply + ReadTowerAvailableMax();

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

        public float ReadTowerAvailableMax() =>
            Tower != null && Tower.HasCoal ? Mathf.Max(0f, Tower.MaxHeatOutputPerSecond) : 0f;

        public float ReadCurrentSupply() =>
            ReadFixedSupply() + Mathf.Max(0f, Tower?.CurrentHeatOutputPerSecond ?? 0f);

        public float ReadMaxCapacity() =>
            ReadFixedSupply() + Mathf.Max(0f, Tower?.MaxHeatOutputPerSecond ?? 0f);
    }

    private readonly Dictionary<IntVec3, List<Building_HeatingNode>> nodesAt = new();
    private readonly Dictionary<Building_HeatingNode, PipeNetwork> conductorNetworks = new();
    private readonly Dictionary<Building_HeatConsumer, HashSet<PipeNetwork>> consumerNetworks = new();
    private readonly HashSet<PipeNetwork> networks = new();
    private readonly HashSet<PipeNetwork> affectedNetworks = new();
    private readonly HashSet<Building_HeatingNode> pendingRoots = new();
    private readonly Queue<Building_HeatingNode> frontier = new();
    private readonly List<(Building_HeatConsumer consumer, PipeNetwork network)> singleRequests = new();
    private readonly List<(Building_HeatConsumer consumer, float demand, HashSet<PipeNetwork> attached)> multiRequests = new();
    private readonly List<(Building_HeatConsumer consumer, float demand, int sliceStart, int sliceCount)> multiAllocations = new();
    private readonly List<(PipeNetwork network, float demand)> multiSlices = new();
    private Building_EnergyTower tower;

    public HeatingNetwork(Map map) : base(map)
    {
    }

    internal int PipeCount { get; private set; }
    internal bool ShowOverlay { get; set; }

    internal bool HasPortAt(IntVec3 cell) => nodesAt.ContainsKey(cell);

    internal bool HasPipeAt(IntVec3 cell)
    {
        if (nodesAt.TryGetValue(cell, out var nodes))
        {
            foreach (Building_HeatingNode node in nodes)
            {
                if (node is Building_HeatingPipe)
                    return true;
            }
        }
        return false;
    }

    internal bool HasDeviceAt(IntVec3 cell)
    {
        if (nodesAt.TryGetValue(cell, out var nodes))
        {
            foreach (Building_HeatingNode node in nodes)
            {
                if (node is not Building_HeatingPipe)
                    return true;
            }
        }
        return false;
    }

    public bool IsConnected(Building_HeatingPipe pipe)
    {
        RebuildChangedNetworks();
        return conductorNetworks.TryGetValue(pipe, out PipeNetwork network) && network.Sources.Count > 0;
    }

    public bool IsConnected(Building_Radiator radiator) => IsConnected((Building_HeatConsumer)radiator);

    private bool IsConnected(Building_HeatConsumer consumer)
    {
        RebuildChangedNetworks();
        if (!consumerNetworks.TryGetValue(consumer, out var attached))
            return false;
        foreach (PipeNetwork network in attached)
        {
            if (network.Sources.Count > 0)
                return true;
        }
        return false;
    }

    internal string ConsumerStatus(Building_HeatConsumer consumer)
    {
        if (IsConnected(consumer))
            return "LastAutumn_HeatConnected".Translate();
        return (consumerNetworks.ContainsKey(consumer) ? "LastAutumn_HeatDisconnected" : "LastAutumn_HeatNoPipe").Translate();
    }

    internal string DescribeNetwork(Building_HeatingNode conductor)
    {
        RebuildChangedNetworks();
        if (!conductorNetworks.TryGetValue(conductor, out PipeNetwork network) || network.PipeCount == 0)
            return "LastAutumn_HeatNoPipe".Translate();

        string summary = "LastAutumn_HeatNetworkSummary".Translate(
            network.PipeCount,
            network.Consumers.Count,
            network.ReadCurrentSupply().ToString("0.#"),
            network.ReadMaxCapacity().ToString("0.#"));
        return network.Sources.Count > 0 ? summary : summary + "\n" + "LastAutumn_HeatDisconnected".Translate();
    }

    internal void Register(Building_HeatingNode node)
    {
        foreach (IntVec3 cell in node.OccupiedRect())
        {
            if (!nodesAt.TryGetValue(cell, out var nodes))
                nodesAt.Add(cell, nodes = new List<Building_HeatingNode>());
            nodes.Add(node);
        }

        if (node is Building_HeatingPipe)
            PipeCount++;
        pendingRoots.Add(node);
        MarkAffectedNetworks(node);
    }

    internal void Deregister(Building_HeatingNode node)
    {
        MarkAffectedNetworks(node);
        pendingRoots.Remove(node);

        foreach (IntVec3 cell in node.OccupiedRect())
        {
            if (nodesAt.TryGetValue(cell, out var nodes) && nodes.Remove(node) && nodes.Count == 0)
                nodesAt.Remove(cell);
        }

        if (node is Building_HeatingPipe)
            PipeCount--;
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
            network.ActualSupply = network.FixedSupply;
            network.Demand = 0f;
            network.Tower?.ResetCurrentOutput();
        }

        if (consumerNetworks.Count == 0)
            return;

        foreach (var entry in consumerNetworks)
        {
            Building_HeatConsumer consumer = entry.Key;
            float demand = consumer.CurrentHeatDemand;
            if (demand <= 0f)
                continue;

            if (entry.Value.Count == 1)
            {
                PipeNetwork singleNet = FirstNetwork(entry.Value);
                if (singleNet.MaxSupply <= 0f && singleNet.Tower == null)
                    continue;
                singleNet.Demand += demand;
                if (singleNet.MaxSupply > 0f)
                    singleRequests.Add((consumer, singleNet));
            }
            else
            {
                multiRequests.Add((consumer, demand, entry.Value));
            }
        }

        AllocateMultiNetworkDemands();

        foreach (PipeNetwork network in networks)
        {
            float towerOutput = 0f;
            if (network.Tower != null)
            {
                float needed = Mathf.Max(0f, network.Demand - network.FixedSupply);
                towerOutput = network.Tower.ConsumeCoalForHeatDemand(needed);
            }
            network.ActualSupply = network.FixedSupply + towerOutput;
        }

        foreach (var request in singleRequests)
        {
            float fraction = request.network.Demand > 0f
                ? Mathf.Min(1f, request.network.ActualSupply / request.network.Demand)
                : 0f;
            if (fraction > 0f)
                request.consumer.ReceiveHeat(fraction);
        }

        foreach (var allocation in multiAllocations)
        {
            float delivered = 0f;
            for (int i = 0; i < allocation.sliceCount; i++)
            {
                var slice = multiSlices[allocation.sliceStart + i];
                if (slice.network.Demand > 0f)
                    delivered += slice.demand * Mathf.Min(1f, slice.network.ActualSupply / slice.network.Demand);
            }

            float fraction = Mathf.Min(1f, delivered / allocation.demand);
            if (fraction > 0f)
                allocation.consumer.ReceiveHeat(fraction);
        }

        singleRequests.Clear();
        multiRequests.Clear();
        multiAllocations.Clear();
        multiSlices.Clear();
    }

    private void AllocateMultiNetworkDemands()
    {
        foreach (var request in multiRequests)
        {
            float sumSpareFixed = 0f;
            float sumMaxSupply = 0f;
            foreach (PipeNetwork net in request.attached)
            {
                sumSpareFixed += Mathf.Max(0f, net.FixedSupply - net.Demand);
                sumMaxSupply += net.MaxSupply;
            }

            if (sumMaxSupply <= 0f)
            {
                foreach (PipeNetwork net in request.attached)
                {
                    if (net.Tower != null)
                        net.Demand += request.demand;
                }
                continue;
            }

            int sliceStart = multiSlices.Count;
            float remaining = request.demand;

            if (sumSpareFixed > 0f)
            {
                float fromFixed = Mathf.Min(remaining, sumSpareFixed);
                foreach (PipeNetwork net in request.attached)
                {
                    float spare = Mathf.Max(0f, net.FixedSupply - net.Demand);
                    if (spare > 0f)
                    {
                        float share = fromFixed * (spare / sumSpareFixed);
                        net.Demand += share;
                        multiSlices.Add((net, share));
                    }
                }
                remaining -= fromFixed;
            }

            if (remaining > 0.0001f)
            {
                float sumSpareTotal = 0f;
                foreach (PipeNetwork net in request.attached)
                    sumSpareTotal += Mathf.Max(0f, net.MaxSupply - net.Demand);

                if (sumSpareTotal > 0f)
                {
                    float fromSpare = Mathf.Min(remaining, sumSpareTotal);
                    foreach (PipeNetwork net in request.attached)
                    {
                        float spare = Mathf.Max(0f, net.MaxSupply - net.Demand);
                        if (spare > 0f)
                        {
                            float share = fromSpare * (spare / sumSpareTotal);
                            net.Demand += share;
                            multiSlices.Add((net, share));
                        }
                    }
                    remaining -= fromSpare;
                }
            }

            if (remaining > 0.0001f)
            {
                foreach (PipeNetwork net in request.attached)
                {
                    if (net.MaxSupply > 0f)
                    {
                        float share = remaining * (net.MaxSupply / sumMaxSupply);
                        net.Demand += share;
                        multiSlices.Add((net, share));
                    }
                }
            }

            int sliceCount = multiSlices.Count - sliceStart;
            if (sliceCount > 0)
                multiAllocations.Add((request.consumer, request.demand, sliceStart, sliceCount));
        }
    }

    private static PipeNetwork FirstNetwork(HashSet<PipeNetwork> set)
    {
        foreach (PipeNetwork net in set)
            return net;
        return null;
    }

    private void MarkAffectedNetworks(Building_HeatingNode node)
    {
        if (conductorNetworks.TryGetValue(node, out PipeNetwork previous))
            affectedNetworks.Add(previous);

        foreach (Building_HeatingNode neighbor in LinkedNodes(node))
        {
            if (conductorNetworks.TryGetValue(neighbor, out PipeNetwork network))
                affectedNetworks.Add(network);
        }
    }

    private void RebuildChangedNetworks()
    {
        Building_EnergyTower current = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (current?.Map != map)
            current = null;

        if (current != tower)
        {
            if (tower?.Map == map)
            {
                tower.ResetCurrentOutput();
                MarkAffectedNetworks(tower);
            }
            tower = current;
            if (tower != null)
            {
                MarkAffectedNetworks(tower);
                pendingRoots.Add(tower);
            }
        }

        // Drop the old memberships as a batch before flooding any pieces of a split or merged network.
        foreach (PipeNetwork network in affectedNetworks)
        {
            networks.Remove(network);
            foreach (Building_HeatingNode node in network.Conductors)
            {
                conductorNetworks.Remove(node);
                if (node.Map == map)
                    pendingRoots.Add(node);
            }
            foreach (Building_HeatConsumer consumer in network.Consumers)
            {
                var attached = consumerNetworks[consumer];
                attached.Remove(network);
                if (attached.Count == 0)
                    consumerNetworks.Remove(consumer);
            }
        }
        affectedNetworks.Clear();

        foreach (Building_HeatingNode root in pendingRoots)
        {
            if (root.Map == map && IsConductor(root) && !conductorNetworks.ContainsKey(root))
                FloodNetwork(root);
        }
        pendingRoots.Clear();
    }

    private bool IsConductor(Building_HeatingNode node) =>
        node is Building_HeatingPipe || node is Building_HeatSource && (node is not Building_EnergyTower || node == tower);

    private void FloodNetwork(Building_HeatingNode root)
    {
        var network = new PipeNetwork();
        networks.Add(network);
        conductorNetworks.Add(root, network);
        frontier.Enqueue(root);

        while (frontier.TryDequeue(out Building_HeatingNode node))
        {
            network.Conductors.Add(node);
            if (node is Building_HeatSource source)
            {
                network.Sources.Add(source);
                if (source is Building_EnergyTower energyTower)
                    network.Tower = energyTower;
            }
            else
            {
                network.PipeCount++;
            }

            foreach (Building_HeatingNode neighbor in LinkedNodes(node))
            {
                if (neighbor is Building_HeatConsumer consumer)
                {
                    if (!network.Consumers.Add(consumer))
                        continue;
                    if (!consumerNetworks.TryGetValue(consumer, out var attached))
                        consumerNetworks.Add(consumer, attached = new HashSet<PipeNetwork>());
                    attached.Add(network);
                }
                else if (IsConductor(neighbor) && conductorNetworks.TryAdd(neighbor, network))
                {
                    frontier.Enqueue(neighbor);
                }
            }
        }
    }

    private IEnumerable<Building_HeatingNode> LinkedNodes(Building_HeatingNode node)
    {
        bool pipe = node is Building_HeatingPipe;
        foreach (IntVec3 cell in ConnectionCells(node))
        {
            if (!nodesAt.TryGetValue(cell, out var nodes))
                continue;
            foreach (Building_HeatingNode neighbor in nodes)
            {
                if (neighbor != node && (pipe || neighbor is Building_HeatingPipe))
                    yield return neighbor;
            }
        }
    }

    private static IEnumerable<IntVec3> ConnectionCells(Building_HeatingNode node)
    {
        foreach (IntVec3 cell in node.OccupiedRect())
            yield return cell;
        foreach (IntVec3 cell in GenAdj.CellsAdjacentCardinal(node))
            yield return cell;
    }
}
