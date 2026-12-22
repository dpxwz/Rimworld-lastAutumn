using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class Verb_XueHumanShield : Verb_CastAbility
{
    public override bool MultiSelect => false;

    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ) =>
        CasterPawn.carryTracker is { CarriedThing: null } && XueStrike.InReach(CasterPawn, root, targ.Pawn) &&
        targ.Pawn.carryTracker?.CarriedThing == null;

    protected override bool TryCastShot()
    {
        Pawn pawn = CasterPawn;
        Pawn victim = currentTarget.Pawn;
        if (pawn.jobs.curDriver is not JobDriver_XueShieldRush rush || !ability.CanCast ||
            !CanHitTargetFrom(pawn.Position, currentTarget) ||
            !ability.CompOfType<XueShieldTarget>().CanPursue(victim, currentDestination.Pawn))
            return false;

        return rush.TryGrab(victim) && base.TryCastShot();
    }
}

public sealed class CompProperties_XueShieldTarget : CompProperties_EffectWithDest
{
    public CompProperties_XueShieldTarget() => compClass = typeof(XueShieldTarget);
}

public sealed class XueShieldTarget : CompAbilityEffect_WithDest, ITargetingSource
{
    public override TargetingParameters targetParams => new()
    {
        canTargetPawns = true, canTargetBuildings = false, neverTargetIncapacitated = true
    };

    public override bool CanHitTarget(LocalTargetInfo target) =>
        parent.verb.CanHitTargetFrom(CasterPawn.Position, selectedTarget) && CanPursue(selectedTarget.Pawn, target.Pawn);

    internal bool CanPursue(Pawn victim, Pawn target)
    {
        Pawn pawn = CasterPawn;
        return target != null && target != victim && pawn.Position.InHorDistOf(target.Position, Props.range) &&
            XueStrike.Enemy(pawn, target) &&
            GenSight.LineOfSight(pawn.Position, target.Position, pawn.Map) &&
            (ClearThrow(pawn, target, victim) || pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly));
    }

    void ITargetingSource.DrawHighlight(LocalTargetInfo target)
    {
        GenDraw.DrawRadiusRing(CasterPawn.Position, Props.range);
        GenDraw.DrawTargetHighlight(selectedTarget);
        if (CanHitTarget(target))
        {
            XueStrike.Line(CasterPawn.Position, target.Cell, SimpleColor.Yellow);
            GenDraw.DrawTargetHighlight(target);
        }
    }

    // Use the same grid crossings for clearance and flight, including off-axis throws.
    internal static IntVec3 Next(IntVec3 origin, IntVec3 from, IntVec3 to)
    {
        IntVec3 d = to - origin;
        int steps = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.z));
        if (steps == 0)
            return IntVec3.Zero;
        IntVec3 offset = from - origin;
        float t = (Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.z)) + 1f) / steps;
        return new IntVec3(Mathf.RoundToInt(d.x * t), 0, Mathf.RoundToInt(d.z * t)) - offset;
    }

    internal static bool ClearThrow(Pawn pawn, Pawn target, Pawn ignore = null)
    {
        IntVec3 cell = pawn.Position;
        if (cell == target.Position || !cell.InHorDistOf(target.Position, 4f))
            return false;
        while (cell != target.Position)
        {
            IntVec3 step = Next(pawn.Position, cell, target.Position);
            if (XueStrike.CornerBlocked(cell, step, pawn.Map))
                return false;
            cell += step;
            if (cell != target.Position && !XueFlight.Free(cell, pawn.Map, ignore))
                return false;
        }
        return true;
    }
}

public sealed class JobDriver_XueShieldRush : JobDriver
{
    private bool wasDrafted;
    private bool fireAtWill;

    internal Pawn Shield => TargetPawnA is { Dead: false } victim && pawn.carryTracker?.CarriedThing == victim ? victim : null;

