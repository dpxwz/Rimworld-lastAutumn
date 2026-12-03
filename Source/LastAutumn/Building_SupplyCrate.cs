using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

public enum SupplyCrateState
{
    ClosedLocked,
    ClosedUnlocked,
    Open
}

public sealed class SupplyCrateExtension : DefModExtension
{
    public GraphicData openGraphicData;
    public float defaultLockpickWork = 600f;
    public List<ThingDefCountClass> defaultLoot = new();
}

public sealed class Building_SupplyCrate : Building
{
    private const float FallbackLockpickWork = 600f;

    private SupplyCrateState state = SupplyCrateState.ClosedLocked;
    private float lockpickWork = FallbackLockpickWork;
    private float workDone;
    private bool lootDropped;
    private List<ThingDefCountClass> loot = new();

    public SupplyCrateState State => state;
    public float LockpickWork => lockpickWork;
    public float WorkDone => workDone;
    public float LockpickProgress => lockpickWork <= 0f ? 1f : Math.Min(1f, workDone / lockpickWork);
    internal bool HasDroppedLoot(ThingDef thingDef) =>
        lootDropped && loot.Exists(entry => entry?.thingDef == thingDef);

    private SupplyCrateExtension Extension => def.GetModExtension<SupplyCrateExtension>();

    public override Graphic Graphic =>
        state == SupplyCrateState.Open && Extension?.openGraphicData != null
            ? Extension.openGraphicData.GraphicColoredFor(this)
            : base.Graphic;

    public override void PostMake()
    {
        base.PostMake();
        SupplyCrateExtension ext = Extension;
        if (ext != null)
        {
            lockpickWork = Math.Max(1f, ext.defaultLockpickWork);
            loot = CloneLoot(ext.defaultLoot);
        }
    }

    public void Configure(
        float requiredLockpickWork,
        IEnumerable<ThingDefCountClass> dropLoot,
        SupplyCrateState initialState = SupplyCrateState.ClosedLocked)
    {
        lockpickWork = Math.Max(1f, requiredLockpickWork);
        loot = CloneLoot(dropLoot);
        workDone = 0f;
        lootDropped = initialState != SupplyCrateState.ClosedLocked;
        SetState(initialState);
    }

    public void SetState(SupplyCrateState newState)
    {
        if (state == newState)
            return;
        state = newState;
        if (Spawned && Map != null)
            DirtyMapMesh(Map);
    }

    internal static bool HasLockpick(Pawn pawn)
    {
        ThingDef lockpickDef = LastAutumnDefs.LastAutumn_Lockpick;
        if (pawn == null || lockpickDef == null)
            return false;

        if (pawn.equipment != null)
        {
            List<ThingWithComps> eq = pawn.equipment.AllEquipmentListForReading;
            for (int i = 0; i < eq.Count; i++)
            {
                if (eq[i].def == lockpickDef)
                    return true;
            }
        }

        if (pawn.inventory?.innerContainer != null && pawn.inventory.innerContainer.TotalStackCountOfDef(lockpickDef) > 0)
            return true;

        return pawn.carryTracker?.CarriedThing?.def == lockpickDef;
    }

    internal bool DoLockpickWork(Pawn worker, int ticks)
    {
        if (state != SupplyCrateState.ClosedLocked)
            return true;

        float workAmount = ticks * worker.GetStatValue(StatDefOf.GeneralLaborSpeed);
        workDone = Math.Min(lockpickWork, workDone + workAmount);
        if (workDone < lockpickWork)
            return false;

        CompleteUnlock(worker);
        return true;
    }

    internal void UnlockAndOpenByAuthorized(IntVec3? dropCell = null)
    {
        if (state == SupplyCrateState.Open && lootDropped)
            return;

        workDone = lockpickWork;
        SetState(SupplyCrateState.Open);
        DropLoot(dropCell ?? Position);
        QuestUtility.SendQuestTargetSignals(questTags, "Unlocked");
    }

    private void CompleteUnlock(Pawn worker)
    {
        workDone = lockpickWork;
        SetState(SupplyCrateState.Open);
        DropLoot(worker?.Position ?? Position);
        QuestUtility.SendQuestTargetSignals(questTags, "Unlocked");
    }

    private void DropLoot(IntVec3 dropCell)
    {
        if (lootDropped || Map == null)
            return;
        lootDropped = true;

        if (loot == null)
            return;

        MapComponent_TransferStation station = Map.GetComponent<MapComponent_TransferStation>();
        bool isBlueprintCrate = station?.BlueprintCrate == this;
        bool isRosterCrate = station?.RosterCrate == this;
        for (int i = 0; i < loot.Count; i++)
        {
            ThingDefCountClass entry = loot[i];
            if (entry?.thingDef == null || entry.count <= 0)
                continue;

            // An unopened crate from an older save still lists the former reward.
            if (isBlueprintCrate && entry.thingDef == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintCore)
                entry.thingDef = LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler;

            int remaining = entry.count;
            int stackLimit = Math.Max(1, entry.thingDef.stackLimit);
            ThingDef stuff = GenStuff.DefaultStuffFor(entry.thingDef);
            while (remaining > 0)
            {
                int batch = Math.Min(remaining, stackLimit);
                Thing item = ThingMaker.MakeThing(entry.thingDef, stuff);
                item.stackCount = batch;
                if (GenPlace.TryPlaceThing(item, dropCell, Map, ThingPlaceMode.Near))
                {
                    if (isBlueprintCrate && entry.thingDef == LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler)
                        station.TrackBlueprint(item);
                    else if (isRosterCrate && entry.thingDef == LastAutumnDefs.LastAutumn_PersonnelRoster)
                        station.TrackRoster(item);
                }
                remaining -= batch;
            }
        }
    }

