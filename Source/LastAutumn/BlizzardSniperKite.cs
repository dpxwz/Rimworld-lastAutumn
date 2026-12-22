using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace LastAutumn;

public sealed class JobGiver_BlizzardSniperKite : ThinkNode_JobGiver
{
    private const float Safety = 35f;
    private const float Preferred = 51f;
    private const int RetryTicks = 120;

    private static bool Eligible(Pawn p, Pawn target) =>
        target is { Spawned: true, Dead: false, Downed: false } && target.Map == p.Map &&
        target.Faction == Faction.OfPlayer && !target.IsPrisoner && !target.IsPsychologicallyInvisible() &&
        (target.IsFreeColonist || target.IsSlaveOfColony || target.IsColonyMech) && p.HostileTo(target);

    private static Verb_RebelSniper Rifle(Pawn p) =>
        p.equipment?.PrimaryEq?.PrimaryVerb as Verb_RebelSniper;

    internal static bool CanShoot(Pawn p, Pawn target, Verb_RebelSniper rifle, out float loss)
    {
        loss = float.PositiveInfinity;
        if (rifle?.Projectile == null || !Eligible(p, target) || !rifle.CanHitTargetFrom(p.Position, target))
            return false;
        loss = Bullet_RebelSniper.PredictedLoss(p.Map, p.Position, target.Position,
            rifle.Projectile.projectile.GetDamageAmount(p.equipment.Primary));
        return !float.IsInfinity(loss);
    }

