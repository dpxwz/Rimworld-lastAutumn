using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class Building_DamagedEnergyTower : Building
{
    private const float ExtractionWork = 100f;
    private float workDone;
    private bool extracted;
    internal bool extractionDisabled;
    internal bool Extracted => extracted;
    internal bool CanExtractBlueprint => !extracted && !extractionDisabled && Map?.Parent is not Site_Project141;
    internal float Progress => workDone / ExtractionWork;

    internal bool Extract(Pawn worker, int ticks)
    {
        if (Extracted)
            return true;
        workDone = System.Math.Min(ExtractionWork, workDone + ticks * worker.GetStatValue(StatDefOf.GeneralLaborSpeed));
        if (workDone < ExtractionWork)
            return false;

        Thing blueprint = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler);
        if (GenPlace.TryPlaceThing(blueprint, worker.Position, Map, ThingPlaceMode.Near))
        {
            extracted = true;
            QuestUtility.SendQuestTargetSignals(Map.Parent.questTags, "BlueprintExtracted");
        }
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref workDone, "workDone");
        Scribe_Values.Look(ref extracted, "extracted");
        Scribe_Values.Look(ref extractionDisabled, "extractionDisabled");
    }
}

public sealed class FloatMenuOptionProvider_ExtractBoilerBlueprint : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_DamagedEnergyTower { CanExtractBlueprint: true } tower || !pawn.IsColonistPlayerControlled)
            return null;
        string label = "LastAutumn_ExtractBlueprint".Translate();
        if (!pawn.CanReach(tower, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
        return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(LastAutumnDefs.LastAutumn_ExtractBoilerBlueprint, tower),
                JobTag.Misc)), pawn, tower);
    }
}

public sealed class JobDriver_ExtractBoilerBlueprint : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled && job.targetA.Thing is Building_DamagedEnergyTower { CanExtractBlueprint: true } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var tower = (Building_DamagedEnergyTower)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !tower.CanExtractBlueprint);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        Toil work = ToilMaker.MakeToil();
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        work.WithProgressBar(TargetIndex.A, () => tower.Progress);
        work.tickIntervalAction = delta =>
        {
            pawn.rotationTracker.FaceTarget(tower);
            if (tower.Extract(pawn, delta))
                ReadyForNextToil();
        };
        yield return work;
    }
}
