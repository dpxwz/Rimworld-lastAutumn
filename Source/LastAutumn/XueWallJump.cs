using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

internal struct WallKick
{
    internal IntVec3 wall, foot;
    internal bool Active => wall != foot;
    internal Vector3 Contact => foot.ToVector3Shifted() + (wall - foot).ToVector3() * 0.42f;

    internal WallKick(IntVec3 wall, IntVec3 foot)
    {
        this.wall = wall;
        this.foot = foot;
    }

    internal bool Faces(IntVec3 from)
    {
        IntVec3 normal = foot - wall, delta = from - foot;
        return delta.x * normal.x + delta.z * normal.z >= 0;
    }

    // A single-cell door updates its rotation when drawn. Use the same calculation
    // off screen so AI and player jumps agree on which walls flank the opening.
    internal Building_Door SideDoor(IntVec3 adjacent, Map map)
    {
        if (!adjacent.InBounds(map) || adjacent.GetEdifice(map) is not Building_Door { Open: false } door)
            return null;
        Rot4 rotation = door.def.size == IntVec2.One
            ? DoorUtility.DoorRotationAt(door.Position, map, door.def.building.preferConnectingToFences)
            : door.Rotation;
        return rotation.IsHorizontal == (adjacent.x == wall.x) ? door : null;
    }

    internal bool CanTouch(Pawn pawn, Map map) =>
        XueFlight.Free(foot, map, pawn) || (SideDoor(foot, map) != null && WallRoute.CanLand(pawn, map, foot));

    // CanTouch already verified the orientation when adding this kick to the search.
    internal bool InDoorway(Map map) => foot.GetEdifice(map) is Building_Door { Open: false };

    internal void Expose(string prefix)
    {
        Scribe_Values.Look(ref wall, prefix + "Wall");
        Scribe_Values.Look(ref foot, prefix + "Foot");
    }
}

