using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class Building_SteamWarmingBench : Building_HeatConsumer
{
    internal const int HeatDemand = 85;
    internal const int WarmTicks = 750;
    internal const int MaxSessionTicks = 2400;
    private const float MinimumSupply = 0.9f;

    private Pawn worker;
    private int receivedTicks;
    private CompFlickable Switch => GetComp<CompFlickable>();
    internal bool Roofed
    {
        get
        {
            if (!Spawned) return false;
            foreach (IntVec3 cell in this.OccupiedRect())
                if (!cell.Roofed(Map)) return false;
            return true;
        }
    }
    internal bool On => Switch?.SwitchIsOn != false;
    internal static JobDef WarmJob => DefDatabase<JobDef>.GetNamed("LastAutumn_WarmAtSteamBench");
    internal static HediffDef WarmHands => DefDatabase<HediffDef>.GetNamed("LastAutumn_PredepartureWarmth");

    private bool InUse => worker?.CurJob is { } job && job.def == WarmJob && job.targetA.Thing == this;
    private bool DrawingSteam => InUse && On && Roofed;
    internal override float CurrentHeatDemand => DrawingSteam ? HeatDemand : 0;
    internal override float RatedHeatDemand => HeatDemand;
    internal override bool IsSwitchedOffForUI => !On;
    internal override bool IsStandbyForUI => !DrawingSteam;
    internal int WarmProgress => receivedTicks;

    internal string CannotStart(Pawn pawn)
    {
        if (!Roofed) return "LastAutumn_WarmingNeedsRoof".Translate();
        if (!On) return "LastAutumn_SwitchedOff".Translate();
        if (pawn.health.hediffSet.HasHediff(WarmHands)) return "LastAutumn_WarmingAlready".Translate();
        if (!Map.GetComponent<HeatingNetwork>().IsConnected(this))
            return "LastAutumn_WarmingNeedsNetwork".Translate();
        return null;
    }

    internal void Begin(Pawn pawn)
    {
        if (worker == pawn) return;
        worker = pawn;
        receivedTicks = 0;
    }

    internal void End(Pawn pawn)
    {
        if (worker != pawn) return;
        worker = null;
        receivedTicks = 0;
    }

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (!DrawingSteam || supplyFraction < MinimumSupply)
        {
            receivedTicks = 0;
            return;
        }
        receivedTicks = System.Math.Min(WarmTicks, receivedTicks + GenTicks.TicksPerRealSecond);
    }

    public override string GetInspectString()
    {
        string before = base.GetInspectString();
        string status = !Roofed ? "LastAutumn_WarmingNeedsRoof".Translate().RawText :
            !On ? "LastAutumn_SwitchedOff".Translate().RawText :
            !Map.GetComponent<HeatingNetwork>().IsConnected(this) ? "LastAutumn_WarmingNeedsNetwork".Translate().RawText :
            DrawingSteam ? "LastAutumn_WarmingWork".Translate(((float)receivedTicks / WarmTicks).ToStringPercent()).RawText :
            "LastAutumn_WarmingIdle".Translate().RawText;
        return string.IsNullOrEmpty(before) ? status : before + "\n" + status;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref worker, "warmingWorker");
        Scribe_Values.Look(ref receivedTicks, "warmingReceivedTicks");
    }
}

public sealed class FloatMenuOptionProvider_SteamWarmingBench : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_SteamWarmingBench bench || bench.Faction != Faction.OfPlayer ||
            context.FirstSelectedPawn is not { IsColonistPlayerControlled: true } pawn || pawn.Downed)
            yield break;

        string label = "LastAutumn_WarmingJob".Translate();
        if (bench.CannotStart(pawn) is { } reason)
            yield return new FloatMenuOption(label + ": " + reason, null);
        else if (!pawn.CanReach(bench, PathEndMode.Touch, Danger.Deadly))
            yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
        else if (pawn.CanReserve(bench))
            yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
                pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(Building_SteamWarmingBench.WarmJob, bench), JobTag.Misc)),
                pawn, bench);
    }
}

public sealed class JobDriver_SteamWarmingBench : JobDriver
{
    private Building_SteamWarmingBench Bench => job.targetA.Thing as Building_SteamWarmingBench;
    private int sessionTicks;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        Bench is { Spawned: true } bench && bench.Faction == Faction.OfPlayer && bench.CannotStart(pawn) == null &&
        pawn.Reserve(bench, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        AddFinishAction(_ => Bench?.End(pawn));
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        var warm = ToilMaker.MakeToil("WarmAtSteamBench");
        warm.defaultCompleteMode = ToilCompleteMode.Never;
        warm.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        warm.FailOn(() => Bench == null || !Bench.Roofed || !Bench.On || Bench.Faction != Faction.OfPlayer);
        warm.WithProgressBar(TargetIndex.A, () =>
            (float)(Bench?.WarmProgress ?? 0) / Building_SteamWarmingBench.WarmTicks);
        warm.initAction = () => Bench.Begin(pawn);
        warm.tickIntervalAction = delta =>
        {
            sessionTicks += delta;
            if (Bench.WarmProgress >= Building_SteamWarmingBench.WarmTicks)
            {
                if (!pawn.health.hediffSet.HasHediff(Building_SteamWarmingBench.WarmHands))
                    pawn.health.AddHediff(Building_SteamWarmingBench.WarmHands);
                EndJobWith(JobCondition.Succeeded);
            }
            else if (sessionTicks >= Building_SteamWarmingBench.MaxSessionTicks)
            {
                if (job.playerForced)
                    Messages.Message("LastAutumn_WarmingInsufficient".Translate(), pawn, MessageTypeDefOf.RejectInput);
                EndJobWith(JobCondition.Incompletable);
            }
        };
        yield return warm;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref sessionTicks, "warmingSessionTicks");
    }
}