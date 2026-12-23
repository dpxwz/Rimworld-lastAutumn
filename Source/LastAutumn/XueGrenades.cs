using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

public sealed class Verb_XueGrenade : Verb_CastAbility
{
    private float Radius => ability.CompOfType<CompAbilityEffect_LaunchProjectile>().Props.projectileDef.projectile.explosionRadius;
    private bool EMP => ability.def == LastAutumnDefs.LastAutumn_XueEMPGrenade;
    private bool Flash => ability.def == LastAutumnDefs.LastAutumn_XueFlashbang;

    public override void DrawHighlight(LocalTargetInfo target)
    {
        base.DrawHighlight(target);
        // An area-of-effect AbilityDef would apply the launch comp once per victim.
        if (target.IsValid && CanHitTarget(target))
            GenDraw.DrawRadiusRing(target.Cell, Radius, RadiusHighlightColor);
    }

    protected override bool TryCastShot()
    {
        if (!ability.CanCast || !currentTarget.IsValid || !CanHitTargetFrom(caster.Position, currentTarget))
            return false;
        // The target and nearby friendlies can move during the windup.
        if (!CasterPawn.IsPlayerControlled && CasterPawn.CurJob?.playerForced != true)
        {
            if (Flash && !currentTarget.HasThing && currentTarget.Cell == caster.Position)
            {
                if (Value(currentTarget.Cell) < 2)
                    return false;
            }
            else if (!Candidate(currentTarget.Thing) || Value(currentTarget.Cell) <= 0)
                return false;
        }
        return base.TryCastShot();
    }

    internal static Job DefensiveFlash(Pawn pawn)
    {
        Ability flash = pawn.abilities.GetAbility(LastAutumnDefs.LastAutumn_XueFlashbang, true);
        // Target the cell, not the caster. Value excludes the immune thrower and vetoes friendly fire.
        if (flash != null && flash.CanCast && flash.verb is Verb_XueGrenade verb &&
            verb.CanHitTargetFrom(pawn.Position, pawn.Position) && verb.Value(pawn.Position) >= 2)
            return flash.GetJob(pawn.Position, LocalTargetInfo.Invalid);
        return null;
    }

    private static bool EMPVulnerable(Pawn target)
    {
        if (target.RaceProps.IsMechanoid && target.stances?.stunner.Stunned != true)
            return true;
        if (target.TryGetComp<CompShield>()?.ShieldState == ShieldState.Active)
            return true;
        if (target.apparel != null)
            foreach (Apparel item in target.apparel.WornApparel)
                if (item.TryGetComp<CompShield>()?.ShieldState == ShieldState.Active)
                    return true;
        return false;
    }

    private bool Candidate(Thing thing) => thing switch
    {
        Pawn p => XueStrike.Enemy(CasterPawn, p) && (!EMP || EMPVulnerable(p)) &&
            (!Flash || (Projectile_XueFlashbang.Susceptible(p, caster) && p.stances?.stunner.Stunned != true)),
        Building_Turret t => !Flash && t.Spawned && t.Map == caster.Map && caster.HostileTo(t) && !t.ThreatDisabled(CasterPawn),
        _ => false
    };

    private int Value(IntVec3 center)
    {
        float radius = Radius;
        if (!Flash && caster.Position.InHorDistOf(center, radius + 1f))
            return 0;

        int count = 0;
        foreach (Thing thing in GenRadial.RadialDistinctThingsAround(center, caster.Map, radius, true))
        {
            if (thing is not Pawn && thing is not Building_Turret)
                continue;
            if (Flash && (thing is not Pawn p || !Projectile_XueFlashbang.Susceptible(p, caster) ||
                !GenSight.LineOfSight(center, p.Position, caster.Map, skipFirstCell: true)))
                continue;
            if (thing.Faction != null && !caster.HostileTo(thing))
                return 0;
            if (Candidate(thing) && (Flash || GenSight.LineOfSight(center, thing.Position, caster.Map, skipFirstCell: true)))
                count++;
        }
        return count;
    }

    internal static Job Choose(Pawn pawn, out bool priority)
    {
        priority = false;
        var emp = Ready(LastAutumnDefs.LastAutumn_XueEMPGrenade);
        var frag = Ready(LastAutumnDefs.LastAutumn_XueFragGrenade);
        var flash = Ready(LastAutumnDefs.LastAutumn_XueFlashbang);
        if ((emp == null && frag == null && flash == null) || pawn.Map.attackTargetsCache == null)
            return null;

        Verb_XueGrenade best = null;
        Thing target = null;
        int bestScore = 0;
        foreach (IAttackTarget enemy in pawn.Map.attackTargetsCache.GetPotentialTargetsFor(pawn))
        {
            Thing thing = enemy.Thing;
            Evaluate(emp, thing);
            Evaluate(frag, thing);
            Evaluate(flash, thing);
        }
        priority = bestScore >= 20;
        return best?.ability.GetJob(target, LocalTargetInfo.Invalid);

        Verb_XueGrenade Ready(AbilityDef def)
        {
            Ability power = pawn.abilities.GetAbility(def, true);
            return power != null && power.CanCast ? power.verb as Verb_XueGrenade : null;
        }

        void Evaluate(Verb_XueGrenade verb, Thing thing)
        {
            if (verb == null || !pawn.Position.InHorDistOf(thing.Position, verb.EffectiveRange) ||
                !verb.Candidate(thing) || !verb.CanHitTargetFrom(pawn.Position, thing))
                return;
            int count = verb.Value(thing.Position);
            if (count == 0)
                return;
            bool gunner = Hediff_EnhancedPhysique.Ranged(thing as Pawn);
            // Use a flash to interrupt shooters or stun a dispersed group before closing.
            if (verb.Flash && count == 1 && !gunner)
                return;
            if (!verb.EMP && !verb.Flash && count == 1 && pawn.Position.InHorDistOf(thing.Position, 6f))
                return;
            int score = count * 10 + (verb.EMP ? 15 : verb.Flash && gunner ? 10 : 0)
                + (gunner ? 2 : 0) + (thing == pawn.mindState.enemyTarget ? 1 : 0);
            if (score > bestScore)
            {
                best = verb;
                target = thing;
                bestScore = score;
            }
        }
    }
}

public sealed class Projectile_XueFlashbang : Projectile_Explosive
{
    internal static bool Susceptible(Pawn pawn, Thing thrower) =>
        pawn != thrower && !pawn.Dead && !pawn.RaceProps.IsMechanoid && !pawn.RaceProps.IsDrone &&
        (!ModsConfig.AnomalyActive || pawn.RaceProps.FleshType != FleshTypeDefOf.EntityMechanical);

    protected override void Explode()
    {
        Map map = Map;
        IntVec3 center = Position;
        float radius = def.projectile.explosionRadius;
        Thing thrower = Launcher;
        Destroy();
        FleckMaker.Static(center, map, FleckDefOf.ExplosionFlash, radius * 2f);
        DamageDefOf.Stun.soundExplosion.PlayOneShot(new TargetInfo(center, map));
        Flash(map, center, radius, thrower);
    }

    internal static void Flash(Map map, IntVec3 center, float radius, Thing thrower)
    {
        foreach (Thing thing in GenRadial.RadialDistinctThingsAround(center, map, radius, true))
        {
            if (thing is Pawn p && Susceptible(p, thrower) &&
                GenSight.LineOfSight(center, p.Position, map, skipFirstCell: true))
                p.stances.stunner.StunFor(180, thrower, addBattleLog: false);
        }
    }
}
