using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class SnowMeltPipeProperties : DefModExtension
{
    public float heatRequiredPerSecond = 4f;
    public float snowMeltPerSecond = 0.015f;
    public int meltRadius = 1;
}

public sealed class Building_SnowMeltHeatingPipe : Building_HeatConsumer, IHeatingPipe
{
    private const float ActiveHeatSupplyEpsilon = 0.001f;
    private const int HeatSupplyTimeoutTicks = GenTicks.TicksPerRealSecond * 2;

    private OverlayHandle? switchedOffOverlay;
    private float lastHeatSupplyFraction;
    private int lastHeatSuppliedTick = -9999;

    private SnowMeltPipeProperties Properties => def.GetModExtension<SnowMeltPipeProperties>();
    private CompFlickable Flickable => GetComp<CompFlickable>();

    public bool IsSwitchedOn => Flickable == null || Flickable.SwitchIsOn;
    public float HeatRequiredPerSecond => Properties?.heatRequiredPerSecond ?? 0f;
    public float SnowMeltPerSecond => Properties?.snowMeltPerSecond ?? 0f;
    public int MeltRadius => Properties?.meltRadius ?? 1;

    internal float CurrentHeatSupplyFraction =>
        Spawned && IsSwitchedOn && Find.TickManager.TicksGame - lastHeatSuppliedTick <= HeatSupplyTimeoutTicks
            ? lastHeatSupplyFraction
            : 0f;

    internal bool IsSupplyingProxyHeat => CurrentHeatSupplyFraction > ActiveHeatSupplyEpsilon;

    internal override float CurrentHeatDemand => IsSwitchedOn ? HeatRequiredPerSecond : 0f;
    internal override float RatedHeatDemand => IsSwitchedOn ? HeatRequiredPerSecond : 0f;
    internal override bool IsSwitchedOffForUI => !IsSwitchedOn;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lastHeatSupplyFraction, "lastHeatSupplyFraction", 0f);
        Scribe_Values.Look(ref lastHeatSuppliedTick, "lastHeatSuppliedTick", -9999);
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        UpdateSwitchedOffOverlay();
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        base.DeSpawn(mode);
        switchedOffOverlay = null;
        lastHeatSupplyFraction = 0f;
        lastHeatSuppliedTick = -9999;
    }

    protected override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal == CompFlickable.FlickedOffSignal)
            lastHeatSupplyFraction = 0f;
        if (signal is CompFlickable.FlickedOnSignal or CompFlickable.FlickedOffSignal)
            UpdateSwitchedOffOverlay();
    }

    public override void Print(SectionLayer layer)
    {
        if (!HeatingPipeGraphic.TryPrintPipe(this, layer))
            base.Print(layer);
    }

    internal override void ReceiveHeat(float supplyFraction)
    {
        float clampedSupply = Spawned && IsSwitchedOn ? Mathf.Clamp01(supplyFraction) : 0f;
        lastHeatSupplyFraction = clampedSupply;
        lastHeatSuppliedTick = Find.TickManager.TicksGame;

        if (clampedSupply <= 0f)
            return;

        float meltAmount = SnowMeltPerSecond * clampedSupply;
        if (meltAmount <= 0f)
            return;

        Map map = Map;
        SnowGrid snowGrid = map.snowGrid;
        MapComponent_DeepSnow deepSnow = map.GetComponent<MapComponent_DeepSnow>();
        bool hasAnyDeepSnow = deepSnow != null && deepSnow.HasAnyExtraSnow;

        foreach (IntVec3 cell in CellRect.CenteredOn(Position, MeltRadius))
        {
            if (!cell.InBounds(map))
                continue;

            bool hasSnow = snowGrid.GetDepth(cell) > 0f || (hasAnyDeepSnow && deepSnow.GetExtraDepth(cell) > 0f);
            if (!hasSnow)
                continue;

            snowGrid.AddDepth(cell, -meltAmount);
        }
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        string heating = "LastAutumn_HeatDemand".Translate(HeatRequiredPerSecond.ToString("0.#")) + "\n" +
            network.ConsumerStatus(this) + "\n" +
            network.DescribeNetwork(this, includeComposition: true);
        return string.IsNullOrEmpty(details) ? heating : details + "\n" + heating;
    }

    private void UpdateSwitchedOffOverlay()
    {
        if (!Spawned)
            return;

        if (IsSwitchedOn)
        {
            if (switchedOffOverlay.HasValue)
                Map.overlayDrawer.Disable(this, ref switchedOffOverlay);
        }
        else if (!switchedOffOverlay.HasValue)
        {
            switchedOffOverlay = Map.overlayDrawer.Enable(this, OverlayTypes.PowerOff);
        }
    }
}
