using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

// The reservoir is part of the tower. Removing the control chip isolates its
// heat from the network without transferring that heat to the loose item.
internal sealed class TowerReservoir : IHeatStorage
{
    private float stored;
    internal bool allowCharging = true;
    public Building_HeatingNode Node { get; }
    public float StoredHeat => stored;
    public float MaxStoredHeat => 1000000f;
    public float StoredHeatPercent => stored / MaxStoredHeat;
    public float CurrentNaturalHeatLossPerSecond => 0f;
    public float LastNetworkHeatFlowPerSecond { get; private set; }
    public bool IsStorageSwitchedOffForUI => false;
    public float MaxChargeIntakeThisSecond => allowCharging ? Mathf.Min(1000f, MaxStoredHeat - stored) : 0f;
    public float MaxDischargeOutputThisSecond => Mathf.Min(1250f, stored);
    public float EstimatedChargeDemandForSnapshot => MaxChargeIntakeThisSecond;
    public float EstimatedDischargeAvailableForSnapshot => MaxDischargeOutputThisSecond;

    internal TowerReservoir(Building_EnergyTower tower) => Node = tower;

    internal void ExposeData()
    {
        Scribe_Values.Look(ref stored, "towerStoredHeat");
        Scribe_Values.Look(ref allowCharging, "towerAllowCharging", true);
        stored = Mathf.Clamp(stored, 0f, MaxStoredHeat);
    }

    public void BeginNetworkTick() => LastNetworkHeatFlowPerSecond = 0f;
    public float ApplyNaturalHeatLoss() => 0f;
    public void SpendStoredFraction(float fraction) => stored -= stored * Mathf.Clamp01(fraction);

    public float ReceiveCharge(float amount)
    {
        float accepted = Mathf.Clamp(amount, 0f, MaxChargeIntakeThisSecond);
        stored += accepted;
        LastNetworkHeatFlowPerSecond += accepted;
        return accepted;
    }

    public float DischargeHeat(float amount)
    {
        float released = Mathf.Clamp(amount, 0f, MaxDischargeOutputThisSecond);
        stored -= released;
        LastNetworkHeatFlowPerSecond -= released;
        return released;
    }
}

public sealed partial class Building_EnergyTower
{
    private const int MaxFlushRadius = 50;
    private const float MaxFlushHeat = 500f;
    private const float MeltPerSecond = .02f;
    private bool flushEnabled;
    private int flushRadius = 25;
    private float flushHeat;
    private List<IntVec3> snowyCells;
    private TowerReservoir reservoir;

    internal TowerReservoir Reservoir => reservoir ??= new TowerReservoir(this);
    internal string Distribution => BlueprintPlan[2];
    internal bool Flushing => Distribution == "Flush" && flushEnabled;
    internal float FlushHeat => flushHeat;

    private void ExposeDistribution()
    {
        Reservoir.ExposeData();
        ExposeRadialHeating();
        Scribe_Values.Look(ref flushEnabled, "towerFlushEnabled");
        Scribe_Values.Look(ref flushRadius, "towerFlushRadius", 25);
        Scribe_Values.Look(ref flushHeat, "towerFlushHeat");
        flushRadius = Mathf.Clamp(flushRadius, 1, MaxFlushRadius);
        if (!Flushing)
            flushHeat = 0f;
    }

    private void DistributionChanged()
    {
        ResetRadialHeating();
        flushEnabled = false;
        flushHeat = 0f;
        Reservoir.BeginNetworkTick();
        Map.GetComponent<HeatingNetwork>().TowerRefitted(this);
    }

    private static float FlushCost(int radius) =>
        MaxFlushHeat * radius * radius / (MaxFlushRadius * MaxFlushRadius);

