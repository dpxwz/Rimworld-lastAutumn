using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

internal enum TrainControl { KingdomHostile, HijackedByPlayer, Neutralized }
internal enum TrainMovement { Anchored, Moving, LockedInPlace }

internal sealed class PendingRailwayShell : IExposable
{
    internal bool fromBeta;
    internal bool high;
    internal bool guaranteed;
    internal RailwayShellKind kind;
    internal int launchTick = -1;
    internal PlanetTile origin = PlanetTile.Invalid;
    internal int impactTick;
    internal int number;
    internal float east;
    internal float north;
    internal float azimuth;
    internal float elevation;
    internal int charge;

    public void ExposeData()
    {
        Scribe_Values.Look(ref fromBeta, "fromBeta");
        Scribe_Values.Look(ref high, "high");
        Scribe_Values.Look(ref guaranteed, "guaranteed");
        Scribe_Values.Look(ref kind, "kind");
        Scribe_Values.Look(ref launchTick, "launchTick", -1);
        Scribe_Values.Look(ref origin, "origin", PlanetTile.Invalid);
        Scribe_Values.Look(ref impactTick, "impactTick");
        Scribe_Values.Look(ref number, "number");
        Scribe_Values.Look(ref east, "east");
        Scribe_Values.Look(ref north, "north");
        Scribe_Values.Look(ref azimuth, "azimuth");
        Scribe_Values.Look(ref elevation, "elevation");
        Scribe_Values.Look(ref charge, "charge");
    }
}

internal sealed class RailwayShotReport : IExposable
{
    internal int number;
    internal RailwayShellKind kind;
    internal bool hit;
    internal float east, north, targetEast, targetNorth, along, right;
    internal string detail;

    internal string Text => $"#{number} " + ("LA_RG_" + kind).Translate() + " " +
        (detail ?? (hit ? "LA_RG_Hit" : "LA_RG_Miss")).Translate() + "\n" +
        "LA_RG_Error".Translate(along.ToString("+0;-0;0"), right.ToString("+0;-0;0"));

    public void ExposeData()
    {
        Scribe_Values.Look(ref number, "number");
        Scribe_Values.Look(ref kind, "kind");
        Scribe_Values.Look(ref hit, "hit");
        Scribe_Values.Look(ref east, "east");
        Scribe_Values.Look(ref north, "north");
        Scribe_Values.Look(ref targetEast, "targetEast");
        Scribe_Values.Look(ref targetNorth, "targetNorth");
        Scribe_Values.Look(ref along, "along");
        Scribe_Values.Look(ref right, "right");
        Scribe_Values.Look(ref detail, "detail");
    }
}

internal sealed class RailwayGunUnit : IExposable
{
    internal bool beta;
    // Only the Project 144 train has an independent guard complement.
    internal int projectGuards;
    internal bool Nuclear => projectGuards > 0;
    internal bool captured;
    internal bool generated;
    internal bool reinforced;
    internal bool overheated;
    internal bool retaliating;
    internal bool autoWatch = true;
    internal TrainControl control;
    internal TrainMovement movement;
    internal List<PlanetTile> route = new();
    internal List<int> sidings = new();
    internal int index;
    internal int direction = 1;
    internal int travel;
    internal int round = 1;
    internal int nextFire;
    internal int fixTick;
    internal int radius = 2;
    internal int flashUntil;
    internal int shots;
    internal PlanetTile fix = PlanetTile.Invalid;
    internal IntVec3 aim = IntVec3.Invalid;
    internal Site_KingdomRailwayGun site;
    internal Building_KingdomRailwayGun gun;
    internal Building_RailwayGunCommandTerminal terminal;
    internal List<Pawn> gunners = new();
    internal List<Pawn> guards = new();
    internal List<RailwayBuildingState> buildings = new();
    internal List<IntVec3> roofs = new();
    internal float azimuth;
    internal float heat;
    internal float bearing;
    internal float elevation = 30f;
    internal int charge = 2;
    internal int loadRemaining;
    internal int loadTotal;
    internal int orderId;
    internal RailwayShellKind kind;
    internal List<RailwayShotReport> logs = new();
    internal float lastAlong;
    internal float lastRight;
    internal float lastRange;
    internal float lastElevation;
    internal int lastCharge;

