using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal enum NetworkHealthState
{
    NoSource,
    Offline,
    Deficit,
    Surplus
}

internal enum ConsumerSupplyState
{
    NoPipe,
    SwitchedOff,
    BrokenDown,
    MissingWall,
    Idle,
    NoHeatSource,
    CutOff,
    Insufficient,
    Supplied
}

internal enum OverlayPipeTone : byte
{
    None = 0,
    Surplus = 1,
    Deficit = 2,
    Outage = 3,
    Inactive = 4
}

internal enum OverlayDeviceTone : byte
{
    None = 0,
    SourceActive = 1,
    SourceOffline = 2,
    ConsumerSupplied = 3,
    ConsumerInsufficient = 4,
    ConsumerCutOff = 5,
    ConsumerInactive = 6
}

internal readonly struct NetworkSnapshot
{
    public readonly int PipeCount;
    public readonly int SourceCount;
    public readonly int ActiveSourceCount;
    public readonly int ConsumerCount;
    public readonly int SuppliedConsumerCount;
    public readonly int InsufficientConsumerCount;
    public readonly int CutOffConsumerCount;
    public readonly int InactiveConsumerCount;
    public readonly float FixedSupply;
    public readonly float AvailableSupply;
    public readonly float RatedCapacity;
    public readonly float CurrentSupply;
    public readonly float CurrentDemand;
    public readonly float PeakDemand;
    public readonly float Balance;
    public readonly float PeakBalance;
    public readonly float SupplyFraction;
    public readonly NetworkHealthState HealthState;

    public NetworkSnapshot(
        int pipeCount,
        int sourceCount,
        int activeSourceCount,
        int consumerCount,
        int suppliedConsumerCount,
        int insufficientConsumerCount,
        int cutOffConsumerCount,
        int inactiveConsumerCount,
        float fixedSupply,
        float availableSupply,
        float ratedCapacity,
        float currentSupply,
        float currentDemand,
        float peakDemand,
        float supplyFraction,
        NetworkHealthState healthState)
    {
        PipeCount = pipeCount;
        SourceCount = sourceCount;
        ActiveSourceCount = activeSourceCount;
        ConsumerCount = consumerCount;
        SuppliedConsumerCount = suppliedConsumerCount;
        InsufficientConsumerCount = insufficientConsumerCount;
        CutOffConsumerCount = cutOffConsumerCount;
        InactiveConsumerCount = inactiveConsumerCount;
        FixedSupply = fixedSupply;
        AvailableSupply = availableSupply;
        RatedCapacity = ratedCapacity;
        CurrentSupply = currentSupply;
        CurrentDemand = currentDemand;
        PeakDemand = peakDemand;
        Balance = availableSupply - currentDemand;
        PeakBalance = availableSupply - peakDemand;
        SupplyFraction = supplyFraction;
        HealthState = healthState;
    }
}

internal readonly struct ConsumerSupplyInfo
{
    public readonly ConsumerSupplyState State;
    public readonly float Demand;
    public readonly float Received;
    public readonly float SupplyFraction;
    public readonly float NetworkAvailableSupply;
    public readonly bool HasNetwork;
    public readonly bool HasHeatSource;
    public readonly bool IsStandby;

    public ConsumerSupplyInfo(
        ConsumerSupplyState state,
        float demand,
        float received,
        float supplyFraction,
        float networkAvailableSupply,
        bool hasNetwork,
        bool hasHeatSource,
        bool isStandby)
    {
        State = state;
        Demand = demand;
        Received = received;
        SupplyFraction = supplyFraction;
        NetworkAvailableSupply = networkAvailableSupply;
        HasNetwork = hasNetwork;
        HasHeatSource = hasHeatSource;
        IsStandby = isStandby;
    }
}

internal sealed class NetworkOverviewEntry
{
    public readonly NetworkSnapshot Snapshot;
    public readonly List<Building_HeatSource> Sources;
    public readonly List<Building_HeatConsumer> Consumers;
    public readonly HashSet<Building_HeatingNode> Nodes;
    public readonly Building_HeatingNode AnchorNode;
    public readonly bool IsUnconnectedGroup;

    public NetworkOverviewEntry(
        NetworkSnapshot snapshot,
        List<Building_HeatSource> sources,
        List<Building_HeatConsumer> consumers,
        HashSet<Building_HeatingNode> nodes,
        Building_HeatingNode anchorNode,
        bool isUnconnectedGroup = false)
    {
        Snapshot = snapshot;
        Sources = sources;
        Consumers = consumers;
        Nodes = nodes;
        AnchorNode = anchorNode;
        IsUnconnectedGroup = isUnconnectedGroup;
    }