internal readonly struct WallRoute
{
    internal const float Reach = 5f;
    internal const float Range = 15f;
    internal const float MaxRange = Reach + 2f * Range;
    internal const int Hold = 7;
    internal readonly WallKick first, second;
    internal readonly IntVec3 end;
    internal readonly int firstRelease, secondRelease, Duration;
    internal int Kicks => second.Active ? 2 : first.Active ? 1 : 0;
    internal WallKick Last => second.Active ? second : first;

    internal WallRoute(IntVec3 origin, IntVec3 end, WallKick first = default, WallKick second = default)
    {
        this.first = first;
        this.second = second;
        this.end = end;
        firstRelease = first.Active ? Mathf.RoundToInt(origin.DistanceTo(first.foot) * 60f / 16f) + Hold : 0;
        secondRelease = second.Active ? firstRelease + LeapTicks(first.foot, second.foot) + Hold : firstRelease;
        Duration = secondRelease + LeapTicks(first.Active ? Last.foot : origin, end);
    }

    internal static int LeapTicks(IntVec3 from, IntVec3 to) => Mathf.CeilToInt(from.DistanceTo(to) * 60f / 24f);

    internal static bool Support(IntVec3 wall, Map map)
    {
        Building b = wall.GetEdifice(map);
        return b != null && b is not Building_Door && (b.def.IsWall || b.def.building?.isNaturalRock == true);
    }

    // Door landings and contacts inside a doorway share the same safety checks.
    internal static bool CanLand(Pawn pawn, Map map, IntVec3 cell)
    {
        if (!cell.InBounds(map))
            return false;
        if (cell.GetEdifice(map) is Building_Door { Open: false })
            return !cell.Fogged(map) && !cell.Impassable(map) && cell.WalkableBy(map, pawn) &&
                cell.Walkable(map) && cell.GetFirstPawn(map) == null;
        return XueFlight.Free(cell, map) && JumpUtility.ValidJumpTarget(pawn, map, cell);
    }

    // Landing evaluation needs only the first usable face. Route planning collects them all.
    internal static bool FindLaunchWalls(IntVec3 start, Pawn pawn, List<WallRoute> routes = null)
    {
        Map map = pawn.Map;
        int count = GenRadial.NumCellsInRadius(Reach);
        for (int i = 1; i < count; i++)
        {
            IntVec3 wall = start + GenRadial.RadialPattern[i];
            if (!wall.InBounds(map) || !Support(wall, map))
                continue;
            foreach (IntVec3 normal in GenAdj.CardinalDirections)
            {
                var kick = new WallKick(wall, wall + normal);
                if (!kick.Faces(start) || !kick.CanTouch(pawn, map) ||
                    !GenSight.LineOfSight(start, kick.foot, map, skipFirstCell: true))
                    continue;
                if (routes == null)
                    return true;
                routes.Add(new WallRoute(start, kick.foot, kick));
            }
        }
        return routes?.Count > 0;
    }

    internal static bool Outward(IntVec3 normal, IntVec3 delta, bool doorway = false)
    {
        int squared = delta.LengthHorizontalSquared;
        if (squared == 0 || squared > Range * Range)
            return false;
        float dot = normal.x * delta.x + normal.z * delta.z;
        // A push off the jamb can go straight along the passage, tangent to the wall.
        if (doorway)
            return dot >= 0f;
        return dot > 0f && dot * dot >= 0.0669873f * squared; // cos²(75 degrees)
    }

    // Head for the foot of a wall. The regular jump selector takes over as soon
    // as the approach is within reach, and revalidates the wall and landing.
    internal static IntVec3 Approach(Pawn pawn, Pawn target, MapComponent_DeepSnow snow)
    {
        IntVec3 start = pawn.Position;
        Map map = pawn.Map;
        float distance = start.DistanceTo(target.Position);
        if (distance < 6f || distance > Range + 13f)
            return IntVec3.Invalid;

        IntVec3 best = IntVec3.Invalid;
        float bestCost = distance;
        int count = GenRadial.NumCellsInRadius(13f);
        for (int i = 1; i < count; i++)
        {
            IntVec3 wall = start + GenRadial.RadialPattern[i];
            if (!wall.InBounds(map) || !Support(wall, map))
                continue;
            foreach (IntVec3 normal in GenAdj.CardinalDirections)
            {
                IntVec3 foot = wall + normal;
                if (foot == start || !XueFlight.Free(foot, map))
                    continue;
                float walk = start.DistanceTo(foot);
                if (walk >= bestCost || !GenSight.LineOfSight(start, foot, map, skipFirstCell: true))
                    continue;
                foreach (IntVec3 offset in GenAdj.AdjacentCells)
                {
                    IntVec3 end = target.Position + offset;
                    if (!Outward(normal, end - foot) || !CanLand(pawn, map, end) ||
                        !XueStrike.InReach(pawn, end, target) ||
                        !GenSight.LineOfSight(foot, end, map, skipFirstCell: true))
                        continue;
                    float cost = walk + 0.25f * foot.DistanceTo(end) - (XueSnowVeil.Covered(snow, end) ? 1f : 0f);
                    if (cost >= bestCost || !pawn.CanReach(foot, PathEndMode.OnCell, Danger.Deadly))
                        continue;
                    bestCost = cost;
                    best = foot;
                }
            }
        }
        return best;
    }
}

// A search is shared by all candidate landings for one preview or AI decision.
internal sealed class WallJumpSearch
{
    private readonly Pawn pawn;
    private readonly Map map;
    private readonly IntVec3 start;
    private List<WallRoute> singles, doubles;

    internal WallJumpSearch(Pawn pawn)
    {
        this.pawn = pawn;
        map = pawn.Map;
        start = pawn.Position;
    }

    private bool CanLand(IntVec3 end) => end != start && WallRoute.CanLand(pawn, map, end);

    private bool Clear(IntVec3 from, IntVec3 end) => GenSight.LineOfSight(from, end, map, skipFirstCell: true);