    public void ExposeData()
    {
        Scribe_Values.Look(ref beta, "beta");
        Scribe_Values.Look(ref projectGuards, "projectGuards");
        Scribe_Values.Look(ref captured, "captured");
        Scribe_Values.Look(ref generated, "generated");
        Scribe_Values.Look(ref reinforced, "reinforced");
        Scribe_Values.Look(ref overheated, "overheated");
        Scribe_Values.Look(ref retaliating, "retaliating");
        Scribe_Values.Look(ref autoWatch, "autoWatch", true);
        Scribe_Values.Look(ref control, "control");
        Scribe_Values.Look(ref movement, "movement");
        Scribe_Collections.Look(ref route, "route", LookMode.Value);
        Scribe_Collections.Look(ref sidings, "sidings", LookMode.Value);
        Scribe_Values.Look(ref index, "index");
        Scribe_Values.Look(ref direction, "direction", 1);
        Scribe_Values.Look(ref travel, "travel");
        Scribe_Values.Look(ref round, "round", 1);
        Scribe_Values.Look(ref nextFire, "nextFire");
        Scribe_Values.Look(ref fixTick, "fixTick");
        Scribe_Values.Look(ref radius, "radius", 2);
        Scribe_Values.Look(ref flashUntil, "flashUntil");
        Scribe_Values.Look(ref shots, "shots");
        Scribe_Values.Look(ref fix, "fix", PlanetTile.Invalid);
        Scribe_Values.Look(ref aim, "aim", IntVec3.Invalid);
        Scribe_References.Look(ref site, "site");
        Scribe_References.Look(ref gun, "gun");
        Scribe_References.Look(ref terminal, "terminal");
        Scribe_Collections.Look(ref gunners, "gunners", LookMode.Reference);
        Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
        Scribe_Collections.Look(ref buildings, "buildings", LookMode.Deep);
        Scribe_Collections.Look(ref roofs, "roofs", LookMode.Value);
        Scribe_Values.Look(ref azimuth, "azimuth");
        Scribe_Values.Look(ref heat, "heat");
        Scribe_Values.Look(ref bearing, "bearing");
        Scribe_Values.Look(ref elevation, "elevation", 30f);
        Scribe_Values.Look(ref charge, "charge", 2);
        Scribe_Values.Look(ref loadRemaining, "loadRemaining");
        Scribe_Values.Look(ref loadTotal, "loadTotal");
        Scribe_Values.Look(ref orderId, "orderId");
        Scribe_Values.Look(ref kind, "kind");
        Scribe_Collections.Look(ref logs, "logs", LookMode.Deep);
        Scribe_Values.Look(ref lastAlong, "lastAlong");
        Scribe_Values.Look(ref lastRight, "lastRight");
        Scribe_Values.Look(ref lastRange, "lastRange");
        Scribe_Values.Look(ref lastElevation, "lastElevation");
        Scribe_Values.Look(ref lastCharge, "lastCharge");
    }
    internal string Name => Nuclear
        ? "☢ " + DefDatabase<ThingDef>.GetNamed("LastAutumn_KingdomRailwayGun").LabelCap + " · 144"
        : (beta ? "LA_RG_Beta" : "LA_RG_Alpha").Translate();
    internal PlanetTile Tile => route[index];
    internal PlanetTile Fix => radius == 0 || !fix.Valid ? Tile : fix;
    internal bool Hostile => control == TrainControl.KingdomHostile;
    internal bool Moving => movement == TrainMovement.Moving;
    internal bool Locked => movement == TrainMovement.LockedInPlace;
    internal bool Ready => gun?.Usable == true && terminal?.Usable == true;
    internal bool HasCrew => site?.Map?.mapPawns.FreeColonistsSpawned.Exists(CanOperate) == true;
    internal int Crew => site?.Map?.mapPawns.FreeColonistsSpawned.FindAll(CanOperate).Count ?? 0;
    internal static bool CanOperate(Pawn p) => p.IsColonistPlayerControlled && !p.Downed && p.Awake() &&
        p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);

    internal string Countdown => Hostile ? Math.Max(0, nextFire - Find.TickManager.TicksGame).ToStringTicksToPeriod()
        : (captured && Ready ? "LA_RG_Controlled" : "LA_RG_Disabled").Translate();
    internal static Vector2 Offset(PlanetTile from, PlanetTile to) =>
        RailwayBallistics.Axis(from.Layer.GetHeadingFromTo(from, to)) *
        (from.Layer.ApproxDistanceInTiles(from, to) * MetersPerWorldTile);

    internal Vector2 PositionFrom(PlanetTile from)
    {
        Vector2 start = Offset(from, Tile);
        return Moving ? Vector2.Lerp(start, Offset(from, route[index + direction]), (float)travel / TravelTicks) : start;
    }

    // Another quest or a new settlement can claim a rail tile after route planning.
    // Never let the tile-based map loader resolve an unrelated map as a train.
    internal bool EnsureFreeTile()
    {
        if (Locked) return site?.Spawned == true;
        var occupant = Find.WorldObjects.MapParentAt(Tile);
        if (occupant == null || occupant == site) return true;
        for (int distance = 1; distance < route.Count; distance++)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                int next = index + side * distance;
                if (next < 0 || next >= route.Count || !KingdomConvoyRoute.CanUseTile(route[next])) continue;
                index = next;
                if (index == 0 || index == route.Count - 1) direction = index == 0 ? 1 : -1;
                travel = 0;
                fix = PlanetTile.Invalid;
                return true;
            }
        }
        return false;
    }

    internal bool UpdateSighting(int now)
    {
        if (Locked) return site?.Spawned == true;
        if (site != null && site.Tile != Tile)
            RemoveMovingSite();
        if (!EnsureFreeTile()) return false;

        float distance = float.MaxValue;
        if (!Nuclear && now >= flashUntil)
            foreach (var c in Find.WorldObjects.Caravans)
                if (c.IsPlayerControlled && c.Tile.Layer == Tile.Layer)
                    distance = Mathf.Min(distance, Tile.Layer.ApproxDistanceInTiles(Tile, c.Tile));

        radius = Nuclear || now < flashUntil || distance < 1.6f ? 0 : distance < 4 ? 1 : 2;
        if (radius == 0)
        {
            RevealSite(now);
            return true;
        }
        RemoveMovingSite();
        if (now - fixTick >= FixInterval || !fix.Valid || Tile.Layer.ApproxDistanceInTiles(Tile, fix) > radius + .2f)
        {
            fix = route[Mathf.Clamp(index + Rand.RangeInclusive(-1, 1), 0, route.Count - 1)];
            fixTick = now;
        }
        return true;
    }

    internal void RemoveMovingSite()
    {
        if (Locked || site == null || site.HasMap) return;
        if (site.Spawned) site.Destroy();
        site = null;
    }

    internal void Lock()
    {
        if (Locked) return;
        RevealSite(Find.TickManager.TicksGame);
        movement = TrainMovement.LockedInPlace;
    }

    private void RevealSite(int now)
    {
        radius = 0;
        fix = Tile;
        fixTick = now;
        if (site?.Spawned == true) return;
        site = (Site_KingdomRailwayGun)SiteMaker.MakeSite(
            DefDatabase<SitePartDef>.GetNamed("LastAutumn_RailwayGunPart"), Tile,
            LastAutumnCampaign.GetOrCreateKingdom(), ifHostileThenMustRemainHostile: false, threatPoints: 0,
            worldObjectDef: DefDatabase<WorldObjectDef>.GetNamed("LastAutumn_RailwayGunSite"));
        site.beta = beta;
        if (Nuclear) site.projectTrain = this;
        site.customLabel = Name;
        Find.WorldObjects.Add(site);
    }

    // Refresh the world site on the exact tick the train crosses a tile boundary.
    internal bool Advance(int now, int delta)
    {
        if (!Moving)
            return false;
        nextFire = Math.Max(nextFire, now + CounterBatteryTuning.TelegraphLeadTicks);
        travel += delta;
        if (travel < TravelTicks)
            return false;
        travel = 0;
        index += direction;
        if (index == 0 || index == route.Count - 1)
            direction *= -1;
        if (sidings.Contains(index))
            movement = TrainMovement.Anchored;
        return true;
    }
}