    public bool ContainsNode(Building_HeatingNode node) => node != null && Nodes.Contains(node);
}

public sealed class HeatingNetwork : MapComponent
{
    private const float HeatEpsilon = 0.05f;

    private sealed class PipeNetwork
    {
        public readonly List<IntVec3> Cells = new();
        public readonly HashSet<Building_HeatingNode> Nodes = new();
        public readonly List<Building_HeatSource> Sources = new();
        public readonly List<Building_HeatConsumer> Consumers = new();
        public readonly List<Building_EnergyTower> Towers = new();
        public readonly List<Building_SteamAccumulator> Accumulators = new();
        public bool HasSupplyDevice => Sources.Count > 0 || Accumulators.Count > 0;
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

        public float ReadRatedCapacity()
        {
            float capacity = 0f;
            foreach (Building_HeatSource source in Sources)
                capacity += Mathf.Max(0f, source.MaxHeatOutputPerSecond);
            return capacity;
        }

        public float ReadManualTowerSupply()
        {
            float supply = 0f;
            foreach (Building_EnergyTower tower in Towers)
            {
                if (tower.IsManualHeatOutput)
                    supply += Mathf.Max(0f, tower.AvailableHeatOutputPerSecond);
            }
            return supply;
        }

        public float ReadAutoTowerAvailableSupply()
        {
            float supply = 0f;
            foreach (Building_EnergyTower tower in Towers)
            {
                if (!tower.IsManualHeatOutput)
                    supply += Mathf.Max(0f, tower.AvailableHeatOutputPerSecond);
            }
            return supply;
        }
    }

    private readonly List<Building_HeatingNode>[] cellNodes;
    private readonly PipeNetwork[] cellNetworks;
    private readonly byte[] cellOverlayStates;
    private readonly HashSet<Building_HeatingNode> registeredNodes = new();
    private readonly List<Building_HeatSource> allSources = new();
    private readonly List<Building_HeatConsumer> allConsumers = new();
    private readonly Dictionary<Building_HeatingNode, PipeNetwork> nodeNetworks = new();
    private readonly HashSet<PipeNetwork> networks = new();
    private readonly HashSet<PipeNetwork> affectedNetworks = new();
    private readonly HashSet<Building_HeatingNode> pendingNodes = new();
    private readonly Queue<IntVec3> frontier = new();
    private readonly List<Building_HeatConsumer> activeConsumers = new();
    private Building_EnergyTower tower;

    private bool wasOverlayVisible;

    public HeatingNetwork(Map map) : base(map)
    {
        int cellCount = map.cellIndices.NumGridCells;
        cellNodes = new List<Building_HeatingNode>[cellCount];
        cellNetworks = new PipeNetwork[cellCount];
        cellOverlayStates = new byte[cellCount];
    }

    internal int PipeCount { get; private set; }
    internal bool ShowOverlay { get; set; }
    internal bool HasAnyHeatingNode => registeredNodes.Count > 0;
    internal IReadOnlyList<Building_HeatSource> AllSources => allSources;
    internal IReadOnlyList<Building_HeatConsumer> AllConsumers => allConsumers;

    internal void ToggleOverlay()
    {
        ShowOverlay = !ShowOverlay;
        if (ShowOverlay)
            RefreshOverlayMeshes(overlayVisible: true);
    }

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

    internal void GetCellOverlayTones(IntVec3 cell, out OverlayPipeTone pipeTone, out OverlayDeviceTone deviceTone)
    {
        RebuildChangedNetworks();
        pipeTone = OverlayPipeTone.None;
        deviceTone = OverlayDeviceTone.None;
        if (!cell.InBounds(map))
            return;

        int index = map.cellIndices.CellToIndex(cell);
        List<Building_HeatingNode> nodes = cellNodes[index];
        if (nodes == null || nodes.Count == 0)
            return;

        PipeNetwork network = cellNetworks[index];
        if (network != null)
        {
            NetworkSnapshot snapshot = ComputeSnapshot(network);
            pipeTone = GetPipeTone(snapshot);
        }
        else
        {
            pipeTone = OverlayPipeTone.Inactive;
        }

        // Priority for cells containing non-pipe devices: CutOff > Insufficient > OfflineSource > ActiveSource > Supplied > Inactive
        OverlayDeviceTone best = OverlayDeviceTone.None;
        foreach (Building_HeatingNode node in nodes)
        {
            if (node is Building_HeatingPipe)
                continue;

            OverlayDeviceTone tone = node switch
            {
                Building_HeatSource source => source.AvailableHeatOutputPerSecond > HeatEpsilon
                    ? OverlayDeviceTone.SourceActive
                    : OverlayDeviceTone.SourceOffline,
                Building_HeatConsumer consumer => GetConsumerDeviceTone(GetConsumerSupplyInfo(consumer)),
                Building_SteamAccumulator accumulator => accumulator.AvailableDischarge > HeatEpsilon
                    ? OverlayDeviceTone.SourceActive : OverlayDeviceTone.ConsumerInactive,
                _ => OverlayDeviceTone.ConsumerInactive
            };

            if (DeviceTonePriority(tone) > DeviceTonePriority(best))
                best = tone;
        }

        deviceTone = best;
    }

