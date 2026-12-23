using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class Hediff_EnhancedPhysique
{
    private IntVec3 dangerOrigin;
    private int regroupUntil;
    private bool Regrouping => GenTicks.TicksGame < regroupUntil;

    internal void AfterEscape(IntVec3 origin)
    {
        dangerOrigin = origin;
        regroupUntil = GenTicks.TicksGame + 150;
    }

    private static bool Active(Pawn other) =>
        other.stances?.stunner.Stunned != true && other.Awake() && !other.WorkTagIsDisabled(WorkTags.Violent);

    private int AdjacentThreats(out bool engaged, out bool fightingGunner)
    {
        engaged = fightingGunner = false;
        int count = 0;
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 cell = pawn.Position + offset;
            if (!cell.InBounds(pawn.Map))
                continue;
            Pawn other = cell.GetFirstPawn(pawn.Map);
            if (!XueStrike.InReach(pawn, pawn.Position, other))
                continue;
            engaged = true;
            if (!Active(other))
                continue;
            count++;
            fightingGunner |= Ranged(other);
        }
        return count;
    }

    private Job Reposition(Ability jump, MapComponent_DeepSnow snow, int threats, bool flankOnly = false)
    {
        Map map = pawn.Map;
        IntVec3 from = pawn.Position;
        var enemies = new List<Pawn>();
        var shooters = new List<Pawn>();
        foreach (Pawn enemy in map.mapPawns.AllPawnsSpawned)
        {
            if (!from.InHorDistOf(enemy.Position, WallRoute.MaxRange + 4f) ||
                !XueStrike.Enemy(pawn, enemy) || !Active(enemy))
                continue;
            enemies.Add(enemy);
            if (Ranged(enemy) && GenSight.LineOfSight(from, enemy.Position, map))
                shooters.Add(enemy);
        }

        IntVec3 best = IntVec3.Invalid;
        float bestScore = float.MinValue;
        var search = new WallJumpSearch(pawn);
        if (flankOnly)
        {
            // A duel only warrants a detour for an exposed shooter.
            foreach (Pawn shooter in shooters)
                foreach (IntVec3 offset in GenAdj.AdjacentCells)
                {
                    IntVec3 cell = shooter.Position + offset;
                    if (XueStrike.InReach(pawn, cell, shooter) && search.Best(cell, out WallRoute route))
                        Consider(cell, route.Kicks);
                }
        }
        else
        {
            var zones = new List<IntVec3>[] { new(), new(), new() };
            search.Preview(zones, new HashSet<IntVec3>());
            for (int kicks = 0; kicks < zones.Length; kicks++)
                foreach (IntVec3 cell in zones[kicks])
                    Consider(cell, kicks);
        }
        // CastJump uses A only. B marks the origin of an AI disengagement for the flyer.
        return best.IsValid ? jump.GetJob(best, from) : null;

        void Consider(IntVec3 cell, int kicks)
        {
            float distance = from.DistanceTo(cell);
            if (distance < 3f || (Regrouping && cell.InHorDistOf(dangerOrigin, 3f)))
                return;

            int adjacent = 0, close = 0;
            int nearestMeleeSquared = 8 * 8;
            Pawn gunner = null;
            foreach (Pawn enemy in enemies)
            {
                int squared = cell.DistanceToSquared(enemy.Position);
                if (squared < nearestMeleeSquared && !Ranged(enemy))
                    nearestMeleeSquared = squared;
                if (squared > 9 || !GenSight.LineOfSight(cell, enemy.Position, map))
                    continue;
                close++;
                if (!XueStrike.InReach(pawn, cell, enemy))
                    continue;
                adjacent++;
                if (shooters.Contains(enemy))
                    gunner = enemy;
            }

            bool isolated = gunner != null && close == 1;
            if (flankOnly ? !isolated : adjacent >= threats)
                return;

            float score = (isolated ? 40f : -40f * adjacent - 10f * close)
                + (XueSnowVeil.Covered(snow, cell) ? 35f : 0f)
                + 3f * Mathf.Sqrt(nearestMeleeSquared) - distance * 0.35f - 2f * kicks;
            int exits = 0;
            foreach (IntVec3 step in GenAdj.CardinalDirections)
                if (XueFlight.Free(cell + step, map, pawn))
                    exits++;
            if (exits <= 1)
                score -= 30f;
            foreach (Pawn shooter in shooters)
                if (!GenSight.LineOfSight(shooter.Position, cell, map))
                {
                    score += 20f;
                    break;
                }
            if (score + 15f <= bestScore)
                return;
            if (WallRoute.FindLaunchWalls(cell, pawn))
                score += 15f;
            if (score > bestScore)
            {
                bestScore = score;
                best = cell;
            }
        }
    }

    // Don't pursue someone back through the cluster just left.
    private bool SafePursuit(Pawn target)
    {
        IntVec3 delta = target.Position - pawn.Position;
        IntVec3 danger = dangerOrigin - pawn.Position;
        float t = Mathf.Clamp01((danger.x * delta.x + danger.z * delta.z) /
            (float)Mathf.Max(1, delta.LengthHorizontalSquared));
        return (danger.ToVector3() - delta.ToVector3() * t).sqrMagnitude > 9f;
    }

    private Job Regroup(Pawn gunner)
    {
        if (Verb_XueGrenade.Choose(pawn, out _) is Job grenade)
            return grenade;
        if (gunner != null)
            return Pursue(gunner);
        foreach (Pawn enemy in pawn.Map.mapPawns.AllPawnsSpawned)
        {
            if (!pawn.Position.InHorDistOf(enemy.Position, 8f) || !XueStrike.Enemy(pawn, enemy) ||
                !Active(enemy) || !SafePursuit(enemy) || !GenSight.LineOfSight(pawn.Position, enemy.Position, pawn.Map))
                continue;
            bool isolated = true;
            foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
                if (other != enemy && enemy.Position.InHorDistOf(other.Position, 3f) &&
                    XueStrike.Enemy(pawn, other) && Active(other))
                {
                    isolated = false;
                    break;
                }
            if (isolated && pawn.CanReach(enemy, PathEndMode.Touch, Danger.Deadly))
                return Pursue(enemy);
        }
        return HoldPosition();
    }

    private Job HoldPosition()
    {
        if (pawn.CurJobDef == JobDefOf.Wait_Combat)
            return null;
        Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat);
        wait.expiryInterval = regroupUntil - GenTicks.TicksGame;
        return wait;
    }
}
