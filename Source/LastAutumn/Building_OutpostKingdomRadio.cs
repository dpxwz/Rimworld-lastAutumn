using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace LastAutumn;

public sealed class Building_OutpostKingdomRadio : Building
{
    // Placeholder sabotage work; scales with StatDefOf.ConstructionSpeed and saves progress across interruptions.
    private const float SabotageWorkRequired = 450f;

    private float sabotageWorkDone;
    private bool sabotaged;

    public bool Sabotaged => sabotaged;
    public bool IsFunctional => Spawned && !Destroyed && !sabotaged;
    public float SabotageProgress => SabotageWorkRequired <= 0f ? 1f : Math.Min(1f, sabotageWorkDone / SabotageWorkRequired);

    internal bool DoSabotageWork(Pawn worker, int ticks)
    {
        if (sabotaged)
            return true;

        float speed = Math.Max(0.1f, worker.GetStatValue(StatDefOf.ConstructionSpeed));
        sabotageWorkDone = Math.Min(SabotageWorkRequired, sabotageWorkDone + ticks * speed);
        if (sabotageWorkDone < SabotageWorkRequired)
            return false;

        sabotageWorkDone = SabotageWorkRequired;
        sabotaged = true;
        SoundDefOf.Building_Deconstructed.PlayOneShot(new TargetInfo(Position, Map));
        Messages.Message("LastAutumn_OutpostRadioSabotaged".Translate(), this, MessageTypeDefOf.PositiveEvent);
        return true;
    }

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
            sb.AppendLine(baseText);

        if (sabotaged)
        {
            sb.Append("LastAutumn_OutpostRadioStatusBroken".Translate());
        }
        else
        {
            sb.Append("LastAutumn_OutpostRadioStatusOperational".Translate());
            if (sabotageWorkDone > 0f)
            {
                sb.AppendLine();
                sb.Append("LastAutumn_OutpostRadioSabotageProgress".Translate(SabotageProgress.ToStringPercent()));
            }
        }

        return sb.ToString().TrimEndNewlines();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref sabotageWorkDone, "sabotageWorkDone", 0f);
        Scribe_Values.Look(ref sabotaged, "sabotaged", false);
    }
}

public sealed class FloatMenuOptionProvider_SabotageOutpostRadio : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_OutpostKingdomRadio { Sabotaged: false } radio || !pawn.IsColonistPlayerControlled)
            return null;

        string label = "LastAutumn_SabotageOutpostRadio".Translate();
        if (pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction))
            return new FloatMenuOption(label + ": " + "LastAutumn_CannotSabotageRadioNoConstruction".Translate(), null);

        if (!pawn.CanReach(radio, PathEndMode.Touch, Danger.Deadly))
            return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
                pawn.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(LastAutumnDefs.LastAutumn_SabotageOutpostRadio, radio),
                    JobTag.Misc)),
            pawn, radio);
    }
}

public sealed class JobDriver_SabotageOutpostRadio : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        !pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction) &&
        job.targetA.Thing is Building_OutpostKingdomRadio { Sabotaged: false } &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var radio = (Building_OutpostKingdomRadio)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => radio.Sabotaged || pawn.WorkTypeIsDisabled(WorkTypeDefOf.Construction));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil work = ToilMaker.MakeToil();
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        work.WithProgressBar(TargetIndex.A, () => radio.SabotageProgress);
        work.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        work.tickIntervalAction = delta =>
        {
            pawn.rotationTracker.FaceTarget(radio);
            if (radio.DoSabotageWork(pawn, delta))
                ReadyForNextToil();
        };
        yield return work;
    }
}
