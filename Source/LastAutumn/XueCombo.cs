using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Verb_XueCombo : Verb_XueStrike
{
    // Vanilla saves the burst count, target and interval, and stops the burst on stun.
    protected override int ShotsPerBurst => BurstShotCount;

    protected override bool TryCastShot()
    {
        Pawn pawn = CasterPawn;
        Pawn victim = currentTarget.Pawn;
        int index = ShotsPerBurst - burstShotsLeft;
        if (pawn.Downed || pawn.Dead || pawn.stances.stunner.Stunned || pawn.WorkTagIsDisabled(WorkTags.Violent))
            return false;
        if (index == 0)
        {
            if (!ability.CanCast || !CanHitTargetFrom(pawn.Position, victim))
                return false;
        }
        else if (pawn.CurJob?.ability != ability)
        {
            // A cancelled burst must not replace the next job's stance with its own recovery.
            nonInterruptingSelfCast = true;
            return false;
        }
        else if (!StillInReach(pawn, victim))
            return false;

        // Release only our own inter-strike stance or the last recovery tick of the previous swing.
        if (pawn.stances.curStance is Stance_Cooldown recovery && (recovery.verb == this || recovery.ticksLeft == 1))
            pawn.stances.CancelBusyStanceHard();
        if (pawn.stances.FullBodyBusy || pawn.meleeVerbs.TryGetMeleeVerb(victim) is not Verb_MeleeAttack attack ||
            !attack.CanHitTarget(victim))
            return false;
        if (index == 0)
        {
            if (!ability.Activate(currentTarget, currentDestination))
                return false;
            victim.stances.stunner.StunFor((ShotsPerBurst - 1) * TicksBetweenBurstShots + 1, pawn,
                addBattleLog: false, showMote: false);
        }

        // The outer burst owns recovery. Each inner swing still rolls hit, dodge, armour and weapon damage.
        Mote_XueSlash.Play(victim, victim.Position - pawn.Position, index, burstShotsLeft == 1);
        if (!attack.TryStartCastOn(victim, nonInterruptingSelfCast: true))
            return false;
        if (burstShotsLeft == 1 && pawn.Spawned && !pawn.Downed && StillInReach(pawn, victim))
            Throw(pawn, victim, victim.Position - pawn.Position, 0);
        return true;
    }

    // A downed but living victim can still be thrown. Never redirect remaining hits to a bystander.
    private static bool StillInReach(Pawn pawn, Pawn victim) =>
        victim is { Spawned: true, Dead: false } && victim.Map == pawn.Map &&
        pawn.Position.AdjacentTo8Way(victim.Position) &&
        !XueStrike.CornerBlocked(pawn.Position, victim.Position - pawn.Position, pawn.Map);
}

public sealed class Mote_XueSlash : Mote
{
    private Vector3 axis, bend;
    private bool finisher;

    internal static void Play(Pawn victim, IntVec3 direction, int index, bool last)
    {
        if (MoteMaker.MakeStaticMote(victim.DrawPos, victim.Map, LastAutumnDefs.LastAutumn_XueSlash)
            is not Mote_XueSlash slash)
            return;
        // Two alternating crosscuts, two wider sweeps and a straight thrust along the throw.
        float angle = index switch { 0 => 48f, 1 => -48f, 2 => 108f, 3 => -108f, _ => 0f };
        Vector3 forward = direction.ToVector3().normalized;
        slash.axis = Quaternion.AngleAxis(angle, Vector3.up) * forward * (last ? 1.08f : 0.78f);
        slash.bend = last ? Vector3.zero : forward * 0.27f;
        slash.finisher = last;
    }

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        if (paused || Find.UIRoot.HideMotes)
            return;
        Vector3 center = exactPosition;
        center.y = def.altitudeLayer.AltitudeFor();
        float head = Mathf.Clamp01(0.4f + AgeSecs * 15f);
        float tail = 1f - Alpha;
        Vector3 previous = Point(tail);
        for (int i = 1; i <= 10; i++)
        {
            Vector3 next = Point(Mathf.Lerp(tail, head, i / 10f));
            float width = Mathf.Sin((i - 0.5f) * Mathf.PI / 10f) * Alpha * (finisher ? 0.18f : 0.11f);
            GenDraw.DrawLineBetween(previous, next, finisher ? SimpleColor.Orange : SimpleColor.Cyan, width);
            GenDraw.DrawLineBetween(previous + Altitudes.AltIncVect, next + Altitudes.AltIncVect,
                SimpleColor.White, width * 0.45f);
            previous = next;
        }

        Vector3 Point(float t) => center + axis * (2f * t - 1f) + bend * (4f * t * (1f - t) - 0.5f);
    }
}
