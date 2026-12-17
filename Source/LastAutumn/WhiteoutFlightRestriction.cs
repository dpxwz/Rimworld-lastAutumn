using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace LastAutumn;

internal static class WhiteoutFlightUtility
{
    private static readonly AccessTools.FieldRef<TravellingTransporters, List<ActiveTransporterInfo>> TransportersRef =
        AccessTools.FieldRefAccess<TravellingTransporters, List<ActiveTransporterInfo>>("transporters");

    private static readonly AccessTools.FieldRef<TravellingTransporters, float> TraveledPctRef =
        AccessTools.FieldRefAccess<TravellingTransporters, float>("traveledPct");

    private static readonly AccessTools.FieldRef<TransportersArrivalAction_LandInSpecificCell, bool> LandInShuttleRef =
        AccessTools.FieldRefAccess<TransportersArrivalAction_LandInSpecificCell, bool>("landInShuttle");

    private static Game lastGame;
    private static readonly HashSet<int> NotifiedHoldingFlights = new();
    private static readonly HashSet<int> NotifiedHoldingShips = new();

    internal static bool IsWhiteoutActive(Map map)
    {
        if (map == null)
            return false;

        WeatherDef whiteout = LastAutumnDefs.LastAutumn_Whiteout;
        if (whiteout != null &&
            (map.weatherManager?.curWeather == whiteout ||
             map.weatherManager?.CurWeatherPerceived == whiteout))
        {
            return true;
        }

        GameCondition_Whiteout condition = map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>();
        return condition != null && condition.CanApplyOnMap(map);
    }

    internal static Map FindWhiteoutMapAt(PlanetTile tile)
    {
        if (!tile.Valid)
            return null;

        List<Map> maps = Find.Maps;
        for (int i = 0; i < maps.Count; i++)
        {
            Map map = maps[i];
            if (map != null && map.Tile == tile && IsWhiteoutActive(map))
                return map;
        }

        return null;
    }

    internal static bool IsShuttleOrBalloon(Thing thing) =>
        thing is Building_HotAirBalloon or Building_PassengerShuttle ||
        thing?.TryGetComp<CompShuttle>() != null;

    internal static bool IsShuttleOrBalloonFlight(TravellingTransporters flight)
    {
        if (flight == null)
            return false;

        List<ActiveTransporterInfo> transporters = TransportersRef(flight);
        if (transporters != null && transporters.IsShuttle())
            return true;

        if (flight.def == WorldObjectDefOf.TravelingShuttle)
            return true;

        if (flight.arrivalAction is TransportersArrivalAction_TransportShip)
            return true;

        if (flight.arrivalAction is TransportersArrivalAction_LandInSpecificCell land && LandInShuttleRef(land))
            return true;

        return false;
    }

    internal static bool IsHoldingForWhiteout(TravellingTransporters flight) =>
        flight != null &&
        TraveledPctRef(flight) >= 1f &&
        IsShuttleOrBalloonFlight(flight) &&
        FindWhiteoutMapAt(flight.destinationTile) != null;

    internal static void TryDivertPods(TravellingTransporters flight, ActiveTransporterInfo pod)
    {
        // FlyShipLeaving adds the whole launch group one pod at a time. Roll only on
        // the first pod, after fuel has been paid and before the flight starts moving.
        PlanetTile target = flight.destinationTile;
        if (TransportersRef(flight).Count != 1 || !flight.IsPlayerControlled ||
            pod.sentTransporterDef?.GetCompProperties<CompProperties_Launchable_TransportPod>() == null ||
            IsShuttleOrBalloonFlight(flight) || !target.Valid || target.Layer != Find.WorldGrid.Surface ||
            (FindWhiteoutMapAt(flight.Tile) == null && FindWhiteoutMapAt(target) == null) ||
            !Rand.Chance(0.5f))
            return;

        List<PlanetTile> neighbors = new(6);
        target.Layer.GetTileNeighbors(target, neighbors);
        neighbors.RemoveAll(tile => !CanDivertTo(tile));
        if (neighbors.Count == 0)
            return;

        flight.destinationTile = neighbors.RandomElement();
        // A gift, attack, quest delivery or cell selection belongs to the original
        // target. Null lets vanilla resolve the actual map, caravan or loss on arrival.
        flight.arrivalAction = null;
        Messages.Message("LastAutumn_WhiteoutPodsDiverted".Translate(),
            new GlobalTargetInfo(flight.destinationTile), MessageTypeDefOf.NegativeEvent);
    }

