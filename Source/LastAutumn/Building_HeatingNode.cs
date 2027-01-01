using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal interface IHeatingPipe
{
}

public abstract class Building_HeatingNode : Building
{
    // HeatingNetwork updates each pipe once per simulated second (1,000 times per day).
    private const float FreezePerDegreePerDay = 0.025f;
    private const float ThawDays = 0.12f;
    private const float RuptureThreshold = 0.5f;
    private const float DaysPerNetworkTick = (float)GenTicks.TicksPerRealSecond / GenDate.TicksPerDay;

    private float pipeIce;
    private bool pipeRuptured;

    protected virtual bool ConnectsToHeatingNetwork => true;
    internal bool IsPipe => this is IHeatingPipe;
    internal bool IsPipeRuptured => pipeRuptured && HitPoints < MaxHitPoints;

    public override void ExposeData()
    {
        base.ExposeData();
        if (!IsPipe)
            return;

        Scribe_Values.Look(ref pipeIce, "pipeIce", 0f);
        Scribe_Values.Look(ref pipeRuptured, "pipeRuptured", false);
    }

    internal void UpdatePipeIce(bool hasHeatFlow)
    {
        if (IsPipeRuptured)
            return;

        // A ruptured pipe can freeze again once it has been completely repaired.
        pipeRuptured = false;
        if (!hasHeatFlow)
        {
            if (pipeIce < 1f)
            {
                float degreesBelowFreezing = Mathf.Max(0f, -AmbientTemperature);
                pipeIce = Mathf.Clamp01(pipeIce + degreesBelowFreezing * FreezePerDegreePerDay * DaysPerNetworkTick);
            }
            return;
        }

        if (pipeIce >= RuptureThreshold)
        {
            float severity = Mathf.InverseLerp(RuptureThreshold, 1f, pipeIce);
            if (Rand.Chance(Mathf.Lerp(0.002f, 0.04f, severity)))
            {
                pipeIce = 0f;
                pipeRuptured = true;
                HitPoints = 1;
                Map.listerBuildingsRepairable.Notify_BuildingTookDamage(this);
                if (Faction?.IsPlayer == true)
                    Messages.Message("LastAutumn_PipeRuptureMessage".Translate(LabelCap), this, MessageTypeDefOf.NegativeEvent);
                return;
            }
        }

        pipeIce = Mathf.Max(0f, pipeIce - DaysPerNetworkTick / ThawDays);
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!IsPipe)
            return details;

        string iceStatus = "LastAutumn_PipeIceStatus".Translate(HeatingNetwork.FormatPercent(pipeIce));
        if (IsPipeRuptured)
            iceStatus += "\n" + "LastAutumn_PipeRuptureStatus".Translate();
        return string.IsNullOrEmpty(details) ? iceStatus : details + "\n" + iceStatus;
    }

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
            toggleAction = () => network.ToggleOverlay()
        };
        yield return new Command_Action
        {
            defaultLabel = "LastAutumn_HeatingOverview".Translate(),
            defaultDesc = "LastAutumn_HeatingOverviewDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("Things/Building/LastAutumn/SteamHub/SteamHub"),
            action = () => Dialog_HeatingNetworkOverview.OpenOrFocus(Map, this)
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
    internal virtual float LiveHeatDemand => CurrentHeatDemand;
    internal virtual float RatedHeatDemand => LiveHeatDemand;
    internal virtual bool IsSwitchedOffForUI => false;
    internal virtual bool IsBrokenDownForUI => false;
    internal virtual bool IsMissingSupportForUI => false;
    internal virtual bool IsStandbyForUI => false;
    internal abstract void ReceiveHeat(float supplyFraction);
}

public abstract class Building_HeatSource : Building_HeatingNode
{
    public abstract float HeatOutputPerSecond { get; }
    public virtual float MaxHeatOutputPerSecond => HeatOutputPerSecond;
    public virtual float AvailableHeatOutputPerSecond => HeatOutputPerSecond;
    public virtual bool IsSourceSwitchedOffForUI => false;
    public virtual bool IsSourceOutOfFuelForUI => false;
    public virtual bool IsSourceMaintenanceShutdownForUI => false;
    public virtual bool IsSourceBlockedByRoofForUI => false;
    protected string HeatOutputDescription => "LastAutumn_HeatOutput".Translate(HeatOutputPerSecond.ToString("0.#"));

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned || !ConnectsToHeatingNetwork)
            return details;

        string network = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this, includeComposition: false);
        return string.IsNullOrEmpty(details) ? network : details + "\n" + network;
    }
}

internal interface IHeatStorage
{
    Building_HeatingNode Node { get; }
    float StoredHeat { get; }
    float MaxStoredHeat { get; }
    float StoredHeatPercent { get; }
    float LastNetworkHeatFlowPerSecond { get; }
    float CurrentNaturalHeatLossPerSecond { get; }
    bool IsStorageSwitchedOffForUI { get; }
    float MaxChargeIntakeThisSecond { get; }
    float MaxDischargeOutputThisSecond { get; }
    float EstimatedChargeDemandForSnapshot { get; }
    float EstimatedDischargeAvailableForSnapshot { get; }
    void BeginNetworkTick();
    float ApplyNaturalHeatLoss();
    float ReceiveCharge(float amount);
    float DischargeHeat(float amount);
    void SpendStoredFraction(float fraction);
}

public abstract class Building_HeatStorage : Building_HeatingNode, IHeatStorage
{
    public Building_HeatingNode Node => this;
    public abstract float StoredHeat { get; }
    public abstract float MaxStoredHeat { get; }
    public abstract float MaxChargePerSecond { get; }
    public abstract float MaxDischargePerSecond { get; }
    public abstract float CurrentNaturalHeatLossPerSecond { get; }
    public abstract float PotentialNaturalHeatLossPerSecond { get; }
    public abstract float OptimalAmbientTemperature { get; }
    public abstract float MinHeatLossPerSecond { get; }
    public abstract float LastNetworkHeatFlowPerSecond { get; }
    public abstract float LastNaturalHeatLossPerSecond { get; }
    public virtual bool IsStorageSwitchedOffForUI => false;
    public virtual bool AllowChargingForUI => true;
    public float StoredHeatPercent => MaxStoredHeat > 0f ? Mathf.Clamp01(StoredHeat / MaxStoredHeat) : 0f;

    public abstract float MaxChargeIntakeThisSecond { get; }
    public abstract float MaxDischargeOutputThisSecond { get; }
    public abstract float EstimatedChargeDemandForSnapshot { get; }
    public abstract float EstimatedDischargeAvailableForSnapshot { get; }

    public abstract void BeginNetworkTick();
    public abstract float ApplyNaturalHeatLoss();
    public abstract float ReceiveCharge(float amount);
    public abstract float DischargeHeat(float amount);
    public abstract void SpendStoredFraction(float fraction);
}
