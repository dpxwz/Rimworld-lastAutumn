using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class RadiatorProperties : DefModExtension
{
    public float heatRequiredPerSecond = 1f;
    public IntVec3 wallOffset = IntVec3.Zero;

    internal bool HasWallSupport(IntVec3 position, Rot4 rotation, ThingDef def, Map map)
    {
        if (wallOffset == IntVec3.Zero)
            return true;

        IntVec3 offset = wallOffset.RotatedBy(rotation);
        CellRect footprint = GenAdj.OccupiedRect(position, rotation, def.size);
        foreach (IntVec3 cell in footprint)
        {
            IntVec3 wallCell = cell + offset;
            if (footprint.Contains(wallCell))
                continue;

            if (!wallCell.InBounds(map) || wallCell.GetEdifice(map)?.def.building.supportsWallAttachments != true)
                return false;
        }

        return true;
    }
}

public sealed class Building_Radiator : Building_HeatConsumer
{
    private OverlayHandle? switchedOffOverlay;
    private bool heating;
    private float previousSecondSupply;
    internal bool PumpActive { get; set; }
    private float PumpFactor => PumpActive ? 1.35f : 1f;
    private float lastHeatSupplyFraction;
    private int lastHeatSuppliedTick = -9999;

    private RadiatorProperties Properties => def.GetModExtension<RadiatorProperties>();
    private CompTempControl TemperatureControl => GetComp<CompTempControl>();
    private CompFlickable Flickable => GetComp<CompFlickable>();
    private bool HasWallSupport => Properties.HasWallSupport(Position, Rotation, def, Map);

    public bool IsSwitchedOn => Flickable == null || Flickable.SwitchIsOn;
    public float HeatRequiredPerSecond => Properties.heatRequiredPerSecond;
    private float StandbyHeatRequiredPerSecond => HeatRequiredPerSecond * TemperatureControl.Props.lowPowerConsumptionFactor;
    internal bool IsHotAndSupplied => Spawned && IsSwitchedOn && HasWallSupport &&
        lastHeatSupplyFraction > 0.05f && Find.TickManager.TicksGame - lastHeatSuppliedTick <= 120;
    internal bool IsActivelyHeating => IsHotAndSupplied && heating;

    public override void ExposeData()
    {
        base.ExposeData();
        bool pump = PumpActive;
        Scribe_Values.Look(ref pump, "towerPump");
        PumpActive = pump;
        Scribe_Values.Look(ref heating, "radiatorHeating");
        Scribe_Values.Look(ref lastHeatSupplyFraction, "radiatorSupplyFraction");
        Scribe_Values.Look(ref lastHeatSuppliedTick, "radiatorSupplyTick", -9999);
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        map.GetComponent<MapComponent_IndoorFrost>().Radiators.Add(this);
        UpdateSwitchedOffOverlay();
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        Map.GetComponent<MapComponent_IndoorFrost>().Radiators.Remove(this);
        base.DeSpawn(mode);
        switchedOffOverlay = null;
        ResetHeating();
    }

    protected override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal == CompFlickable.FlickedOffSignal)
            ResetHeating();
        if (signal is CompFlickable.FlickedOnSignal or CompFlickable.FlickedOffSignal)
            UpdateSwitchedOffOverlay();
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

    internal override float CurrentHeatDemand
    {
        get
        {
            if (!IsSwitchedOn || !HasWallSupport)
                return 0f;
            return heating ? HeatRequiredPerSecond : StandbyHeatRequiredPerSecond;
        }
    }

    internal override float RatedHeatDemand => IsSwitchedOn && HasWallSupport ? HeatRequiredPerSecond : 0f;
    internal override bool IsSwitchedOffForUI => !IsSwitchedOn;
    internal override bool IsMissingSupportForUI => !HasWallSupport;
    internal override bool IsStandbyForUI => IsSwitchedOn && HasWallSupport && !heating;

    private void ResetHeating()
    {
        heating = false;
        lastHeatSupplyFraction = 0f;
        lastHeatSuppliedTick = -9999;
    }

    internal void SampleHeatDemand()
    {
        // Only a full-power request from the intervening network tick can
        // contribute heat. Standby and missed deliveries carry no energy.
        previousSecondSupply = heating && GenTicks.TicksGame - lastHeatSuppliedTick == GenTicks.TicksPerRealSecond
            ? lastHeatSupplyFraction * PumpFactor : 0f;
        Room room = Position.GetRoom(Map);
        heating = IsSwitchedOn && HasWallSupport && room != null && !room.UsesOutdoorTemperature &&
            room.Temperature < Mathf.Min(TemperatureControl.TargetTemperature, 120f);
    }

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (!IsSwitchedOn)
            return;

        if (supplyFraction > 0f)
        {
            lastHeatSupplyFraction = supplyFraction;
            lastHeatSuppliedTick = GenTicks.TicksGame;
        }

        if (!heating || !HeatingNetwork.IsRoomHeatingTick)
            return;

        float suppliedSeconds = previousSecondSupply + supplyFraction * PumpFactor;
        if (suppliedSeconds <= 0f)
            return;

        CompTempControl control = TemperatureControl;
        float efficiency = Mathf.InverseLerp(120f, 20f, AmbientTemperature);
        float energy = control.Props.energyPerSecond * efficiency * suppliedSeconds;
        float change = GenTemperature.ControlTemperatureTempChange(Position, Map, energy, control.TargetTemperature);
        if (change > 0f)
            Position.GetRoom(Map).Temperature += change;
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        string heating = "LastAutumn_RadiatorHeatDemandLine".Translate(
            HeatRequiredPerSecond.ToString("0.#"),
            StandbyHeatRequiredPerSecond.ToString("0.#"));
        heating += "\n" + (HasWallSupport ? network.ConsumerStatus(this) : "LastAutumn_RadiatorNeedsWall".Translate().ToString());
        if (PumpActive)
            heating += "\n" + TowerBlueprint.Label("PumpBonus");
        string netSummary = network.DescribeConsumerNetworkBrief(this);
        if (!string.IsNullOrEmpty(netSummary))
            heating += "\n" + netSummary;
        return string.IsNullOrEmpty(details) ? heating : details + "\n" + heating;
    }
}

public sealed class PlaceWorker_WallRadiator : PlaceWorker
{
    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        var def = (ThingDef)checkingDef;
        return def.GetModExtension<RadiatorProperties>().HasWallSupport(loc, rot, def, map)
            ? AcceptanceReport.WasAccepted
            : new AcceptanceReport("LastAutumn_RadiatorNeedsWall".Translate());
    }
}
