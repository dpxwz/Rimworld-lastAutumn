using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class EnergyTowerConstruction
{
    private sealed class WorkRemainder
    {
        public double Amount;
    }

    private static readonly ConditionalWeakTable<Frame, WorkRemainder> workRemainders = new();

    static EnergyTowerConstruction()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(EnergyTowerConstruction)).Patch();
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.FinalizeValue))]
    private static IEnumerable<CodeInstruction> ApplyTowerWorkMaximum(IEnumerable<CodeInstruction> instructions)
    {
        var maxValue = AccessTools.Field(typeof(StatDef), nameof(StatDef.maxValue));
        foreach (CodeInstruction instruction in instructions)
        {
            if (!instruction.LoadsField(maxValue))
            {
                yield return instruction;
                continue;
            }

            instruction.opcode = OpCodes.Ldarg_1;
            instruction.operand = null;
            yield return instruction;
            yield return CodeInstruction.Call(typeof(EnergyTowerConstruction), nameof(WorkStatMaximum));
        }
    }

    private static float WorkStatMaximum(StatDef stat, StatRequest request)
    {
        // The furnace core exceeds the game's default maximum of 9,999,999 internal units.
        if (stat == StatDefOf.WorkToBuild && request.Def is ThingDef def &&
            def.thingClass == typeof(Building_EnergyTowerUpgrade))
            return float.MaxValue;
        return stat.maxValue;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WorkGiver_ConstructFinishFrames), nameof(WorkGiver_ConstructFinishFrames.JobOnThing))]
    private static bool GiveConstructionJob(Pawn pawn, Thing t, bool forced, ref Job __result)
    {
        if (t is not Frame frame || frame.BuildDef?.thingClass != typeof(Building_EnergyTowerUpgrade))
            return true;

        __result = null;
        if (!frame.Spawned || frame.Faction != pawn.Faction || !Qualified(pawn, frame) ||
            frame.workDone >= WorkLimit(frame) || !GenConstruct.CanTouchTargetFromValidCell(frame, pawn))
            return false;
        if (GenConstruct.FirstBlockingThing(frame, pawn) != null)
        {
            __result = GenConstruct.HandleBlockingThingJob(frame, pawn, forced);
            return false;
        }
        if (GenConstruct.CanConstruct(frame, pawn, checkSkills: true, forced, JobDefOf.HaulToContainer))
        {
            IntVec3 cell = FindWorkCell(pawn, frame, forced);
            if (cell.IsValid)
                __result = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_UpgradeEnergyTower, frame, cell);
        }
        return false;
    }

    internal static bool Qualified(Pawn pawn, Frame frame)
    {
        int level = pawn.skills?.GetSkill(SkillDefOf.Construction).Level ??
            (pawn.IsColonyMech ? pawn.RaceProps.mechFixedSkillLevel : 0);
        if (level >= frame.BuildDef.constructionSkillPrerequisite)
            return true;
        JobFailReason.Is("LastAutumn_TowerSkillRequired".Translate(frame.BuildDef.constructionSkillPrerequisite));
        return false;
    }

    internal static bool UsesPartialDeliveries(BuildableDef project) =>
        project != null &&
        (project == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeRig ||
         project == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeBoiler ||
         project == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore ||
         project == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeComplete);

    internal static float WorkLimit(Frame frame)
    {
        if (!UsesPartialDeliveries(frame.BuildDef))
            return frame.IsCompleted() ? frame.WorkToBuild : 0f;
        return WorkLimit(frame, out _);
    }

    private static float WorkLimit(Frame frame, out ThingDef limitingMaterial)
    {
        double prefabFraction = 1d;
        double partsFraction = 1d;
        bool coreUpgrade = frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore;
        bool completeUpgrade = frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeComplete;
        ThingDef missingPart = null;
        foreach (ThingDefCountClass cost in frame.TotalMaterialCost())
        {
            int delivered = frame.resourceContainer.TotalStackCountOfDef(cost.thingDef);
            if (delivered >= cost.count)
                continue;
            if (cost.thingDef == LastAutumnDefs.LastAutumn_PrefabricatedMaterial)
                prefabFraction = (double)delivered / cost.count;
            else
            {
                // Non-prefab milestones hold back progress until fully delivered:
                // - Rig / Boiler: 1 milestone holds back 50% (starts at 50%).
                // - Core: 3 milestones hold back 25% each (starts at 25%, matching Project 141).
                // - Complete: 4 milestones hold back 18.75% (3/16) each (starts at 25%, matching Project 144).
                partsFraction = coreUpgrade ? partsFraction - 0.25d :
                    completeUpgrade ? partsFraction - 0.1875d :
                    0.5d;
                missingPart = cost.thingDef;
            }
        }
        partsFraction = System.Math.Max(0d, partsFraction);
        limitingMaterial = prefabFraction < partsFraction ? LastAutumnDefs.LastAutumn_PrefabricatedMaterial : missingPart;
        return (float)(frame.WorkToBuild * System.Math.Min(prefabFraction, partsFraction));
    }

    internal static float AddWork(Frame frame, float limit, float speed, int ticks)
    {
        // Large projects can make one tick of work smaller than the spacing between float values.
        // Carry the fraction across workers and round down so a frame cannot complete early.
        WorkRemainder remainder = workRemainders.GetValue(frame, _ => new WorkRemainder());
        double previousWork = frame.workDone + remainder.Amount;
        double totalWork = System.Math.Min(limit, previousWork + (double)speed * ticks);
        float roundedWork = (float)totalWork;
        frame.workDone = roundedWork > totalWork ? System.MathF.BitDecrement(roundedWork) : roundedWork;
        remainder.Amount = totalWork - frame.workDone;
        return (float)((totalWork - previousWork) / speed);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(Frame), nameof(Frame.GetInspectString))]
    private static void InspectProgress(Frame __instance, ref string __result)
    {
        if (!UsesPartialDeliveries(__instance.BuildDef))
            return;
        float limit = WorkLimit(__instance, out ThingDef limitingMaterial);
        __result += "\n" + "LastAutumn_TowerWorkProgress".Translate(__instance.PercentComplete.ToStringPercent("F1"),
            (limit / __instance.WorkToBuild).ToStringPercent("F1"));
        if (limitingMaterial != null && __instance.workDone >= limit)
        {
            if (__instance.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore &&
                limitingMaterial != LastAutumnDefs.LastAutumn_PrefabricatedMaterial)
            {
                __result += "\n" + "LastAutumn_WaitingForCoreParts".Translate();
            }
            else if (__instance.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeComplete &&
                limitingMaterial != LastAutumnDefs.LastAutumn_PrefabricatedMaterial)
            {
                __result += "\n" + "LastAutumn_WaitingForCompleteParts".Translate();
            }
            else
            {
                __result += "\n" + "LastAutumn_TowerWaitingFor".Translate(limitingMaterial.LabelCap);
            }
        }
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
        if (job.targetA.Thing is not Frame { Spawned: true } frame || frame.Map != pawn.Map ||
            !EnergyTowerConstruction.Qualified(pawn, frame) || frame.workDone >= EnergyTowerConstruction.WorkLimit(frame))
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

        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);

        Toil build = ToilMaker.MakeToil("BuildEnergyTower");
        build.defaultCompleteMode = ToilCompleteMode.Delay;
        build.defaultDuration = WorkShiftTicks;
        build.activeSkill = () => SkillDefOf.Construction;
        build.handlingFacing = true;
        build.WithEffect(() => frame.ConstructionEffect, TargetIndex.A);
        build.FailOn(() => pawn.Position != job.targetB.Cell ||
            !GenConstruct.CanConstruct(frame, pawn, checkSkills: true, jobForReservation: JobDefOf.HaulToContainer));
        build.initAction = () => GenClamor.DoClamor(pawn, 15f, ClamorDefOf.Construction);
        build.tickIntervalAction = delta =>
        {
            // A different worker can finish the frame before this worker's next interval.
            if (!frame.Spawned || !EnergyTowerConstruction.Qualified(pawn, frame))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }
            float limit = EnergyTowerConstruction.WorkLimit(frame);
            if (frame.workDone < limit)
            {
                pawn.rotationTracker.FaceTarget(frame);
                float speed = pawn.GetStatValue(StatDefOf.ConstructionSpeed) * 1.7f;
                if (speed > 0f)
                {
                    float ticksWorked = EnergyTowerConstruction.AddWork(frame, limit, speed, delta);
                    if (frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeBoiler)
                        Current.Game.GetComponent<LastAutumnCampaign>().NotifyBoilerProgress(frame);
                    else if (frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore)
                        Current.Game.GetComponent<LastAutumnCampaign>().NotifyCoreProgress(frame);
                    else if (frame.BuildDef == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeComplete)
                        Current.Game.GetComponent<LastAutumnCampaign>().NotifyCompleteProgress(frame);
                    pawn.skills?.Learn(SkillDefOf.Construction, 0.25f * ticksWorked);
                }
            }
            if (frame.workDone < limit)
                return;
            if (frame.workDone >= frame.WorkToBuild && frame.IsCompleted())
                frame.CompleteConstruction(pawn);
            ReadyForNextToil();
        };
        yield return build;
    }
}
