using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

internal static class XueStrike
{
    internal static bool Enemy(Pawn caster, Pawn target) =>
        target != null && target != caster && target.Spawned && target.Map == caster.Map &&
        !target.Dead && !target.Downed && caster.HostileTo(target) && !target.IsPsychologicallyInvisible();

    internal static bool InReach(Pawn caster, IntVec3 from, Pawn target) =>
        Enemy(caster, target) && from != target.Position && from.AdjacentTo8Way(target.Position) &&
        !CornerBlocked(from, target.Position - from, caster.Map);

    internal static bool CornerBlocked(IntVec3 from, IntVec3 d, Map map) =>
        d.x != 0 && d.z != 0 &&
        (Solid(from + new IntVec3(d.x, 0, 0), map) || Solid(from + new IntVec3(0, 0, d.z), map));

    private static bool Solid(IntVec3 c, Map map) =>
        !c.InBounds(map) || c.Impassable(map) || c.GetEdifice(map) is Building_Door { Open: false };

    internal static IntVec3 Direction(IntVec3 d, int turn) =>
        turn == 0 ? d : new IntVec3(d.z * turn, 0, -d.x * turn);

    internal static int Turn(IntVec3 d, IntVec3 aim) => System.Math.Sign(d.z * aim.x - d.x * aim.z);

    internal static bool CanTurn(Pawn caster, IntVec3 from, Pawn target, int turn)
    {
        IntVec3 d = target.Position - from;
        IntVec3 outDir = Direction(d, turn);
        IntVec3 middle = new IntVec3(System.Math.Sign(d.x + outDir.x), 0, System.Math.Sign(d.z + outDir.z));
        return turn != 0 && XueFlight.Free(from + outDir, caster.Map, caster) &&
            XueFlight.Free(from + middle, caster.Map, caster) && !CornerBlocked(from, outDir, caster.Map);
    }

    internal static float Distance(float bodySize) => Mathf.Clamp(10f / Mathf.Sqrt(Mathf.Max(0.01f, bodySize)), 1f, 14f);

    // Used both by the AI and by the two targeting stages. Live flight rechecks each cell.
    internal static float Preview(Pawn caster, IntVec3 from, Pawn victim, int turn, bool draw)
    {
        IntVec3 direction = Direction(victim.Position - from, turn);
        IntVec3 start = from + direction;
        var path = new KnockbackPath(start, direction, Distance(victim.BodySize), true);
        while (path.Step(caster.Map, caster, victim, false, draw)) { }
        if (draw)
        {
            if (turn != 0)
                Line(victim.Position, start, SimpleColor.Cyan);
            Line(start, path.cell, SimpleColor.Yellow);
            GenDraw.DrawTargetHighlight(path.cell);
        }
        return path.bonusDamage + path.extraStun / 15f + path.collisionScore;
    }

    internal static void Line(IntVec3 from, IntVec3 to, SimpleColor color)
    {
        if (from != to)
            GenDraw.DrawLineBetween(from.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays),
                to.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays), color, 0.12f);
    }
}

// One step is one grid crossing, charged by Euclidean distance. Buildings are damaged
// only by a live flyer. Predictions use current HP and never mutate the map.
internal struct KnockbackPath
{
    internal IntVec3 cell, dir;
    internal float energy, bonusDamage, collisionScore;
    internal int extraStun;
    internal bool transfer;
    internal float StepLength => dir.x != 0 && dir.z != 0 ? 1.41421356f : 1f;

    internal KnockbackPath(IntVec3 cell, IntVec3 dir, float energy, bool transfer) : this()
    {
        this.cell = cell;
        this.dir = dir;
        this.energy = energy;
        this.transfer = transfer;
    }

    internal bool Step(Map map, Pawn caster, Pawn victim, bool live, bool draw)
    {
        IntVec3 next = cell + dir;
        if (dir == IntVec3.Zero || energy < StepLength || !next.InBounds(map) || XueStrike.CornerBlocked(cell, dir, map))
            return false;

        Building b = next.GetEdifice(map);
        float cost = StepLength;
        if (b is Building_Door door ? !door.Open : b != null && (b.def.passability == Traversability.Impassable || b.def.IsWall))
        {
            float power = Mathf.Min(10f, energy);
            bonusDamage = Mathf.Min(30f, bonusDamage + Mathf.Max(8f, 4f + 2f * power));
            extraStun = Mathf.Min(210, extraStun + Mathf.RoundToInt(60f + 12f * power));
            if (draw)
                GenDraw.DrawTargetHighlight(next);
            if (live)
            {
                FleckMaker.ThrowDustPuff(next.ToVector3Shifted(), map, 2f);
                SoundDefOf.Pawn_Melee_Punch_HitBuilding_Generic.PlayOneShot(new TargetInfo(next, map));
            }
            if (!b.def.destroyable || !b.def.useHitPoints)
                return false;
            int hp = b.HitPoints;
            int damage = Mathf.RoundToInt(energy * 50f);
            if (live)
            {
                b.TakeDamage(new DamageInfo(DamageDefOf.Blunt, damage, 1f, -1f, caster));
                if (!b.Destroyed || !next.Walkable(map))
                    return false;
            }
            else if (hp > damage)
                return false;
            cost = Mathf.Max(cost, hp / 50f);
        }
        else if (!next.Walkable(map))
            return false;

        Pawn hit = next.GetFirstPawn(map);
        if (hit != null && hit != victim)
        {
            if (!transfer || hit == caster || hit.Downed || hit.Dead)
                return false;
            transfer = false;
            collisionScore = caster != null && caster.HostileTo(hit) ? 14f : -60f;
            float passed = energy * 0.7f;
            energy *= 0.3f;
            bonusDamage = Mathf.Min(30f, bonusDamage + 6f);
            extraStun = Mathf.Min(210, extraStun + 45);
            if (live)
                XueKnockbackFlyer.Start(caster, hit, dir, 0, passed, false);
            else
            {
                var secondary = new KnockbackPath(next, dir, passed, false);
                while (secondary.Step(map, caster, hit, false, draw)) { }
                if (draw)
                {
                    XueStrike.Line(next, secondary.cell, SimpleColor.Orange);
                    GenDraw.DrawTargetHighlight(secondary.cell);
                }
                if (secondary.cell == next)
                    return false;
            }
            if (energy < cost || passed < StepLength)
                return false;
        }
        cell = next;
        energy -= cost;
        return true;
    }