    public bool IsConnected(Building_HeatingPipe pipe) => IsConnected((Building_HeatingNode)pipe);

    public bool IsConnected(Building_Radiator radiator) => IsConnected((Building_HeatingNode)radiator);

    public bool IsConnected(Building_HeatingNode node)
    {
        RebuildChangedNetworks();
        return nodeNetworks.TryGetValue(node, out PipeNetwork network) && network.HasSupplyDevice;
    }

    internal bool TryGetNetworkSnapshot(Building_HeatingNode node, out NetworkSnapshot snapshot)
    {
        RebuildChangedNetworks();
        if (node == null || !nodeNetworks.TryGetValue(node, out PipeNetwork network))
        {
            snapshot = default;
            return false;
        }

        snapshot = ComputeSnapshot(network);
        return true;
    }

    internal ConsumerSupplyInfo GetConsumerSupplyInfo(Building_HeatConsumer consumer)
    {
        RebuildChangedNetworks();
        if (consumer == null || !consumer.Spawned)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoPipe, 0f, 0f, 0f, 0f, false, false, false);

        bool hasNetwork = nodeNetworks.TryGetValue(consumer, out PipeNetwork network) && network.Nodes.Count > 1;
        bool hasHeatSource = hasNetwork && network.HasSupplyDevice;
        NetworkSnapshot snapshot = hasNetwork ? ComputeSnapshot(network) : default;
        float networkAvailable = hasNetwork ? snapshot.AvailableSupply : 0f;
        float networkFraction = hasNetwork ? snapshot.SupplyFraction : 0f;

        if (consumer.IsMissingSupportForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.MissingWall, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);

        if (consumer.IsSwitchedOffForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.SwitchedOff, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);

        if (consumer.IsBrokenDownForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.BrokenDown, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);

