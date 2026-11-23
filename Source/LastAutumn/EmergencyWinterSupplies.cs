using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_EmergencyWinterSupplies : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled &&
        Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter?.number is 2 or 3 &&
        QuestPart_EmergencyWinterSupplies.TryFindStationTile(ResolveColony(slate), out _);

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_EmergencyWinterSuppliesName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_EmergencyWinterSuppliesDescription".Translate(
            LastAutumnDefs.LastAutumn_WinterClothingStation.LabelCap, WorldObject_WinterClothingStation.OpenDays,
            WorldObject_WinterClothingStation.MinimumInsulation, WorldObject_WinterClothingStation.SilverPerItem).RawText);

        QuestGen.quest.AddPart(new QuestPart_EmergencyWinterSupplies
        {
            colony = ResolveColony(slate)?.Parent,
            inSignalEnable = QuestGen.quest.InitiateSignal,
            delayTicks = WorldObject_WinterClothingStation.OpenDays * GenDate.TicksPerDay,
            destroyOnCleanup = true
        });
    }

    private static Map ResolveColony(Slate slate) =>
        WorldObject_WinterClothingStation.ResolveColony(slate.Get<Map>("map")?.Parent);
}

public sealed class QuestPart_EmergencyWinterSupplies : QuestPart_WorldObjectTimeout
{
    internal MapParent colony;

    internal static bool TryFindStationTile(Map home, out PlanetTile tile)
    {
        tile = PlanetTile.Invalid;
        return home != null && TileFinder.TryFindNewSiteTile(out tile, home.Tile, 2, 12,
            selectLandmarkChance: 0f, validator: candidate =>
                !Find.WorldObjects.AnyWorldObjectAt(candidate) && Find.WorldReachability.CanReach(home.Tile, candidate));
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        Map home = WorldObject_WinterClothingStation.ResolveColony(colony);
        if (!TryFindStationTile(home, out PlanetTile tile))
        {
            Messages.Message("LastAutumn_WinterClothingStationNoTile".Translate(), MessageTypeDefOf.RejectInput);
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return;
        }

        var station = (WorldObject_WinterClothingStation)WorldObjectMaker.MakeWorldObject(
            LastAutumnDefs.LastAutumn_WinterClothingStation);
        station.Tile = tile;
        station.colony = home.Parent;
        worldObject = station;
        Find.WorldObjects.Add(station);
    }

    protected override void DelayFinished()
    {
        bool supplied = worldObject is WorldObject_WinterClothingStation { Supplied: true };
        base.DelayFinished();
        quest.End(supplied ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref colony, "colony");
    }
}

public sealed class WorldObject_WinterClothingStation : WorldObject
{
    internal const int OpenDays = 14;
    internal const float MinimumInsulation = 10f;
    internal const int SilverPerItem = 200;

    internal MapParent colony;
    private bool supplied;

    internal bool Supplied => supplied;
    internal bool IsOpen => Spawned && Find.TickManager.TicksGame - creationGameTicks < OpenDays * GenDate.TicksPerDay;

    internal static Map ResolveColony(MapParent preferred)
    {
        if (preferred?.Map is { IsPlayerHome: true } map && !map.Tile.LayerDef.isSpace)
            return map;

        return Find.Maps.Find(home => home.IsPlayerHome && !home.Tile.LayerDef.isSpace);
    }

    private static bool CanBuy(Thing thing) =>
        thing is Apparel && !thing.Destroyed && thing.GetStatValue(StatDefOf.Insulation_Cold) >= MinimumInsulation;

    internal static IEnumerable<Thing> TransporterCargo(IEnumerable<IThingHolder> transporters)
    {
        foreach (IThingHolder transporter in transporters)
        {
            // A shuttle launching from a caravan is loaded only after the destination is chosen.
            IEnumerable<Thing> cargo = transporter is CompTransporter comp &&
                                       ThingOwnerUtility.GetAnyParent<Caravan>(comp.parent) is Caravan caravan
                ? CaravanInventoryUtility.AllInventoryItems(caravan)
                : transporter.GetDirectlyHeldThings();
            foreach (Thing thing in cargo)
                yield return thing;
        }
    }

    internal FloatMenuAcceptanceReport CanDeliver(IEnumerable<Thing> cargo)
    {
        if (!IsOpen)
            return false;
        if (ResolveColony(colony) == null)
            return FloatMenuAcceptanceReport.WithFailMessage("LastAutumn_WinterClothingStationNoColony".Translate());
        foreach (Thing item in cargo)
        {
            if (CanBuy(item))
                return true;
        }
        return FloatMenuAcceptanceReport.WithFailMessage(
            "LastAutumn_WinterClothingStationNoClothes".Translate(MinimumInsulation));
    }

