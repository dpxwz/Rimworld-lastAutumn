using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class SteamHubProperties : DefModExtension
{
    public float heatOutputPerSecond;
}

public sealed class Building_SteamHub : Building_HeatSource
{
    private CompFlickable Flickable => GetComp<CompFlickable>();
    private CompRefuelable Refuelable => GetComp<CompRefuelable>();

    public bool IsSwitchedOn => Flickable == null || Flickable.SwitchIsOn;
    public bool HasCoal => Refuelable == null || Refuelable.HasFuel;
    public bool IsActive => IsSwitchedOn && HasCoal;
    public override float MaxHeatOutputPerSecond => def.GetModExtension<SteamHubProperties>()?.heatOutputPerSecond ?? 0f;
    public override float AvailableHeatOutputPerSecond => HeatOutputPerSecond;
    public override bool IsSourceSwitchedOffForUI => !IsSwitchedOn;
    public override bool IsSourceOutOfFuelForUI => !HasCoal;

    public override float HeatOutputPerSecond => IsActive ? MaxHeatOutputPerSecond : 0f;

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        string output = HeatOutputDescription;
        if (!IsSwitchedOn)
            output += "\n" + "LastAutumn_SwitchedOff".Translate();

        return string.IsNullOrEmpty(details) ? output : details + "\n" + output;
    }
}
