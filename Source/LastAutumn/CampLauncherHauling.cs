using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class WorkGiver_LoadCampLauncher : WorkGiver_Scanner
{
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(LastAutumnDefs.LastAutumn_CampLauncher);

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_CampLauncher station || !station.Spawned || station.Faction != pawn.Faction ||
            station.IsForbidden(pawn) || station.IsBurning() || station.Requested is not { } order ||
            !pawn.CanReserve(station, 1, -1, null, forced))
            return null;

        foreach (var line in order)
        {
            if (station.Remaining(line) == 0 || pawn.Map.listerThings.ThingsOfDef(line.thingDef).Count == 0 ||
                pawn.carryTracker.MaxStackSpaceEver(line.thingDef) <= 0) continue;
            Thing stack = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(line.thingDef),
                PathEndMode.ClosestTouch, TraverseParms.For(pawn, forced ? Danger.Deadly : pawn.NormalMaxDanger()),
                validator: item => !item.Position.Fogged(pawn.Map) && !item.IsForbidden(pawn) &&
                    !item.IsBurning() && item.GetRotStage() == RotStage.Fresh &&
                    pawn.CanReserve(item, 1, -1, null, forced) && station.Needed(item) > 0);
            if (stack == null) continue;
            var job = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_LoadCampLauncher, station, stack);
            job.count = Math.Min(stack.stackCount, station.Needed(stack));
            return job;
        }
        return null;
    }
}

public sealed class JobDriver_LoadCampLauncher : JobDriver
{
    private int podId;
    private Building_CampLauncher Station => (Building_CampLauncher)job.targetA.Thing;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref podId, "podId");
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        podId = Station.Pod?.parent.thingIDNumber ?? 0;
        return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) &&
               pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOnBurningImmobile(TargetIndex.A);
        this.FailOnDestroyedNullOrForbidden(TargetIndex.B);
        // A launch during hauling must not turn cargo into materials for the next pod.
        this.FailOn(() => Station.Faction != pawn.Faction || (Station.Pod?.parent.thingIDNumber ?? 0) != podId ||
            Station.Requested == null);
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(TargetIndex.B)
            .FailOnSomeonePhysicallyInteracting(TargetIndex.B);
        yield return Toils_Haul.StartCarryThing(TargetIndex.B);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (pawn.carryTracker.CarriedThing is not Thing stack || !Station.Deliver(stack))
                EndJobWith(JobCondition.Incompletable);
        });
    }
}