    // Sample once per network second, including snow banked above vanilla depth.
    private float PrepareFlush()
    {
        if (!Flushing || !Spawned)
            return 0f;
        snowyCells ??= new List<IntVec3>();
        snowyCells.Clear();
        Map map = Map;
        SnowGrid snow = map.snowGrid;
        var deep = map.GetComponent<MapComponent_DeepSnow>();
        bool hasDeepSnow = deep?.HasAnyExtraSnow == true;
        int count = GenRadial.NumCellsInRadius(flushRadius);
        for (int i = 0; i < count; i++)
        {
            IntVec3 cell = Position + GenRadial.RadialPattern[i];
            if (cell.InBounds(map) && (snow.GetDepth(cell) > 0f || hasDeepSnow && deep.GetExtraDepth(cell) > 0f))
                snowyCells.Add(cell);
        }
        return snowyCells.Count == 0 ? 0f : FlushCost(flushRadius);
    }

    private void RunFlush(float requested, float available)
    {
        flushHeat = Mathf.Min(requested, available);
        if (flushHeat <= 0f)
            return;
        float melt = MeltPerSecond * (flushHeat / requested);
        SnowGrid snow = Map.snowGrid;
        foreach (IntVec3 cell in snowyCells)
            snow.AddDepth(cell, -melt);
    }

    public override void DrawExtraSelectionOverlays()
    {
        base.DrawExtraSelectionOverlays();
        if (Distribution == "Flush" && Spawned)
            GenDraw.DrawRadiusRing(Position, flushRadius, new Color(.55f, .9f, 1f));
        if (Distribution == "RadialArray" && Spawned)
            foreach (var band in RadialBands)
                GenDraw.DrawRadiusRing(Position, band.Radius, band.Color);
    }

    private void SetFlushRadius(int radius)
    {
        flushRadius = Mathf.Clamp(radius, 1, MaxFlushRadius);
        RefreshHeatingNetworkOverlay();
    }

    private IEnumerable<Gizmo> DistributionCommands()
    {
        if (Distribution == "RadialArray")
            yield return new Command_Toggle
            {
                defaultLabel = TowerBlueprint.Label("RadialAction"),
                defaultDesc = TowerBlueprint.Label("RadialHelp"),
                icon = Installed(2).def.uiIcon,
                isActive = () => RadialHeating,
                toggleAction = () =>
                {
                    if (RadialHeating)
                        ResetRadialHeating();
                    else
                        radialEnabled = true;
                    ResetCurrentOutput();
                    RefreshHeatingNetworkOverlay();
                }
            };
        if (Distribution == "Recirculation")
        {
            yield return new Gizmo_WaterTankHeatStatus(Reservoir);
            yield return new Command_Toggle
            {
                defaultLabel = "LastAutumn_WaterTankAllowChargingLabel".Translate(),
                defaultDesc = TowerBlueprint.Label("RecirculationHelp"),
                icon = Installed(2).def.uiIcon,
                isActive = () => Reservoir.allowCharging,
                toggleAction = () =>
                {
                    Reservoir.allowCharging = !Reservoir.allowCharging;
                    RefreshHeatingNetworkOverlay();
                }
            };
        }
        if (Distribution != "Flush")
            yield break;
        yield return new Command_Toggle
        {
            defaultLabel = TowerBlueprint.Label("FlushAction"),
            defaultDesc = TowerBlueprint.Label("FlushHelp"),
            icon = Installed(2).def.uiIcon,
            isActive = () => Flushing,
            toggleAction = () =>
            {
                flushEnabled = !flushEnabled;
                if (!flushEnabled)
                    flushHeat = 0f;
                RefreshHeatingNetworkOverlay();
            }
        };
        yield return new Command_Action
        {
            defaultLabel = "LA_Plan_FlushRadius".Translate(flushRadius),
            defaultDesc = "LA_Plan_FlushCost".Translate(flushRadius, FlushCost(flushRadius).ToString("0.#")),
            icon = ContentFinder<Texture2D>.Get("UI/TowerBlueprint/Pin"),
            action = () => Find.WindowStack.Add(new Dialog_Slider(
                n => "LA_Plan_FlushCost".Translate(n, FlushCost(n).ToString("0.#")),
                1, MaxFlushRadius, SetFlushRadius, flushRadius))
        };
    }
}
