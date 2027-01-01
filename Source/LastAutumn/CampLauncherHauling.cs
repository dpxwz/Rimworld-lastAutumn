using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class WorkGiver_LoadCampLauncher : WorkGiver_Scanner
{
    private static readonly Dictionary<ThingDef, int> TmpInFlight = new();
    private static readonly Dictionary<ThingDef, int> TmpNeeded = new();

    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(LastAutumnDefs.LastAutumn_CampLauncher);

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

    public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
        pawn.Map.listerThings.ThingsOfDef(LastAutumnDefs.LastAutumn_CampLauncher).Count == 0;

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        t is Building_CampLauncher station && FindThingToLoad(pawn, station, forced).Thing != null;

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_CampLauncher station)
            return null;

        ThingCount chosen = FindThingToLoad(pawn, station, forced);
        if (chosen.Thing == null || chosen.Count <= 0)
            return null;

        var job = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_LoadCampLauncher, station, chosen.Thing);
        job.count = chosen.Count;
        return job;
    }

    private static ThingCount FindThingToLoad(Pawn pawn, Building_CampLauncher station, bool forced)
    {
        if (!station.Spawned || station.Faction != pawn.Faction || station.IsForbidden(pawn) || station.IsBurning())
            return default;

        List<ThingDefCountClass> order = station.Requested;
        if (order == null || order.Count == 0)
            return default;

        if (!pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            return default;

        if (!pawn.CanReach(station, PathEndMode.Touch, forced ? Danger.Deadly : pawn.NormalMaxDanger()))
            return default;

        TmpInFlight.Clear();
        TmpNeeded.Clear();
        float inFlightMass = 0f;

        IReadOnlyList<Pawn> allPawns = station.Map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < allPawns.Count; i++)
        {
            Pawn other = allPawns[i];
            if (other == pawn || other.CurJobDef != LastAutumnDefs.LastAutumn_LoadCampLauncher)
                continue;

            Job otherJob = other.CurJob;
            if (otherJob?.targetA.Thing != station)
                continue;

            Thing targetItem = otherJob.targetB.Thing;
            Thing carried = other.carryTracker?.CarriedThing;
            ThingDef def;
            int count;
            float unitMass;

            if (carried != null && (targetItem == null || carried.def == targetItem.def))
            {
                def = carried.def;
                count = carried.stackCount;
                unitMass = carried.GetStatValue(StatDefOf.Mass);
            }
            else if (targetItem != null)
            {
                int planned = other.jobs?.curDriver is JobDriver_LoadCampLauncher driver && driver.PlannedCount > 0
                    ? driver.PlannedCount
                    : otherJob.count;
                def = targetItem.def;
                count = Math.Max(0, planned);
                unitMass = targetItem.GetStatValue(StatDefOf.Mass);
            }
            else
            {
                continue;
            }

            if (count <= 0)
                continue;

            TmpInFlight[def] = TmpInFlight.TryGetValue(def, out int existing) ? existing + count : count;
            inFlightMass += count * unitMass;
        }

        bool loadingPod = station.Pod != null;
        float remainingMass = loadingPod
            ? Building_CampLauncher.Capacity - station.LoadedMass - inFlightMass
            : float.PositiveInfinity;
        if (loadingPod && remainingMass <= 0.0001f)
        {
            TmpInFlight.Clear();
            return default;
        }

        for (int i = 0; i < order.Count; i++)
        {
            ThingDefCountClass line = order[i];
            int inFlight = TmpInFlight.TryGetValue(line.thingDef, out int queued) ? queued : 0;
            int remaining = station.Remaining(line) - inFlight;
            if (remaining <= 0)
                continue;

            int carrySpace = forced
                ? pawn.carryTracker.MaxStackSpaceEver(line.thingDef)
                : pawn.carryTracker.AvailableStackSpace(line.thingDef);
            if (carrySpace <= 0)
                continue;

            TmpNeeded[line.thingDef] = remaining;
        }

        TmpInFlight.Clear();
        if (TmpNeeded.Count == 0)
            return default;

        Thing stack = GenClosest.ClosestThingReachable(
            pawn.Position,
            pawn.Map,
            ThingRequest.ForGroup(ThingRequestGroup.HaulableEver),
            PathEndMode.ClosestTouch,
            TraverseParms.For(pawn),
            9999f,
            item => TmpNeeded.TryGetValue(item.def, out int rem) &&
                !item.PositionHeld.Fogged(pawn.Map) &&
                !item.IsForbidden(pawn) &&
                !item.IsBurning() &&
                item.GetRotStage() == RotStage.Fresh &&
                pawn.CanReserve(item, 1, -1, null, forced) &&
                NeededForItem(loadingPod, rem, remainingMass, item) > 0,
            lookInHaulSources: true);

        ThingCount result = default;
        if (stack != null && TmpNeeded.TryGetValue(stack.def, out int neededRemaining))
        {
            int needed = NeededForItem(loadingPod, neededRemaining, remainingMass, stack);
            int carrySpace = forced
                ? pawn.carryTracker.MaxStackSpaceEver(stack.def)
                : pawn.carryTracker.AvailableStackSpace(stack.def);
            int count = Math.Min(Math.Min(stack.stackCount, needed), carrySpace);
            if (count > 0)
                result = new ThingCount(stack, count);
        }

        TmpNeeded.Clear();
        return result;
    }

    private static int NeededForItem(bool loadingPod, int remaining, float remainingMass, Thing item)
    {
        if (remaining <= 0 || !loadingPod)
            return Math.Max(0, remaining);

        float unit = item.GetStatValue(StatDefOf.Mass);
        if (unit <= 0f)
            return remaining;

        int fits = Mathf.FloorToInt((remainingMass + 0.0001f) / unit);
        return Mathf.Clamp(fits, 0, remaining);
    }
}

public sealed class JobDriver_LoadCampLauncher : JobDriver
{
    private int podId;
    private int initialCount;
    private Building_CampLauncher Station => (Building_CampLauncher)job.targetA.Thing;

    internal int PlannedCount => initialCount;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref podId, "podId");
        Scribe_Values.Look(ref initialCount, "initialCount");
    }

    public override void Notify_Starting()
    {
        base.Notify_Starting();
        if (job.playerForced && pawn.carryTracker.CarriedThing != null &&
            pawn.carryTracker.CarriedThing != job.targetB.Thing)
        {
            pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
        }
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        podId = Station.Pod?.parent.thingIDNumber ?? 0;
        initialCount = job.count;
        // Match vanilla LoadTransporters: do not exclusively reserve the launcher building
        // so multiple haulers can load concurrently and refueling does not block loading.
        return pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOnBurningImmobile(TargetIndex.A);
        this.FailOnDestroyedNullOrForbidden(TargetIndex.B);
        // A launch during hauling must not turn cargo into materials for the next pod.
        this.FailOn(() => Station.Faction != pawn.Faction || (Station.Pod?.parent.thingIDNumber ?? 0) != podId ||
            Station.Requested == null);
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch, canGotoSpawnedParent: true)
            .FailOnSelfAndParentsDespawnedOrNull(TargetIndex.B)
            .FailOnSomeonePhysicallyInteracting(TargetIndex.B);
        yield return Toils_Haul.StartCarryThing(TargetIndex.B, putRemainderInQueue: false, subtractNumTakenFromJobCount: true);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (pawn.carryTracker.CarriedThing is not Thing stack || !Station.Deliver(stack))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            if (pawn.carryTracker.CarriedThing != null)
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
        });
    }
}