    internal void ExposeData()
    {
        Scribe_Values.Look(ref cell, "pathCell");
        Scribe_Values.Look(ref dir, "direction");
        Scribe_Values.Look(ref energy, "energy");
        Scribe_Values.Look(ref bonusDamage, "bonusDamage");
        Scribe_Values.Look(ref extraStun, "extraStun");
        Scribe_Values.Look(ref transfer, "transfer");
    }
}

public sealed class XueKnockbackFlyer : XueFlight
{
    private const int SpinTicks = 21;
    private Pawn attacker;
    private IntVec3 throwTarget;
    private IntVec3 pivot;
    private int turn;
    private KnockbackPath path;
    private float progress;
    private bool secondary;
    private Vector3 segmentStart;

    internal static void Start(Pawn caster, Pawn victim, IntVec3 direction, int turn, float energy, bool transfer,
        IntVec3? throwTarget = null)
    {
        SoundDefOf.Pawn_Melee_Punch_HitPawn.PlayOneShot(new TargetInfo(victim.Position, victim.Map));
        victim.stances.stunner.StunFor(transfer ? 90 : 45, caster, addBattleLog: false);
        victim.stances.CancelBusyStanceHard();
        var flight = Launch<XueKnockbackFlyer>(victim, LastAutumnDefs.LastAutumn_XueKnockbackFlyer);
        flight.attacker = caster;
        flight.throwTarget = throwTarget ?? IntVec3.Invalid;
        flight.secondary = !transfer;
        flight.turn = turn;
        flight.pivot = turn == 0 ? flight.origin : caster.Position;
        flight.path = new KnockbackPath(turn == 0 ? flight.origin : flight.pivot + direction, direction, energy, transfer);
        flight.segmentStart = flight.ground;
    }

    protected override bool Advance()
    {
        if (turn != 0 && ticksFlying <= SpinTicks)
        {
            if (attacker == null || !attacker.Spawned || attacker.Map != Map || attacker.Position != pivot ||
                attacker.Downed || attacker.stances.stunner.Stunned || !Free(path.cell, Map))
                return false;
            float t = ticksFlying / (float)SpinTicks;
            Vector3 center = pivot.ToVector3Shifted();
            Vector3 pos = center + Quaternion.AngleAxis(turn * t * 90f, Vector3.up) * (startVec - center);
            if (!Free(pos.ToIntVec3(), Map))
                return false;
            Move(pos, 0.18f, turn * 65f * t);
            attacker.rotationTracker.Face(pos);
            if (ticksFlying == SpinTicks)
            {
                RememberLanding(path.cell);
                segmentStart = pos;
            }
            return true;
        }

        // Commit collisions at the leading edge of each segment, then interpolate to its center.
        if (progress <= 0f)
        {
            if (path.transfer && throwTarget.IsValid && path.cell != throwTarget)
                path.dir = XueShieldTarget.Next(origin, path.cell, throwTarget);
            if (!path.Step(Map, attacker, FlyingPawn, true, false))
                return false;
            progress += path.StepLength;
            segmentStart = ground;
        }
        progress -= def.pawnFlyer.flightSpeed / 60f;
        Vector3 end = path.cell.ToVector3Shifted();
        Move(Vector3.Lerp(segmentStart, end, 1f - progress / path.StepLength), 0.18f,
            path.dir.x < 0 ? -74f : 74f);
        if (progress <= 0f)
        {
            if (!Free(path.cell, Map))
                return false;
            RememberLanding(path.cell);
        }
        return true;
    }

    protected override void OnLanded(Pawn pawn)
    {
        int stun = (secondary ? 45 : 90) + path.extraStun;
        pawn.stances.stunner.StunFor(stun, attacker, addBattleLog: false);
        pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, secondary ? 6f : 8f, 0.2f, -1f, attacker));
        if (path.bonusDamage > 0f && !pawn.Dead && pawn.Spawned)
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, path.bonusDamage, 0.2f, -1f, attacker));
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref attacker, "attacker");
        Scribe_Values.Look(ref throwTarget, "throwTarget", IntVec3.Invalid);
        Scribe_Values.Look(ref pivot, "pivot");
        Scribe_Values.Look(ref turn, "turn");
        Scribe_Values.Look(ref progress, "progress");
        Scribe_Values.Look(ref secondary, "secondary");
        Scribe_Values.Look(ref segmentStart, "segmentStart");
        path.ExposeData();
    }
}
