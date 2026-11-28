using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class SteamHubProperties : DefModExtension
{
    public float heatOutputPerSecond;
}

public class Building_SteamHub : Building_HeatSource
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

public sealed class Building_OverloadedSteamHub : Building_SteamHub
{
    // Placeholder mean time between spontaneous fires while actively fueled and running.
    internal const float SpontaneousFireMtbHours = 12f;
    private const int SpontaneousFireCheckIntervalTicks = 250;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        RoyalHearingUtility.NotifyOverloadedSteamHubSpawned(this);
    }

    protected override void Tick()
    {
        base.Tick();
        if (!Spawned || !IsActive || !this.IsHashIntervalTick(SpontaneousFireCheckIntervalTicks))
            return;

        if (Rand.MTBEventOccurs(SpontaneousFireMtbHours, GenDate.TicksPerHour, SpontaneousFireCheckIntervalTicks))
            TryStartSpontaneousFire();
    }

    internal bool TryStartSpontaneousFire()
    {
        if (!Spawned || Map == null)
            return false;

        var candidates = new List<IntVec3>();
        foreach (IntVec3 cell in this.OccupiedRect())
        {
            if (cell.InBounds(Map))
                candidates.Add(cell);
        }
        candidates.Shuffle();

        for (int i = 0; i < candidates.Count; i++)
        {
            if (FireUtility.TryStartFireIn(candidates[i], Map, Rand.Range(0.25f, 0.45f), this))
            {
                Messages.Message("LastAutumn_OverloadedSteamHubSpontaneousFire".Translate(),
                    new TargetInfo(this), MessageTypeDefOf.NegativeEvent);
                return true;
            }
        }

        candidates.Clear();
        foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(this))
        {
            if (cell.InBounds(Map))
                candidates.Add(cell);
        }
        candidates.Shuffle();

        for (int i = 0; i < candidates.Count; i++)
        {
            if (FireUtility.TryStartFireIn(candidates[i], Map, Rand.Range(0.25f, 0.45f), this))
            {
                Messages.Message("LastAutumn_OverloadedSteamHubSpontaneousFire".Translate(),
                    new TargetInfo(this), MessageTypeDefOf.NegativeEvent);
                return true;
            }
        }

        return false;
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        string progress = RoyalHearingUtility.GetOverloadedSteamHubInspectProgress(this);
        if (string.IsNullOrEmpty(progress))
            return details;

        return string.IsNullOrEmpty(details) ? progress : details + "\n" + progress;
    }
}

public sealed class PlaceWorker_OverloadedSteamHub : PlaceWorker
{
    public override bool IsBuildDesignatorVisible(BuildableDef def) => false;

    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        if (map == null || checkingDef != LastAutumnDefs.LastAutumn_OverloadedSteamHub)
            return new AcceptanceReport("LastAutumn_OverloadedSteamHubRequiresBlueprint".Translate());

        if (!RoyalHearingUtility.HasMatchingMonumentMarkerForOverloadedHub(map, loc))
            return new AcceptanceReport("LastAutumn_OverloadedSteamHubRequiresBlueprint".Translate());

        if (RoyalHearingUtility.HasAnotherOverloadedHubOrProject(map, loc, thingToIgnore))
            return new AcceptanceReport("LastAutumn_OverloadedSteamHubOnlyOneAllowed".Translate());

        return AcceptanceReport.WasAccepted;
    }
}
