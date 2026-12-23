using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

internal readonly struct WallRoute
{
    internal const float Reach = 5f;
    internal const float Range = 15f;
    internal const int Hold = 7;
    internal readonly IntVec3 wall, foot, end;
    internal readonly int approach, leap;
    internal int Duration => approach + Hold + leap;

    internal WallRoute(IntVec3 origin, IntVec3 wall, IntVec3 foot, IntVec3 end)
    {
        this.wall = wall;
        this.foot = foot;
        this.end = end;
        approach = Mathf.RoundToInt(origin.DistanceTo(foot) * 60f / 16f);
        leap = Mathf.CeilToInt(foot.DistanceTo(end) * 60f / 24f);
    }

    internal static bool Support(IntVec3 wall, Map map)
    {
        Building b = wall.GetEdifice(map);
        return b != null && b is not Building_Door && (b.def.IsWall || b.def.building?.isNaturalRock == true);
    }

    internal static bool Outward(IntVec3 normal, IntVec3 delta)
    {
        float distance = delta.LengthHorizontal;
        return distance >= 1f && distance <= Range &&
            normal.x * delta.x + normal.z * delta.z >= 0.25881905f * distance; // cos(75 degrees)
    }

    // Build this short list once for all landing cells in a targeting preview or AI decision.
    internal static List<WallRoute> Supports(Pawn pawn)
    {
        var options = new List<WallRoute>();
        Map map = pawn.Map;
        IntVec3 start = pawn.Position;
        int count = GenRadial.NumCellsInRadius(Reach);
        for (int i = 1; i < count; i++)
        {
            IntVec3 wall = start + GenRadial.RadialPattern[i];
            if (!wall.InBounds(map) || !Support(wall, map))
                continue;
            foreach (IntVec3 normal in GenAdj.CardinalDirections)
            {
                IntVec3 foot = wall + normal;
                IntVec3 incoming = start - foot;
                if (incoming.x * normal.x + incoming.z * normal.z < 0 || !XueFlight.Free(foot, map, pawn) ||
                    !GenSight.LineOfSight(start, foot, map, skipFirstCell: true))
                    continue;
                options.Add(new WallRoute(start, wall, foot, foot));
            }
        }
        return options;
    }

    internal static bool Best(Pawn pawn, IntVec3 end, List<WallRoute> options, out WallRoute best)
    {
        best = default;
        if (end == pawn.Position || !XueFlight.Free(end, pawn.Map) || !JumpUtility.ValidJumpTarget(pawn, pawn.Map, end))
            return false;
        int time = int.MaxValue;
        foreach (WallRoute option in options)
        {
            if (!Outward(option.foot - option.wall, end - option.foot))
                continue;
            var candidate = new WallRoute(pawn.Position, option.wall, option.foot, end);
            if (candidate.Duration >= time || !GenSight.LineOfSight(option.foot, end, pawn.Map, skipFirstCell: true))
                continue;
            time = candidate.Duration;
            best = candidate;
        }
        return time < int.MaxValue;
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
                    if (!Outward(normal, end - foot) || !XueFlight.Free(end, map) ||
                        !XueStrike.InReach(pawn, end, target) || !JumpUtility.ValidJumpTarget(pawn, map, end) ||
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

public sealed class XueJumpFlyer : XueFlight
{
    private IntVec3 wall, foot, end;
    private bool completed;

    internal static void Start(Pawn pawn, WallRoute route)
    {
        FleckMaker.ThrowDustPuff(pawn.DrawPos, pawn.Map, 1.2f);
        var jump = Launch<XueJumpFlyer>(pawn, LastAutumnDefs.LastAutumn_XueJumpFlyer);
        jump.wall = route.wall;
        jump.foot = route.foot;
        jump.end = route.end;
    }

    protected override bool Advance()
    {
        var route = new WallRoute(origin, wall, foot, end);
        int elapsed = ticksFlying - route.approach;
        Vector3 contact = foot.ToVector3Shifted() + (wall - foot).ToVector3() * 0.42f;
        if (elapsed <= WallRoute.Hold)
        {
            if (!WallRoute.Support(wall, Map) || !Free(foot, Map))
                return false;
            float t = route.approach == 0 ? 1f : Mathf.Clamp01(ticksFlying / (float)route.approach);
            Rotation = Rot4.FromIntVec3(wall - foot);
            float angle = Rotation == Rot4.East ? -78f : Rotation == Rot4.West ? 78f :
                Rotation == Rot4.North ? 164f : 12f;
            Move(Vector3.Lerp(startVec, contact, t), 0.55f * t, angle * t);
            if (elapsed == WallRoute.Hold)
            {
                FleckMaker.ThrowDustPuff(contact, Map, 1.8f);
                SoundDefOf.Pawn_Melee_Punch_HitBuilding_Generic.PlayOneShot(new TargetInfo(wall, Map));
            }
        }
        else
        {
            float t = Mathf.Clamp01((elapsed - WallRoute.Hold) / (float)route.leap);
            Vector3 delta = (end - foot).ToVector3();
            Rotation = Rot4.FromAngleFlat(delta.AngleFlat());
            trail = t < 0.92f;
            Move(Vector3.Lerp(contact, end.ToVector3Shifted(), t),
                (1f - t) * 0.55f + 3.4f * t * (1f - t), Mathf.Sign(delta.x) * 35f * (1f - t));
        }

        if (!Position.CanBeSeenOverFast(Map) || Position.GetEdifice(Map) is Building_Door { Open: false })
            return false;
        if (Free(Position, Map))
            RememberLanding(Position);
        if (ticksFlying < route.Duration)
            return true;
        completed = safeCell == end && Free(end, Map);
        return false;
    }

    protected override void OnLanded(Pawn pawn)
    {
        if (pawn.Downed || pawn.stances.stunner.Stunned)
            return;
        if (completed && pawn.Position == end)
            XueLandingStrike.TryAttack(pawn, foot.DistanceTo(end));
        if (!pawn.stances.FullBodyBusy)
            pawn.stances.SetStance(new Stance_Cooldown(12, null, null));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref wall, "wall");
        Scribe_Values.Look(ref foot, "foot");
        Scribe_Values.Look(ref end, "end");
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
        int best = -1;
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 cell = pawn.Position + offset;
            if (!cell.InBounds(pawn.Map))
                continue;
            Pawn other = cell.GetFirstPawn(pawn.Map);
            if (!XueStrike.InReach(pawn, pawn.Position, other))
                continue;
            int score = (Hediff_EnhancedPhysique.Ranged(other) ? 2 : 0) + (other == pawn.mindState.enemyTarget ? 1 : 0);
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
