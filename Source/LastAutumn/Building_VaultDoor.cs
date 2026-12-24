using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

public sealed class Building_VaultDoor : Building_Door
{
    internal const float ForceBreachWorkTotal = 1800f;

    private static readonly AccessTools.FieldRef<Building_Door, bool> HoldOpenField =
        AccessTools.FieldRefAccess<Building_Door, bool>("holdOpenInt");

    private bool isLocked = true;
    private bool forceBreachEnabled;
    private float breachWorkDone;
    private IntVec3 innerRoomCell = IntVec3.Invalid;

    public bool IsLocked => isLocked;
    public bool ForceBreachEnabled => forceBreachEnabled;
    public float BreachProgress => ForceBreachWorkTotal <= 0f ? 1f : Mathf.Clamp01(breachWorkDone / ForceBreachWorkTotal);

    internal void SetInnerRoomCell(IntVec3 cell) => innerRoomCell = cell;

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

    internal void UnlockByAuth()
    {
        if (!isLocked)
            return;

        isLocked = false;
        forceBreachEnabled = false;
        OpenAndHoldForever();

        if (Spawned && Map != null)
        {
            UnfogInteriorOn(Map, Position);
            SoundDefOf.Door_OpenPowered.PlayOneShot(new TargetInfo(Position, Map));
            Messages.Message("LastAutumn_VaultDoorUnlockedMsg".Translate(), this, MessageTypeDefOf.PositiveEvent);
        }
    }

    internal void EnableForceBreach()
    {
        if (!isLocked)
            return;
        forceBreachEnabled = true;
    }

    internal bool DoBreachWork(Pawn worker, int ticks)
    {
        if (!isLocked)
            return true;

        float speed = worker != null ? Mathf.Max(0.4f, worker.GetStatValue(StatDefOf.GeneralLaborSpeed)) : 1f;
        breachWorkDone = Mathf.Min(ForceBreachWorkTotal, breachWorkDone + Math.Max(1, ticks) * speed);
        if (breachWorkDone < ForceBreachWorkTotal)
            return false;

        breachWorkDone = ForceBreachWorkTotal;
        isLocked = false;
        forceBreachEnabled = false;
        OpenAndHoldForever();

        if (Spawned && Map != null)
        {
            UnfogInteriorOn(Map, Position);
            SoundDefOf.Building_Complete.PlayOneShot(new TargetInfo(Position, Map));
            Messages.Message("LastAutumn_VaultDoorBreachedMsg".Translate(), this, MessageTypeDefOf.PositiveEvent);
        }
        return true;
    }

    private void OpenAndHoldForever()
    {
        HoldOpenField(this) = true;
        DoorOpen(int.MaxValue);
    }

    private void UnfogInteriorOn(Map map, IntVec3 doorPos)
    {
        if (map == null)
            return;

        IntVec3 target = innerRoomCell.IsValid ? innerRoomCell : doorPos + IntVec3.North;
        if (target.InBounds(map) && target.Fogged(map))
            FloodFillerFog.FloodUnfog(target, map);

        for (int i = 0; i < 4; i++)
        {
            IntVec3 adj = doorPos + GenAdj.CardinalDirections[i];
            if (adj.InBounds(map) && adj.Fogged(map))
                FloodFillerFog.FloodUnfog(adj, map);
        }
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        Map prevMap = Map;
        IntVec3 prevPos = Position;
        base.Destroy(mode);

        if (mode != DestroyMode.Vanish && prevMap != null)
            UnfogInteriorOn(prevMap, prevPos);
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
                sb.Append("LastAutumn_VaultDoorInspectLocked".Translate());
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
        Scribe_Values.Look(ref innerRoomCell, "innerRoomCell", IntVec3.Invalid);
    }
}

public sealed class FloatMenuOptionProvider_ForceBreachVaultDoor : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_VaultDoor { IsLocked: true, ForceBreachEnabled: true } door ||
            !door.Spawned || pawn == null || !pawn.IsColonistPlayerControlled)
        {
            return null;
        }

        string label = "LastAutumn_VaultDoorOptForceBreach".Translate();
        if (!pawn.CanReach(door, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
            {
                JobDef jobDef = LastAutumnDefs.LastAutumn_ForceBreachVaultDoor
                    ?? DefDatabase<JobDef>.GetNamedSilentFail("LastAutumn_ForceBreachVaultDoor");
                if (jobDef != null)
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
