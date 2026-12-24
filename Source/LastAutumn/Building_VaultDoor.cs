using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class Building_VaultDoor : Building_Door
{
    internal const float ForceBreachWorkTotal = 1800f;

    private bool isLocked = true;
    private bool forceBreachEnabled;
    private float breachWorkDone;

    public bool IsLocked => isLocked;
    public bool ForceBreachEnabled => forceBreachEnabled;
    public float BreachProgress => ForceBreachWorkTotal <= 0f ? 1f : Mathf.Clamp01(breachWorkDone / ForceBreachWorkTotal);

    protected override void DoorOpen(int ticksToClose = 110)
    {
        if (!isLocked)
            base.DoorOpen(ticksToClose);
    }

    public override bool PawnCanOpen(Pawn p)
    {
        if (isLocked)
            return false;
        return base.PawnCanOpen(p);
    }

    public override bool BlocksPawn(Pawn p)
    {
        if (isLocked)
            return true;
        return base.BlocksPawn(p);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        if (isLocked)
            yield break;

        foreach (Gizmo g in base.GetGizmos())
            yield return g;
    }

    internal void UnlockByAuth() => Unlock("LastAutumn_VaultDoorUnlockedMsg");

    private void Unlock(string messageKey)
    {
        if (!isLocked)
            return;

        isLocked = false;
        forceBreachEnabled = false;
        holdOpenInt = true;
        if (!Spawned)
            return;

        DoorOpen();

        // Only reveal the entry room. Interior doors keep the next rooms fogged.
        IntVec3 entry = Position + IntVec3.North;
        if (entry.InBounds(Map) && entry.Fogged(Map))
            FloodFillerFog.FloodUnfog(entry, Map);
        Messages.Message(messageKey.Translate(), this, MessageTypeDefOf.PositiveEvent);
    }

    internal bool DoBreachWork(Pawn worker, int ticks)
    {
        if (!isLocked)
            return true;

        float speed = worker != null ? Mathf.Max(0.4f, worker.GetStatValue(StatDefOf.GeneralLaborSpeed)) : 1f;
        breachWorkDone = Mathf.Min(ForceBreachWorkTotal, breachWorkDone + Math.Max(1, ticks) * speed);
        if (breachWorkDone < ForceBreachWorkTotal)
            return false;

        Unlock("LastAutumn_VaultDoorBreachedMsg");
        return true;
    }

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseStr = base.GetInspectString();
        if (!baseStr.NullOrEmpty())
            sb.AppendLine(baseStr);

        if (isLocked)
        {
            if (forceBreachEnabled)
            {
                sb.Append("LastAutumn_VaultDoorInspectBreachReady".Translate());
                if (breachWorkDone > 0f)
                {
                    sb.AppendLine();
                    sb.Append("LastAutumn_VaultDoorInspectBreachProgress".Translate(BreachProgress.ToStringPercent()));
                }
            }
            else
            {
                sb.Append("LastAutumn_VaultDoorInspectLocked".Translate(RemainingAttempts, MaxAuthAttempts));
            }
        }
        else
        {
            sb.Append("LastAutumn_VaultDoorInspectUnlocked".Translate());
        }

        return sb.ToString().TrimEndNewlines();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref isLocked, "isLocked", true);
        Scribe_Values.Look(ref forceBreachEnabled, "forceBreachEnabled", false);
        Scribe_Values.Look(ref breachWorkDone, "breachWorkDone", 0f);
        Scribe_Collections.Look(ref targetStates, "targetStates", LookMode.Value);
        Scribe_Collections.Look(ref trialStates, "trialStates", LookMode.Value);
        Scribe_Values.Look(ref attemptsUsed, "attemptsUsed");
        Scribe_Values.Look(ref diagnosedMask, "diagnosedMask");
    }
}

public sealed class FloatMenuOptionProvider_VaultDoor : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_VaultDoor { IsLocked: true } door ||
            !door.Spawned || pawn == null || !pawn.IsColonistPlayerControlled)
        {
            return null;
        }

        JobDef jobDef = door.ForceBreachEnabled
            ? LastAutumnDefs.LastAutumn_ForceBreachVaultDoor
            : LastAutumnDefs.LastAutumn_OperateVaultTerminal;
        string label = door.ForceBreachEnabled
            ? "LastAutumn_VaultDoorOptForceBreach".Translate()
            : "LastAutumn_VaultDoorOptAuthenticate".Translate();
        if (!pawn.CanReach(door, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
            {
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(jobDef, door), JobTag.Misc);
            }),
            pawn,
            door);
    }
}

public sealed class JobDriver_ForceBreachVaultDoor : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_VaultDoor { Spawned: true, IsLocked: true, ForceBreachEnabled: true } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        if (job.targetA.Thing is not Building_VaultDoor door)
            yield break;

        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !door.IsLocked || !door.ForceBreachEnabled);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil cut = ToilMaker.MakeToil("ForceBreachVaultDoor");
        cut.defaultCompleteMode = ToilCompleteMode.Never;
        cut.handlingFacing = true;
        cut.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        cut.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        cut.WithProgressBar(TargetIndex.A, () => door.BreachProgress);
        cut.tickIntervalAction = delta =>
        {
            pawn.rotationTracker.FaceTarget(door);
            pawn.skills?.Learn(SkillDefOf.Crafting, 0.08f * delta);
            if (door.DoBreachWork(pawn, delta))
                ReadyForNextToil();
        };
        yield return cut;
    }
}
