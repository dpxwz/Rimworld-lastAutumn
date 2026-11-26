using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class SteamGeneratorProperties : DefModExtension
{
    public float heatRequiredPerSecond = 1f;
}

public sealed class Building_SteamGenerator : Building_HeatConsumer
{
    private float lastSupplyFraction;
    private int lastSupplyTick = -1;

    private SteamGeneratorProperties Properties => def.GetModExtension<SteamGeneratorProperties>();
    private CompFlickable Flickable => GetComp<CompFlickable>();
    private CompBreakdownable Breakdownable => GetComp<CompBreakdownable>();
    private CompPowerPlantSteamGenerator PowerPlant => GetComp<CompPowerPlantSteamGenerator>();

    public bool IsSwitchedOn => Flickable == null || Flickable.SwitchIsOn;
    public bool IsBrokenDown => Breakdownable != null && Breakdownable.BrokenDown;
    public float HeatRequiredPerSecond => Properties?.heatRequiredPerSecond ?? 0f;

    private bool CanOperate => Spawned && IsSwitchedOn && !IsBrokenDown;

    public float CurrentSupplyFraction
    {
        get
        {
            if (!CanOperate || lastSupplyTick < 0)
                return 0f;
            if (GenTicks.TicksGame - lastSupplyTick > GenTicks.TicksPerRealSecond)
                return 0f;
            return lastSupplyFraction;
        }
    }

    internal override float CurrentHeatDemand => CanOperate ? HeatRequiredPerSecond : 0f;
    internal override float RatedHeatDemand => CanOperate ? HeatRequiredPerSecond : 0f;
    internal override bool IsSwitchedOffForUI => !IsSwitchedOn;
    internal override bool IsBrokenDownForUI => IsBrokenDown;

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (!CanOperate)
        {
            ClearSupply();
            return;
        }

        lastSupplyFraction = Mathf.Clamp01(supplyFraction);
        lastSupplyTick = GenTicks.TicksGame;
        PowerPlant?.UpdateDesiredPowerOutput();
    }

    protected override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal is CompFlickable.FlickedOffSignal or CompBreakdownable.BreakdownSignal)
        {
            ClearSupply();
            PowerPlant?.UpdateDesiredPowerOutput();
        }
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        ClearSupply();
        base.DeSpawn(mode);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref lastSupplyFraction, "steamGenSupplyFraction", 0f);
        Scribe_Values.Look(ref lastSupplyTick, "steamGenSupplyTick", -1);
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        string heating = "LastAutumn_HeatDemand".Translate(HeatRequiredPerSecond.ToString("0.#")) + "\n" +
            network.ConsumerStatus(this);
        string netSummary = network.DescribeConsumerNetworkBrief(this);
        if (!string.IsNullOrEmpty(netSummary))
            heating += "\n" + netSummary;
        return string.IsNullOrEmpty(details) ? heating : details + "\n" + heating;
    }

    private void ClearSupply()
    {
        lastSupplyFraction = 0f;
        lastSupplyTick = -1;
    }
}

public sealed class CompPowerPlantSteamGenerator : CompPowerPlant
{
    protected override float DesiredPowerOutput
    {
        get
        {
            if (parent is not Building_SteamGenerator generator)
                return 0f;
            return base.DesiredPowerOutput * generator.CurrentSupplyFraction;
        }
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        base.PostSpawnSetup(respawningAfterLoad);
        UpdateDesiredPowerOutput();
    }
}
