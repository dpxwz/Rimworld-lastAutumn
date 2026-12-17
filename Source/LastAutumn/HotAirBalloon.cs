using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public class Building_HotAirBalloon : Building_PassengerShuttle
{
    public virtual bool Automated => false;

    internal bool Crewed
    {
        get
        {
            if (!Spawned && this.GetCaravan() is Caravan caravan)
                return caravan.PawnsListForReading.Exists(IsCrew);
            foreach (Thing thing in TransporterComp.innerContainer)
                if (thing is Pawn pawn && IsCrew(pawn))
                    return true;
            return false;
        }
    }

    private static bool IsCrew(Pawn pawn) => pawn.IsFreeColonist && !pawn.Dead;

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in BalloonPatches.BuildingGizmos(this))
            yield return gizmo;
        if (Faction == Faction.OfPlayer && Find.Selector.NumSelected == 1)
            yield return CoalCommand(TransporterComp.innerContainer);
    }

    internal Gizmo CoalCommand(IList<Thing> cargo)
    {
        int available = 0;
        foreach (Thing thing in cargo)
            if (thing.def == LastAutumnDefs.LastAutumn_Coal)
                available += thing.stackCount;
        int limit = Mathf.Min(available, Mathf.FloorToInt(MaxFuelLevel - FuelLevel));
        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_BalloonRefuel".Translate(),
            defaultDesc = "LastAutumn_BalloonRefuelDesc".Translate(),
            icon = LastAutumnDefs.LastAutumn_Coal.uiIcon,
            action = () => Find.WindowStack.Add(new Dialog_Slider(
                n => "LastAutumn_BalloonCoal".Translate(n), 1, limit, count =>
                {
                    for (int i = cargo.Count - 1; i >= 0 && count > 0; i--)
                    {
                        Thing coal = cargo[i];
                        if (coal.def != LastAutumnDefs.LastAutumn_Coal || coal.Destroyed)
                            continue;
                        int units = Mathf.Min(count, coal.stackCount);
                        coal.SplitOff(units).Destroy();
                        RefuelableComp.Refuel(units);
                        count -= units;
                    }
                }))
        };
        if (limit <= 0)
            command.Disable("LastAutumn_BalloonCannotRefuel".Translate());
        return command;
    }

    internal bool Allowed(PlanetTile tile, TransportersArrivalAction action)
    {
        if (tile.Layer != Tile.Layer || action == null)
            return false;
        if (action is BalloonCampTrip trip)
            return Spawned && trip.CanDepart(this, tile);
        if (Crewed)
            return true;
        return Automated && action is TransportersArrivalAction_LandInSpecificCell &&
            Find.Maps.Exists(m => m.Tile == tile && m.IsPlayerHome);
    }
}

public sealed class Building_AutomatedBalloon : Building_HotAirBalloon
{
    public override bool Automated => true;
}

public sealed class CompBalloonLaunchable : CompLaunchable
{
    public override AcceptanceReport CanLaunch(float? overrideFuelLevel = null)
    {
        var balloon = (Building_HotAirBalloon)parent;
        if (!balloon.Automated && !balloon.Crewed)
            return "LastAutumn_BalloonNeedsCrew".Translate();
        return base.CanLaunch(overrideFuelLevel);
    }

    public override string CompInspectStringExtra()
    {
        if (parent is Building_HotAirBalloon { Automated: false, Crewed: false })
            return "LastAutumn_BalloonNeedsCrew".Translate();
        return base.CompInspectStringExtra();
    }

