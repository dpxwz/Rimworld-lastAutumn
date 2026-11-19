using Verse;

namespace LastAutumn;

public sealed class SteamHubProperties : DefModExtension
{
    public float heatOutputPerSecond;
}

public sealed class Building_SteamHub : Building_HeatSource
{
    public override float HeatOutputPerSecond => def.GetModExtension<SteamHubProperties>()?.heatOutputPerSecond ?? 0f;

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        return string.IsNullOrEmpty(details) ? HeatOutputDescription : details + "\n" + HeatOutputDescription;
    }
}
