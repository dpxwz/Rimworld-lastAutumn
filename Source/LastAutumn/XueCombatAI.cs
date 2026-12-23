using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

// Only this hediff runs the tactical selector. Normal combat jobs still handle walking,
// ordinary dagger attacks, and target acquisition outside the ability envelope.
public sealed class Hediff_EnhancedPhysique : Hediff
{
    public override void PostRemoved()
    {
        base.PostRemoved();
        XueSnowVeil.Clear(pawn);
    }

    public override void PostTick()
    {
        base.PostTick();
        XueSnowVeil.Update(pawn);
        if (!pawn.Spawned || pawn.Downed || pawn.Dead || pawn.Faction == null || pawn.IsPlayerControlled ||
            !pawn.Faction.HostileTo(Faction.OfPlayer) || pawn.IsPrisoner || pawn.InMentalState ||
            pawn.stances.stunner.Stunned || !pawn.Awake() || pawn.CurJob?.exitMapOnArrival == true)
            return;

        JobDef job = pawn.CurJobDef;
        if (job != null && job != JobDefOf.AttackMelee && job != JobDefOf.Goto && job != JobDefOf.Wait &&
            job != JobDefOf.Wait_Combat && job != JobDefOf.GotoWander)
            return;

        // Catch the last recovery tick before an ongoing AttackMelee job starts its next swing.
        bool recovering = pawn.stances.curStance is Stance_Cooldown { ticksLeft: 1 };
        if (!recovering && (pawn.stances.FullBodyBusy || !pawn.IsHashIntervalTick(10)))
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
        Pawn victim = null;
        int turn = 0;
        float best = -1f;
        bool engaged = false;
        foreach (IntVec3 offset in GenAdj.AdjacentCells)
        {
            IntVec3 cell = from + offset;
            if (!cell.InBounds(pawn.Map))
                continue;
            Pawn target = cell.GetFirstPawn(pawn.Map);
            if (!XueStrike.InReach(pawn, from, target))
                continue;
            engaged = true;
            if (canGrab && shield.verb.CanHitTargetFrom(from, target) &&
                ShieldTarget(shield.CompOfType<XueShieldTarget>(), target) is Pawn second)
                return shield.GetJob(target, second);
            float score = BestStrike(from, target, canHit, canTurn, out int direction);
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
        if (engaged)
            return null;

        // A single step through heavy snow can span several AI decisions.
        MapComponent_DeepSnow snow = pawn.Map.GetComponent<MapComponent_DeepSnow>();
        if (pawn.CurJob is Job current && current.def == JobDefOf.Goto &&
            from.AdjacentTo8Way(current.targetA.Cell) && XueSnowVeil.Covered(snow, current.targetA.Cell))
            return null;

        Job grenade = Verb_XueGrenade.Choose(pawn, out bool priority);
        if (priority)
            return grenade;
        if (canJump && JumpJob(jump, canHit, canTurn, snow) is Job leap)
            return leap;
        return XueSnowVeil.Approach(pawn, snow) ?? grenade;
    }

    private Job JumpJob(Ability jump, bool canHit, bool canTurn, MapComponent_DeepSnow snow)
    {
        IntVec3 from = pawn.Position;
        var options = WallRoute.Supports(pawn);
        if (options.Count == 0)
            return null;
        IntVec3 landing = IntVec3.Invalid;
        float best = float.MinValue;
        foreach (Pawn target in pawn.Map.mapPawns.AllPawnsSpawned)
        {
            float distance = from.DistanceTo(target.Position);
            if (distance < 3f || distance > 21.5f || !XueStrike.Enemy(pawn, target))
                continue;
            bool pursuing = pawn.mindState.enemyTarget == target || pawn.CurJob?.targetA.Thing == target;
            if (!pursuing && !GenSight.LineOfSight(from, target.Position, pawn.Map))
                continue;
            foreach (IntVec3 offset in GenAdj.AdjacentCells)
            {
                IntVec3 cell = target.Position + offset;
                if (!WallRoute.Best(pawn, cell, options, out WallRoute route) || !XueStrike.InReach(pawn, cell, target))
                    continue;
                float followUp = canHit || canTurn ? BestStrike(cell, target, canHit, canTurn, out _) : 0f;
                float score = followUp + (pursuing ? 12f : 0f) + (XueSnowVeil.Covered(snow, cell) ? 15f : 0f)
                    - route.Duration * 0.15f - distance * 0.3f;
                if (score > best)
                {
                    best = score;
                    landing = cell;
                }
            }
        }
        return landing.IsValid ? jump.GetJob(landing, LocalTargetInfo.Invalid) : null;
    }

    private Pawn ShieldTarget(XueShieldTarget selector, Pawn victim)
    {
        Pawn best = null;
        float bestScore = float.MinValue;
        foreach (Pawn other in pawn.Map.mapPawns.AllPawnsSpawned)
        {
            if (!selector.CanPursue(victim, other))
                continue;
            float score = (other.equipment?.Primary?.def.IsRangedWeapon == true ? 12f : 0f) +
                (pawn.mindState.enemyTarget == other ? 4f : 0f) - pawn.Position.DistanceTo(other.Position);
            if (score > bestScore)
            {
                best = other;
                bestScore = score;
            }
        }
        return best;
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
