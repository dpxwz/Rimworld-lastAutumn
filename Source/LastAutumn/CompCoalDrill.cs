using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class CompProperties_CoalDrill : CompProperties
{
    public float heatPerSecond;
    public float heatedSpeedFactor = 1f;

    public CompProperties_CoalDrill() => compClass = typeof(CompCoalDrill);
}

public sealed class CompCoalDrill : ThingComp
{
    private const float WorkPerPortion = 10000f;
    private float progress;
    private float yieldWork;
    private int unplacedCoal;

    internal CompProperties_CoalDrill Settings => (CompProperties_CoalDrill)props;

    internal void AddWork(float work, float miningYield, Pawn miner = null)
    {
        while (work > 0f)
        {
            float applied = Mathf.Min(work, WorkPerPortion - progress);
            progress += applied;
            yieldWork += applied * miningYield;
            work -= applied;
            if (progress < WorkPerPortion)
                break;

            int portion = LastAutumnDefs.LastAutumn_Coal.deepCountPerPortion;
            unplacedCoal += Mathf.Max(1, GenMath.RoundRandom(portion * yieldWork / WorkPerPortion));
            progress = 0f;
            yieldWork = 0f;
            PlaceCoal();
            if (miner != null)
                Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.Mined, miner.Named(HistoryEventArgsNames.Doer)));
        }
    }

    private void PlaceCoal()
    {
        Thing coal = ThingMaker.MakeThing(LastAutumnDefs.LastAutumn_Coal);
        coal.stackCount = unplacedCoal;
        CellRect footprint = parent.OccupiedRect();
        IntVec3 output = parent.def.hasInteractionCell ? parent.InteractionCell : parent.Position;
        bool placed = GenPlace.TryPlaceThing(coal, output, parent.Map, ThingPlaceMode.Near,
            extraValidator: cell => !footprint.Contains(cell) && cell != output);
        unplacedCoal = placed ? 0 : coal.stackCount;
    }

    public override void PostExposeData()
    {
        Scribe_Values.Look(ref progress, "portionProgress");
        Scribe_Values.Look(ref yieldWork, "portionYieldWork");
        Scribe_Values.Look(ref unplacedCoal, "unplacedCoal");
    }

    public override string CompInspectStringExtra() => "ProgressToNextPortion".Translate() + ": " +
        (progress / WorkPerPortion).ToStringPercent("F0");
}

public sealed class Building_HeatedCoalDrill : Building_HeatConsumer
{
    private CompCoalDrill drill;
    private Pawn operatorPawn;
    private int workInterval = -1;
    private int staffedTicks;
    private float staffedWork;
    private float staffedYieldWork;

    // Network allocation runs after pawn work on the last tick of each interval.
    private int CurrentInterval => (GenTicks.TicksGame + Map.uniqueID - 1) / GenTicks.TicksPerRealSecond;
    private bool Automatic => !def.hasInteractionCell;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        drill = GetComp<CompCoalDrill>();
    }

    internal void RecordOperation(Pawn miner, int ticks, float work, float miningYield)
    {
        if (workInterval != CurrentInterval)
        {
            staffedTicks = 0;
            staffedWork = 0f;
            staffedYieldWork = 0f;
            workInterval = CurrentInterval;
        }
        staffedTicks = Mathf.Min(GenTicks.TicksPerRealSecond, staffedTicks + ticks);
        staffedWork += work;
        staffedYieldWork += work * miningYield;
        operatorPawn = miner;
    }

    private bool IsActivelyStaffed =>
        operatorPawn != null && !operatorPawn.Destroyed && operatorPawn.Spawned &&
        operatorPawn.CurJob?.def == LastAutumnDefs.LastAutumn_OperateCoalDrill &&
        operatorPawn.CurJob.targetA.Thing == this && operatorPawn.Position == InteractionCell;

    internal override float CurrentHeatDemand
    {
        get
        {
            if (Automatic)
                return drill.Settings.heatPerSecond;
            if (workInterval != CurrentInterval || staffedWork <= 0f || !IsActivelyStaffed)
                return 0f;
            return drill.Settings.heatPerSecond * staffedTicks / GenTicks.TicksPerRealSecond;
        }
    }

    internal override float LiveHeatDemand
    {
        get
        {
            if (drill == null)
                return 0f;
            if (Automatic)
                return drill.Settings.heatPerSecond;
            return IsActivelyStaffed ? drill.Settings.heatPerSecond : 0f;
        }
    }

    internal override float RatedHeatDemand => LiveHeatDemand;

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (supplyFraction <= 0f)
            return;

        if (Automatic)
        {
            drill.AddWork(GenTicks.TicksPerRealSecond * drill.Settings.heatedSpeedFactor * supplyFraction, 1f);
            return;
        }
        float bonus = staffedWork * (drill.Settings.heatedSpeedFactor - 1f) * supplyFraction;
        drill.AddWork(bonus, staffedYieldWork / staffedWork, operatorPawn);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref operatorPawn, "coalDrillOperator");
        Scribe_Values.Look(ref workInterval, "coalDrillInterval", -1);
        Scribe_Values.Look(ref staffedTicks, "coalDrillStaffedTicks");
        Scribe_Values.Look(ref staffedWork, "coalDrillStaffedWork");
        Scribe_Values.Look(ref staffedYieldWork, "coalDrillStaffedYieldWork");
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;
        HeatingNetwork network = Map.GetComponent<HeatingNetwork>();
        string heat = "LastAutumn_HeatDemand".Translate(drill.Settings.heatPerSecond.ToString("0.#")) +
            "\n" + network.ConsumerStatus(this);
        string netSummary = network.DescribeConsumerNetworkBrief(this);
        if (!string.IsNullOrEmpty(netSummary))
            heat += "\n" + netSummary;
        return string.IsNullOrEmpty(details) ? heat : details + "\n" + heat;
    }
}
