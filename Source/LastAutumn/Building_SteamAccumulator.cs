using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Building_SteamAccumulator : Building_HeatingNode
{
    // HeatingNetwork settles once per 60 ticks. Reserve is heat, not an independent source.
    internal const float Capacity = 24000f;
    internal const float ChargeLimit = 120f;
    internal const float DischargeLimit = 150f;
    internal const float ChargeEfficiency = 0.85f;
    private float reserve;

    internal float Reserve => reserve;
    internal bool Enabled => Spawned && (GetComp<CompFlickable>()?.SwitchIsOn ?? true);
    internal float AvailableDischarge => Enabled ? Mathf.Min(reserve, DischargeLimit) : 0f;

    internal float Charge(float excess)
    {
        if (!Enabled || excess <= 0f)
            return 0f;
        float intake = Mathf.Min(Mathf.Min(excess, ChargeLimit), (Capacity - reserve) / ChargeEfficiency);
        reserve = Mathf.Min(Capacity, reserve + intake * ChargeEfficiency);
        return intake;
    }

    internal float Discharge(float deficit)
    {
        float output = Mathf.Min(Mathf.Max(0f, deficit), AvailableDischarge);
        reserve -= output;
        return output;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref reserve, "steamReserve", 0f);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            reserve = Mathf.Clamp(reserve, 0f, Capacity);
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;
        string charge = "LastAutumn_AccumulatorCharge".Translate(
            HeatingNetwork.FormatPercent(reserve / Capacity), HeatingNetwork.FormatHeat(reserve),
            HeatingNetwork.FormatHeat(Capacity), HeatingNetwork.FormatHeat(AvailableDischarge));
        string network = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this);
        return (string.IsNullOrEmpty(details) ? "" : details + "\n") + charge + "\n" + network;
    }
}