    private AcceptanceReport CanLaunchEmpty(Building_AutomatedBalloon balloon)
    {
        if (balloon.Spawned && balloon.Position.Roofed(balloon.Map))
            return "CommandLaunchGroupFailUnderRoof".Translate();
        if (FuelLevel < Props.minFuelCost)
            return "CommandLaunchGroupFailNoFuel".Translate();
        int remaining = Props.cooldownTicks - Find.TickManager.TicksGame + lastLaunchTick;
        if (Props.cooldownTicks > 0 && lastLaunchTick > 0 && remaining > 0)
            return "CommandLaunchGroupCooldown".Translate() + " (" + remaining.ToStringTicksToPeriod() + ")";
        return balloon.ShuttleComp.CanLaunch;
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        foreach (Gizmo gizmo in base.CompGetGizmosExtra())
        {
            // Empty flights have no loading job to create the transporter group.
            if (gizmo is Command_Action command && command.icon == LaunchCommandTex &&
                parent is Building_AutomatedBalloon balloon && !balloon.TransporterComp.LoadingInProgressOrReadyToLaunch)
            {
                AcceptanceReport emptyReport = CanLaunchEmpty(balloon);
                command.Disabled = !emptyReport.Accepted;
                command.disabledReason = emptyReport.Accepted ? null : emptyReport.Reason;
                command.action = () =>
                {
                    TransporterUtility.InitiateLoading(Gen.YieldSingle(balloon.TransporterComp));
                    AcceptanceReport report = CanLaunch();
                    if (report)
                        StartChoosingDestination(TryLaunch);
                    else
                        Messages.Message(report.Reason, MessageTypeDefOf.RejectInput, false);
                };
            }
            yield return gizmo;
        }
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class BalloonPatches
{
    static BalloonPatches() => new Harmony("alan.lastautumn").CreateClassProcessor(typeof(BalloonPatches)).Patch();

    // Skip the Odyssey-specific chemfuel command while retaining standard building controls.
    [HarmonyReversePatch, HarmonyPatch(typeof(Building), nameof(Building.GetGizmos))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static IEnumerable<Gizmo> BuildingGizmos(Building instance) => throw new NotImplementedException();

    [HarmonyPrefix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.HasPilot), MethodType.Getter)]
    private static bool Pilot(CompShuttle __instance, ref bool __result)
    {
        if (__instance.parent is not Building_HotAirBalloon balloon)
            return true;
        __result = balloon.Automated || balloon.Crewed;
        return false;
    }

    // Automated balloons ignore non-whiteout weather launch blocks such as blizzards.
    [HarmonyPrefix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.CanLaunch), MethodType.Getter)]
    private static bool AutomatedBalloonCanLaunch(CompShuttle __instance, ref AcceptanceReport __result)
    {
        if (__instance.parent is not Building_AutomatedBalloon balloon)
            return true;
        if (balloon.Spawned)
        {
            if (WhiteoutFlightUtility.IsWhiteoutActive(balloon.Map))
            {
                __result = "LastAutumn_WhiteoutCannotLaunch".Translate();
                return false;
            }
            foreach (GameCondition activeCondition in balloon.Map.GameConditionManager.ActiveConditions)
                if (activeCondition.def.preventShuttleLaunch)
                {
                    __result = activeCondition.LabelCap;
                    return false;
                }
        }
        __result = true;
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.IsPlayerShuttle), MethodType.Getter)]
    private static void PlayerShuttle(CompShuttle __instance, ref bool __result)
    {
        if (__instance.parent is Building_HotAirBalloon)
            __result = true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompLaunchable), nameof(CompLaunchable.TargetingLabelGetter))]
    private static void CoalLabel(CompLaunchable launchable, ref TaggedString __result)
    {
        if (launchable?.parent is Building_HotAirBalloon && !__result.NullOrEmpty())
            __result = __result.RawText.Replace(ThingDefOf.Chemfuel.label, LastAutumnDefs.LastAutumn_Coal.label);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompLaunchable), "GetTransportersFloatMenuOptionsAt")]
    private static void Options(CompLaunchable __instance, PlanetTile tile,
        Action<PlanetTile, TransportersArrivalAction> launchAction, ref IEnumerable<FloatMenuOption> __result)
    {
        if (__instance.parent is not Building_HotAirBalloon balloon)
            return;
        if (tile.Layer == balloon.Tile.Layer)
        {
            if (balloon.Crewed)
                return;
            if (Find.WorldObjects.WorldObjectAt<WorldObject_RefugeeCamp>(tile) is { } camp &&
                camp.Faction == Faction.OfPlayer)
            {
                __result = BalloonCampTrip.Options(balloon, camp, launchAction);
                return;
            }
            foreach (Map map in Find.Maps)
                if (map.Tile == tile && map.IsPlayerHome)
                {
                    __result = map.Parent.GetShuttleFloatMenuOptions(Gen.YieldSingle(balloon.TransporterComp), launchAction);
                    return;
                }
        }
        __result = Gen.YieldSingle(new FloatMenuOption("LastAutumn_BalloonInvalid".Translate(), null));
    }

    // Recheck at execution because passengers can leave while the target menu is open.
    [HarmonyPrefix, HarmonyPatch(typeof(CompLaunchable), nameof(CompLaunchable.TryLaunch))]
    private static bool MapLaunch(CompLaunchable __instance, PlanetTile destinationTile, TransportersArrivalAction arrivalAction)
        => __instance.parent is not Building_HotAirBalloon balloon || balloon.Allowed(destinationTile, arrivalAction);

    [HarmonyPrefix, HarmonyPatch(typeof(CaravanShuttleUtility), nameof(CaravanShuttleUtility.LaunchShuttle))]
    private static bool CaravanLaunch(Caravan caravan, PlanetTile destinationTile, TransportersArrivalAction arrivalAction)
        => caravan.Shuttle is not Building_HotAirBalloon balloon || balloon.Allowed(destinationTile, arrivalAction);

    [HarmonyPrefix, HarmonyPatch(typeof(Caravan), "GetRefuelGizmo")]
    private static bool Refuel(Caravan __instance, ref Gizmo __result)
    {
        if (__instance.Shuttle is not Building_HotAirBalloon balloon)
            return true;
        __result = balloon.CoalCommand(new List<Thing>(CaravanInventoryUtility.AllInventoryItems(__instance)));
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Caravan), nameof(Caravan.GetGizmos))]
    private static IEnumerable<Gizmo> CaravanCommands(IEnumerable<Gizmo> gizmos, Caravan __instance)
    {
        foreach (Gizmo gizmo in gizmos)
            yield return gizmo;
        if (ModsConfig.OdysseyActive || !__instance.IsPlayerControlled ||
            Find.WorldSelector.NumSelectedObjects != 1 || __instance.Shuttle is not Building_HotAirBalloon balloon)
            yield break;
        var launch = new Command_Action
        {
            defaultLabel = "CommandLaunchGroup".Translate(),
            defaultDesc = "CommandLaunchGroupDesc".Translate(),
            icon = CompLaunchable.LaunchCommandTex,
            action = () => balloon.LaunchableComp.StartChoosingDestination(
                (tile, action) => CaravanShuttleUtility.LaunchShuttle(__instance, tile, action))
        };
        AcceptanceReport report = CaravanShuttleUtility.CanLaunchCaravanShuttle(__instance);
        if (!report)
            launch.Disable(report.Reason);
        yield return launch;
        yield return balloon.CoalCommand(new List<Thing>(CaravanInventoryUtility.AllInventoryItems(__instance)));
    }
}
