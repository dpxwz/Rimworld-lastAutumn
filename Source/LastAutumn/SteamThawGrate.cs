using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Building_SteamThawGrate : Building_HeatConsumer
{
    internal const int NarrowRadius = 2;
    internal const int WideRadius = 3;
    internal const float HeatPerCell = 7f;
    private const float ClearDepth = 0.02f;
    private const float NarrowMelt = 0.032f;
    private const float WideMelt = 0.022f;
    private static readonly IntVec3[] NarrowOffsets = RadialOffsets(NarrowRadius);
    private static readonly IntVec3[] WideOffsets = RadialOffsets(WideRadius);

    private bool wide;
    private bool On => GetComp<CompFlickable>()?.SwitchIsOn != false;
    internal int Radius => wide ? WideRadius : NarrowRadius;
    private IntVec3[] Offsets => wide ? WideOffsets : NarrowOffsets;
    private bool OpenToSky => Spawned && !Position.Roofed(Map);
    private bool CanMelt => OpenToSky && On && Faction == Faction.OfPlayer;
    internal override float CurrentHeatDemand => SnowyCells * HeatPerCell;
    internal override float RatedHeatDemand => Offsets.Length * HeatPerCell;
    internal override bool IsSwitchedOffForUI => !On;
    internal override bool IsMissingSupportForUI => !OpenToSky;
    internal override bool IsStandbyForUI => SnowyCells == 0;

    internal int SnowyCells
    {
        get
        {
            if (!CanMelt)
                return 0;
            int count = 0;
            Map map = Map;
            foreach (IntVec3 offset in Offsets)
            {
                IntVec3 cell = Position + offset;
                if (cell.InBounds(map) && map.snowGrid.GetDepth(cell) > ClearDepth && CanReachSnow(cell, map))
                    count++;
            }
            return count;
        }
    }

    private bool CanReachSnow(IntVec3 cell, Map map) =>
        cell.InBounds(map) && cell.Walkable(map) && !cell.Roofed(map) && !cell.Fogged(map) &&
        (cell == Position || GenSight.LineOfSight(Position, cell, map, skipFirstCell: true));

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (!CanMelt || supplyFraction <= 0f)
            return;
        Map map = Map;
        float melt = (wide ? WideMelt : NarrowMelt) * supplyFraction;
        foreach (IntVec3 offset in Offsets)
        {
            IntVec3 cell = Position + offset;
            if (!cell.InBounds(map))
                continue;
            float depth = map.snowGrid.GetDepth(cell);
            if (depth > ClearDepth && CanReachSnow(cell, map))
                map.snowGrid.SetDepth(cell, Mathf.Max(ClearDepth, depth - melt));
        }
    }

    private static IntVec3[] RadialOffsets(int radius)
    {
        var result = new List<IntVec3>();
        for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
                if (x * x + z * z <= radius * radius)
                    result.Add(new IntVec3(x, 0, z));
        return result.ToArray();
    }

    public override void DrawExtraSelectionOverlays()
    {
        base.DrawExtraSelectionOverlays();
        if (Spawned)
            GenDraw.DrawRadiusRing(Position, Radius, new Color(0.69f, 0.87f, 1f), cell => CanReachSnow(cell, Map));
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;
        if (Faction != Faction.OfPlayer)
            yield break;
        yield return new Command_Toggle
        {
            defaultLabel = "LastAutumn_ThawGrateWide".Translate(),
            defaultDesc = "LastAutumn_ThawGrateWideDesc".Translate(NarrowRadius, WideRadius),
            icon = ContentFinder<Texture2D>.Get("Things/Building/LastAutumn/SteamThawGrate/SteamThawGrate"),
            isActive = () => wide,
            toggleAction = () => wide = !wide
        };
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;
        var net = Map.GetComponent<HeatingNetwork>();
        int snowy = SnowyCells;
        string status = !OpenToSky ? "LastAutumn_ThawGrateOpenSky".Translate().RawText :
            !On ? "LastAutumn_SwitchedOff".Translate().RawText :
            !net.IsConnected(this) ? "LastAutumn_ThawGrateNeedsSteam".Translate().RawText :
            "LastAutumn_ThawGrateCoverage".Translate(Radius, snowy, snowy * HeatPerCell).RawText;
        string network = net.IsConnected(this) ? net.DescribeConsumerNetworkBrief(this) : null;
        if (!string.IsNullOrEmpty(network))
            status += "\n" + network;
        return string.IsNullOrEmpty(details) ? status : details + "\n" + status;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref wide, "wideThawGrate");
    }
}

public sealed class PlaceWorker_SteamThawGrate : PlaceWorker
{
    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null) =>
        loc.Roofed(map) ? new AcceptanceReport("LastAutumn_ThawGrateOpenSky".Translate()) : AcceptanceReport.WasAccepted;

    public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null) =>
        GenDraw.DrawRadiusRing(center, Building_SteamThawGrate.NarrowRadius);
}