    public override string GetInspectString()
    {
        var sb = new StringBuilder();
        string baseText = base.GetInspectString();
        if (!baseText.NullOrEmpty())
            sb.AppendLine(baseText);

        string stateKey = state switch
        {
            SupplyCrateState.ClosedLocked => "LastAutumn_SupplyCrateState_ClosedLocked",
            SupplyCrateState.ClosedUnlocked => "LastAutumn_SupplyCrateState_ClosedUnlocked",
            SupplyCrateState.Open => "LastAutumn_SupplyCrateState_Open",
            _ => "LastAutumn_SupplyCrateState_ClosedLocked"
        };
        sb.Append(stateKey.Translate());

        if (state == SupplyCrateState.ClosedLocked && workDone > 0f)
        {
            sb.AppendLine();
            sb.Append("LastAutumn_SupplyCrateLockpickProgress".Translate(LockpickProgress.ToStringPercent()));
        }

        return sb.ToString().TrimEndNewlines();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref state, "state", SupplyCrateState.ClosedLocked);
        Scribe_Values.Look(ref lockpickWork, "lockpickWork", FallbackLockpickWork);
        Scribe_Values.Look(ref workDone, "workDone", 0f);
        Scribe_Values.Look(ref lootDropped, "lootDropped", false);
        Scribe_Collections.Look(ref loot, "loot", LookMode.Deep);
        loot ??= new List<ThingDefCountClass>();
    }

    private static List<ThingDefCountClass> CloneLoot(IEnumerable<ThingDefCountClass> source)
    {
        var result = new List<ThingDefCountClass>();
        if (source == null)
            return result;

        foreach (ThingDefCountClass entry in source)
        {
            if (entry?.thingDef != null && entry.count > 0)
                result.Add(new ThingDefCountClass(entry.thingDef, entry.count));
        }

        return result;
    }
}

public sealed class FloatMenuOptionProvider_SupplyCrate : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        Pawn pawn = context.FirstSelectedPawn;
        if (clickedThing is not Building_SupplyCrate crate || !pawn.IsColonistPlayerControlled)
            return null;

        switch (crate.State)
        {
            case SupplyCrateState.ClosedLocked:
            {
                string label = "LastAutumn_SupplyCratePickLock".Translate();
                if (!Building_SupplyCrate.HasLockpick(pawn))
                    return new FloatMenuOption("LastAutumn_SupplyCrateMissingLockpick".Translate(), null);
                if (!pawn.CanReach(crate, PathEndMode.Touch, Danger.Deadly))
                    return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption(label, () =>
                        pawn.jobs.TryTakeOrderedJob(
                            JobMaker.MakeJob(LastAutumnDefs.LastAutumn_PickSupplyCrateLock, crate),
                            JobTag.Misc)),
                    pawn, crate);
            }

            case SupplyCrateState.Open:
            {
                string label = "LastAutumn_SupplyCrateClose".Translate();
                if (!pawn.CanReach(crate, PathEndMode.Touch, Danger.Deadly))
                    return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption(label, () =>
                        pawn.jobs.TryTakeOrderedJob(
                            JobMaker.MakeJob(LastAutumnDefs.LastAutumn_CloseSupplyCrate, crate),
                            JobTag.Misc)),
                    pawn, crate);
            }

            case SupplyCrateState.ClosedUnlocked:
            {
                string label = "LastAutumn_SupplyCrateOpen".Translate();
                if (!pawn.CanReach(crate, PathEndMode.Touch, Danger.Deadly))
                    return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                return FloatMenuUtility.DecoratePrioritizedTask(
                    new FloatMenuOption(label, () =>
                        pawn.jobs.TryTakeOrderedJob(
                            JobMaker.MakeJob(LastAutumnDefs.LastAutumn_OpenSupplyCrate, crate),
                            JobTag.Misc)),
                    pawn, crate);
            }

            default:
                return null;
        }
    }
}

public sealed class JobDriver_PickSupplyCrateLock : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_SupplyCrate { State: SupplyCrateState.ClosedLocked } &&
        Building_SupplyCrate.HasLockpick(pawn) &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var crate = (Building_SupplyCrate)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => crate.State != SupplyCrateState.ClosedLocked || !Building_SupplyCrate.HasLockpick(pawn));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil work = ToilMaker.MakeToil();
        work.defaultCompleteMode = ToilCompleteMode.Never;
        work.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        work.WithProgressBar(TargetIndex.A, () => crate.LockpickProgress);
        work.tickIntervalAction = delta =>
        {
            pawn.rotationTracker.FaceTarget(crate);
            if (crate.DoLockpickWork(pawn, delta))
                ReadyForNextToil();
        };
        yield return work;
    }
}

public sealed class JobDriver_ToggleSupplyCrate : JobDriver
{
    private const int ToggleTicks = 20;

    private bool IsOpening => job.def == LastAutumnDefs.LastAutumn_OpenSupplyCrate;

    private bool IsValidState(Building_SupplyCrate crate) =>
        IsOpening
            ? crate.State == SupplyCrateState.ClosedUnlocked
            : crate.State == SupplyCrateState.Open;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        pawn.IsColonistPlayerControlled &&
        job.targetA.Thing is Building_SupplyCrate crate &&
        IsValidState(crate) &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        var crate = (Building_SupplyCrate)job.targetA.Thing;
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => !IsValidState(crate));

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil wait = Toils_General.Wait(ToggleTicks, TargetIndex.A);
        wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        wait.WithProgressBarToilDelay(TargetIndex.A);
        yield return wait;

        yield return Toils_General.Do(() =>
        {
            if (crate.Spawned && IsValidState(crate))
                crate.SetState(IsOpening ? SupplyCrateState.Open : SupplyCrateState.ClosedUnlocked);
        });
    }
}