    private static bool CanDivertTo(PlanetTile tile)
    {
        if (!tile.Valid || Find.World.Impassable(tile) || Find.WorldGrid[tile].WaterCovered)
            return false;

        foreach (WorldObject obj in Find.WorldObjects.ObjectsAt(tile))
        {
            // Never trigger negotiations, enter foreign maps or deliver to a quest by accident.
            if (obj is PeaceTalks or WorldObject_RefugeeCamp or WorldObject_WinterClothingStation
                or WorldObject_KingdomRendezvous)
                return false;
            if (obj is MapParent parent && (parent.Faction != Faction.OfPlayer || !parent.HasMap ||
                                            parent.EnterCooldownBlocksEntering()))
                return false;
        }
        return true;
    }

    internal static bool IsRawWhiteoutReason(string reason)
    {
        if (reason.NullOrEmpty())
            return false;

        WeatherDef weather = LastAutumnDefs.LastAutumn_Whiteout;
        if (weather != null && string.Equals(reason, weather.LabelCap.RawText, StringComparison.Ordinal))
            return true;

        GameConditionDef condition = DefDatabase<GameConditionDef>.GetNamedSilentFail("LastAutumn_Whiteout");
        return condition != null && string.Equals(reason, condition.LabelCap.RawText, StringComparison.Ordinal);
    }

    internal static Map ResolveArrivalMap(ShipJob_Arrive arrive)
    {
        if (arrive == null)
            return null;

        MapParent targetParent = arrive.mapOfPawn?.MapHeld?.Parent ?? arrive.mapParent;
        if (targetParent is PocketMapParent pocket && pocket.sourceMap?.Parent != null)
            targetParent = pocket.sourceMap.Parent;

        if (targetParent != null && targetParent.HasMap)
            return targetParent.Map;

        return Find.AnyPlayerHomeMap;
    }

    internal static void NotifyFlightHoldingOnce(TravellingTransporters flight, Map destinationMap)
    {
        SyncGameCache();
        if (flight == null || destinationMap == null || !NotifiedHoldingFlights.Add(flight.ID))
            return;

        string targetLabel = destinationMap.Parent?.LabelCap ?? destinationMap.ToString();
        Messages.Message(
            "LastAutumn_WhiteoutHoldingMessage".Translate(flight.LabelCap, targetLabel),
            flight, MessageTypeDefOf.CautionInput, historical: false);
    }

    internal static void ClearFlightHoldingNotice(TravellingTransporters flight)
    {
        SyncGameCache();
        if (flight != null)
            NotifiedHoldingFlights.Remove(flight.ID);
    }

    internal static void NotifyShipHoldingOnce(TransportShip ship, Map destinationMap)
    {
        SyncGameCache();
        if (ship == null || destinationMap == null || !NotifiedHoldingShips.Add(ship.loadID))
            return;

        string shipLabel = ship.shipThing?.LabelCap ?? ship.def?.LabelCap ?? "Shuttle";
        string targetLabel = destinationMap.Parent?.LabelCap ?? destinationMap.ToString();
        Messages.Message(
            "LastAutumn_WhiteoutHoldingMessage".Translate(shipLabel, targetLabel),
            destinationMap.Parent, MessageTypeDefOf.CautionInput, historical: false);
    }

    internal static void ClearShipHoldingNotice(TransportShip ship)
    {
        SyncGameCache();
        if (ship != null)
            NotifiedHoldingShips.Remove(ship.loadID);
    }

