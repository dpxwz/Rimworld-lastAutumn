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
    ConsumerInactive = 6,
    StorageCharging = 7,
    StorageDischarging = 8,
    StorageIdle = 9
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
    public readonly int StorageCount;
    public readonly float StoredHeat;
    public readonly float StoredHeatCapacity;
    public readonly float StorageAvailableDischarge;
    public readonly float StorageChargeDemand;
    public readonly float StorageNetFlow;
    public readonly float StorageNaturalLoss;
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
        int storageCount,
        float storedHeat,
        float storedHeatCapacity,
        float storageAvailableDischarge,
        float storageChargeDemand,
        float storageNetFlow,
        float storageNaturalLoss,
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
        StorageCount = storageCount;
        StoredHeat = storedHeat;
        StoredHeatCapacity = storedHeatCapacity;
        StorageAvailableDischarge = storageAvailableDischarge;
        StorageChargeDemand = storageChargeDemand;
        StorageNetFlow = storageNetFlow;
        StorageNaturalLoss = storageNaturalLoss;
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
    public readonly List<IHeatStorage> Storages;
    public readonly HashSet<Building_HeatingNode> Nodes;
    public readonly Building_HeatingNode AnchorNode;
    public readonly bool IsUnconnectedGroup;

    public NetworkOverviewEntry(
        NetworkSnapshot snapshot,
        List<Building_HeatSource> sources,
        List<Building_HeatConsumer> consumers,
        List<IHeatStorage> storages,
        HashSet<Building_HeatingNode> nodes,
        Building_HeatingNode anchorNode,
        bool isUnconnectedGroup = false)
    {
        Snapshot = snapshot;
        Sources = sources;
        Consumers = consumers;
        Storages = storages;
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
        public int SnapshotFrame = -1;
        public int SnapshotTick = -1;
        public NetworkSnapshot UiSnapshot;
        public readonly List<IntVec3> Cells = new();
        public readonly HashSet<Building_HeatingNode> Nodes = new();
        public readonly List<Building_HeatSource> Sources = new();
        public readonly List<Building_HeatConsumer> Consumers = new();
        public readonly List<IHeatStorage> Storages = new();
        public readonly List<Building_EnergyTower> Towers = new();
        public readonly List<Building_HeatingNode> Pipes = new();
        public int PipeCount;
        public float FixedSupply;
        public float ActualSupply;
        public float Demand;

        public bool HasRupturedPipe => Pipes.Exists(static pipe => pipe.IsPipeRuptured);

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
    private readonly List<Building_HeatStorage> allStorages = new();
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
    internal IReadOnlyList<Building_HeatStorage> AllStorages => allStorages;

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
        nodes.Exists(static node => node.IsPipe);

    internal bool HasDeviceAt(IntVec3 cell)
    {
        if (!cell.InBounds(map))
            return false;

        List<Building_HeatingNode> nodes = cellNodes[map.cellIndices.CellToIndex(cell)];
        if (nodes == null)
            return false;

        foreach (Building_HeatingNode node in nodes)
        {
            if (node is Building_HeatSource or Building_HeatConsumer or Building_HeatStorage)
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
        NetworkSnapshot snapshot = network != null ? GetUiSnapshot(network) : default;
        pipeTone = nodes.Exists(static node => node.IsPipeRuptured) ? OverlayPipeTone.Outage :
            network != null ? GetPipeTone(snapshot) : OverlayPipeTone.Inactive;
        deviceTone = ComputeCellDeviceTone(index, network, snapshot);
    }

    public bool IsConnected(Building_HeatingPipe pipe) => IsConnected((Building_HeatingNode)pipe);

    internal void TowerRefitted(Building_EnergyTower changed) => MarkAffectedNetworks(changed);

    internal float AvailableStoredHeat(Building_EnergyTower source)
    {
        RebuildChangedNetworks();
        if (!nodeNetworks.TryGetValue(source, out var network))
            return 0f;
        float available = 0f;
        foreach (var storage in network.Storages)
            if (storage.MaxDischargeOutputThisSecond > 0f)
                available += storage.StoredHeat;
        return available;
    }

    // A steam blast is a one-off withdrawal. Revalidate all storage at firing
    // time before bypassing ordinary per-second transfer limits.
    internal bool TrySpendStoredHeat(Building_EnergyTower source, float cost)
    {
        float available = AvailableStoredHeat(source);
        if (cost <= 0f || available < cost)
            return false;
        var network = nodeNetworks[source];
        foreach (var storage in network.Storages)
            if (storage.MaxDischargeOutputThisSecond > 0f)
                storage.SpendStoredFraction(cost / available);
        network.SnapshotTick = network.SnapshotFrame = -1;
        return true;
    }

    public bool IsConnected(Building_Radiator radiator) => IsConnected((Building_HeatingNode)radiator);

    public bool IsConnected(Building_HeatingNode node)
    {
        RebuildChangedNetworks();
        return nodeNetworks.TryGetValue(node, out PipeNetwork network) && network.Sources.Count > 0;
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

        nodeNetworks.TryGetValue(consumer, out PipeNetwork network);
        NetworkSnapshot snapshot = network != null ? GetUiSnapshot(network) : default;
        return ComputeConsumerInfoInNetwork(consumer, network, snapshot);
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
        if (consumer == null || !nodeNetworks.TryGetValue(consumer, out PipeNetwork network) ||
            (network.Nodes.Count <= 1 && !consumer.IsPipe))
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
            NetworkHealthState.Deficit => snap.StorageAvailableDischarge > HeatEpsilon
                ? "LastAutumn_ConsumerNetDeficitStorage".Translate(
                    FormatHeat(-snap.Balance),
                    FormatHeat(snap.CurrentDemand),
                    FormatHeat(snap.AvailableSupply),
                    FormatPercent(snap.SupplyFraction)).ToString()
                : "LastAutumn_ConsumerNetDeficit".Translate(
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
            (!node.IsPipe && network.Nodes.Count <= 1))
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
            NetworkHealthState.Deficit => snap.StorageAvailableDischarge > HeatEpsilon
                ? "LastAutumn_HeatNetDeficitStorage".Translate(
                    FormatHeat(-snap.Balance),
                    FormatHeat(snap.CurrentDemand),
                    FormatHeat(snap.AvailableSupply),
                    FormatPercent(snap.SupplyFraction)).ToString()
                : "LastAutumn_HeatNetDeficit".Translate(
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

        if (snap.StorageCount > 0)
        {
            string line3 = "LastAutumn_HeatNetStorageLine".Translate(
                Building_WaterTank.FormatStoredHeat(snap.StoredHeat),
                Building_WaterTank.FormatStoredHeat(snap.StoredHeatCapacity),
                snap.StorageCount).ToString();
            return line1 + "\n" + line2 + "\n" + line3;
        }

        return line1 + "\n" + line2;
    }

    // The legend needs totals only. Avoid copying and sorting every node for the dialog.
    internal (float available, float demand, int cutOff, int insufficient) GetOverlayTotals()
    {
        RebuildChangedNetworks();
        float available = 0f, demand = 0f;
        int cutOff = 0, insufficient = 0;
        foreach (PipeNetwork network in networks)
        {
            if (network.Sources.Count == 0 && network.Consumers.Count == 0 && network.Storages.Count == 0)
                continue;

            NetworkSnapshot snapshot = GetUiSnapshot(network);
            available += snapshot.AvailableSupply;
            demand += snapshot.CurrentDemand;
            cutOff += snapshot.CutOffConsumerCount;
            insufficient += snapshot.InsufficientConsumerCount;
        }
        return (available, demand, cutOff, insufficient);
    }

    internal List<NetworkOverviewEntry> BuildOverviewEntries()
    {
        RebuildChangedNetworks();
        var entries = new List<NetworkOverviewEntry>();
        var isolatedConsumers = new List<Building_HeatConsumer>();
        var isolatedNodes = new HashSet<Building_HeatingNode>();

        foreach (PipeNetwork network in networks)
        {
            if (network.Sources.Count == 0 && network.Consumers.Count == 0 && network.Storages.Count == 0)
                continue;

            // Single isolated consumer with no pipe attached -> collect into unconnected group.
            if (network.Nodes.Count == 1 && network.Consumers.Count == 1 && network.Sources.Count == 0 && network.Storages.Count == 0)
            {
                Building_HeatConsumer lonely = network.Consumers[0];
                isolatedConsumers.Add(lonely);
                isolatedNodes.Add(lonely);
                continue;
            }

            NetworkSnapshot snapshot = GetUiSnapshot(network);
            Building_HeatingNode anchor = network.Towers.Count > 0 ? network.Towers[0]
                : network.Sources.Count > 0 ? network.Sources[0]
                : network.Consumers.Count > 0 ? network.Consumers[0]
                : network.Storages[0].Node;
            entries.Add(new NetworkOverviewEntry(
                snapshot,
                new List<Building_HeatSource>(network.Sources),
                new List<Building_HeatConsumer>(network.Consumers),
                new List<IHeatStorage>(network.Storages),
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
                storageCount: 0,
                storedHeat: 0f,
                storedHeatCapacity: 0f,
                storageAvailableDischarge: 0f,
                storageChargeDemand: 0f,
                storageNetFlow: 0f,
                storageNaturalLoss: 0f,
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
                new List<IHeatStorage>(),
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
        else if (node is Building_HeatStorage storage)
            allStorages.Add(storage);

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

        if (node.IsPipe)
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
        else if (node is Building_HeatStorage storage)
            allStorages.Remove(storage);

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

        if (node.IsPipe)
            PipeCount--;
        return true;
    }

    // Room equalization runs in MapPreTick at tick 7 mod 120. TickManager
    // increments TicksGame before MapPostTick dispatches map components.
    private const int AfterRoomEqualization = 8;
    private const int RuptureSteamInterval = 12;
    internal static bool IsRoomHeatingTick => GenTicks.TicksGame % 120 == AfterRoomEqualization;

    public override void MapComponentTick()
    {
        if (GenTicks.TicksGame % GenTicks.TicksPerRealSecond != AfterRoomEqualization)
        {
            if (GenTicks.TicksGame % RuptureSteamInterval == AfterRoomEqualization)
                EmitRuptureSteam();
            return;
        }

        RebuildChangedNetworks();
        tower?.ResetCurrentOutput();

        foreach (PipeNetwork network in networks)
        {
            network.FixedSupply = network.ReadFixedSupply();
            network.Demand = 0f;

            for (int i = 0; i < network.Storages.Count; i++)
            {
                IHeatStorage storage = network.Storages[i];
                storage.BeginNetworkTick();
                storage.ApplyNaturalHeatLoss();
            }

            float actualSupply = network.FixedSupply;
            foreach (Building_EnergyTower energyTower in network.Towers)
            {
                if (energyTower.IsManualHeatOutput)
                    actualSupply += energyTower.ConsumeCoalForHeatDemand(energyTower.ManualHeatOutputPerSecond);
            }

            bool pump = network.Towers.Exists(static t => t.Distribution == "Pump");
            activeConsumers.Clear();
            foreach (Building_HeatConsumer consumer in network.Consumers)
            {
                if (consumer is Building_Radiator radiator)
                {
                    if (IsRoomHeatingTick)
                        radiator.SampleHeatDemand();
                    radiator.PumpActive = pump;
                }
                float demand = consumer.CurrentHeatDemand;
                if (demand <= 0f)
                    continue;
                network.Demand += demand;
                activeConsumers.Add(consumer);
            }

            if (network.HasRupturedPipe)
                network.Demand = float.PositiveInfinity;

            float totalChargeDemand = 0f;
            for (int i = 0; i < network.Storages.Count; i++)
                totalChargeDemand += network.Storages[i].MaxChargeIntakeThisSecond;

            float remainingAutoNeed = Mathf.Max(0f, network.Demand + totalChargeDemand - actualSupply);
            foreach (Building_EnergyTower energyTower in network.Towers)
            {
                if (energyTower.IsManualHeatOutput)
                    continue;

                if (remainingAutoNeed <= 0f && energyTower.PowerHeatTarget <= 0 &&
                    !energyTower.Flushing && !energyTower.RadialHeating && energyTower.RepairHeatRequest <= 0f)
                {
                    energyTower.ResetCurrentOutput();
                    continue;
                }

                float produced = energyTower.ConsumeCoalForHeatDemand(remainingAutoNeed);
                actualSupply += produced;
                remainingAutoNeed = Mathf.Max(0f, remainingAutoNeed - produced);
            }

            float totalAvailableDischarge = 0f;
            for (int i = 0; i < network.Storages.Count; i++)
                totalAvailableDischarge += network.Storages[i].MaxDischargeOutputThisSecond;

            // Pipes in a connected network share its heat flow, even when a leak consumes the entire output.
            bool hasHeatFlow = actualSupply > 0f || (network.Demand > actualSupply && totalAvailableDischarge > 0f);
            foreach (Building_HeatingNode pipe in network.Pipes)
                pipe.UpdatePipeIce(hasHeatFlow);

            // A new rupture consumes heat immediately, before charging storage or serving consumers.
            if (network.HasRupturedPipe)
                network.Demand = float.PositiveInfinity;

            if (actualSupply >= network.Demand)
            {
                float surplus = actualSupply - network.Demand;
                if (surplus > 0f && totalChargeDemand > 0f)
                {
                    float chargeFraction = Mathf.Min(1f, surplus / totalChargeDemand);
                    for (int i = 0; i < network.Storages.Count; i++)
                    {
                        IHeatStorage storage = network.Storages[i];
                        float intake = storage.MaxChargeIntakeThisSecond;
                        if (intake > 0f)
                            storage.ReceiveCharge(intake * chargeFraction);
                    }
                }
            }
            else
            {
                float deficit = network.Demand - actualSupply;
                if (deficit > 0f && totalAvailableDischarge > 0f)
                {
                    float dischargeFraction = Mathf.Min(1f, deficit / totalAvailableDischarge);
                    for (int i = 0; i < network.Storages.Count; i++)
                    {
                        IHeatStorage storage = network.Storages[i];
                        float avail = storage.MaxDischargeOutputThisSecond;
                        if (avail > 0f)
                            actualSupply += storage.DischargeHeat(avail * dischargeFraction);
                    }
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
        EmitRuptureSteam();
        bool overlayVisible = SectionLayer_HeatingOverlay.ShouldShowOverlay(map);
        RefreshOverlayMeshes(overlayVisible);
    }

    private void EmitRuptureSteam()
    {
        FleckDef steamDef = LastAutumnDefs.LastAutumn_Fleck_PipeRuptureSteam;
        if (steamDef == null || Find.CurrentMap != map || Find.CameraDriver == null)
            return;

        CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(3);
        Rand.PushState();
        try
        {
            foreach (PipeNetwork network in networks)
            {
                // An infinite demand is the leak, and ActualSupply includes heat released from storage.
                if (!float.IsPositiveInfinity(network.Demand) || network.ActualSupply <= 0f)
                    continue;

                foreach (Building_HeatingNode pipe in network.Pipes)
                {
                    if (!pipe.Spawned || !pipe.IsPipeRuptured || !viewRect.Contains(pipe.Position) || pipe.Position.Fogged(map))
                        continue;

                    // Keep each pipe's jet pointed in a stable direction until the steam disperses.
                    float direction = Rand.RangeSeeded(0f, 360f, pipe.thingIDNumber);
                    FleckCreationData data = FleckMaker.GetDataStatic(pipe.TrueCenter(), map, steamDef, Rand.Range(0.32f, 0.48f));
                    data.velocityAngle = direction + Rand.Range(-16f, 16f);
                    data.velocitySpeed = Rand.Range(2.2f, 3.2f);
                    data.rotation = Rand.Range(0f, 360f);
                    data.rotationRate = Rand.Range(-35f, 35f);
                    data.instanceColor = new Color(0.95f, 0.98f, 1f, Rand.Range(0.78f, 0.95f));
                    map.flecks.CreateFleck(data);
                }
            }
        }
        finally
        {
            Rand.PopState();
        }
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
            NetworkSnapshot snapshot = GetUiSnapshot(network, refresh: true);
            OverlayPipeTone pipeTone = GetPipeTone(snapshot);

            foreach (IntVec3 cell in network.Cells)
            {
                if (!cell.InBounds(map))
                    continue;

                int index = map.cellIndices.CellToIndex(cell);
                OverlayDeviceTone deviceTone = ComputeCellDeviceTone(index, network, snapshot);
                OverlayPipeTone cellPipeTone = cellNodes[index].Exists(static node => node.IsPipeRuptured)
                    ? OverlayPipeTone.Outage : pipeTone;
                byte encoded = (byte)(((byte)cellPipeTone << 4) | (byte)deviceTone);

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
            else if (node is Building_HeatStorage storage)
            {
                tone = GetStorageDeviceTone(storage);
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
        bool hasNetwork = network != null && (network.Nodes.Count > 1 || consumer.IsPipe);
        bool hasHeatSource = hasNetwork && (network.Sources.Count > 0 || snapshot.StorageAvailableDischarge > HeatEpsilon);
        float effectiveAvailable = hasNetwork ? snapshot.AvailableSupply + snapshot.StorageAvailableDischarge : 0f;
        float networkFraction = hasNetwork ? snapshot.SupplyFraction : 0f;

        if (consumer.IsMissingSupportForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.MissingWall, 0f, 0f, 0f, effectiveAvailable, hasNetwork, hasHeatSource, false);
        if (consumer.IsSwitchedOffForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.SwitchedOff, 0f, 0f, 0f, effectiveAvailable, hasNetwork, hasHeatSource, false);
        if (consumer.IsBrokenDownForUI)
            return new ConsumerSupplyInfo(ConsumerSupplyState.BrokenDown, 0f, 0f, 0f, effectiveAvailable, hasNetwork, hasHeatSource, false);

        float demand = Mathf.Max(0f, consumer.LiveHeatDemand);
        if (demand <= HeatEpsilon)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Idle, 0f, 0f, networkFraction, effectiveAvailable, hasNetwork, hasHeatSource, false);
        if (!hasNetwork)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoPipe, demand, 0f, 0f, 0f, false, false, false);
        if (!hasHeatSource)
            return new ConsumerSupplyInfo(ConsumerSupplyState.NoHeatSource, demand, 0f, 0f, 0f, true, false, false);
        if (effectiveAvailable <= HeatEpsilon || snapshot.SupplyFraction <= 0.0001f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.CutOff, demand, 0f, 0f, effectiveAvailable, true, true, consumer.IsStandbyForUI);

        float received = demand * snapshot.SupplyFraction;
        if (snapshot.SupplyFraction < 0.999f)
            return new ConsumerSupplyInfo(ConsumerSupplyState.Insufficient, demand, received, snapshot.SupplyFraction, effectiveAvailable, true, true, consumer.IsStandbyForUI);

        return new ConsumerSupplyInfo(ConsumerSupplyState.Supplied, demand, demand, 1f, effectiveAvailable, true, true, consumer.IsStandbyForUI);
    }

    // Each rebuilt pipe network starts with an empty cache. Explicit mesh refreshes
    // also cover same-frame changes such as toggling a tank while paused.
    private NetworkSnapshot GetUiSnapshot(PipeNetwork network, bool refresh = false)
    {
        int frame = Time.frameCount;
        int tick = GenTicks.TicksGame;
        if (refresh || network.SnapshotFrame != frame || network.SnapshotTick != tick)
        {
            network.UiSnapshot = ComputeSnapshot(network);
            network.SnapshotFrame = frame;
            network.SnapshotTick = tick;
        }
        return network.UiSnapshot;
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

        if (network.HasRupturedPipe)
        {
            currentDemand = float.PositiveInfinity;
            peakDemand = float.PositiveInfinity;
        }

        float storedHeat = 0f;
        float storedHeatCapacity = 0f;
        float storageAvailableDischarge = 0f;
        float storageChargeDemand = 0f;
        float storageNetFlow = 0f;
        float storageNaturalLoss = 0f;

        for (int i = 0; i < network.Storages.Count; i++)
        {
            IHeatStorage storage = network.Storages[i];
            storedHeat += storage.StoredHeat;
            storedHeatCapacity += storage.MaxStoredHeat;
            storageAvailableDischarge += storage.EstimatedDischargeAvailableForSnapshot;
            storageChargeDemand += storage.EstimatedChargeDemandForSnapshot;
            storageNetFlow += storage.LastNetworkHeatFlowPerSecond;
            storageNaturalLoss += storage.CurrentNaturalHeatLossPerSecond;
        }

        float currentSupply;
        if (availableSupply >= currentDemand)
        {
            float autoUsed = Mathf.Min(autoTowerAvailable, Mathf.Max(0f, currentDemand + storageChargeDemand - fixedSupply));
            currentSupply = fixedSupply + autoUsed;
        }
        else
        {
            float storageSupport = Mathf.Min(currentDemand - availableSupply, storageAvailableDischarge);
            currentSupply = availableSupply + storageSupport;
        }

        NetworkHealthState health;
        float fraction;
        if (currentDemand > availableSupply + HeatEpsilon)
        {
            if (availableSupply + storageAvailableDischarge <= HeatEpsilon)
            {
                health = network.Sources.Count == 0 ? NetworkHealthState.NoSource : NetworkHealthState.Offline;
                fraction = 0f;
            }
            else
            {
                health = NetworkHealthState.Deficit;
                fraction = Mathf.Clamp01((availableSupply + storageAvailableDischarge) / currentDemand);
            }
        }
        else
        {
            if (network.Sources.Count == 0)
            {
                health = NetworkHealthState.NoSource;
                fraction = storageAvailableDischarge > HeatEpsilon ? 1f : 0f;
            }
            else if (availableSupply <= HeatEpsilon)
            {
                health = NetworkHealthState.Offline;
                fraction = storageAvailableDischarge > HeatEpsilon ? 1f : 0f;
            }
            else
            {
                health = NetworkHealthState.Surplus;
                fraction = 1f;
            }
        }

        int supplied = 0;
        int insufficient = 0;
        int cutOff = 0;
        if (activeConsumerCount > 0)
        {
            if (fraction >= 0.999f)
                supplied = activeConsumerCount;
            else if (fraction > 0.0001f)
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
            network.Storages.Count,
            storedHeat,
            storedHeatCapacity,
            storageAvailableDischarge,
            storageChargeDemand,
            storageNetFlow,
            storageNaturalLoss,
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

    private static OverlayDeviceTone GetStorageDeviceTone(Building_HeatStorage storage)
    {
        if (storage == null || storage.IsStorageSwitchedOffForUI)
            return OverlayDeviceTone.StorageIdle;

        if (storage.LastNetworkHeatFlowPerSecond < -HeatEpsilon)
            return OverlayDeviceTone.StorageDischarging;
        if (storage.LastNetworkHeatFlowPerSecond > HeatEpsilon)
            return OverlayDeviceTone.StorageCharging;
        return storage.StoredHeat > HeatEpsilon ? OverlayDeviceTone.StorageCharging : OverlayDeviceTone.StorageIdle;
    }

    private static int DeviceTonePriority(OverlayDeviceTone tone)
    {
        return tone switch
        {
            OverlayDeviceTone.ConsumerCutOff => 9,
            OverlayDeviceTone.ConsumerInsufficient => 8,
            OverlayDeviceTone.SourceOffline => 7,
            OverlayDeviceTone.StorageDischarging => 6,
            OverlayDeviceTone.SourceActive => 5,
            OverlayDeviceTone.StorageCharging => 4,
            OverlayDeviceTone.ConsumerSupplied => 3,
            OverlayDeviceTone.StorageIdle => 2,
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
        if (float.IsPositiveInfinity(value))
            return "∞";
        if (float.IsNegativeInfinity(value))
            return "-∞";
        if (Mathf.Abs(value) < HeatEpsilon)
            return "0";
        return value.ToString("0.#");
    }

    internal static string FormatSignedHeat(float value)
    {
        if (Mathf.Abs(value) < HeatEpsilon)
            return "+0";
        return value > 0f ? "+" + FormatHeat(value) : FormatHeat(value);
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
                            if (energyTower.Distribution == "Recirculation")
                                network.Storages.Add(energyTower.Reservoir);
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
                    else if (node is Building_HeatStorage storage)
                    {
                        network.Storages.Add(storage);
                    }

                    if (node.IsPipe)
                    {
                        network.PipeCount++;
                        network.Pipes.Add(node);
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