internal static class RailwayGunRoutePlanner
{
    internal const int MinLength = 5, MaxLength = 8;
    internal static bool TryPlan(PlanetTile home, out RailwayGunUnit alpha, out RailwayGunUnit beta)
    {
        alpha = beta = null;
        if (!home.Valid || home.Layer is not SurfaceLayer)
            return false;
        var near = new List<PlanetTile>();
        var far = new List<PlanetTile>();
        home.Layer.Filler.FloodFill(home, _ => true, (tile, depth) =>
        {
            if (depth > 11)
                return true;
            if (depth >= 2 && KingdomConvoyRoute.CanUseTile(tile))
            {
                float distance = home.Layer.ApproxDistanceInTiles(home, tile);
                if (distance >= 2 && distance <= 5) near.Add(tile);
                if (distance >= 5 && distance <= 9) far.Add(tile);
            }
            return false;
        });
        near.Shuffle();
        far.Shuffle();
        var times = new Dictionary<PlanetTile, int>();
        foreach (var tile in near)
            if (Find.WorldReachability.CanReach(home, tile))
            {
                int cost = GameComponent_KingdomCounterBattery.EstimateOverlandMarchTicks(home, tile, Find.TickManager.TicksAbs);
                if (cost >= 0) times[tile] = cost;
            }
        near.RemoveAll(t => !times.ContainsKey(t));
        near.Sort((a,b) => times[a].CompareTo(times[b]));
        far.RemoveAll(t => !Find.WorldReachability.CanReach(home, t));

        // Prefer opposite sectors and keep even a very cold gun in range. Relax only preferences on narrow coasts.
        foreach (bool preferred in new[] { true, false })
        foreach (var a in near)
        {
            var first = Grow(a, near, preferred ? Rand.RangeInclusive(MinLength, MaxLength) : MinLength);
            if (first == null) continue;
            var choices = far.FindAll(t => first.TrueForAll(s =>
            {
                float metres = home.Layer.ApproxDistanceInTiles(s, t) * MetersPerWorldTile;
                return metres >= RouteMin && metres <= (preferred ? PreferredRouteMax : RouteMax);
            }));
            foreach (var b in choices)
            {
                if (preferred && Math.Abs(Mathf.DeltaAngle(home.Layer.GetHeadingFromTo(home, a),
                    home.Layer.GetHeadingFromTo(home, b))) < 60) continue;
                var second = Grow(b, choices, preferred ? Rand.RangeInclusive(MinLength, MaxLength) : MinLength);
                if (second == null) continue;
                alpha = Make(first, false);
                beta = Make(second, true);
                return true;
            }
        }
        return false;
    }