    private static void SyncGameCache()
    {
        if (lastGame == Current.Game)
            return;

        lastGame = Current.Game;
        NotifiedHoldingFlights.Clear();
        NotifiedHoldingShips.Clear();
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class WhiteoutFlightPatches
{
    static WhiteoutFlightPatches() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(WhiteoutFlightPatches)).Patch();

    // --- Takeoff restrictions ---

    [HarmonyPostfix, HarmonyPatch(typeof(TravellingTransporters), nameof(TravellingTransporters.AddTransporter))]
    private static void DivertPodsDuringWhiteout(TravellingTransporters __instance,
        ActiveTransporterInfo contents, bool justLeftTheMap)
    {
        if (justLeftTheMap)
            WhiteoutFlightUtility.TryDivertPods(__instance, contents);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.CanLaunch), MethodType.Getter)]
    private static void BlockShuttleLaunch(CompShuttle __instance, ref AcceptanceReport __result)
    {
        if (__instance?.parent is not { Spawned: true } parent ||
            !WhiteoutFlightUtility.IsWhiteoutActive(parent.Map))
        {
            return;
        }

        if (__result.Accepted || WhiteoutFlightUtility.IsRawWhiteoutReason(__result.Reason))
            __result = "LastAutumn_WhiteoutCannotLaunch".Translate();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.CompInspectStringExtra))]
    private static void ShuttleWhiteoutInspectString(CompShuttle __instance, ref string __result)
    {
        if (__instance?.parent is not { Spawned: true } parent ||
            !WhiteoutFlightUtility.IsWhiteoutActive(parent.Map))
        {
            return;
        }

        string note = "LastAutumn_WhiteoutCannotLaunch".Translate();
        __result = __result.NullOrEmpty() ? note : __result + "\n" + note;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CaravanShuttleUtility), nameof(CaravanShuttleUtility.CanLaunchCaravanShuttle))]
    private static void BlockCaravanShuttleLaunch(Caravan caravan, ref AcceptanceReport __result)
    {
        if (caravan == null || WhiteoutFlightUtility.FindWhiteoutMapAt(caravan.Tile) == null)
            return;

        if (__result.Accepted || WhiteoutFlightUtility.IsRawWhiteoutReason(__result.Reason))
            __result = "LastAutumn_WhiteoutCannotLaunch".Translate();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CompLaunchable), nameof(CompLaunchable.TryLaunch))]
    private static bool GuardMapLaunch(CompLaunchable __instance, PlanetTile destinationTile)
    {
        if (__instance?.parent == null || !WhiteoutFlightUtility.IsShuttleOrBalloon(__instance.parent))
            return true;

        if (__instance.parent.Spawned && WhiteoutFlightUtility.IsWhiteoutActive(__instance.parent.Map))
        {
            Messages.Message("LastAutumn_WhiteoutCannotLaunch".Translate(), __instance.parent,
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (WhiteoutFlightUtility.FindWhiteoutMapAt(destinationTile) != null)
        {
            Messages.Message("LastAutumn_WhiteoutCannotLand".Translate(), new GlobalTargetInfo(destinationTile),
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        return true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CaravanShuttleUtility), nameof(CaravanShuttleUtility.LaunchShuttle))]
    private static bool GuardCaravanLaunch(Caravan caravan, PlanetTile destinationTile)
    {
        if (caravan?.Shuttle == null)
            return true;

        if (WhiteoutFlightUtility.FindWhiteoutMapAt(caravan.Tile) != null)
        {
            Messages.Message("LastAutumn_WhiteoutCannotLaunch".Translate(), caravan,
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (WhiteoutFlightUtility.FindWhiteoutMapAt(destinationTile) != null)
        {
            Messages.Message("LastAutumn_WhiteoutCannotLand".Translate(), new GlobalTargetInfo(destinationTile),
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ShipJob_Wait), nameof(ShipJob_Wait.GetJobGizmos))]
    private static IEnumerable<Gizmo> DisableShipWaitGizmos(IEnumerable<Gizmo> gizmos, ShipJob_Wait __instance)
    {
        bool blocked = __instance?.transportShip is { ShipExistsAndIsSpawned: true } ship &&
                       WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) &&
                       WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map);
        string reason = blocked ? "LastAutumn_WhiteoutCannotLaunch".Translate().RawText : null;

        foreach (Gizmo gizmo in gizmos)
        {
            if (blocked && gizmo is Command command && !command.Disabled)
                command.Disable(reason);
            yield return gizmo;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShipJob_Wait), "Launch")]
    private static bool GuardPermitShuttleLaunch(ShipJob_Wait __instance, PlanetTile destinationTile)
    {
        if (__instance?.transportShip is { ShipExistsAndIsSpawned: true } ship &&
            WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) &&
            WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map))
        {
            Messages.Message("LastAutumn_WhiteoutCannotLaunch".Translate(), ship.shipThing,
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        if (WhiteoutFlightUtility.FindWhiteoutMapAt(destinationTile) != null)
        {
            Messages.Message("LastAutumn_WhiteoutCannotLand".Translate(), new GlobalTargetInfo(destinationTile),
                MessageTypeDefOf.RejectInput, historical: false);
            return false;
        }

        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ShipJob_WaitTime), "ShouldEnd", MethodType.Getter)]
    private static void HoldTimedShuttleDuringWhiteout(ShipJob_WaitTime __instance, ref bool __result)
    {
        if (!__result)
            return;

        if (__instance?.transportShip is { ShipExistsAndIsSpawned: true } ship &&
            WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) &&
            WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map))
        {
            __result = false;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShipJob_Wait), "SendAway")]
    private static bool BlockWaitSendAway(ShipJob_Wait __instance) =>
        !(__instance?.transportShip is { ShipExistsAndIsSpawned: true } ship &&
          WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) &&
          WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map));

    [HarmonyPrefix, HarmonyPatch(typeof(ShipJob_WaitSendable), "SendAway")]
    private static bool BlockWaitSendableSendAway(ShipJob_WaitSendable __instance) =>
        !(__instance?.transportShip is { ShipExistsAndIsSpawned: true } ship &&
          WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) &&
          WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map));

    [HarmonyPrefix, HarmonyPatch(typeof(ShipJob_FlyAway), nameof(ShipJob_FlyAway.TryStart))]
    private static bool BlockShipFlyAway(ShipJob_FlyAway __instance, ref bool __result)
    {
        if (__instance?.transportShip is not { ShipExistsAndIsSpawned: true } ship ||
            !WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing) ||
            !WhiteoutFlightUtility.IsWhiteoutActive(ship.shipThing.Map))
        {
            return true;
        }

        // Allow unsatisfied cargo/passengers to unload before holding the shuttle on the ground.
        if (ship.ShuttleComp != null && !ship.ShuttleComp.AllRequiredThingsLoaded &&
            __instance.dropMode != TransportShipDropMode.None &&
            ship.TransporterComp?.innerContainer?.Any == true)
        {
            return true;
        }

        __result = false;
        return false;
    }

    // --- Landing restrictions ---

    [HarmonyPrefix, HarmonyPatch(typeof(RoyalTitlePermitWorker_CallShuttle), nameof(RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere))]
    private static bool BlockShuttleLandingCell(Map map, ref AcceptanceReport __result)
    {
        if (!WhiteoutFlightUtility.IsWhiteoutActive(map))
            return true;

        __result = new AcceptanceReport("ShuttleCannotLand".Translate() + ": " + "LastAutumn_WhiteoutCannotLand".Translate());
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RoyalTitlePermitWorker_CallShuttle), nameof(RoyalTitlePermitWorker_CallShuttle.GetRoyalAidOptions))]
    private static IEnumerable<FloatMenuOption> DisablePermitCallShuttleOnWhiteoutMap(
        IEnumerable<FloatMenuOption> options, RoyalTitlePermitWorker_CallShuttle __instance, Map map)
    {
        bool blocked = WhiteoutFlightUtility.IsWhiteoutActive(map);
        foreach (FloatMenuOption option in options)
        {
            if (blocked && !option.Disabled)
            {
                option.action = null;
                option.Label = __instance.def.LabelCap + ": " + "LastAutumn_WhiteoutCannotLand".Translate();
            }
            yield return option;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RoyalTitlePermitWorker_CallShuttle), nameof(RoyalTitlePermitWorker_CallShuttle.GetCaravanGizmos))]
    private static IEnumerable<Gizmo> DisablePermitCaravanShuttleOnWhiteoutTile(
        IEnumerable<Gizmo> gizmos, Pawn pawn)
    {
        bool blocked = pawn?.GetCaravan() is { } caravan &&
                       WhiteoutFlightUtility.FindWhiteoutMapAt(caravan.Tile) != null;
        string reason = blocked ? "LastAutumn_WhiteoutCannotLand".Translate().RawText : null;

        foreach (Gizmo gizmo in gizmos)
        {
            if (blocked && gizmo is Command command && !command.Disabled)
                command.Disable(reason);
            yield return gizmo;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(MapParent), nameof(MapParent.GetShuttleFloatMenuOptions))]
    private static bool DisableMapShuttleLandingOption(MapParent __instance, ref IEnumerable<FloatMenuOption> __result)
    {
        if (__instance == null || !__instance.HasMap || !WhiteoutFlightUtility.IsWhiteoutActive(__instance.Map))
            return true;

        __result = Gen.YieldSingle(new FloatMenuOption(
            "LandInExistingMap".Translate(__instance.Label) + " (" + "LastAutumn_WhiteoutCannotLandShort".Translate() + ")",
            null));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CompLaunchable), nameof(CompLaunchable.ChoseWorldTarget),
        new[]
        {
            typeof(GlobalTargetInfo),
            typeof(PlanetTile),
            typeof(IEnumerable<IThingHolder>),
            typeof(int),
            typeof(Action<PlanetTile, TransportersArrivalAction>),
            typeof(CompLaunchable),
            typeof(float?)
        })]
    private static bool RejectWhiteoutWorldTarget(GlobalTargetInfo target, CompLaunchable launchable, ref bool __result)
    {
        bool isShuttle = launchable == null || WhiteoutFlightUtility.IsShuttleOrBalloon(launchable.parent);
        if (!isShuttle || !target.IsValid || WhiteoutFlightUtility.FindWhiteoutMapAt(target.Tile) == null)
            return true;

        Messages.Message("LastAutumn_WhiteoutCannotLand".Translate(), target,
            MessageTypeDefOf.RejectInput, historical: false);
        __result = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(TravellingTransporters), "Arrived")]
    private static bool HoldAirborneShuttleDuringWhiteout(TravellingTransporters __instance)
    {
        if (!WhiteoutFlightUtility.IsShuttleOrBalloonFlight(__instance))
            return true;

        Map whiteoutMap = WhiteoutFlightUtility.FindWhiteoutMapAt(__instance.destinationTile);
        if (whiteoutMap != null)
        {
            WhiteoutFlightUtility.NotifyFlightHoldingOnce(__instance, whiteoutMap);
            return false;
        }

        WhiteoutFlightUtility.ClearFlightHoldingNotice(__instance);
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(WorldObject), nameof(WorldObject.GetInspectString))]
    private static void HoldingFlightInspectString(WorldObject __instance, ref string __result)
    {
        if (__instance is not TravellingTransporters flight || !WhiteoutFlightUtility.IsHoldingForWhiteout(flight))
            return;

        string note = "LastAutumn_WhiteoutHoldingInFlight".Translate();
        __result = __result.NullOrEmpty() ? note : __result + "\n" + note;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShipJob_Arrive), nameof(ShipJob_Arrive.TryStart))]
    private static bool HoldShipArrivalDuringWhiteout(ShipJob_Arrive __instance, ref bool __result)
    {
        TransportShip ship = __instance?.transportShip;
        if (ship == null || !WhiteoutFlightUtility.IsShuttleOrBalloon(ship.shipThing))
            return true;

        Map targetMap = WhiteoutFlightUtility.ResolveArrivalMap(__instance);
        if (WhiteoutFlightUtility.IsWhiteoutActive(targetMap))
        {
            WhiteoutFlightUtility.NotifyShipHoldingOnce(ship, targetMap);
            __result = false;
            return false;
        }

        WhiteoutFlightUtility.ClearShipHoldingNotice(ship);
        return true;
    }
}
