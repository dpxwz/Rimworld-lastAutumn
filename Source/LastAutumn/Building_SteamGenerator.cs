using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompProperties_SteamGenerator : CompProperties_Power
{
    public float heatPerSecond;

    public CompProperties_SteamGenerator() => compClass = typeof(CompSteamGenerator);
}

public sealed class CompSteamGenerator : CompPowerPlant
{
    private float suppliedFraction;
    private int lastPoweredTick = -1;

    internal float RatedHeatDemand => ((CompProperties_SteamGenerator)props).heatPerSecond;
    internal bool Running => PowerOn && flickableComp.SwitchIsOn && !breakdownableComp.BrokenDown;

    protected override float DesiredPowerOutput =>
        GenTicks.TicksGame <= lastPoweredTick ? base.DesiredPowerOutput * suppliedFraction : 0f;

    internal void SupplyHeat(float fraction)
    {
        suppliedFraction = fraction;
        // The network only calls consumers with a positive allocation.
        lastPoweredTick = GenTicks.TicksGame + GenTicks.TicksPerRealSecond;
        UpdateDesiredPowerOutput();
    }

    public override void SetUpPowerVars()
    {
        base.SetUpPowerVars();
        PowerOutput = DesiredPowerOutput;
    }

    public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
    {
        lastPoweredTick = -1;
        base.PostDeSpawn(map, mode);
    }
}

public sealed class Building_SteamGenerator : Building_HeatConsumer
{
    private CompSteamGenerator generator;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        generator = GetComp<CompSteamGenerator>();
        base.SpawnSetup(map, respawningAfterLoad);
    }

    internal override float CurrentHeatDemand => generator.Running ? generator.RatedHeatDemand : 0f;
    internal override void ReceiveHeat(float supplyFraction) => generator.SupplyHeat(supplyFraction);

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        string heat = "LastAutumn_HeatDemand".Translate(generator.RatedHeatDemand.ToString("0.#")) +
            "\n" + Map.GetComponent<HeatingNetwork>().ConsumerStatus(this);
        return string.IsNullOrEmpty(details) ? heat : details + "\n" + heat;
    }
}
