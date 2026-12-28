using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class Hediff_EnhancedPhysique
{
    private int counterReadyTick;
    private int weakPointReadyTick;
    private Pawn counterTarget;

    public override string LabelInBrackets
    {
        get
        {
            int now = GenTicks.TicksGame;
            string text = counterReadyTick > now
                ? "LastAutumn_XueCounter".Translate() + " " + (counterReadyTick - now).ToStringSecondsFromTicks()
                : base.LabelInBrackets;
            if (weakPointReadyTick <= now)
                return text;
            return (text.NullOrEmpty() ? "" : text + ", ") + "LastAutumn_XueWeakPoint".Translate() + " " +
                (weakPointReadyTick - now).ToStringSecondsFromTicks();
        }
    }

    internal void TryWeakPoint(Pawn victim)
    {
        if (GenTicks.TicksGame < weakPointReadyTick || !pawn.IsPsychologicallyInvisible() ||
            !victim.health.hediffSet.TryGetBodyPartRecord(BodyPartDefOf.Neck, out BodyPartRecord neck))
            return;
        weakPointReadyTick = GenTicks.TicksGame + 30 * GenTicks.TicksPerRealSecond;
        MoteMaker.ThrowText(victim.DrawPos, victim.Map, "LastAutumn_XueWeakPoint".Translate(), 1.2f);
        victim.TakeDamage(new DamageInfo(DamageDefOf.Cut, 20f, instigator: pawn, hitPart: neck,
            weapon: pawn.equipment?.Primary?.def));
    }

    internal bool TryBlock(Pawn attacker)
    {
        if (GenTicks.TicksGame < counterReadyTick || pawn.Dead || pawn.Downed ||
            pawn.stances.stunner.Stunned || !pawn.Awake() || !Rand.Chance(1f / 3f))
            return false;

        counterReadyTick = GenTicks.TicksGame + 600;
        counterTarget = attacker;
        return true;
    }

    // Launching a flyer despawns the attacker. Wait until the melee verb has finished
    // updating its stance and job before moving it off the map.
    private void ResolveCounter()
    {
        Pawn attacker = counterTarget;
        if (attacker == null)
            return;
        counterTarget = null;
        if (!pawn.Spawned || pawn.Dead || pawn.Downed || !attacker.Spawned || attacker.Map != pawn.Map ||
            attacker.Dead || attacker.Downed || !attacker.Position.AdjacentTo8WayOrInside(pawn.Position))
            return;

        IntVec3 direction = attacker.Position - pawn.Position;
        if (direction == IntVec3.Zero)
            direction = attacker.Rotation.Opposite.FacingCell;
        pawn.Drawer.Notify_MeleeAttackOn(attacker);
        TryWeakPoint(attacker);
        if (!attacker.Spawned || attacker.Dead)
            return;
        float distance = Mathf.Clamp(XueStrike.Distance(attacker.BodySize) * 0.4f, 1.42f, 5f);
        XueKnockbackFlyer.Start(pawn, attacker, direction, 0, distance, transfer: false);
    }
}

// Roll once per swing, before vanilla branches into hit, miss or dodge. A blocked
// attack consumes its normal recovery time without applying any of its damage packets.
[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Verb_MeleeAttack), "TryCastShot")]
internal static class XueMeleeCounter
{
    static XueMeleeCounter()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(XueMeleeCounter)).Patch();
    }

    // Resolve once per swing, even on a miss or dodge. A melee verb may deal several damage packets.
    private static void Postfix(Verb_MeleeAttack __instance)
    {
        if (__instance.CurrentTarget.Pawn is Pawn victim &&
            __instance.CasterPawn is { Spawned: true } attacker && !attacker.stances.FullBodyBusy)
            WeakPoint(attacker, victim);
    }

    internal static void WeakPoint(Pawn attacker, Pawn victim)
    {
        if (victim != attacker && victim.Spawned && !victim.Dead && victim.Map == attacker.Map &&
            attacker.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_EnhancedPhysique)
                is Hediff_EnhancedPhysique physique)
            physique.TryWeakPoint(victim);
    }

    private static bool Prefix(Verb_MeleeAttack __instance, ref bool __result)
    {
        if (__instance.CurrentTarget.Pawn is not { Spawned: true } defender ||
            defender.health.hediffSet.GetFirstHediffOfDef(LastAutumnDefs.LastAutumn_EnhancedPhysique)
                is not Hediff_EnhancedPhysique physique)
            return true;

        Pawn attacker = __instance.CasterPawn;
        if (attacker == null || attacker == defender || !attacker.Spawned || attacker.Map != defender.Map ||
            attacker.stances.FullBodyBusy || !__instance.CanHitTarget(defender) || !physique.TryBlock(attacker))
            return true;

        attacker.Drawer.Notify_MeleeAttackOn(defender);
        if (__instance.maneuver?.combatLogRulesDeflect != null)
            __instance.CreateCombatLog(m => m.combatLogRulesDeflect, alwaysShow: true);
        MoteMaker.ThrowText(defender.DrawPos, defender.Map, "LastAutumn_XueCounter".Translate(), 1.2f);
        __result = false;
        return false;
    }
}
