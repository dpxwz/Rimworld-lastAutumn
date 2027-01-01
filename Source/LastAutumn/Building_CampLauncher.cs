using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Building_CampLauncher : Building, IThingHolder, ISearchableContents
{
    // The bay holds either assembly inputs or one unspawned vanilla pod. Only the
    // pod's cargo ticks, via GetChildHolders. Neither building exposes a fueling port.
    private ThingOwner<Thing> bay;
    private List<ThingDefCountClass> manifest = new();
    private WorldObject_RefugeeCamp destination;
    private int intervalDays = 1;
    private bool sendLate;
    private long due = -1;

    public Building_CampLauncher() => bay = new ThingOwner<Thing>(this) { dontTickContents = true };

    internal static float Capacity => ThingDefOf.TransportPod.GetCompProperties<CompProperties_Transporter>().massCapacity;
    internal IReadOnlyList<ThingDefCountClass> Manifest => manifest;
    internal WorldObject_RefugeeCamp Destination => destination;
    internal int IntervalDays => intervalDays;
    internal bool SendLate => sendLate;
    internal CompTransporter Pod => bay.Count == 1 && bay[0].def == ThingDefOf.TransportPod
        ? bay[0].TryGetComp<CompTransporter>() : null;
    internal ThingOwner Cargo => Pod?.innerContainer;
    public ThingOwner SearchableContents => Cargo;
    private CompRefuelable Tank => GetComp<CompRefuelable>();
    private static int Now => Find.TickManager.TicksGame;
    private bool Due => due >= 0 && Now >= due;
    internal bool HasSchedule => due >= 0 && manifest.Count > 0 &&
        TransportersArrivalAction_SupplyRefugeeCamp.CanSupply(destination);
    internal bool CanScheduleNow => HasSchedule && !Due;
    private bool Active => Due && manifest.Count > 0 && TransportersArrivalAction_SupplyRefugeeCamp.CanSupply(destination);
    private bool Late => sendLate && Due && Now - due >= GenDate.TicksPerDay;
    internal float LoadedMass => CollectionsMassCalculator.MassUsage(Cargo, IgnorePawnsInventoryMode.IgnoreIfAssignedToUnload);
    internal List<ThingDefCountClass> Requested => Pod == null ? ThingDefOf.TransportPod.CostList :
        Active && !Late ? manifest : null;

    public ThingOwner GetDirectlyHeldThings() => bay;
    public void GetChildHolders(List<IThingHolder> children) =>
        ThingOwnerUtility.AppendThingHoldersFromThings(children, bay);

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref bay, "bay", this);
        Scribe_References.Look(ref destination, "destination");
        Scribe_Collections.Look(ref manifest, "manifest", LookMode.Deep);
        Scribe_Values.Look(ref intervalDays, "intervalDays", 1);
        Scribe_Values.Look(ref sendLate, "sendLate");
        Scribe_Values.Look(ref due, "due", -1L);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            manifest ??= new();
            manifest.RemoveAll(line => line?.thingDef == null || line.count <= 0);
            intervalDays = Math.Max(1, intervalDays);
        }
    }

    private Vector3 PadDrawPos(Vector3 drawLoc)
    {
        Vector3 pos = drawLoc - Rotation.FacingCell.ToVector3() * 0.45f;
        pos.y = AltitudeLayer.BuildingOnTop.AltitudeFor();
        return pos;
    }

    private IntVec3 PadCell => PadDrawPos(DrawPos).ToIntVec3();

    protected override void DrawAt(Vector3 drawLoc, bool flip = false)
    {
        base.DrawAt(drawLoc, flip);
        if (Pod is not { } pod) return;
        pod.parent.Graphic.Draw(PadDrawPos(drawLoc), Rot4.North, pod.parent);
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        if (Spawned)
        {
            if (Cargo is ThingOwner cargo)
            {
                cargo.TryDropAll(Position, Map, ThingPlaceMode.Near);
                bay.ClearAndDestroyContents();
            }
            else
                bay.TryDropAll(Position, Map, ThingPlaceMode.Near);
        }
        base.Destroy(mode);
    }

    internal void Configure(WorldObject_RefugeeCamp camp, int days, bool late, List<ThingDefCountClass> order)
    {
        if (camp == null)
            due = -1;
        else if (due < 0)
            due = Now;
        else if (!Due && days != intervalDays)
            due = Math.Max(Now, due + (long)(days - intervalDays) * GenDate.TicksPerDay);
        destination = camp;
        intervalDays = days;
        sendLate = late;
        manifest = order;
        ReturnSurplus();
    }

    internal void ScheduleNow()
    {
        if (!CanScheduleNow) return;
        due = Now;
    }

    private void ReturnSurplus()
    {
        if (Cargo is not ThingOwner cargo) return;
        for (int i = cargo.Count - 1; i >= 0; i--)
        {
            Thing stack = cargo[i];
            int keep = manifest.Find(x => x.thingDef == stack.def)?.count ?? 0;
            int excess = cargo.TotalStackCountOfDef(stack.def) - keep;
            if (excess > 0)
                cargo.TryDrop(stack, Position, Map, ThingPlaceMode.Near, Math.Min(excess, stack.stackCount), out _);
        }
    }

    internal int Loaded(ThingDef item) => Cargo?.TotalStackCountOfDef(item) ?? 0;

    internal int Remaining(ThingDefCountClass line) =>
        Math.Max(0, line.count - (Cargo ?? bay).TotalStackCountOfDef(line.thingDef));

    internal int Needed(Thing item)
    {
        var line = Requested?.Find(x => x.thingDef == item.def);
        if (line == null) return 0;
        int wanted = Remaining(line);
        if (wanted == 0 || Pod == null) return wanted;
        float unit = item.GetStatValue(StatDefOf.Mass);
        if (unit <= 0f) return wanted;
        int fits = Mathf.FloorToInt((Capacity - LoadedMass + 0.0001f) / unit);
        return Mathf.Clamp(fits, 0, wanted);
    }

    internal bool Deliver(Thing stack)
    {
        int count = Math.Min(stack.stackCount, Needed(stack));
        if (count <= 0 || (Cargo ?? bay).TryAddOrTransfer(stack, count, canMergeWithExistingStacks: false) == 0)
            return false;
        if (Pod == null && Complete(bay, ThingDefOf.TransportPod.CostList))
        {
            Thing pod = ThingMaker.MakeThing(ThingDefOf.TransportPod);
            pod.SetFactionDirect(Faction);
            bay.ClearAndDestroyContents();
            bay.TryAdd(pod);
        }
        return true;
    }

    private static bool Complete(ThingOwner contents, List<ThingDefCountClass> order)
    {
        foreach (var line in order)
            if (contents.TotalStackCountOfDef(line.thingDef) < line.count) return false;
        return true;
    }

    protected override void Tick()
    {
        base.Tick();
        if (!Spawned || !Due || (!this.IsHashIntervalTick(60) && Now != due + GenDate.TicksPerDay)) return;
        if (Faction == Faction.OfPlayer && Pod != null && Active && (Late || Complete(Cargo, manifest)))
            TryDispatch(destination, false);
    }

    // Use the pod's own launch calculations without registering a launchable
    // component on the station or starting vanilla map targeting.
    internal AcceptanceReport Route(WorldObject_RefugeeCamp camp, out float fuel, bool launching)
    {
        fuel = 0f;
        if (!Spawned || Faction != Faction.OfPlayer || !TransportersArrivalAction_SupplyRefugeeCamp.CanSupply(camp))
            return "LA_CampPod_NoDestination".Translate();
        var launch = Pod?.Launchable ?? new CompLaunchable
            { props = ThingDefOf.TransportPod.GetCompProperties<CompProperties_Launchable_TransportPod>() };
        int distance = Find.WorldGrid.TraversalDistanceBetween(Map.Tile, camp.Tile, passImpassable: true,
            int.MaxValue, canTraverseLayers: true);
        var layer = camp.Tile.Layer;
        fuel = Mathf.Max(1f, launch.FuelNeededToLaunchAtDist(distance, layer));
        if (distance > launch.MaxLaunchDistanceAtFuelLevel(Tank.Props.fuelCapacity, layer) ||
            fuel > Tank.Props.fuelCapacity)
            return "TransportPodDestinationBeyondMaximumRange".Translate();
        if (!launching) return true;
        if (Pod == null) return "LA_CampPod_NoPod".Translate();
        if (Position.Roofed(Map) || PadCell.Roofed(Map)) return "CommandLaunchGroupFailUnderRoof".Translate();
        if (LoadedMass > Capacity + 0.0001f) return "CommandLaunchGroupFailOverMassCapacity".Translate();
        if (Tank.Fuel < fuel || distance > launch.MaxLaunchDistanceAtFuelLevel(Tank.Fuel, layer))
            return "TransportPodNotEnoughFuel".Translate();
        return true;
    }

    internal void TryDispatch(WorldObject_RefugeeCamp camp, bool manual)
    {
        AcceptanceReport report = Route(camp, out float fuel, true);
        if (!report)
        {
            if (manual) Messages.Message(report.Reason, this, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var props = Pod.Launchable.Props;
        var active = (ActiveTransporter)ThingMaker.MakeThing(props.activeTransporterDef ?? ThingDefOf.ActiveDropPod);
        active.Contents = new ActiveTransporterInfo { sentTransporterDef = ThingDefOf.TransportPod };
        Cargo.TryTransferAllToContainer(active.Contents.innerContainer);
        var flight = (FlyShipLeaving)SkyfallerMaker.MakeSkyfaller(props.skyfallerLeaving ?? ThingDefOf.DropPodLeaving, active);
        flight.groupID = Find.UniqueIDsManager.GetNextTransporterGroupID();
        flight.destinationTile = camp.Tile;
        flight.arrivalAction = new TransportersArrivalAction_SupplyRefugeeCamp(camp);
        flight.worldObjectDef = props.worldObjectDef ?? WorldObjectDefOf.TravellingTransporters;
        Tank.ConsumeFuel(fuel);
        bay.ClearAndDestroyContents();
        GenSpawn.Spawn(flight, PadCell, Map);

        // Skip missed slots, keeping the original cadence even after a late or redirected launch.
        if (Due)
        {
            long period = (long)intervalDays * GenDate.TicksPerDay;
            due += ((Now - due) / period + 1) * period;
        }
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (var gizmo in base.GetGizmos()) yield return gizmo;
        if (Faction != Faction.OfPlayer) yield break;
        yield return new Command_Action
        {
            groupable = false,
            defaultLabel = "LA_CampPod_Set".Translate(),
            defaultDesc = "LA_CampPod_SetDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter"),
            action = () => Find.WindowStack.Add(new Dialog_CampLauncher(this))
        };
        if (HasSchedule)
        {
            var loadNow = new Command_Action
            {
                groupable = false,
                defaultLabel = "LA_CampPod_ScheduleNow".Translate(),
                defaultDesc = "LA_CampPod_ScheduleNowDesc".Translate(intervalDays),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/TempReset"),
                action = ScheduleNow
            };
            if (!CanScheduleNow) loadNow.Disable("LA_CampPod_AlreadyDue".Translate());
            yield return loadNow;
        }
        var fire = new Command_Action
        {
            groupable = false,
            defaultLabel = "LA_CampPod_Send".Translate(),
            defaultDesc = "LA_CampPod_SendDesc".Translate(),
            icon = CompLaunchable.LaunchCommandTex,
            action = () => Dialog_CampLauncher.ChooseCamp(this, camp => TryDispatch(camp, true), true)
        };
        if (Pod == null) fire.Disable("LA_CampPod_NoPod".Translate());
        yield return fire;
    }

    public override string GetInspectString()
    {
        string status = base.GetInspectString();
        if (Pod == null)
        {
            var progress = new List<string>();
            foreach (var cost in ThingDefOf.TransportPod.CostList)
                progress.Add($"{cost.thingDef.LabelCap} {bay.TotalStackCountOfDef(cost.thingDef)}/{cost.count}");
            status += "\n" + "LA_CampPod_Assembly".Translate(string.Join(", ", progress));
        }
        else
            status += "\n" + "LA_CampPod_Load".Translate(LoadedMass.ToString("0.##"), Capacity);

        if (due < 0) return (status + "\n" + "LA_CampPod_Idle".Translate()).Trim();
        if (destination?.Spawned != true || manifest.Count == 0)
            return (status + "\n" + "LA_CampPod_NoDestination".Translate()).Trim();
        string state = !Due ? "LA_CampPod_Next".Translate(((int)(due - Now)).ToStringTicksToPeriod()) :
            sendLate && !Late ? "LA_CampPod_Limit".Translate(((int)(due + GenDate.TicksPerDay - Now)).ToStringTicksToPeriod()) :
            "LA_CampPod_Wait".Translate();
        if (Due && Pod != null && (Late || Complete(Cargo, manifest)))
        {
            var report = Route(destination, out _, true);
            state = report ? "LA_CampPod_Ready".Translate() : report.Reason;
        }
        return (status + "\n" + destination.Label + " · " + state).Trim();
    }
}

public sealed class ITab_CampLauncherContents : ITab_ContentsBase
{
    private Building_CampLauncher Station => SelThing as Building_CampLauncher;

    public override IList<Thing> container => Station?.Cargo ?? (IList<Thing>)Array.Empty<Thing>();

    public override bool UseDiscardMessage => false;

    public override bool IsVisible =>
        Station != null &&
        (Station.Faction == null || Station.Faction == Faction.OfPlayer) &&
        Station.Pod != null;

    public ITab_CampLauncherContents()
    {
        labelKey = "TabTransporterContents";
        containedItemsKey = "ContainedItems";
    }

    protected override void OnDropThing(Thing t, int count)
    {
        base.OnDropThing(t, count);
        Station?.Pod?.Notify_ThingRemoved(t);
    }
}