        float demand = Mathf.Max(0f, consumer.LiveHeatDemand);
        if (demand <= HeatEpsilon)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Idle, 0f, 0f, networkFraction, networkAvailable, hasNetwork, hasHeatSource, false);

        if (!hasNetwork)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoPipe, demand, 0f, 0f, 0f, false, false, false);

        if (!hasHeatSource)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoHeatSource, demand, 0f, 0f, 0f, true, false, false);

        if (snapshot.AvailableSupply <= HeatEpsilon || snapshot.SupplyFraction <= 0.0001f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.CutOff, demand, 0f, 0f, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);

        float received = demand * snapshot.SupplyFraction;
        if (snapshot.SupplyFraction < 0.999f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Insufficient, demand, received, snapshot.SupplyFraction, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);

        return new ConsumerSupplyInfo(ConsumerSupplyState.Supplied, demand, demand, 1f, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);
    }

    internal string ConsumerStatus(Building_HeatConsumer consumer)
    {
        ConsumerSupplyInfo info = GetConsumerSupplyInfo(consumer);
        return info.State switch
        {
            ConsumerSupplyState.MissingWall => "LastAutumn_RadiatorNeedsWall".Translate(),
            ConsumerSupplyState.SwitchedOff => "LastAutumn_HeatStatusSwitchedOff".Translate(),
            ConsumerSupplyState.BrokenDown => "LastAutumn_HeatStatusBrokenDown".Translate(),
            ConsumerSupplyState.NoPipe => "LastAutumn_HeatStatusNoPipe".Translate(),
            ConsumerSupplyState.NoHeatSource => "LastAutumn_HeatStatusNoSource".Translate(FormatHeat(info.Demand)),
            ConsumerSupplyState.CutOff => "LastAutumn_HeatStatusCutOff".Translate(FormatHeat(info.Demand)),
            ConsumerSupplyState.Insufficient => "LastAutumn_HeatStatusInsufficient".Translate(
                FormatPercent(info.SupplyFraction), FormatHeat(info.Received), FormatHeat(info.Demand)),
            ConsumerSupplyState.Supplied => info.IsStandby
                ? "LastAutumn_HeatStatusSuppliedStandby".Translate(FormatHeat(info.Received))
                : "LastAutumn_HeatStatusSupplied".Translate(FormatHeat(info.Received)),
            ConsumerSupplyState.Idle => FormatIdleStatus(info),
            _ => "LastAutumn_HeatStatusNoPipe".Translate()
        };
    }

    internal string DescribeConsumerNetworkBrief(Building_HeatConsumer consumer)
    {
        RebuildChangedNetworks();
        if (consumer == null || !nodeNetworks.TryGetValue(consumer, out PipeNetwork network) || network.Nodes.Count <= 1)
        {
            // Avoid repeating "not connected" when ConsumerStatus already says NoPipe.
            return consumer != null && (consumer.IsSwitchedOffForUI || consumer.IsBrokenDownForUI || consumer.IsMissingSupportForUI)
                ? "LastAutumn_HeatNoPipe".Translate().ToString()
                : null;
        }

        NetworkSnapshot snap = ComputeSnapshot(network);
        return snap.HealthState switch
        {
            NetworkHealthState.NoSource => snap.CurrentDemand > HeatEpsilon
                ? "LastAutumn_ConsumerNetNoSourceDemand".Translate(FormatHeat(snap.CurrentDemand)).ToString()
                : "LastAutumn_ConsumerNetNoSource".Translate().ToString(),
            NetworkHealthState.Offline => snap.CurrentDemand > HeatEpsilon
                ? "LastAutumn_ConsumerNetOutage".Translate(FormatHeat(snap.CurrentDemand)).ToString()
                : "LastAutumn_ConsumerNetOffline".Translate(FormatHeat(snap.RatedCapacity)).ToString(),
            NetworkHealthState.Deficit => "LastAutumn_ConsumerNetDeficit".Translate(
                FormatHeat(-snap.Balance),
                FormatHeat(snap.CurrentDemand),
                FormatHeat(snap.AvailableSupply),
                FormatPercent(snap.SupplyFraction)).ToString(),
            NetworkHealthState.Surplus => "LastAutumn_ConsumerNetSurplus".Translate(
                FormatHeat(snap.Balance),
                FormatHeat(snap.CurrentDemand),
                FormatHeat(snap.AvailableSupply)).ToString(),
            _ => null
        };
    }

    internal string DescribeNetwork(Building_HeatingNode node, bool includeComposition = false)
    {
        RebuildChangedNetworks();
        if (!nodeNetworks.TryGetValue(node, out PipeNetwork network) ||
            (node is not Building_HeatingPipe && network.Nodes.Count <= 1))
        {
            return "LastAutumn_HeatNoPipe".Translate();
        }

        NetworkSnapshot snap = ComputeSnapshot(network);
        string line1 = snap.HealthState switch
        {
            NetworkHealthState.NoSource => snap.CurrentDemand > HeatEpsilon
                ? "LastAutumn_HeatNetNoSourceDemand".Translate(FormatHeat(snap.CurrentDemand)).ToString()
                : "LastAutumn_HeatNetNoSource".Translate().ToString(),
            NetworkHealthState.Offline => snap.CurrentDemand > HeatEpsilon
                ? "LastAutumn_HeatNetOutage".Translate(FormatHeat(snap.CurrentDemand)).ToString()
                : "LastAutumn_HeatNetSourcesOffline".Translate(FormatHeat(snap.RatedCapacity)).ToString(),
            NetworkHealthState.Deficit => "LastAutumn_HeatNetDeficit".Translate(
                FormatHeat(-snap.Balance),
                FormatHeat(snap.CurrentDemand),
                FormatHeat(snap.AvailableSupply),
                FormatPercent(snap.SupplyFraction)).ToString(),
            NetworkHealthState.Surplus => snap.PeakDemand > snap.CurrentDemand + HeatEpsilon
                ? "LastAutumn_HeatNetSurplusPeak".Translate(
                    FormatHeat(snap.Balance),
                    FormatHeat(snap.CurrentDemand),
                    FormatHeat(snap.AvailableSupply),
                    FormatHeat(snap.PeakDemand)).ToString()
                : "LastAutumn_HeatNetSurplus".Translate(
                    FormatHeat(snap.Balance),
                    FormatHeat(snap.CurrentDemand),
                    FormatHeat(snap.AvailableSupply)).ToString(),
            _ => "LastAutumn_HeatNoPipe".Translate().ToString()
        };

        if (!includeComposition)
            return line1;

        string line2 = snap.RatedCapacity > snap.AvailableSupply + HeatEpsilon
            ? "LastAutumn_HeatNetCompositionRated".Translate(
                snap.PipeCount, snap.SourceCount, snap.ConsumerCount, FormatHeat(snap.RatedCapacity)).ToString()
            : "LastAutumn_HeatNetComposition".Translate(
                snap.PipeCount, snap.SourceCount, snap.ConsumerCount).ToString();

        return line1 + "\n" + line2;
    }

    internal List<NetworkOverviewEntry> BuildOverviewEntries()
    {
        RebuildChangedNetworks();
        var entries = new List<NetworkOverviewEntry>();
        var isolatedConsumers = new List<Building_HeatConsumer>();
        var isolatedNodes = new HashSet<Building_HeatingNode>();

        foreach (PipeNetwork network in networks)
        {
            if (!network.HasSupplyDevice && network.Consumers.Count == 0)
                continue;

            // Single isolated consumer with no pipe attached -> collect into unconnected group.
            if (network.Nodes.Count == 1 && network.Consumers.Count == 1 && !network.HasSupplyDevice)
            {
                Building_HeatConsumer lonely = network.Consumers[0];
                isolatedConsumers.Add(lonely);
                isolatedNodes.Add(lonely);
                continue;
            }

            NetworkSnapshot snapshot = ComputeSnapshot(network);
            Building_HeatingNode anchor = network.Towers.Count > 0 ? network.Towers[0]
                : network.Sources.Count > 0 ? network.Sources[0]
                : network.Accumulators.Count > 0 ? network.Accumulators[0] : network.Consumers[0];
            entries.Add(new NetworkOverviewEntry(
                snapshot,
                new List<Building_HeatSource>(network.Sources),
                new List<Building_HeatConsumer>(network.Consumers),
                new HashSet<Building_HeatingNode>(network.Nodes),
                anchor,
                isUnconnectedGroup: false));
        }

        // Order networks: Energy Tower network first, then highest rated capacity, then highest consumer count.
        entries.Sort((a, b) =>
        {
            bool aHasTower = a.Sources.Exists(static s => s is Building_EnergyTower);
            bool bHasTower = b.Sources.Exists(static s => s is Building_EnergyTower);
            if (aHasTower != bHasTower)
                return bHasTower.CompareTo(aHasTower);

            int capCmp = b.Snapshot.RatedCapacity.CompareTo(a.Snapshot.RatedCapacity);
            if (capCmp != 0)
                return capCmp;

            int consCmp = b.Snapshot.ConsumerCount.CompareTo(a.Snapshot.ConsumerCount);
            if (consCmp != 0)
                return consCmp;

            return b.Snapshot.PipeCount.CompareTo(a.Snapshot.PipeCount);
        });

        if (isolatedConsumers.Count > 0)
        {
            float demand = 0f;
            float peak = 0f;
            int cutOff = 0;
            int inactive = 0;
            foreach (Building_HeatConsumer consumer in isolatedConsumers)
            {
                float d = Mathf.Max(0f, consumer.LiveHeatDemand);
                demand += d;
                peak += Mathf.Max(0f, consumer.RatedHeatDemand);
                if (d > HeatEpsilon)
                    cutOff++;
                else
                    inactive++;
            }

            var isoSnap = new NetworkSnapshot(
                pipeCount: 0,
                sourceCount: 0,
                activeSourceCount: 0,
                consumerCount: isolatedConsumers.Count,
                suppliedConsumerCount: 0,
                insufficientConsumerCount: 0,
                cutOffConsumerCount: cutOff,
                inactiveConsumerCount: inactive,
                fixedSupply: 0f,
                availableSupply: 0f,
                ratedCapacity: 0f,
                currentSupply: 0f,
                currentDemand: demand,
                peakDemand: peak,
                supplyFraction: 0f,
                healthState: NetworkHealthState.NoSource);

            entries.Add(new NetworkOverviewEntry(
                isoSnap,
                new List<Building_HeatSource>(),
                isolatedConsumers,
                isolatedNodes,
                isolatedConsumers[0],
                isUnconnectedGroup: true));
        }

        return entries;
    }

    internal bool Register(Building_HeatingNode node)
    {
        if (!registeredNodes.Add(node))
            return false;

        if (node is Building_HeatSource source)
            allSources.Add(source);
        else if (node is Building_HeatConsumer consumer)
            allConsumers.Add(consumer);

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

        if (node is Building_HeatSource source)
            allSources.Remove(source);
        else if (node is Building_HeatConsumer consumer)
            allConsumers.Remove(consumer);

        MarkAffectedNetworks(node);
        pendingNodes.Remove(node);

        foreach (IntVec3 cell in node.OccupiedRect())
        {
            if (!cell.InBounds(map))
                continue;

            int index = map.cellIndices.CellToIndex(cell);
            List<Building_HeatingNode> nodes = cellNodes[index];
            if (nodes != null && nodes.Remove(node) && nodes.Count == 0)
            {
                cellNodes[index] = null;
                cellOverlayStates[index] = 0;
            }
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

            float actualSupply = network.FixedSupply;
            foreach (Building_EnergyTower energyTower in network.Towers)
            {
                if (energyTower.IsManualHeatOutput)
                    actualSupply += energyTower.ConsumeCoalForHeatDemand(energyTower.ManualHeatOutputPerSecond);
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

            foreach (Building_EnergyTower energyTower in network.Towers)
            {
                if (energyTower.IsManualHeatOutput)
                    continue;
                float needed = Mathf.Max(0f, network.Demand - actualSupply);
                actualSupply += energyTower.ConsumeCoalForHeatDemand(needed);
            }

            // Preserve existing auto-tower behavior: it is asked only for live demand.
            // Tanks share the same surplus or shortfall sequentially, never their own output.
            float residual = actualSupply - network.Demand;
            if (residual > 0f)
            {
                foreach (Building_SteamAccumulator accumulator in network.Accumulators)
                {
                    residual -= accumulator.Charge(residual);
                    if (residual <= 0f)
                        break;
                }
            }
            else if (residual < 0f)
            {
                foreach (Building_SteamAccumulator accumulator in network.Accumulators)
                {
                    float output = accumulator.Discharge(-residual);
                    actualSupply += output;
                    residual += output;
                    if (residual >= 0f)
                        break;
                }
            }

            network.ActualSupply = actualSupply;

            if (network.Demand > 0f)
            {
                float fraction = network.ActualSupply > 0f ? Mathf.Min(1f, network.ActualSupply / network.Demand) : 0f;
                foreach (Building_HeatConsumer consumer in activeConsumers)
                    consumer.ReceiveHeat(fraction);
            }
        }

        activeConsumers.Clear();
        bool overlayVisible = SectionLayer_HeatingOverlay.ShouldShowOverlay(map);
        RefreshOverlayMeshes(overlayVisible);
    }

    public override void MapComponentOnGUI()
    {
        bool overlayVisible = SectionLayer_HeatingOverlay.ShouldShowOverlay(map);
        if (overlayVisible && !wasOverlayVisible)
            RefreshOverlayMeshes(overlayVisible: true);
        wasOverlayVisible = overlayVisible;

        HeatingNetworkOverlayHUD.DrawOnGUI(map, this);
    }

    internal void RefreshOverlayMeshes(bool overlayVisible)
    {
        if (!overlayVisible || registeredNodes.Count == 0)
            return;

        RebuildChangedNetworks();
        ulong dirtyFlag = (ulong)MapMeshFlagDefOf.Buildings;

        foreach (PipeNetwork network in networks)
        {
            NetworkSnapshot snapshot = ComputeSnapshot(network);
            OverlayPipeTone pipeTone = GetPipeTone(snapshot);

            foreach (IntVec3 cell in network.Cells)
            {
                if (!cell.InBounds(map))
                    continue;

                int index = map.cellIndices.CellToIndex(cell);
                OverlayDeviceTone deviceTone = ComputeCellDeviceTone(index, network, snapshot);
                byte encoded = (byte)(((byte)pipeTone << 4) | (byte)deviceTone);

                if (cellOverlayStates[index] != encoded)
                {
                    cellOverlayStates[index] = encoded;
                    map.mapDrawer.MapMeshDirty(cell, dirtyFlag);
                }
            }
        }
    }

    private OverlayDeviceTone ComputeCellDeviceTone(int cellIndex, PipeNetwork network, NetworkSnapshot snapshot)
    {
        List<Building_HeatingNode> nodes = cellNodes[cellIndex];
        if (nodes == null)
            return OverlayDeviceTone.None;

        OverlayDeviceTone best = OverlayDeviceTone.None;
        foreach (Building_HeatingNode node in nodes)
        {
            if (node is Building_HeatingPipe)
                continue;

            OverlayDeviceTone tone;
            if (node is Building_HeatSource source)
            {
                tone = source.AvailableHeatOutputPerSecond > HeatEpsilon
                    ? OverlayDeviceTone.SourceActive
                    : OverlayDeviceTone.SourceOffline;
            }
            else if (node is Building_HeatConsumer consumer)
            {
                tone = GetConsumerDeviceTone(ComputeConsumerInfoInNetwork(consumer, network, snapshot));
            }
            else if (node is Building_SteamAccumulator accumulator && accumulator.AvailableDischarge > HeatEpsilon)
            {
                tone = OverlayDeviceTone.SourceActive;
            }
            else
            {
                tone = OverlayDeviceTone.ConsumerInactive;
            }

            if (DeviceTonePriority(tone) > DeviceTonePriority(best))
                best = tone;
        }

        return best;
    }

    private ConsumerSupplyInfo ComputeConsumerInfoInNetwork(Building_HeatConsumer consumer, PipeNetwork network, NetworkSnapshot snapshot)
    {
        bool hasNetwork = network != null && network.Nodes.Count > 1;
        bool hasHeatSource = hasNetwork && network.HasSupplyDevice;
        float networkAvailable = hasNetwork ? snapshot.AvailableSupply : 0f;
        float networkFraction = hasNetwork ? snapshot.SupplyFraction : 0f;

        if (consumer.IsMissingSupportForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.MissingWall, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);
        if (consumer.IsSwitchedOffForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.SwitchedOff, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);
        if (consumer.IsBrokenDownForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.BrokenDown, 0f, 0f, 0f, networkAvailable, hasNetwork, hasHeatSource, false);

        float demand = Mathf.Max(0f, consumer.LiveHeatDemand);
        if (demand <= HeatEpsilon)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Idle, 0f, 0f, networkFraction, networkAvailable, hasNetwork, hasHeatSource, false);
        if (!hasNetwork)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoPipe, demand, 0f, 0f, 0f, false, false, false);
        if (!hasHeatSource)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoHeatSource, demand, 0f, 0f, 0f, true, false, false);
        if (snapshot.AvailableSupply <= HeatEpsilon || snapshot.SupplyFraction <= 0.0001f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.CutOff, demand, 0f, 0f, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);

        float received = demand * snapshot.SupplyFraction;
        if (snapshot.SupplyFraction < 0.999f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Insufficient, demand, received, snapshot.SupplyFraction, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);

        return new ConsumerSupplyInfo(ConsumerSupplyState.Supplied, demand, demand, 1f, snapshot.AvailableSupply, true, true, consumer.IsStandbyForUI);
    }

    private NetworkSnapshot ComputeSnapshot(PipeNetwork network)
    {
        float fixedSupply = network.ReadFixedSupply() + network.ReadManualTowerSupply();
        float autoTowerAvailable = network.ReadAutoTowerAvailableSupply();
        float availableSupply = fixedSupply + autoTowerAvailable;
        float ratedCapacity = network.ReadRatedCapacity();

        int activeSources = 0;
        foreach (Building_HeatSource source in network.Sources)
        {
            if (source.AvailableHeatOutputPerSecond > HeatEpsilon)
                activeSources++;
        }

        float currentDemand = 0f;
        float peakDemand = 0f;
        int activeConsumerCount = 0;
        int inactiveConsumerCount = 0;

        foreach (Building_HeatConsumer consumer in network.Consumers)
        {
            float d = Mathf.Max(0f, consumer.LiveHeatDemand);
            float p = Mathf.Max(0f, consumer.RatedHeatDemand);
            currentDemand += d;
            peakDemand += p;
            if (d > HeatEpsilon)
                activeConsumerCount++;
            else
                inactiveConsumerCount++;
        }

        float currentSupply = fixedSupply + Mathf.Min(autoTowerAvailable, Mathf.Max(0f, currentDemand - fixedSupply));

        // Read-only preview; inspecting never changes the stored reserve.
        float deficit = Mathf.Max(0f, currentDemand - currentSupply);
        foreach (Building_SteamAccumulator accumulator in network.Accumulators)
        {
            float output = Mathf.Min(deficit, accumulator.AvailableDischarge);
            currentSupply += output;
            availableSupply += output;
            deficit -= output;
            if (deficit <= 0f)
                break;
        }

        NetworkHealthState health;
        float fraction;
        if (!network.HasSupplyDevice)
        {
            health = NetworkHealthState.NoSource;
            fraction = 0f;
        }
        else if (availableSupply <= HeatEpsilon)
        {
            health = NetworkHealthState.Offline;
            fraction = 0f;
        }
        else if (currentDemand > availableSupply + HeatEpsilon)
        {
            health = NetworkHealthState.Deficit;
            fraction = Mathf.Clamp01(availableSupply / currentDemand);
        }
        else
        {
            health = NetworkHealthState.Surplus;
            fraction = 1f;
        }

        int supplied = 0;
        int insufficient = 0;
        int cutOff = 0;
        if (activeConsumerCount > 0)
        {
            if (health == NetworkHealthState.Surplus)
                supplied = activeConsumerCount;
            else if (health == NetworkHealthState.Deficit)
                insufficient = activeConsumerCount;
            else
                cutOff = activeConsumerCount;
        }

        return new NetworkSnapshot(
            network.PipeCount,
            network.Sources.Count,
            activeSources,
            network.Consumers.Count,
            supplied,
            insufficient,
            cutOff,
            inactiveConsumerCount,
            fixedSupply,
            availableSupply,
            ratedCapacity,
            currentSupply,
            currentDemand,
            peakDemand,
            fraction,
            health);
    }

    private static OverlayPipeTone GetPipeTone(NetworkSnapshot snapshot)
    {
        return snapshot.HealthState switch
        {
            NetworkHealthState.Surplus => OverlayPipeTone.Surplus,
            NetworkHealthState.Deficit => OverlayPipeTone.Deficit,
            NetworkHealthState.Offline => snapshot.CurrentDemand > HeatEpsilon ? OverlayPipeTone.Outage : OverlayPipeTone.Inactive,
            NetworkHealthState.NoSource => snapshot.CurrentDemand > HeatEpsilon ? OverlayPipeTone.Outage : OverlayPipeTone.Inactive,
            _ => OverlayPipeTone.Inactive
        };
    }

    private static OverlayDeviceTone GetConsumerDeviceTone(ConsumerSupplyInfo info)
    {
        return info.State switch
        {
            ConsumerSupplyState.Supplied => OverlayDeviceTone.ConsumerSupplied,
            ConsumerSupplyState.Insufficient => OverlayDeviceTone.ConsumerInsufficient,
            ConsumerSupplyState.CutOff or ConsumerSupplyState.NoHeatSource or ConsumerSupplyState.NoPipe => OverlayDeviceTone.ConsumerCutOff,
            _ => OverlayDeviceTone.ConsumerInactive
        };
    }

    private static int DeviceTonePriority(OverlayDeviceTone tone)
    {
        return tone switch
        {
            OverlayDeviceTone.ConsumerCutOff => 6,
            OverlayDeviceTone.ConsumerInsufficient => 5,
            OverlayDeviceTone.SourceOffline => 4,
            OverlayDeviceTone.SourceActive => 3,
            OverlayDeviceTone.ConsumerSupplied => 2,
            OverlayDeviceTone.ConsumerInactive => 1,
            _ => 0
        };
    }

    private static string FormatIdleStatus(ConsumerSupplyInfo info)
    {
        if (!info.HasNetwork)
            return "LastAutumn_HeatStatusNoPipe".Translate();
        if (!info.HasHeatSource)
            return "LastAutumn_HeatStatusIdleNoSource".Translate();
        if (info.NetworkAvailableSupply <= HeatEpsilon)
            return "LastAutumn_HeatStatusIdleOffline".Translate();
        if (info.SupplyFraction < 0.999f)
            return "LastAutumn_HeatStatusIdleDeficit".Translate();
        return "LastAutumn_HeatStatusIdleReady".Translate();
    }

    internal static string FormatHeat(float value)
    {
        if (Mathf.Abs(value) < HeatEpsilon)
            return "0";
        return value.ToString("0.#");
    }

    internal static string FormatSignedHeat(float value)
    {
        if (Mathf.Abs(value) < HeatEpsilon)
            return "+0";
        return value > 0f ? "+" + value.ToString("0.#") : value.ToString("0.#");
    }

    internal static string FormatPercent(float fraction) =>
        Mathf.RoundToInt(Mathf.Clamp01(fraction) * 100f) + "%";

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
                        network.Sources.Add(source);
                        if (source is Building_EnergyTower energyTower)
                        {
                            if (energyTower == tower)
                                network.Towers.Insert(0, energyTower);
                            else
                                network.Towers.Add(energyTower);
                        }
                    }
                    else if (node is Building_HeatConsumer consumer)
                    {
                        network.Consumers.Add(consumer);
                    }
                    else if (node is Building_SteamAccumulator accumulator)
                    {
                        network.Accumulators.Add(accumulator);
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
