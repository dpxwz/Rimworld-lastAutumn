using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

// The hediff selects a quarry and tactics. Vanilla jobs handle walking and dagger swings.
public sealed partial class Hediff_EnhancedPhysique : Hediff
{
    private int nextWallSearch;
    private IntVec3 blockingDoor = IntVec3.Invalid;
    private IntVec3 doorApproach;
    private readonly List<IntVec3> beyondDoor = new();
    private bool DoorStillClosed => blockingDoor.InBounds(pawn.Map) &&
        blockingDoor.GetEdifice(pawn.Map) is Building_Door { Open: false };

    internal static bool Ranged(Pawn target) => target?.equipment?.Primary?.def.IsRangedWeapon == true;

    public override void PostRemoved()
    {
        base.PostRemoved();
        quarry = null;
        XueSnowVeil.Clear(pawn);
    }

    public override void PostTick()
    {
        base.PostTick();
        ResolveCounter();
        XueSnowVeil.Update(pawn);
        if (!pawn.Spawned)
            return;
        if (pawn.Downed || pawn.Dead || pawn.Faction == null || pawn.IsPlayerControlled ||
            !pawn.Faction.HostileTo(Faction.OfPlayer) || pawn.IsPrisoner || pawn.InMentalState ||
            pawn.CurJob?.exitMapOnArrival == true)
        {
            quarry = null;
            nextScan = 0;
            return;
        }
        if (pawn.stances.stunner.Stunned || !pawn.Awake())
            return;

        if (pawn.IsHashIntervalTick(15))
            Verb_XueSmokeBomb.TakeCover(pawn);
        bool changed = UpdateHunt();
        JobDef job = pawn.CurJobDef;
        if (job != null && job != JobDefOf.AttackMelee && job != JobDefOf.AttackStatic && job != JobDefOf.Goto && job != JobDefOf.Wait &&
            job != JobDefOf.Wait_Combat && job != JobDefOf.GotoWander)
            return;

        // Catch the last recovery tick before an ongoing AttackMelee job starts its next swing.
        bool recovering = pawn.stances.curStance is Stance_Cooldown { ticksLeft: 1 };
        if (!recovering && (pawn.stances.FullBodyBusy || (!changed && !pawn.IsHashIntervalTick(10))))
            return;
        if (pawn.WorkTagIsDisabled(WorkTags.Violent))
            return;

        Job next = ChooseJob();
        if (next != null)
            pawn.jobs.StartJob(next, JobCondition.InterruptForced, cancelBusyStances: !recovering);
    }

