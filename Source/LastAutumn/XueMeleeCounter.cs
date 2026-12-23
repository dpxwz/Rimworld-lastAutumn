using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class Hediff_EnhancedPhysique
{
    private int counterReadyTick;
    private Pawn counterTarget;

    public override string LabelInBrackets => counterReadyTick > 0 && counterReadyTick > GenTicks.TicksGame
        ? "LastAutumn_XueCounter".Translate() + " " + (counterReadyTick - GenTicks.TicksGame).ToStringSecondsFromTicks()
        : base.LabelInBrackets;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref counterReadyTick, "counterReadyTick");
        Scribe_References.Look(ref counterTarget, "counterTarget");
        Scribe_Values.Look(ref dangerOrigin, "dangerOrigin");
        Scribe_Values.Look(ref regroupUntil, "regroupUntil");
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