    private static Pawn Nearest(Pawn p)
    {
        Pawn nearest = null;
        int distance = int.MaxValue;
        foreach (Pawn target in p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        {
            int d = target.Position.DistanceToSquared(p.Position);
            if (d < distance && Eligible(p, target))
            {
                nearest = target;
                distance = d;
            }
        }
        return nearest;
    }

    private static Pawn BestShot(Pawn p, Lord lord, Verb_RebelSniper rifle)
    {
        Pawn best = null;
        (float, bool, float, int, float) bestScore = default;
        foreach (Pawn target in p.Map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
        {
            if (!CanShoot(p, target, rifle, out float loss))
                continue;
            bool free = !lord.ownedPawns.Any(other => other != p && other.CurJobDef == JobDefOf.AttackStatic &&
                other.CurJob.targetA.Thing == target);
            bool working = target.CurJobDef == JobDefOf.ClearSnow || target.CurJobDef == LastAutumnDefs.LastAutumn_MaintainEnergyTower ||
                (target.CurJobDef == JobDefOf.Repair && target.CurJob.targetA.Thing is Building_EnergyTower);
            int exposure = (working ? 2 : 0) + (!target.Position.Roofed(p.Map) ? 1 : 0);
            float hit = ShotReport.HitReportFor(p, rifle, target).TotalEstimatedHitChance;
            var score = (-loss, free, hit, exposure, -Math.Abs(target.Position.DistanceTo(p.Position) - Preferred));
            if (best == null || score.CompareTo(bestScore) > 0)
            {
                best = target;
                bestScore = score;
            }
        }
        return best;
    }

    // Sample three rings instead of pathfinding to every cell within weapon range. Give a
    // blocked sniper lateral options along the perimeter even when no shot is possible yet.
    private static IntVec3 FindPosition(Pawn p, Pawn target, Verb_RebelSniper rifle, bool retreat)
    {
        IntVec3 origin = p.Position;
        float distance = origin.DistanceTo(target.Position);
        int damage = rifle.Projectile.projectile.GetDamageAmount(p.equipment.Primary);
        float range = rifle.EffectiveRange;
        IntVec3 best = IntVec3.Invalid;
        float bestScore = float.NegativeInfinity;
        float angle = p.thingIDNumber % 15;
        for (int i = 0; i < 72; i++)
        {
            float a = (angle + i * 15f) * Mathf.Deg2Rad;
            float radius = 12.5f + (i / 24) * 2.5f;
            IntVec3 c = origin + new IntVec3(Mathf.RoundToInt(Mathf.Cos(a) * radius), 0,
                Mathf.RoundToInt(Mathf.Sin(a) * radius));
            if (origin.DistanceToSquared(c) is < 144 or > 324 ||
                !c.InBounds(p.Map) || !c.Standable(p.Map) || c.Fogged(p.Map) || c.GetFirstPawn(p.Map) != null)
                continue;
            float d = c.DistanceTo(target.Position);
            if (retreat && d < distance + 2f)
                continue;
            float loss = d <= range ? Bullet_RebelSniper.PredictedLoss(p.Map, c, target.Position, damage)
                : float.PositiveInfinity;
            float score = float.IsInfinity(loss) ? -100f : -loss;
            if (float.IsInfinity(loss) && distance <= range && !retreat)
            {
                // Keep circling in the same direction instead of oscillating at a solid wall.
                IntVec3 step = c - origin, toward = target.Position - origin;
                int cross = step.x * toward.z - step.z * toward.x;
                if ((cross > 0) == (p.thingIDNumber % 2 == 0))
                    score += 10f;
            }
            if (d < Safety)
                score -= 120f + (Safety - d) * 4f;
            score -= Math.Abs(d - Preferred);
            if (retreat)
                score += Math.Min(d, Safety + 5) * 8f;
            score -= p.Map.glowGrid.GroundGlowAt(c) * 4f;
            score -= p.Map.pathing.For(p).pathGrid.Cost(c) * 0.1f;
            foreach (IntVec3 offset in GenAdj.CardinalDirections)
            {
                IntVec3 adjacent = c + offset;
                if (adjacent.InBounds(p.Map) && adjacent.GetCover(p.Map) != null)
                {
                    score += 3f;
                    break;
                }
            }
            if (score > bestScore && p.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
            {
                bestScore = score;
                best = c;
            }
        }
        return best;
    }

    internal static bool ShouldInterrupt(Pawn p)
    {
        if (p.CurJobDef == JobDefOf.AttackMelee)
            return !Eligible(p, p.CurJob.targetA.Pawn) || !p.Position.AdjacentTo8Way(p.CurJob.targetA.Cell);
        if (p.CurJobDef != JobDefOf.AttackStatic || p.stances.curStance is not Stance_Warmup)
            return false;
        var rifle = Rifle(p);
        if (!CanShoot(p, p.CurJob.targetA.Pawn, rifle, out _))
            return true;
        Pawn threat = Nearest(p);
        // If pinned, finish the defensive shot instead of repeatedly cancelling warmup.
        return threat != null && p.Position.DistanceTo(threat.Position) < Safety &&
            FindPosition(p, threat, rifle, true).IsValid;
    }

    protected override Job TryGiveJob(Pawn pawn)
    {
        if (pawn.Downed || pawn.GetLord()?.LordJob is not LordJob_BlizzardSniperHarass squad)
            return null;
        if (squad.Leaving(pawn))
            return Exit(pawn);
        var rifle = Rifle(pawn);
        Pawn nearest = Nearest(pawn);
        if (rifle == null || nearest == null)
            return JobMaker.MakeJob(JobDefOf.Wait, RetryTicks);

        bool retreat = pawn.Position.DistanceTo(nearest.Position) < Safety;
        Pawn target = BestShot(pawn, squad.lord, rifle);
        if (retreat || squad.NeedsMove(pawn) || target == null)
        {
            var position = FindPosition(pawn, retreat ? nearest : target ?? nearest, rifle, retreat);
            if (position.IsValid)
            {
                Job move = JobMaker.MakeJob(JobDefOf.Goto, position);
                move.locomotionUrgency = LocomotionUrgency.Jog;
                move.expiryInterval = 1200;
                return move;
            }
        }

        if (pawn.Position.AdjacentTo8Way(nearest.Position) &&
            pawn.CanReachImmediate(nearest, PathEndMode.Touch))
        {
            Job defend = JobMaker.MakeJob(JobDefOf.AttackMelee, nearest);
            defend.maxNumMeleeAttacks = 1;
            defend.expiryInterval = 180;
            return defend;
        }
        if (target == null)
            return JobMaker.MakeJob(JobDefOf.Wait, RetryTicks);
        Job shot = JobMaker.MakeJob(JobDefOf.AttackStatic, target);
        shot.maxNumStaticAttacks = 1;
        shot.endIfCantShootTargetFromCurPos = true;
        shot.endIfCantShootInMelee = true;
        return shot;
    }

    private static bool FindExit(Pawn p, out IntVec3 exit) =>
        RCellFinder.TryFindBestExitSpot(p, out exit, canBash: false) ||
        RCellFinder.TryFindRandomExitSpot(p, out exit);

    internal static int ExitTime(Pawn p)
    {
        if (!FindExit(p, out IntVec3 exit))
            return int.MaxValue;
        using PawnPath path = p.Map.pathFinder.FindPathNow(p.Position, exit, TraverseParms.For(p, Danger.Deadly));
        // Allow extra time for moving targets, congestion, the next check and changing snow.
        return path.Found ? 600 + Mathf.CeilToInt(path.TotalCost * 1.2f) : int.MaxValue;
    }

    private static Job Exit(Pawn p)
    {
        if (!FindExit(p, out IntVec3 exit))
            return JobMaker.MakeJob(JobDefOf.Wait, RetryTicks);
        Job leave = JobMaker.MakeJob(JobDefOf.Goto, exit);
        leave.exitMapOnArrival = true;
        leave.locomotionUrgency = LocomotionUrgency.Jog;
        return leave;
    }
}
