using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class ReportFile : ThingWithComps
{
    internal const float WorkRequired = 5000f;
    private float workDone;
    internal QuestPart_Paperwork objective;
    internal float Progress => workDone / WorkRequired;
    internal bool CanProcess => objective?.AcceptsWork == true;

    internal void AddWork(float amount)
    {
        if (!CanProcess)
            return;
        workDone += amount;
        if (workDone >= WorkRequired)
            objective.FileReport(this);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        base.Destroy(mode);
        objective?.Forget(this);
        objective = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref workDone, "workDone");
    }
}

public sealed class WorkGiver_ProcessReport : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(LastAutumnDefs.LastAutumn_ReportFile);

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not ReportFile { CanProcess: true } || pawn.WorkTypeIsDisabled(WorkTypeDefOf.Research) ||
            t.IsForbidden(pawn) || t.IsBurning() || !pawn.CanReserve(t, 1, -1, null, forced))
            return null;

        Thing bench = GenClosest.ClosestThingReachable(t.Position, pawn.Map,
            ThingRequest.ForGroup(ThingRequestGroup.ResearchBench), PathEndMode.InteractionCell, TraverseParms.For(pawn),
            validator: b => b.Faction == pawn.Faction && !b.IsForbidden(pawn) &&
                !b.IsBurning() && pawn.CanReserve(b, 1, -1, null, forced));
        if (bench == null)
            return null;
        Job job = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_ProcessReport, t, bench);
        job.count = 1;
        return job;
    }
}

public sealed class JobDriver_ProcessReport : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) &&
        pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
        this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
        this.FailOn(() => job.targetA.Thing is not ReportFile { CanProcess: true });
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
        yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.InteractionCell);

        Toil work = ToilMaker.MakeToil();
        work.tickIntervalAction = delta =>
        {
            var report = (ReportFile)job.targetA.Thing;
            pawn.rotationTracker.FaceTarget(job.targetB);
            pawn.skills?.Learn(SkillDefOf.Intellectual, 0.1f * delta);
            report.AddWork(pawn.GetStatValue(StatDefOf.ResearchSpeed) * delta);
            if (report.Destroyed)
                ReadyForNextToil();
        };
        work.defaultCompleteMode = job.playerForced ? ToilCompleteMode.Never : ToilCompleteMode.Delay;
        work.defaultDuration = 4000;
        work.activeSkill = () => SkillDefOf.Intellectual;
        work.FailOnCannotTouch(TargetIndex.B, PathEndMode.InteractionCell);
        work.WithProgressBar(TargetIndex.B, () => ((ReportFile)job.targetA.Thing).Progress);
        work.WithEffect(EffecterDefOf.Research, TargetIndex.B);
        yield return work;
    }
}