    // A short shuttle route. The raiding party cannot reform at 144, so check access
    // and estimate the first intercept from the colony, not from the battlefield.
    internal static RailwayGunUnit PlanProject144(PlanetTile target, PlanetTile home, out int march)
    {
        march = 0;
        if (!target.Valid || target.Layer is not SurfaceLayer || !home.Valid || home.Layer != target.Layer)
            return null;

        var near = new List<PlanetTile>();
        var fallback = new List<PlanetTile>();
        target.Layer.Filler.FloodFill(target, _ => true, (tile, depth) =>
        {
            if (depth > 8) return true;
            if (depth > 0 && KingdomConvoyRoute.CanUseTile(tile))
                (depth >= 2 && depth <= 4 ? near : fallback).Add(tile);
            return false;
        });
        float Distance(PlanetTile t) => home.Layer.ApproxDistanceInTiles(home, t);
        near.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
        fallback.Sort((a, b) => Distance(a).CompareTo(Distance(b)));
        foreach (var tiles in new[] { near, fallback })
        {
            foreach (var start in tiles)
            {
                if (!Find.WorldReachability.CanReach(home, start)) continue;
                int cost = GameComponent_KingdomCounterBattery.EstimateOverlandMarchTicks(home, start, Find.TickManager.TicksAbs);
                if (cost < 0) continue;
                march = cost;
                var path = Grow(start, tiles, 3) ?? Grow(start, tiles, 2) ?? new List<PlanetTile> { start };
                return new RailwayGunUnit
                {
                    route = path, fix = start, radius = 0,
                    fixTick = Find.TickManager.TicksGame
                };
            }
        }
        return null;
    }

    private static List<PlanetTile> Grow(PlanetTile start, List<PlanetTile> choices, int length)
    {
        var path = new List<PlanetTile> { start };
        bool Extend()
        {
            if (path.Count == length) return true;
            var neighbors = new List<PlanetTile>();
            start.Layer.GetTileNeighbors(path[^1], neighbors);
            neighbors.Shuffle();
            foreach (var next in neighbors)
            {
                if (!choices.Contains(next) || path.Contains(next)) continue;
                path.Add(next);
                if (Extend()) return true;
                path.RemoveAt(path.Count - 1);
            }
            return false;
        }
        return Extend() ? path : null;
    }

    private static RailwayGunUnit Make(List<PlanetTile> path, bool beta)
    {
        int now = Find.TickManager.TicksGame;
        return new RailwayGunUnit
        {
            beta = beta, route = path, sidings = new() { 0, path.Count / 2, path.Count - 1 },
            fix = path[1], fixTick = now, nextFire = now + CounterBatteryTuning.InitialRoundDelayTicks
        };
    }
}
