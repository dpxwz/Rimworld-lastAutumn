using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class Verb_XueSmokeBomb : Verb_CastAbility
{
    protected override bool TryCastShot()
    {
        Pawn pawn = CasterPawn;
        if (currentTarget.Pawn != pawn || pawn.Downed || pawn.stances.stunner.Stunned ||
            !ability.CanCast || !base.TryCastShot())
            return false;
        GasUtility.AddGas(pawn.Position, pawn.Map, GasType.BlindSmoke, 4.5f);
        FleckMaker.ThrowSmoke(pawn.DrawPos, pawn.Map, 2f);
        return true;
    }

    internal static void TakeCover(Pawn pawn)
    {
        Ability smoke = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueSmokeBomb, true);
        if (smoke == null || pawn.Map.attackTargetsCache == null || !smoke.CanCast || pawn.IsPsychologicallyInvisible() ||
            pawn.Position.AnyGas(pawn.Map, GasType.BlindSmoke))
            return;

        foreach (IAttackTarget target in pawn.Map.attackTargetsCache.GetPotentialTargetsFor(pawn))
        {
            Verb weapon = target.Thing switch
            {
                Pawn enemy when XueStrike.Enemy(pawn, enemy) && Hediff_EnhancedPhysique.Ranged(enemy)
                    && !enemy.stances.stunner.Stunned && enemy.Awake() => enemy.equipment.PrimaryEq?.PrimaryVerb,
                Building_Turret turret when turret.HostileTo(pawn) && !turret.ThreatDisabled(pawn) => turret.AttackVerb,
                _ => null
            };
            if (weapon != null && weapon.Available() && weapon.CanHitTarget(pawn))
            {
                smoke.verb.TryStartCastOn(pawn);
                return;
            }
        }
    }
}
