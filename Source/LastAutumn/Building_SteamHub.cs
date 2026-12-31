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

        if (def == LastAutumnDefs.LastAutumn_SteamHub && Faction == Faction.OfPlayer &&
            ScenPart_LastAutumn.IsEnabled &&
            Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter is { } chapter)
        {
            int count = PlaceWorker_SteamHub.CountPlayerSteamHubs(Map, def);
            output += "\n" + "LastAutumn_SteamHubChapterCount".Translate(count, chapter.maxSteamHubs);
        }

        return string.IsNullOrEmpty(details) ? output : details + "\n" + output;
    }
}

public sealed class PlaceWorker_SteamHub : PlaceWorker
{
    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        if (map == null || !ScenPart_LastAutumn.IsEnabled)
            return AcceptanceReport.WasAccepted;

        ThingDef hubDef = LastAutumnDefs.LastAutumn_SteamHub;
        if (hubDef == null || checkingDef != hubDef)
            return AcceptanceReport.WasAccepted;

        ChapterDef chapter = Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter;
        if (chapter == null)
            return AcceptanceReport.WasAccepted;

        int currentCount = CountPlayerSteamHubs(map, hubDef, thingToIgnore, thing);
        if (currentCount >= chapter.maxSteamHubs)
        {
            return new AcceptanceReport(
                "LastAutumn_SteamHubChapterLimitReached".Translate(currentCount, chapter.maxSteamHubs, chapter.number));
        }

        return AcceptanceReport.WasAccepted;
    }

    internal static int CountPlayerSteamHubs(Map targetMap, ThingDef hubDef, Thing thingToIgnore = null,
        Thing installingThing = null)
    {
        if (hubDef == null || Find.Maps == null)
            return 0;

        int count = 0;
        foreach (Map map in Find.Maps)
        {
            if (map == null || (!map.IsPlayerHome && map != targetMap))
                continue;

            count += CountPlayerSteamHubsOnMap(map, hubDef, thingToIgnore, installingThing);
        }

        return count;
    }

    private static int CountPlayerSteamHubsOnMap(Map map, ThingDef hubDef, Thing thingToIgnore, Thing installingThing)
    {
        int count = 0;
        foreach (Thing building in map.listerThings.ThingsOfDef(hubDef))
        {
            if (building.Faction == Faction.OfPlayer && building != thingToIgnore && building != installingThing)
                count++;
        }

        if (hubDef.blueprintDef != null)
        {
            foreach (Thing bp in map.listerThings.ThingsOfDef(hubDef.blueprintDef))
            {
                if (bp.Faction == Faction.OfPlayer && bp != thingToIgnore)
                    count++;
            }
        }

        if (hubDef.installBlueprintDef != null)
        {
            foreach (Thing bp in map.listerThings.ThingsOfDef(hubDef.installBlueprintDef))
            {
                if (bp.Faction != Faction.OfPlayer || bp == thingToIgnore)
                    continue;
                if (installingThing != null && bp is Blueprint_Install install && install.ThingToInstall == installingThing)
                    continue;
                count++;
            }
        }

        if (hubDef.frameDef != null)
        {
            foreach (Thing frame in map.listerThings.ThingsOfDef(hubDef.frameDef))
            {
                if (frame.Faction == Faction.OfPlayer && frame != thingToIgnore)
                    count++;
            }
        }

        return count;
    }
}

public sealed class Building_OverloadedSteamHub : Building_SteamHub
{
    // Mean time between spontaneous fires while actively fueled and running (~3 expected fires over the 48h Engineering test).
    internal const float SpontaneousFireMtbHours = 16f;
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
