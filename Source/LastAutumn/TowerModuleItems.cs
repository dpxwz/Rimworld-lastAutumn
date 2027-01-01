using System;
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;
using static LastAutumn.TowerBlueprint;

namespace LastAutumn;

public sealed partial class Building_EnergyTower : IThingHolder
{
    private ThingOwner<Thing> installedModules;

    public Building_EnergyTower() => installedModules = NewModuleHolder();
    private ThingOwner<Thing> NewModuleHolder() => new(this) { dontTickContents = true };
    public ThingOwner GetDirectlyHeldThings() => installedModules;
    public void GetChildHolders(List<IThingHolder> children) =>
        ThingOwnerUtility.AppendThingHoldersFromThings(children, installedModules);

    internal Thing_TowerModule Installed(int index)
    {
        foreach (Thing thing in installedModules)
            if (thing is Thing_TowerModule chip && chip.SlotIndex == index)
                return chip;
        return null;
    }

    private void RefreshInstalledModules()
    {
        Array.Clear(BlueprintPlan, 0, BlueprintPlan.Length);
        foreach (Thing thing in installedModules)
            if (thing is Thing_TowerModule chip && chip.SlotIndex >= 0)
                BlueprintPlan[chip.SlotIndex] = chip.Key;
    }

    internal bool CanRefit(Thing_TowerModule chip, bool removing)
    {
        if (!Spawned || Faction != Faction.OfPlayer || chip == null || chip.Destroyed || chip.SlotIndex < 0)
            return false;
        var old = Installed(chip.SlotIndex);
        if (removing)
            return old == chip;
        return (Chapter?.number ?? 0) >= Slots[chip.SlotIndex].Chapter && old?.def != chip.def;
    }

    internal bool Refit(Pawn worker, Thing_TowerModule chip, bool removing)
    {
        if (!CanRefit(chip, removing) || !worker.CanReachImmediate(this, PathEndMode.Touch))
            return false;
        var old = Installed(chip.SlotIndex);
        var carried = worker.carryTracker.innerContainer;
        if (!removing && (worker.carryTracker.CarriedThing != chip ||
            !carried.TryTransferToContainer(chip, installedModules)))
            return false;
        if (old != null && !installedModules.TryDrop(old, worker.Position, Map, ThingPlaceMode.Near, out _))
        {
            if (!removing)
                installedModules.TryTransferToContainer(chip, carried);
            return false;
        }
        RefreshInstalledModules();
        if (chip.SlotIndex == 2)
            DistributionChanged();
        if (chip.SlotIndex == 3)
            suppressorEnabled = false;
        boosted &= Boiler == "Pulverized";
        ModulesChanged();
        return true;
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (Spawned && mode != DestroyMode.Vanish)
            installedModules.TryDropAll(Position, Map, ThingPlaceMode.Near);
        base.Destroy(mode);
    }
}

public sealed class Thing_TowerModule : ThingWithComps
{
    internal const string Prefix = "LastAutumn_Module_";
    internal string Key => def.defName.Substring(Prefix.Length);
    internal int SlotIndex => Array.FindIndex(Slots, slot => slot.Tier > 0 && slot.Find(Key) != null);

    internal FloatMenuOption OrderOption(Pawn pawn, Building_EnergyTower tower, bool removing, bool showPawn)
    {
        string action = removing ? TowerBlueprint.Label("Remove") : "LA_Plan_Install".Translate(LabelCap).ToString();
        var old = tower?.Installed(SlotIndex);
        if (!removing && old != null && old.def != def)
            action += " " + "LA_Plan_Replace".Translate(old.LabelCap);
        if (showPawn)
            action = pawn.LabelShortCap + " — " + action;
        string reason = tower == null ? TowerBlueprint.Label("NoTower")
            : !removing && old?.def == def ? TowerBlueprint.Label("Already")
            : !tower.CanRefit(this, removing) ? "LA_Plan_Locked".Translate(Slots[SlotIndex].Chapter).ToString()
            : !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation) ||
                !pawn.CanReserveAndReach(tower, PathEndMode.Touch, Danger.Deadly) ||
                (!removing && (!Spawned || this.IsForbidden(pawn) ||
                    !pawn.CanReserveAndReach(this, PathEndMode.ClosestTouch, Danger.Deadly)))
                ? TowerBlueprint.Label("Unavailable") : null;
        if (reason != null)
            return new FloatMenuOption(action + " — " + reason, null);

        return new FloatMenuOption(action, () =>
        {
            var job = JobMaker.MakeJob(removing ? LastAutumnDefs.LastAutumn_RemoveTowerModule :
                LastAutumnDefs.LastAutumn_InstallTowerModule, this, tower);
            job.count = 1;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        });
    }

    internal void ChooseWorker(Building_EnergyTower tower, bool removing)
    {
        var options = new List<FloatMenuOption>();
        foreach (Pawn pawn in tower.Map.mapPawns.FreeColonistsSpawned)
            if (pawn.IsColonistPlayerControlled && !pawn.Downed)
                options.Add(OrderOption(pawn, tower, removing, true));
        if (options.Count > 0)
            Find.WindowStack.Add(new FloatMenu(options));
        else
            Messages.Message(TowerBlueprint.Label("Unavailable"), MessageTypeDefOf.RejectInput, historical: false);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var gizmo in base.GetGizmos())
            yield return gizmo;
        if (!Spawned)
            yield break;
        var tower = TowerModuleResearch.FindTower(Map);
        var command = new Command_Action
        {
            defaultLabel = TowerBlueprint.Label("Fit"),
            defaultDesc = DescriptionFlavor,
            icon = def.uiIcon,
            action = () => ChooseWorker(tower, false)
        };
        if (tower == null)
            command.Disable(TowerBlueprint.Label("NoTower"));
        else if (!tower.CanRefit(this, false))
            command.Disable(tower.Installed(SlotIndex)?.def == def ? TowerBlueprint.Label("Already") :
                "LA_Plan_Locked".Translate(Slots[SlotIndex].Chapter).ToString());
        yield return command;
    }
}

public sealed class FloatMenuOptionProvider_TowerModule : FloatMenuOptionProvider
{
    protected override bool Drafted => true;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Thing_TowerModule chip || context.FirstSelectedPawn is not { IsColonistPlayerControlled: true } pawn)
            return null;
        return chip.OrderOption(pawn, TowerModuleResearch.FindTower(chip.Map), false, false);
    }
}

public sealed class JobDriver_TowerModule : JobDriver
{
    private bool Removing => job.def == LastAutumnDefs.LastAutumn_RemoveTowerModule;
    private Thing_TowerModule Chip => job.targetA.Thing as Thing_TowerModule;
    private Building_EnergyTower Tower => job.targetB.Thing as Building_EnergyTower;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        Tower?.CanRefit(Chip, Removing) == true &&
        pawn.Reserve(job.targetB, job, errorOnFailed: errorOnFailed) &&
        (Removing || pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed));

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
        this.FailOn(() => Tower?.CanRefit(Chip, Removing) != true ||
            !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation));
        if (!Removing)
        {
            this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
        }
        yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
        yield return Toils_General.Wait(180, TargetIndex.B).WithProgressBarToilDelay(TargetIndex.B)
            .FailOnCannotTouch(TargetIndex.B, PathEndMode.Touch);
        yield return Toils_General.Do(() =>
        {
            if (!Tower.Refit(pawn, Chip, Removing))
                EndJobWith(JobCondition.Incompletable);
        });
    }
}