    internal void BuyClothing(IEnumerable<Thing> cargo, Map home)
    {
        if (!IsOpen || home == null)
            return;

        var clothing = new List<Thing>();
        int count = 0;
        foreach (Thing item in cargo)
        {
            if (!CanBuy(item))
                continue;
            clothing.Add(item);
            count += item.stackCount;
        }
        if (count == 0)
            return;

        IntVec3 landingCell = DropCellFinder.TradeDropSpot(home);
        if (!landingCell.IsValid || !DropCellFinder.IsGoodDropSpot(landingCell, home, allowFogged: false, canRoofPunch: false))
        {
            Messages.Message("LastAutumn_WinterClothingStationNoDropSpot".Translate(), this, MessageTypeDefOf.RejectInput);
            return;
        }

        int payment = count * SilverPerItem;
        var pod = new ActiveTransporterInfo();
        for (int remaining = payment; remaining > 0; remaining -= ThingDefOf.Silver.stackLimit)
        {
            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = Math.Min(remaining, ThingDefOf.Silver.stackLimit);
            pod.innerContainer.TryAdd(silver, canMergeWithExistingStacks: false);
        }

        DropPodUtility.MakeDropPodAt(landingCell, home, pod);
        foreach (Thing item in clothing)
            item.Destroy();

        supplied = true;
        Messages.Message("LastAutumn_WinterClothingStationPaid".Translate(count, payment),
            new TargetInfo(landingCell, home), MessageTypeDefOf.PositiveEvent);
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan) =>
        CaravanArrivalActionUtility.GetFloatMenuOptions(
            () => CanDeliver(CaravanInventoryUtility.AllInventoryItems(caravan)),
            () => new CaravanArrivalAction_SellWinterClothing(this),
            "LastAutumn_WinterClothingStationCaravanOption".Translate(Label), caravan, Tile, this);

    public override IEnumerable<FloatMenuOption> GetTransportersFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction) =>
        TransportersArrivalActionUtility.GetFloatMenuOptions(
            () => CanDeliver(TransporterCargo(pods)),
            () => new TransportersArrivalAction_SellWinterClothing(this),
            "LastAutumn_WinterClothingStationTransportOption".Translate(Label), launchAction, Tile);

    public override IEnumerable<FloatMenuOption> GetShuttleFloatMenuOptions(
        IEnumerable<IThingHolder> pods, Action<PlanetTile, TransportersArrivalAction> launchAction) =>
        GetTransportersFloatMenuOptions(pods, launchAction);

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref colony, "colony");
        Scribe_Values.Look(ref supplied, "supplied");
    }
}

public sealed class CaravanArrivalAction_SellWinterClothing : CaravanArrivalAction
{
    private WorldObject_WinterClothingStation station;

    public CaravanArrivalAction_SellWinterClothing() { }

    public CaravanArrivalAction_SellWinterClothing(WorldObject_WinterClothingStation station) => this.station = station;

    public override string Label => "LastAutumn_WinterClothingStationCaravanOption".Translate(station?.Label ?? "");
    public override string ReportString => "LastAutumn_WinterClothingStationCaravanReport".Translate(station?.Label ?? "");

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(caravan, destinationTile);
        if (!report)
            return report;
        if (station == null || station.Tile != destinationTile)
            return false;
        return station.CanDeliver(CaravanInventoryUtility.AllInventoryItems(caravan));
    }

    public override void Arrived(Caravan caravan) => station?.BuyClothing(CaravanInventoryUtility.AllInventoryItems(caravan),
        WorldObject_WinterClothingStation.ResolveColony(station.colony));

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref station, "station");
    }
}

public sealed class TransportersArrivalAction_SellWinterClothing : TransportersArrivalAction
{
    private WorldObject_WinterClothingStation station;
    private MapParent colony;

    public TransportersArrivalAction_SellWinterClothing() { }

    public TransportersArrivalAction_SellWinterClothing(WorldObject_WinterClothingStation station)
    {
        this.station = station;
        colony = station.colony;
    }

    public override bool GeneratesMap => false;

    public override FloatMenuAcceptanceReport StillValid(IEnumerable<IThingHolder> pods, PlanetTile destinationTile) =>
        WorldObject_WinterClothingStation.ResolveColony(colony) != null ||
        TransportersArrivalAction_FormCaravan.CanFormCaravanAt(pods, destinationTile);

    public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
    {
        Map home = WorldObject_WinterClothingStation.ResolveColony(colony);
        if (station?.Tile == tile)
            station.BuyClothing(WorldObject_WinterClothingStation.TransporterCargo(transporters), home);

        if (TransportersArrivalAction_FormCaravan.CanFormCaravanAt(transporters, tile))
        {
            new TransportersArrivalAction_FormCaravan().Arrived(transporters, tile);
            return;
        }

        if (home == null)
            return;

        // Cargo-only shipments return any unsold goods, including when the station closed mid-flight.
        if (transporters.IsShuttle())
        {
            TransportersArrivalActionUtility.DropShuttle(transporters[0], home,
                DropCellFinder.GetBestShuttleLandingSpot(home, Faction.OfPlayer));
        }
        else
        {
            List<ActiveTransporterInfo> unsold = transporters.FindAll(pod => pod.innerContainer.Count > 0);
            if (unsold.Count > 0)
                TransportersArrivalActionUtility.DropTravellingDropPods(unsold, DropCellFinder.TradeDropSpot(home), home);
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref station, "station");
        Scribe_References.Look(ref colony, "colony");
    }
}
