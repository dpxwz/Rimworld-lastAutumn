using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

// A camp has no map to land on. Keep the same shuttle and cargo holder for both legs.
public sealed class BalloonCampTrip : TransportersArrivalAction
{
    private WorldObject_RefugeeCamp camp;
    private MapParent origin;
    private IntVec3 landingCell;
    private List<int> pickupIds = new();
    private List<int> pickupCounts = new();

    public override bool GeneratesMap => false;

    public static IEnumerable<FloatMenuOption> Options(Building_HotAirBalloon balloon,
        WorldObject_RefugeeCamp camp, Action<PlanetTile, TransportersArrivalAction> launch)
    {
        if (!balloon.Spawned || camp.Faction != Faction.OfPlayer)
            yield break;
        var trip = new BalloonCampTrip { camp = camp, origin = balloon.Map.Parent, landingCell = balloon.Position };
        if (!trip.CanDepart(balloon, camp.Tile))
        {
            yield return new FloatMenuOption("LastAutumn_BalloonRoundTripFuel".Translate(), null);
            yield break;
        }
        yield return new FloatMenuOption("LastAutumn_BalloonCamp".Translate(camp.Label), () =>
        {
            var dialog = new Dialog_RefugeeCampTransfer(camp, null);
            dialog.BalloonDispatch = (pawns, items) =>
            {
                var requested = new List<Thing>(pawns);
                requested.AddRange(items.Keys);
                var manifest = new List<Thing>(requested);
                ThingOwner outbound = balloon.TransporterComp.innerContainer;
                Pawn pilot = ReturnPilot(outbound, balloon);
                foreach (Thing thing in outbound)
                    if (thing is Pawn pawn && (pawn == pilot || !RefugeeCampUtility.IsAllowedRefugee(pawn)))
                        manifest.Add(pawn);
                if (Mass(manifest) > balloon.TransporterComp.MassCapacity)
                {
                    Messages.Message("CommandLaunchGroupFailOverMassCapacity".Translate(), MessageTypeDefOf.RejectInput, false);
                    return false;
                }
                foreach (Thing thing in requested)
                {
                    trip.pickupIds.Add(thing.thingIDNumber);
                    trip.pickupCounts.Add(thing.stackCount);
                }
                launch(camp.Tile, trip);
                return true;
            };
            Find.WindowStack.Add(dialog);
        });
    }

    private static float Mass(List<Thing> things) =>
        CollectionsMassCalculator.MassUsage(things, IgnorePawnsInventoryMode.DontIgnore, includePawnsMass: true);

    private float LegCost(Building_HotAirBalloon balloon, PlanetTile tile)
    {
        int distance = Find.WorldGrid.TraversalDistanceBetween(origin.Tile, tile, passImpassable: true);
        return balloon.LaunchableComp.FuelNeededToLaunchAtDist(distance, tile.Layer);
    }

    internal bool CanDepart(Building_HotAirBalloon balloon, PlanetTile tile) =>
        camp.Spawned && camp.Tile == tile && camp.Faction == Faction.OfPlayer &&
        balloon.Map?.Parent == origin && balloon.FuelLevel >= 2f * LegCost(balloon, tile);

    public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
    {
        ActiveTransporterInfo info = transporters[0];
        var balloon = (Building_HotAirBalloon)info.GetShuttle();
        if (origin?.HasMap != true)
        {
            origin = Find.AnyPlayerHomeMap?.Parent;
            landingCell = origin?.Map.Center ?? IntVec3.Invalid;
        }
        if (origin == null)
        {
            if (TransportersArrivalAction_FormCaravan.CanFormCaravanAt(transporters, tile))
                new TransportersArrivalAction_FormCaravan().Arrived(transporters, tile);
            else
                Messages.Message("LastAutumn_BalloonLost".Translate(), MessageTypeDefOf.NegativeEvent, false);
            return;
        }

        if (camp is { Spawned: true } && camp.Tile == tile && camp.Faction == Faction.OfPlayer)
        {
            bool partial = Exchange(info.innerContainer, balloon);
            Messages.Message((partial ? "LastAutumn_BalloonPartial" : "LastAutumn_BalloonReturning").Translate(camp.Label),
                camp, partial ? MessageTypeDefOf.CautionInput : MessageTypeDefOf.TaskCompletion);
        }

        balloon.RefuelableComp.ConsumeFuel(LegCost(balloon, tile));
        var flight = (TravellingTransporters)WorldObjectMaker.MakeWorldObject(balloon.LaunchableComp.Props.worldObjectDef);
        flight.SetFaction(Faction.OfPlayer);
        flight.Tile = tile;
        flight.destinationTile = origin.Tile;
        flight.arrivalAction = new TransportersArrivalAction_LandInSpecificCell(origin, landingCell, Rot4.North, true);
        Find.WorldObjects.Add(flight);
        flight.AddTransporter(info, justLeftTheMap: false);
    }

    private static Pawn ReturnPilot(ThingOwner cargo, Building_HotAirBalloon balloon)
    {
        Pawn pilot = null;
        if (!balloon.Automated)
            foreach (Thing thing in cargo)
                if (thing is Pawn { IsFreeColonist: true } pawn &&
                    (pilot == null || !RefugeeCampUtility.IsAllowedRefugee(pawn)))
                    pilot = pawn;
        return pilot;
    }

    private bool Exchange(ThingOwner cargo, Building_HotAirBalloon balloon)
    {
        bool partial = false;
        Pawn pilot = ReturnPilot(cargo, balloon);
        for (int i = cargo.Count - 1; i >= 0; i--)
        {
            Thing thing = cargo[i];
            if (thing == balloon || thing == pilot)
                continue;
            if (thing is Pawn pawn)
            {
                if (RefugeeCampUtility.IsAllowedRefugee(pawn) && !camp.TryAddRefugee(pawn))
                    partial = true;
            }
            else
                camp.DepositThing(thing, out _, out _, out _);
        }

        if (pickupIds.Count == 0)
            return partial;
        var returning = new List<Thing>(cargo);
        returning.Remove(balloon);
        float freeMass = balloon.TransporterComp.MassCapacity - Mass(returning);
        ThingOwner storage = camp.GetDirectlyHeldThings();
        for (int i = 0; i < pickupIds.Count; i++)
        {
            Thing item = null;
            foreach (Thing candidate in storage)
                if (candidate.thingIDNumber == pickupIds[i])
                {
                    item = candidate;
                    break;
                }
            if (item == null)
            {
                partial = true;
                continue;
            }
            int count = Math.Min(item.stackCount, pickupCounts[i]);
            float mass = item.GetStatValue(StatDefOf.Mass) * count;
            if (mass > freeMass)
            {
                partial = true;
                continue;
            }
            if (item is Pawn pawn)
            {
                if (!camp.RemoveRefugeeForTransfer(pawn) || !cargo.TryAdd(pawn, false))
                {
                    camp.TryAddRefugee(pawn);
                    partial = true;
                    continue;
                }
            }
            else if (storage.TryTransferToContainer(item, cargo, count, canMergeWithExistingStacks: false) != count)
                partial = true;
            partial |= count < pickupCounts[i];
            freeMass -= mass;
        }
        return partial;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref camp, "camp");
        Scribe_References.Look(ref origin, "origin");
        Scribe_Values.Look(ref landingCell, "landingCell");
        Scribe_Collections.Look(ref pickupIds, "pickupIds", LookMode.Value);
        Scribe_Collections.Look(ref pickupCounts, "pickupCounts", LookMode.Value);
    }
}