    private Job ChooseJob()
    {
        Ability strike = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueKnockback, true);
        Ability pivot = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueThrow, true);
        Ability jump = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueWallJump, true);
        Ability shield = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueHumanShield, true);
        bool canHit = strike != null && strike.CanCast;
        bool canTurn = pivot != null && pivot.CanCast;
        bool canJump = jump != null && jump.CanCast;
        bool canGrab = shield != null && shield.CanCast;
        IntVec3 from = pawn.Position;
        MapComponent_DeepSnow snow = pawn.Map.GetComponent<MapComponent_DeepSnow>();
        int threats = AdjacentThreats(out bool engaged);
        if (threats == 3 && Verb_XueGrenade.DefensiveFlash(pawn) is Job flash)
            return flash;
        if (threats >= 3 && canJump && Reposition(jump, snow, threats) is Job escape)
            return escape;
        if (threats >= 4 && Verb_XueGrenade.DefensiveFlash(pawn) is Job emergencyFlash)
            return emergencyFlash;

        bool inReach = XueStrike.InReach(pawn, from, quarry);
        bool chase = quarry?.Spawned == true && (inReach || !Regrouping || SafePursuit(quarry));
        if (chase)
            pawn.mindState.enemyTarget = quarry;
        if (!engaged && Regrouping)
            return Regroup(chase ? quarry : null);

        // Interrupt a duel to get to the quarry. If the jump is unavailable,
        // use a blocker as a shield or throw them out of the way.
        if (engaged && chase && !inReach && canJump && threats < 3 &&
            HuntJump(jump, snow, true, canHit, canTurn) is Job breakout)
            return breakout;

        if (engaged)
        {
            Ability combo = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueCombo, true);
            if (inReach && combo != null && combo.CanCast)
                return combo.GetJob(quarry, LocalTargetInfo.Invalid);
            Pawn victim = null;
            int turn = 0;
            float best = -1f;
            foreach (IntVec3 offset in GenAdj.AdjacentCells)
            {
                IntVec3 cell = from + offset;
                if (!cell.InBounds(pawn.Map))
                    continue;
                Pawn target = cell.GetFirstPawn(pawn.Map);
                if (!XueStrike.InReach(pawn, from, target))
                    continue;
                if (!chase && threats <= 1 && combo != null && combo.CanCast)
                    return combo.GetJob(target, LocalTargetInfo.Invalid);
                if (canGrab && target != quarry && shield.verb.CanHitTargetFrom(from, target) &&
                    ShieldTarget(shield.CompOfType<XueShieldTarget>(), target) is Pawn second)
                    return shield.GetJob(target, second);
                if (inReach && target != quarry)
                    continue;
                float score = BestStrike(from, target, canHit, canTurn, out int direction);
                if (Ranged(target))
                    score += 20f;
                if (score > best)
                {
                    best = score;
                    victim = target;
                    turn = direction;
                }
            }
            if (victim != null)
                return turn == 0 ? strike.GetJob(victim, LocalTargetInfo.Invalid) :
                    pivot.GetJob(victim, from + XueStrike.Direction(victim.Position - from, turn));
            if (threats == 2 && canJump && Reposition(jump, snow, threats) is Job sidestep)
                return sidestep;
            if (chase && !inReach && threats == 2 && Verb_XueGrenade.DefensiveFlash(pawn) is Job cover)
                return cover;
            if (chase)
                return Pursue(quarry);
            return Regrouping ? HoldPosition() : null;
        }

        // Keep following a committed approach, but don't let an old job override a new lock.
        bool approachingWall = canJump && chase && pawn.CurJobDef == JobDefOf.Goto &&
            pawn.CurJob?.targetB.Thing == quarry;
        Job grenade = null;
        if (!approachingWall)
        {
            grenade = Verb_XueGrenade.Choose(pawn, out bool priority);
            if (priority)
                return grenade;
        }
        if (!chase)
            return grenade;
        if (canJump)
        {
            if (HuntJump(jump, snow, false, canHit, canTurn) is Job leap)
                return leap;
            if (approachingWall && GenTicks.TicksGame < nextWallSearch)
                return null;
        }
        if (pawn.CurJob is Job current && current.def == JobDefOf.Goto &&
            from.AdjacentTo8Way(current.targetA.Cell) && XueSnowVeil.Covered(snow, current.targetA.Cell))
            return null;
        return XueSnowVeil.Approach(pawn, snow) ?? grenade ?? Pursue(quarry);
    }

    // Only plan through doors for the selected quarry. Ordinary movement
    // stops on the near side, and the jump itself opens the door.
    private void PlanDoorApproach(Pawn target)
    {
        blockingDoor = IntVec3.Invalid;
        beyondDoor.Clear();
        if (target == null || pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly))
            return;
        using PawnPath path = pawn.Map.pathFinder.FindPathNow(pawn.Position, target,
            TraverseParms.For(pawn, Danger.Deadly, TraverseMode.PassDoors), peMode: PathEndMode.Touch);
        if (!path.Found)
            return;
        var nodes = path.NodesReversed;
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            if (nodes[i] == pawn.Position || nodes[i].GetEdifice(pawn.Map) is not Building_Door { Open: false } door ||
                door.CanPhysicallyPass(pawn))
                continue;
            blockingDoor = nodes[i];
            doorApproach = i + 1 < nodes.Count ? nodes[i + 1] : pawn.Position;
            for (int j = i - 1; j >= 0 && i - j <= WallRoute.Range; j--)
            {
                if (nodes[j].GetEdifice(pawn.Map) is Building_Door { Open: false })
                    break;
                beyondDoor.Add(nodes[j]);
            }
            break;
        }
    }

    private Job Pursue(Pawn target)
    {
        if (target == quarry && DoorStillClosed)
        {
            if (pawn.Position == doorApproach)
                return pawn.CurJobDef == JobDefOf.Wait_Combat ? null : JobMaker.MakeJob(JobDefOf.Wait_Combat, 30);
            if (pawn.CurJobDef == JobDefOf.Goto && pawn.CurJob.targetA.Cell == doorApproach)
                return null;
            return JobMaker.MakeJob(JobDefOf.Goto, doorApproach);
        }
        if (pawn.CurJobDef == JobDefOf.AttackMelee && pawn.CurJob?.targetA.Thing == target)
            return null;
        Job attack = JobMaker.MakeJob(JobDefOf.AttackMelee, target);
        attack.expiryInterval = 300;
        return attack;
    }

    private Job HuntJump(Ability jump, MapComponent_DeepSnow snow, bool disengaging, bool canHit, bool canTurn)
    {
        IntVec3 from = pawn.Position;
        float distance = from.DistanceTo(quarry.Position);
        var search = new WallJumpSearch(pawn);
        bool blocked = DoorStillClosed;
        if (distance < 3f && !blocked)
            return null;
        IntVec3 landing = IntVec3.Invalid;
        float best = float.MinValue;
        if (distance >= 3f && distance <= WallRoute.MaxRange + 1.5f)
        {
            foreach (IntVec3 offset in GenAdj.AdjacentCells)
            {
                IntVec3 cell = quarry.Position + offset;
                if (!cell.InBounds(pawn.Map) || !XueStrike.InReach(pawn, cell, quarry) ||
                    !search.Best(cell, out WallRoute route))
                    continue;
                int guards = NearbyGuards(cell);
                if (guards >= 2)
                    continue;
                float followUp = canHit || canTurn ? BestStrike(cell, quarry, canHit, canTurn, out _) : 0f;
                float score = followUp + (XueSnowVeil.Covered(snow, cell) ? 15f : 0f)
                    - route.Duration * 0.15f - guards * 40f;
                if (score > best)
                {
                    best = score;
                    landing = cell;
                }
            }
        }
        // If the quarry is further away, carry the kick through the doorway
        // along the pursuit path. A direct door landing remains the fallback.
        if (!landing.IsValid && blocked && search.Best(blockingDoor, out _))
        {
            for (int i = beyondDoor.Count - 1; i >= 0; i--)
            {
                IntVec3 cell = beyondDoor[i];
                if (search.Best(cell, out WallRoute route) &&
                    (route.first.foot == blockingDoor || route.second.foot == blockingDoor) && NearbyGuards(cell) == 0)
                {
                    landing = cell;
                    break;
                }
            }
            if (!landing.IsValid && NearbyGuards(blockingDoor) < 2)
                landing = blockingDoor;
        }
        // Walk to a useful wall before spending the jump on a short hop, unless pinned.
        if (!landing.IsValid && !disengaging && GenTicks.TicksGame >= nextWallSearch)
        {
            nextWallSearch = GenTicks.TicksGame + 60;
            IntVec3 foot = WallRoute.Approach(pawn, quarry, snow);
            if (foot.IsValid)
            {
                if (pawn.CurJobDef == JobDefOf.Goto && pawn.CurJob.targetB.Thing == quarry &&
                    pawn.CurJob.targetA.Cell == foot)
                    return null;
                return JobMaker.MakeJob(JobDefOf.Goto, foot, quarry);
            }
        }
        if (!landing.IsValid && GenTicks.TicksGame >= nextTravelJump &&
            (disengaging || pawn.CurJobDef != JobDefOf.Goto || pawn.CurJob.targetB.Thing != quarry))
        {
            nextTravelJump = GenTicks.TicksGame + 60;
            landing = TravelLanding(search, snow);
        }
        return landing.IsValid ? jump.GetJob(landing, disengaging ? from : LocalTargetInfo.Invalid) : null;
    }

    private int NearbyGuards(IntVec3 cell)
    {
        int count = 0;
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 next = cell + offset;
            if (!next.InBounds(pawn.Map))
                continue;
            Pawn other = next.GetFirstPawn(pawn.Map);
            if (other != quarry && XueStrike.InReach(pawn, cell, other) && Active(other))
                count++;
        }
        return count;
    }

    // Project legal jumps onto the actual walking route so a detour around a
    // wall can still make progress even when it leads away from the target.
    private IntVec3 TravelLanding(WallJumpSearch search, MapComponent_DeepSnow snow)
    {
        bool approachingDoor = DoorStillClosed;
        using PawnPath path = pawn.Map.pathFinder.FindPathNow(pawn.Position, approachingDoor ? doorApproach : quarry,
            TraverseParms.For(pawn, Danger.Deadly), peMode: approachingDoor ? PathEndMode.OnCell : PathEndMode.Touch);
        if (!path.Found)
            return IntVec3.Invalid;
        IntVec3 best = IntVec3.Invalid;
        float bestScore = 0f;
        var nodes = path.NodesReversed;
        for (int i = 0; i < nodes.Count - 4; i++)
        {
            int progress = nodes.Count - 1 - i;
            if (progress + 5f <= bestScore)
                break;
            IntVec3 node = nodes[i];
            if (!pawn.Position.InHorDistOf(node, WallRoute.MaxRange + 1.5f))
                continue;
            foreach (IntVec3 offset in GenAdj.AdjacentCellsAndInside)
            {
                IntVec3 cell = node + offset;
                if ((offset != IntVec3.Zero && (progress < 5 || XueStrike.CornerBlocked(node, offset, pawn.Map))) ||
                    !search.Best(cell, out WallRoute route) || NearbyGuards(cell) > 0)
                    continue;
                float score = progress - offset.LengthHorizontal - route.Duration * 0.04f +
                    (XueSnowVeil.Covered(snow, cell) ? 3f : 0f);
                if (score + 2f <= bestScore)
                    continue;
                if (WallRoute.FindLaunchWalls(cell, pawn))
                    score += 2f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = cell;
                }
            }
        }
        return best;
    }

    private Pawn ShieldTarget(XueShieldTarget selector, Pawn victim)
    {
        if (quarry != null)
            return (!Regrouping || SafePursuit(quarry)) && selector.CanPursue(victim, quarry) ? quarry : null;
        foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
            if (selector.CanPursue(victim, other) && (!Regrouping || SafePursuit(other)))
                return other;
        return null;
    }

    private float BestStrike(IntVec3 from, Pawn target, bool direct, bool pivot, out int turn)
    {
        turn = 0;
        float best = direct ? XueStrike.Preview(pawn, from, target, 0, false) : float.MinValue;
        if (!pivot)
            return best;
        for (int side = -1; side <= 1; side += 2)
        {
            if (!XueStrike.CanTurn(pawn, from, target, side))
                continue;
            float score = XueStrike.Preview(pawn, from, target, side, false);
            if (score > best)
            {
                turn = side;
                best = score;
            }
        }
        return best;
    }
}
