using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class WorkGiver_OperateCoalDrill : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.InteractionCell;
    public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        var buildings = pawn.Map.listerBuildings;
        foreach (Building drill in buildings.AllBuildingsColonistOfDef(LastAutumnDefs.LastAutumn_ManualCoalDrill))
            yield return drill;
        foreach (Building drill in buildings.AllBuildingsColonistOfDef(LastAutumnDefs.LastAutumn_GearedCoalDrill))
            yield return drill;
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        (t.def == LastAutumnDefs.LastAutumn_ManualCoalDrill || t.def == LastAutumnDefs.LastAutumn_GearedCoalDrill) &&
        t.Faction == pawn.Faction && !t.IsForbidden(pawn) && !t.IsBurning() &&
        t.Map.designationManager.DesignationOn(t, DesignationDefOf.Uninstall) == null &&
        pawn.CanReserve(t, 1, -1, null, forced);

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) =>
        JobMaker.MakeJob(LastAutumnDefs.LastAutumn_OperateCoalDrill, t, 1500, checkOverrideOnExpiry: true);
}

public sealed class JobDriver_OperateCoalDrill : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOnBurningImmobile(TargetIndex.A);
        this.FailOnThingHavingDesignation(TargetIndex.A, DesignationDefOf.Uninstall);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);

        Toil work = ToilMaker.MakeToil();
        work.tickIntervalAction = delta =>
        {
            var building = (Building)job.targetA.Thing;
            float baseWork = delta * pawn.GetStatValue(StatDefOf.DeepDrillingSpeed);
            float miningYield = pawn.GetStatValue(StatDefOf.MiningYield);
            building.GetComp<CompCoalDrill>().AddWork(baseWork, miningYield, pawn);
            if (building is Building_HeatedCoalDrill geared)
                geared.RecordOperation(pawn, delta, baseWork, miningYield);
            pawn.skills?.Learn(SkillDefOf.Mining, 0.065f * delta);
        };
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.WithEffect(EffecterDefOf.Drill, TargetIndex.A);
        work.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
        work.activeSkill = () => SkillDefOf.Mining;
        yield return work;
    }
}
