using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(WorkGiver_ConstructFinishFrames), nameof(WorkGiver_ConstructFinishFrames.JobOnThing))]
internal static class EnergyTowerConstruction
{
    static EnergyTowerConstruction()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(EnergyTowerConstruction)).Patch();
    }

    private static void Postfix(Pawn pawn, bool forced, ref Job __result)
    {
        if (__result == null || __result.def != JobDefOf.FinishFrame || __result.targetA.Thing is not Frame frame ||
            (frame.def.entityDefToBuild as ThingDef)?.thingClass != typeof(Building_EnergyTowerUpgrade))
            return;

        IntVec3 cell = FindWorkCell(pawn, frame, forced);
        if (!cell.IsValid)
        {
            JobMaker.ReturnToPool(__result);
            __result = null;
            return;
        }

        __result.def = LastAutumnDefs.LastAutumn_UpgradeEnergyTower;
        __result.targetB = cell;
    }

    internal static IntVec3 FindWorkCell(Pawn pawn, Frame frame, bool forced)
    {
        IntVec3 closest = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        Map map = frame.Map;
        Danger danger = forced ? Danger.Deadly : pawn.NormalMaxDanger();
        foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(frame))
        {
            int distance = pawn.Position.DistanceToSquared(cell);
            if (distance >= bestDistance || !cell.InBounds(map) || !cell.Standable(map) ||
                cell.IsForbidden(pawn) || cell.GetDangerFor(pawn, map) > danger ||
                PawnUtility.KnownDangerAt(cell, map, pawn) || cell.VacuumConcernTo(pawn) ||
                (cell.GetFirstPawn(map) is Pawn occupant && occupant != pawn) ||
                !ReachabilityImmediate.CanReachImmediate(cell, frame, map, PathEndMode.Touch, pawn) ||
                !pawn.CanReserveAndReach(cell, PathEndMode.OnCell, danger))
                continue;

            closest = cell;
            bestDistance = distance;
            if (distance == 0)
                break;
        }
        return closest;
    }
}

public sealed class JobDriver_UpgradeEnergyTower : JobDriver_ConstructFinishFrame
{
    private const int WorkShiftTicks = 600;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (job.targetA.Thing is not Frame { Spawned: true } frame || frame.Map != pawn.Map)
            return false;
        if (pawn.Map.reservationManager.ReservedBy(job.targetB, pawn, job))
            return true;

        // Recheck when orders start or leave the queue. Even a forced order needs a free cell.
        IntVec3 cell = EnergyTowerConstruction.FindWorkCell(pawn, frame, job.playerForced);
        if (!cell.IsValid || !pawn.Reserve(cell, job, errorOnFailed: errorOnFailed))
            return false;

        job.targetB = cell;
        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        if (job.targetA.Thing is not Frame frame)
            yield break;

        CellRect footprint = frame.OccupiedRect();
        AddFinishAction(_ =>
        {
            PriorityWork priority = pawn.mindState.priorityWork;
            if (job.playerForced && priority.IsPrioritized && footprint.Contains(priority.Cell) &&
                (priority.WorkGiver == job.workGiverDef || (priority.WorkGiver.equivalenceGroup != null &&
                    priority.WorkGiver.equivalenceGroup == job.workGiverDef?.equivalenceGroup)))
                priority.Clear();
        });

        foreach (Toil toil in base.MakeNewToils())
        {
            if (toil.defaultCompleteMode == ToilCompleteMode.PatherArrival)
            {
                // Vanilla GotoBuild can stop at the first adjacent cell instead of our reserved one.
                toil.initAction = () => pawn.pather.StartPath(job.targetB, PathEndMode.OnCell);
                toil.tickIntervalAction = null;
            }
            else if (toil.defaultCompleteMode == ToilCompleteMode.Delay)
            {
                // Keep the vanilla work, XP, failure roll and completion on the shared frame.
                toil.defaultDuration = WorkShiftTicks;
                toil.FailOn(() => pawn.Position != job.targetB.Cell);
                toil.AddPreTickIntervalAction(_ =>
                {
                    if (!frame.Spawned)
                        EndJobWith(JobCondition.Incompletable);
                });
            }
            yield return toil;
        }
    }
}
