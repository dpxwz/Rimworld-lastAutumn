using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

public abstract class QuestPart_SupportShuttle : QuestPart
{
    internal Thing shuttle;
    internal Pawn autoloadPassenger;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref shuttle, "shuttle");
        Scribe_References.Look(ref autoloadPassenger, "autoloadPassenger");

        // RimWorld 1.7 does not serialize the eligibility flag set by these two quests.
        if (Scribe.mode == LoadSaveMode.PostLoadInit && shuttle?.TryGetComp<CompShuttle>() is { } comp)
            comp.onlyAcceptHealthy = true;
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class QuestShuttleAutoload
{
    static QuestShuttleAutoload() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(QuestShuttleAutoload)).Patch();

    // Pickups generated before the XML fix still belong to the Kingdom in saved games.
    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.ShowLoadingGizmos), MethodType.Getter)]
    private static void ShowExistingPickupControls(CompShuttle __instance, ref bool __result)
    {
        if (__result || __instance.shipParent is not { ShowGizmos: true, curJob: ShipJob_Wait } ship ||
            __instance.parent.Faction?.def != LastAutumnDefs.Rakinia)
            return;

        foreach (Quest quest in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (quest?.State == QuestState.Ongoing &&
                quest.root?.defName?.StartsWith("LastAutumn_", StringComparison.Ordinal) == true &&
                quest.QuestReserves(ship))
            {
                __result = true;
                return;
            }
        }
    }

    private static QuestPart OptionalPassengers(CompShuttle shuttle)
    {
        if (shuttle.shipParent?.curJob is not ShipJob_Wait || shuttle.IsPlayerShuttle || shuttle.permitShuttle)
            return null;

        foreach (Quest quest in Find.QuestManager.ActiveQuestsListForReading)
        {
            if (quest?.State != QuestState.Ongoing)
                continue;
            if (quest.GetFirstPartOfType<QuestPart_SupportShuttle>() is { } support && support.shuttle == shuttle.parent)
                return support;
            if (quest.GetFirstPartOfType<QuestPart_Snowpiercer>() is { } rescue && rescue.shuttleThing == shuttle.parent)
                return rescue;
        }
        return null;
    }

    // Vanilla hides its toggle if any allowed passenger isn't a mandatory passenger.
    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), "Autoloadable", MethodType.Getter)]
    private static void AllowOptionalPassengers(CompShuttle __instance, ref bool __result)
    {
        if (!__result && OptionalPassengers(__instance) != null)
            __result = true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CompShuttle), nameof(CompShuttle.CompGetGizmosExtra))]
    private static IEnumerable<Gizmo> ConfigureToggle(IEnumerable<Gizmo> gizmos, CompShuttle __instance)
    {
        foreach (Gizmo gizmo in gizmos)
        {
            if (gizmo is Command_Toggle toggle && toggle.defaultLabel == "CommandAutoloadTransporters".Translate() &&
                OptionalPassengers(__instance) is { } part)
            {
                toggle.alsoClickIfOtherInGroupClicked = false;
                if (part is QuestPart_SupportShuttle support)
                {
                    toggle.defaultDesc = "LastAutumn_AutoloadSupportDesc".Translate();
                    Action toggleAutoload = toggle.toggleAction;
                    toggle.toggleAction = () => ToggleSupport(__instance, support, toggleAutoload);
                }
                else
                    toggle.defaultDesc = "LastAutumn_AutoloadRescueDesc".Translate();
            }
            yield return gizmo;
        }
    }

    private static void ToggleSupport(CompShuttle shuttle, QuestPart_SupportShuttle support, Action toggle)
    {
        if (shuttle.Autoload || shuttle.AllRequiredThingsLoaded)
        {
            support.autoloadPassenger = null;
            if (!shuttle.Autoload)
            {
                // The shuttle can unload a passenger automatically after a long wait.
                foreach (Thing thing in shuttle.Transporter.innerContainer)
                    if (thing is Pawn { IsFreeColonist: true } passenger)
                    {
                        support.autoloadPassenger = passenger;
                        break;
                    }
            }
            toggle();
            return;
        }

        // A lending quest specifies a count, never a particular colonist. Let the player
        // choose once and retry that passenger only, even after saving and reloading.
        var options = new List<FloatMenuOption>();
        var transporters = new List<CompTransporter> { shuttle.Transporter };
        foreach (Pawn pawn in TransporterUtility.AllSendablePawns(transporters, shuttle.parent.Map))
        {
            if (CanLend(shuttle, pawn))
                options.Add(new FloatMenuOption(pawn.LabelShortCap, () =>
                {
                    support.autoloadPassenger = pawn;
                    toggle();
                }));
        }
        if (options.Count == 0)
            Messages.Message("LastAutumn_AutoloadNoPassenger".Translate(), shuttle.parent, MessageTypeDefOf.RejectInput);
        else
            Find.WindowStack.Add(new FloatMenu(options));
    }

    private static bool CanLend(CompShuttle shuttle, Pawn pawn) =>
        pawn is { Spawned: true, IsFreeColonist: true } && pawn.Map == shuttle.parent.Map &&
        pawn.DevelopmentalStage.Adult() && shuttle.IsAllowedNow(pawn);

    // Supply an expanded list only during vanilla's loading pass. Launch requirements,
    // quest signals and the saved passenger list must keep using the original list.
    [HarmonyPrefix, HarmonyPatch(typeof(CompShuttle), "CheckAutoload")]
    private static void IncludeOptionalPassengers(CompShuttle __instance, out List<Pawn> __state)
    {
        __state = null;
        if (!__instance.Autoload || !__instance.parent.Spawned || !__instance.Transporter.LoadingInProgressOrReadyToLaunch)
            return;

        List<Pawn> passengers;
        switch (OptionalPassengers(__instance))
        {
            case QuestPart_SupportShuttle support when !__instance.AllRequiredThingsLoaded &&
                                                       CanLend(__instance, support.autoloadPassenger):
                passengers = new List<Pawn>(__instance.requiredPawns) { support.autoloadPassenger };
                break;
            case QuestPart_Snowpiercer rescue:
                passengers = new List<Pawn>(__instance.requiredPawns);
                foreach (Pawn worker in rescue.workers)
                    if (rescue.IsRescuedWorker(worker))
                        passengers.AddUnique(worker);
                break;
            default:
                return;
        }
        __state = __instance.requiredPawns;
        __instance.requiredPawns = passengers;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(CompShuttle), "CheckAutoload")]
    private static void RestoreRequirements(CompShuttle __instance, List<Pawn> __state)
    {
        if (__state != null)
            __instance.requiredPawns = __state;
    }
}