    public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref wasDrafted, "wasDrafted");
        Scribe_Values.Look(ref fireAtWill, "fireAtWill");
    }

    internal bool TryGrab(Pawn victim)
    {
        if (victim != TargetPawnA)
            return false;
        // DeSpawn removes the draft controller. Restore it before the flyer captures its own state.
        wasDrafted = victim.Drafted;
        fireAtWill = victim.drafter?.FireAtWill ?? true;
        victim.stances.CancelBusyStanceHard();
        IntVec3 cell = victim.Position;
        victim.DeSpawn(DestroyMode.WillReplace);
        if (pawn.carryTracker.TryStartCarry(victim))
            return true;
        GenSpawn.Spawn(victim, cell, pawn.Map);
        RestoreDraft(victim);
        return false;
    }

    private void RestoreDraft(Pawn victim)
    {
        if (victim.drafter != null && !victim.Downed && !victim.Dead)
        {
            victim.drafter.Drafted = wasDrafted;
            victim.drafter.FireAtWill = fireAtWill;
        }
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFinishAction(condition =>
        {
            if (pawn.Spawned && Shield is Pawn victim &&
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _))
                RestoreDraft(victim);
        });
        yield return Toils_General.StopDead();
        Toil grab = Toils_Combat.CastVerb(TargetIndex.A, TargetIndex.B, canHitNonTargetPawns: false);
        grab.FailOn(() => pawn.stances.stunner.Stunned || !XueStrike.Enemy(pawn, TargetPawnB) ||
            (Shield == null && (!job.ability.CanCast || !job.verbToUse.CanHitTargetFrom(pawn.Position, TargetA))));
        yield return grab;

        Toil rush = ToilMaker.MakeToil("ShieldRush");
        rush.defaultCompleteMode = ToilCompleteMode.Never;
        rush.defaultDuration = 360;
        rush.initAction = () => rotateToFace = TargetIndex.B;
        rush.tickAction = Pursue;
        yield return rush;
    }

    private void Pursue()
    {
        Pawn victim = Shield;
        Pawn target = TargetPawnB;
        if (victim == null || ticksLeftThisToil <= 0 || pawn.Downed || pawn.stances.stunner.Stunned ||
            !XueStrike.Enemy(pawn, target))
        {
            EndJobWith(JobCondition.Incompletable);
            return;
        }
        if (!XueShieldTarget.ClearThrow(pawn, target))
        {
            if (!pawn.pather.Moving)
                pawn.pather.StartPath(target, PathEndMode.Touch);
            return;
        }

        pawn.pather.StopDead();
        if (!pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Direct, out Thing dropped) || dropped != victim)
        {
            EndJobWith(JobCondition.Incompletable);
            return;
        }
        RestoreDraft(victim);
        IntVec3 direction = XueShieldTarget.Next(victim.Position, victim.Position, target.Position);
        float energy = Mathf.Clamp(XueStrike.Distance(victim.BodySize) * 1.4f, 10f, 16f);
        XueKnockbackFlyer.Start(pawn, victim, direction, 0, energy, true, target.Position);
        EndJobWith(JobCondition.Succeeded);
    }

    public override bool ModifyCarriedThingDrawPos(ref Vector3 drawPos, ref bool flip)
    {
        if (Shield == null || TargetPawnB is not { Spawned: true } target)
            return false;
        Vector3 offset = (target.Position - pawn.Position).ToVector3().normalized * 0.55f;
        drawPos += offset;
        drawPos.y = pawn.DrawPos.y + PawnRenderUtility.AltitudeForLayer(offset.z > 0f ? -10f : 90f);
        return true;
    }
}

// Intercept before pawn shields, armour or anatomy resolve the hit. A carried pawn is
// unspawned, so damage to the captive cannot enter this redirect again.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
internal static class XueShieldDamage
{
    static XueShieldDamage()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(XueShieldDamage)).Patch();
    }

    private static bool Prefix(Thing __instance, DamageInfo dinfo, ref DamageWorker.DamageResult __result)
    {
        if (__instance is not Pawn { Spawned: true } pawn || pawn.jobs?.curDriver is not JobDriver_XueShieldRush rush ||
            rush.Shield is not Pawn victim)
            return true;

        dinfo.SetHitPart(null);
        __result = victim.TakeDamage(dinfo);
        return false;
    }
}
