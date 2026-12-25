using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

internal static class KingdomConvoyRoute
{
    internal static bool CanUseTile(PlanetTile tile) =>
        !Find.World.Impassable(tile) && !tile.Tile.WaterCovered && !Find.WorldObjects.AnyMapParentAt(tile);

    internal const int OuterRadius = 30;
    internal const int PassRadius = 10;
    private const int TicksPerMove = 1500;

    internal static bool TryPlan(PlanetTile home, out List<PlanetTile> route, out List<int> arrivals)
    {
        route = new();
        arrivals = new();
        if (!home.Valid || home.Layer is not SurfaceLayer)
            return false;

        // Measure hex rings independently of travel cost. Leave settlements and other maps out of the graph.
        var radius = new Dictionary<PlanetTile, int>();
        var passes = new List<PlanetTile>();
        home.Layer.Filler.FloodFill(home, _ => true, (tile, depth) =>
        {
            if (depth > OuterRadius + 1)
                return true;
            if (depth > 0 && CanUseTile(tile))
            {
                radius.Add(tile, depth);
                if (depth <= PassRadius)
                    passes.Add(tile);
            }
            return false;
        });

        // Grow two arms of a route from a reachable point near home. This also works when
        // the direct path between distant endpoints would cut across the colony or miss it.
        passes.Shuffle();
        int attempts = 0;
        foreach (PlanetTile pass in passes)
        {
            if (!Find.WorldReachability.CanReach(home, pass))
                continue;
            if (++attempts > 10)
                break;
            var parent = new Dictionary<PlanetTile, PlanetTile>();
            var starts = new List<PlanetTile>();
            var exits = new List<PlanetTile>();
            FindBranches(pass, radius, parent, starts, exits);
            if (starts.Count == 0 || exits.Count == 0)
                continue;

            for (int i = 0; i < 16; i++)
            {
                PlanetTile exit = exits.RandomElement();
                PlanetTile start = starts.RandomElement();
                for (int j = 0; j < 5; j++)
                {
                    PlanetTile other = starts.RandomElement();
                    if (home.Layer.ApproxDistanceInTiles(other, exit) > home.Layer.ApproxDistanceInTiles(start, exit))
                        start = other;
                }

                var outbound = new List<PlanetTile>();
                for (PlanetTile t = exit; t != pass; t = parent[t])
                    outbound.Add(t);
                outbound.Add(pass);
                route.Clear();
                PlanetTile join = start;
                while (!outbound.Contains(join))
                {
                    route.Add(join);
                    join = parent[join];
                }
                // Trim the shared branch to avoid backtracking through the same ambush twice.
                if (radius[join] > PassRadius)
                    continue;
                int atPass = route.Count;
                for (int j = outbound.IndexOf(join); j >= 0; j--)
                    route.Add(outbound[j]);

                arrivals.Clear();
                arrivals.Add(0);
                int elapsed = 0;
                for (int j = 1; j < route.Count; j++)
                {
                    elapsed += Caravan_PathFollower.CostToMove(TicksPerMove, route[j - 1], route[j],
                        Find.TickManager.TicksAbs + elapsed);
                    arrivals.Add(elapsed);
                }
                if (CaravanArrivalTimeEstimator.EstimatedTicksToArrive(home, join, null)
                    + 2 * GenDate.TicksPerHour <= arrivals[atPass])
                    return true;
            }
        }
        return false;
    }

    private static void FindBranches(PlanetTile pass, Dictionary<PlanetTile, int> radius,
        Dictionary<PlanetTile, PlanetTile> parent, List<PlanetTile> starts, List<PlanetTile> exits)
    {
        var queue = new PriorityQueue<PlanetTile, int>();
        var cost = new Dictionary<PlanetTile, int> { [pass] = 0 };
        var neighbors = new List<PlanetTile>(6);
        queue.Enqueue(pass, 0);
        while (queue.TryDequeue(out PlanetTile tile, out int elapsed))
        {
            if (elapsed != cost[tile])
                continue;
            // The first tile outside the ring is an expiry marker, never a battle tile.
            if (radius[tile] > OuterRadius)
            {
                exits.Add(tile);
                continue;
            }
            if (radius[tile] >= 20)
                starts.Add(tile);
            tile.Layer.GetTileNeighbors(tile, neighbors);
            foreach (PlanetTile next in neighbors)
            {
                if (!radius.ContainsKey(next))
                    continue;
                int total = elapsed + Caravan_PathFollower.CostToMove(TicksPerMove, tile, next, perceivedStatic: true);
                if (cost.TryGetValue(next, out int old) && old <= total)
                    continue;
                cost[next] = total;
                parent[next] = tile;
                queue.Enqueue(next, total);
            }
        }
    }
}