    // Expand each launch cone once, in kick order. The overlay only needs
    // the minimum number of kicks, not the fastest path to every cell.
    internal void Preview(List<IntVec3>[] zones, HashSet<IntVec3> seen)
    {
        seen.Clear();
        foreach (var zone in zones)
            zone.Clear();
        AddZone(default);
        singles ??= FindKicks(null);
        if (singles.Count == 0)
            return;
        foreach (WallRoute path in singles)
            AddZone(path);
        doubles ??= FindKicks(singles);
        foreach (WallRoute path in doubles)
            AddZone(path);

        void AddZone(WallRoute path)
        {
            WallKick kick = path.Last;
            IntVec3 from = kick.Active ? kick.foot : start;
            bool doorway = kick.Active && kick.InDoorway(map);
            List<IntVec3> zone = zones[path.Kicks];
            int count = GenRadial.NumCellsInRadius(kick.Active ? WallRoute.Range : WallRoute.Reach);
            for (int i = 1; i < count; i++)
            {
                IntVec3 delta = GenRadial.RadialPattern[i];
                if (kick.Active && !WallRoute.Outward(kick.foot - kick.wall, delta, doorway))
                    continue;
                IntVec3 end = from + delta;
                if (!seen.Contains(end) && CanLand(end) && Clear(from, end))
                {
                    seen.Add(end);
                    zone.Add(end);
                }
            }
        }
    }

    internal bool Best(IntVec3 end, out WallRoute route)
    {
        route = default;
        int squared = start.DistanceToSquared(end);
        if (squared > WallRoute.MaxRange * WallRoute.MaxRange || !CanLand(end))
            return false;

        if (squared <= WallRoute.Reach * WallRoute.Reach && Clear(start, end))
        {
            route = new WallRoute(start, end);
            return true;
        }

        singles ??= FindKicks(null);
        if (singles.Count == 0)
            return false;
        if (!Fastest(singles, end, default, out WallRoute path))
        {
            doubles ??= FindKicks(singles);
            if (!Fastest(doubles, end, default, out path))
                return false;
        }
        route = new WallRoute(start, end, path.first, path.second);
        return true;
    }

    // Keep only the fastest arrival at each wall face. All onward jumps from
    // that face have the same launch cone, regardless of the first wall.
    private List<WallRoute> FindKicks(List<WallRoute> previous)
    {
        var routes = new List<WallRoute>();
        if (previous == null)
        {
            WallRoute.FindLaunchWalls(start, pawn, routes);
            return routes;
        }
        int count = GenRadial.NumCellsInRadius(WallRoute.Reach + WallRoute.Range + 1f);
        for (int i = 1; i < count; i++)
        {
            IntVec3 wall = start + GenRadial.RadialPattern[i];
            if (!wall.InBounds(map) || !WallRoute.Support(wall, map))
                continue;
            foreach (IntVec3 normal in GenAdj.CardinalDirections)
            {
                IntVec3 foot = wall + normal;
                var kick = new WallKick(wall, foot);
                if (kick.CanTouch(pawn, map) && Fastest(previous, foot, kick, out WallRoute path))
                    routes.Add(new WallRoute(start, foot, path.first, kick));
            }
        }
        return routes;
    }

    private bool Fastest(List<WallRoute> routes, IntVec3 end, WallKick next, out WallRoute best)
    {
        best = default;
        int time = int.MaxValue;
        foreach (WallRoute path in routes)
        {
            WallKick last = path.Last;
            if (!WallRoute.Outward(last.foot - last.wall, end - last.foot, last.InDoorway(map)) ||
                (next.Active && !next.Faces(last.foot)))
                continue;
            int arrival = path.Duration + WallRoute.LeapTicks(last.foot, end);
            if (arrival >= time || !Clear(last.foot, end))
                continue;
            time = arrival;
            best = path;
        }
        return time < int.MaxValue;
    }
}

public sealed class XueJumpFlyer : XueFlight
{
    private static readonly AccessTools.FieldRef<Building_Door, bool> HoldOpen =
        AccessTools.FieldRefAccess<Building_Door, bool>("holdOpenInt");

    private WallKick first, second;
    private IntVec3 end;
    private bool completed;
    private bool disengaging;

    internal static void Start(Pawn pawn, WallRoute route)
    {
        bool disengaging = pawn.CurJob is Job job && job.def == JobDefOf.CastJump &&
            job.targetB.IsValid && job.targetB.Cell == pawn.Position;
        FleckMaker.ThrowDustPuff(pawn.DrawPos, pawn.Map, 1.2f);
        var jump = Launch<XueJumpFlyer>(pawn, LastAutumnDefs.LastAutumn_XueJumpFlyer);
        jump.disengaging = disengaging;
        jump.first = route.first;
        jump.second = route.second;
        jump.end = route.end;
    }

    protected override bool Advance()
    {
        var route = new WallRoute(origin, end, first, second);
        if (ticksFlying <= route.firstRelease)
        {
            if (!TouchWall(first, default, ticksFlying, route.firstRelease))
                return false;
        }
        else if (ticksFlying <= route.secondRelease)
        {
            if (!TouchWall(second, first, ticksFlying - route.firstRelease, route.secondRelease - route.firstRelease))
                return false;
        }
        else
        {
            float t = (ticksFlying - route.secondRelease) / (float)(route.Duration - route.secondRelease);
            IntVec3 from = first.Active ? route.Last.foot : origin;
            Vector3 delta = (end - from).ToVector3();
            Rotation = Rot4.FromAngleFlat(delta.AngleFlat());
            trail = t < 0.92f;
            float lift = first.Active ? 0.55f : 0f;
            Move(Vector3.Lerp(from.ToVector3Shifted(), end.ToVector3Shifted(), t),
                (1f - t) * lift + 3.4f * t * (1f - t), Mathf.Sign(delta.x) * 35f * (1f - t));
            ground = Vector3.Lerp(first.Active ? route.Last.Contact : startVec, end.ToVector3Shifted(), t);
        }

        if (Position.GetEdifice(Map) is Building_Door { Open: false } door)
        {
            // Interpolation enters a doorway slightly before the actual contact.
            if (ticksFlying <= route.firstRelease)
                return Position == first.foot && ticksFlying < route.firstRelease - WallRoute.Hold;
            if (ticksFlying <= route.secondRelease)
                return Position == second.foot && ticksFlying < route.secondRelease - WallRoute.Hold;
            if (Position != end)
                return false;
            if (ticksFlying < route.Duration)
                return true;
            if (!WallRoute.CanLand(FlyingPawn, Map, end))
                return false;
            ForceOpen(door);
        }
        if (!Position.CanBeSeenOverFast(Map))
            return false;
        if (Free(Position, Map))
            RememberLanding(Position);
        if (ticksFlying < route.Duration)
            return true;
        completed = safeCell == end && Free(end, Map);
        return false;
    }

    private void ForceOpen(Building_Door door)
    {
        door.TakeDamage(new DamageInfo(DamageDefOf.Crush, 1f, instigator: FlyingPawn));
        if (door.Spawned && !door.Destroyed)
        {
            HoldOpen(door) = true;
            door.StartManualOpenBy(FlyingPawn);
        }
    }

    private bool TouchWall(WallKick kick, WallKick previous, int elapsed, int release)
    {
        if (!WallRoute.Support(kick.wall, Map) || !kick.CanTouch(FlyingPawn, Map))
            return false;
        int travel = release - WallRoute.Hold;
        float t = travel == 0 ? 1f : Mathf.Clamp01(elapsed / (float)travel);
        Rotation = Rot4.FromIntVec3(kick.wall - kick.foot);
        float angle = Rotation == Rot4.East ? -78f : Rotation == Rot4.West ? 78f :
            Rotation == Rot4.North ? 164f : 12f;
        trail = previous.Active && t < 0.92f;
        float lift = previous.Active ? 0.55f + 3.4f * t * (1f - t) : 0.55f * t;
        // Collision follows cell centers. Only the drawn pawn leans into each wall.
        IntVec3 from = previous.Active ? previous.foot : origin;
        Move(Vector3.Lerp(from.ToVector3Shifted(), kick.foot.ToVector3Shifted(), t), lift, angle * t);
        ground = Vector3.Lerp(previous.Active ? previous.Contact : startVec, kick.Contact, t);
        if (elapsed == Mathf.Max(1, travel))
        {
            foreach (IntVec3 offset in GenAdj.CardinalDirections)
                if (kick.SideDoor(kick.wall + offset, Map) is Building_Door door)
                    ForceOpen(door);
        }
        if (elapsed == release)
        {
            FleckMaker.ThrowDustPuff(kick.Contact, Map, 1.8f);
            SoundDefOf.Pawn_Melee_Punch_HitBuilding_Generic.PlayOneShot(new TargetInfo(kick.wall, Map));
        }
        return true;
    }

    protected override void OnLanded(Pawn pawn)
    {
        if (disengaging && pawn.Position.DistanceToSquared(origin) >= 9 &&
            pawn.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_EnhancedPhysique) is Hediff_EnhancedPhysique ai)
            ai.AfterEscape(origin);
        if (pawn.Downed || pawn.stances.stunner.Stunned)
            return;
        if (completed && pawn.Position == end)
        {
            XueSnowVeil.Update(pawn);
            IntVec3 from = second.Active ? second.foot : first.Active ? first.foot : origin;
            XueLandingStrike.TryAttack(pawn, from.DistanceTo(end));
        }
        if (!pawn.stances.FullBodyBusy)
            pawn.stances.SetStance(new Stance_Cooldown(12, null, null));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        first.Expose("first");
        second.Expose("second");
        Scribe_Values.Look(ref end, "end");
        Scribe_Values.Look(ref disengaging, "disengaging");
    }
}

// Scope the multiplier to the synchronous dagger swing. Vanilla still resolves hit,
// dodge, armour, melee skill, weapon material, quality, log and recovery.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.AdjustedMeleeDamageAmount),
    new[] { typeof(Verb), typeof(Pawn) })]
internal static class XueLandingStrike
{
    private static Verb swing;
    private static float bonus;

    static XueLandingStrike()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(XueLandingStrike)).Patch();
    }

    private static void Postfix(Verb ownerVerb, ref float __result)
    {
        if (swing != null && swing == ownerVerb)
            __result *= 1f + bonus;
    }

    internal static void TryAttack(Pawn pawn, float distance)
    {
        if (pawn.equipment?.PrimaryEq == null || pawn.equipment.Primary.def != LastAutumnDefs.RK_Dagger ||
            pawn.WorkTagIsDisabled(WorkTags.Violent))
            return;
        Pawn enemy = null;
        Pawn quarry = (pawn.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_EnhancedPhysique)
            as Hediff_EnhancedPhysique)?.Quarry;
        int best = -1;
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 cell = pawn.Position + offset;
            if (!cell.InBounds(pawn.Map))
                continue;
            Pawn other = cell.GetFirstPawn(pawn.Map);
            if (!XueStrike.InReach(pawn, pawn.Position, other))
                continue;
            int score = (other == quarry ? 4 : 0) + (Hediff_EnhancedPhysique.Ranged(other) ? 2 : 0)
                + (other == pawn.mindState.enemyTarget ? 1 : 0);
            if (score > best)
            {
                enemy = other;
                best = score;
            }
        }
        if (enemy == null)
            return;
        foreach (Verb attack in pawn.equipment.PrimaryEq.AllVerbs)
        {
            if (attack is not Verb_MeleeAttackDamage || !attack.CanHitTarget(enemy))
                continue;
            swing = attack;
            bonus = 0.5f * Mathf.Clamp01(distance / WallRoute.Range);
            try
            {
                pawn.meleeVerbs.TryMeleeAttack(enemy, attack);
            }
            finally
            {
                swing = null;
            }
            return;
        }
    }
}
