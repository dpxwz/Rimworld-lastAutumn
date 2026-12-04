using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Caravan), nameof(Caravan.GetGizmos))]
internal static class CaravanRefugeeCampGizmosPatch
{
    static CaravanRefugeeCampGizmosPatch()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(CaravanRefugeeCampGizmosPatch)).Patch();
    }

    private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, Caravan __instance)
    {
        foreach (Gizmo gizmo in gizmos)
            yield return gizmo;

        if (__instance == null || !__instance.Spawned || !__instance.IsPlayerControlled)
            yield break;

        WorldObject_RefugeeCamp campHere = FindCampAt(__instance.Tile);
        if (campHere != null)
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_RefugeeCampTransferGizmo".Translate(),
                defaultDesc = "LastAutumn_RefugeeCampTransferGizmoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("World/LastAutumn/RefugeeCamp", reportFailure: false) ?? BaseContent.BadTex,
                action = () => Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(campHere, __instance))
            };
            yield break;
        }

        AcceptanceReport canEstablish = RefugeeCampUtility.CanEstablishCampAt(__instance.Tile);
        var establish = new Command_Action
        {
            defaultLabel = "LastAutumn_RefugeeCampEstablishGizmo".Translate(),
            defaultDesc = "LastAutumn_RefugeeCampEstablishGizmoDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("World/LastAutumn/RefugeeCamp", reportFailure: false) ?? BaseContent.BadTex,
            action = () =>
            {
                WorldObject_RefugeeCamp camp = RefugeeCampUtility.EstablishEmptyCamp(__instance.Tile, __instance.Faction);
                if (camp == null)
                    return;

                Messages.Message(
                    "LastAutumn_RefugeeCampEstablishedMsg".Translate(camp.Label),
                    camp,
                    MessageTypeDefOf.PositiveEvent);

                Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(camp, __instance));
            }
        };

        if (!canEstablish.Accepted)
            establish.Disable(canEstablish.Reason);

        yield return establish;
    }

    private static WorldObject_RefugeeCamp FindCampAt(PlanetTile tile)
    {
        if (!tile.Valid || Find.WorldObjects == null)
            return null;

        List<WorldObject> objects = Find.WorldObjects.AllWorldObjects;
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i] is WorldObject_RefugeeCamp camp && camp.Spawned && camp.Tile == tile &&
                camp.Faction == Faction.OfPlayer)
            {
                return camp;
            }
        }
        return null;
    }
}

public sealed class CaravanArrivalAction_VisitRefugeeCamp : CaravanArrivalAction
{
    private WorldObject_RefugeeCamp camp;

    public CaravanArrivalAction_VisitRefugeeCamp()
    {
    }

    public CaravanArrivalAction_VisitRefugeeCamp(WorldObject_RefugeeCamp camp)
    {
        this.camp = camp;
    }

    public override string Label => "LastAutumn_RefugeeCampVisitOption".Translate(camp?.Label ?? "");
    public override string ReportString => "LastAutumn_RefugeeCampVisitReport".Translate(camp?.Label ?? "");

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(caravan, destinationTile);
        if (!report)
            return report;
        if (camp != null && camp.Tile != destinationTile)
            return false;
        return CanVisit(caravan, camp);
    }

    public override void Arrived(Caravan caravan)
    {
        if (camp == null || !camp.Spawned || caravan == null || !caravan.Spawned)
            return;

        Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(camp, caravan));
    }

    public static FloatMenuAcceptanceReport CanVisit(Caravan caravan, WorldObject_RefugeeCamp camp)
    {
        if (caravan == null || !caravan.IsPlayerControlled || camp == null || !camp.Spawned ||
            camp.Faction != Faction.OfPlayer)
        {
            return false;
        }
        return true;
    }

    public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan, WorldObject_RefugeeCamp camp)
    {
        return CaravanArrivalActionUtility.GetFloatMenuOptions(
            () => CanVisit(caravan, camp),
            () => new CaravanArrivalAction_VisitRefugeeCamp(camp),
            "LastAutumn_RefugeeCampVisitOption".Translate(camp.Label),
            caravan,
            camp.Tile,
            camp);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref camp, "camp");
    }
}

public sealed class TransportersArrivalAction_SupplyRefugeeCamp : TransportersArrivalAction
{
    private WorldObject_RefugeeCamp camp;

    public override bool GeneratesMap => false;

    public TransportersArrivalAction_SupplyRefugeeCamp()
    {
    }

    public TransportersArrivalAction_SupplyRefugeeCamp(WorldObject_RefugeeCamp camp)
    {
        this.camp = camp;
    }

    public override FloatMenuAcceptanceReport StillValid(IEnumerable<IThingHolder> pods, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(pods, destinationTile);
        if (!report)
            return report;
        if (camp != null && camp.Tile != destinationTile)
            return false;
        return CanSupply(camp);
    }

    public override void Arrived(List<ActiveTransporterInfo> transporters, PlanetTile tile)
    {
        if (camp == null || !camp.Spawned)
        {
            if (TransportersArrivalAction_FormCaravan.CanFormCaravanAt(transporters, tile))
                new TransportersArrivalAction_FormCaravan().Arrived(transporters, tile);
            else
                ClearAllTransporters(transporters);
            return;
        }

        int admittedRefugees = 0;
        int rejectedNonRefugees = 0;
        int overflowRefugees = 0;
        float totalNutrition = 0f;
        float totalCoal = 0f;
        int warehouseStacks = 0;

        for (int i = 0; i < transporters.Count; i++)
        {
            ThingOwner container = transporters[i].innerContainer;
            for (int j = container.Count - 1; j >= 0; j--)
            {
                Thing thing = container[j];
                if (thing == null)
                    continue;

                if (thing is Pawn pawn)
                {
                    if (!RefugeeCampUtility.IsAllowedRefugee(pawn))
                    {
                        rejectedNonRefugees++;
                        continue;
                    }

                    if (camp.RemainingCapacity <= 0)
                    {
                        overflowRefugees++;
                        continue;
                    }

                    if (camp.TryAddRefugee(pawn))
                        admittedRefugees++;
                    continue;
                }

                camp.DepositThing(thing, out float nutrition, out float coal, out bool storedInWarehouse);
                totalNutrition += nutrition;
                totalCoal += coal;
                if (storedInWarehouse)
                    warehouseStacks++;
            }
        }

        // Preserve any rejected/overflow pawns by forming a caravan at the camp's tile.
        bool formedOverflowCaravan = false;
        if (HasAnyContents(transporters))
        {
            if (TransportersArrivalAction_FormCaravan.CanFormCaravanAt(transporters, tile))
            {
                new TransportersArrivalAction_FormCaravan().Arrived(transporters, tile);
                formedOverflowCaravan = true;
            }
            else
            {
                ClearAllTransporters(transporters);
            }
        }

        var parts = new List<string>();
        if (admittedRefugees > 0)
            parts.Add("LastAutumn_RefugeeCampDropSummaryRefugees".Translate(admittedRefugees));
        if (totalNutrition > 0.01f)
            parts.Add("LastAutumn_RefugeeCampDropSummaryFood".Translate(totalNutrition.ToString("0.0")));
        if (totalCoal > 0.01f)
            parts.Add("LastAutumn_RefugeeCampDropSummaryCoal".Translate(totalCoal.ToString("0")));
        if (warehouseStacks > 0)
            parts.Add("LastAutumn_RefugeeCampDropSummaryItems".Translate(warehouseStacks));

        if (parts.Count > 0)
        {
            Messages.Message(
                "LastAutumn_RefugeeCampDropArrivedMsg".Translate(camp.Label, string.Join(", ", parts)),
                camp,
                MessageTypeDefOf.PositiveEvent);
        }

        if (rejectedNonRefugees > 0 || overflowRefugees > 0)
        {
            var warn = new StringBuilder();
            if (rejectedNonRefugees > 0)
                warn.AppendLine("LastAutumn_RefugeeCampDropRejectedNonRefugee".Translate(rejectedNonRefugees));
            if (overflowRefugees > 0)
                warn.AppendLine("LastAutumn_RefugeeCampDropOverflowRefugee".Translate(overflowRefugees, camp.MaxCapacity));
            if (formedOverflowCaravan)
                warn.Append("LastAutumn_RefugeeCampDropFormedCaravan".Translate());

            Messages.Message(warn.ToString().TrimEnd(), camp, MessageTypeDefOf.CautionInput);
        }
    }

    private static bool HasAnyContents(List<ActiveTransporterInfo> transporters)
    {
        for (int i = 0; i < transporters.Count; i++)
        {
            if (transporters[i]?.innerContainer?.Count > 0)
                return true;
        }
        return false;
    }

    private static void ClearAllTransporters(List<ActiveTransporterInfo> transporters)
    {
        for (int i = 0; i < transporters.Count; i++)
            transporters[i]?.innerContainer?.ClearAndDestroyContentsOrPassToWorld();
    }

    public static FloatMenuAcceptanceReport CanSupply(WorldObject_RefugeeCamp camp)
    {
        if (camp == null || !camp.Spawned || camp.Faction != Faction.OfPlayer)
            return false;
        return true;
    }

    public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(
        Action<PlanetTile, TransportersArrivalAction> launchAction,
        IEnumerable<IThingHolder> pods,
        WorldObject_RefugeeCamp camp)
    {
        return TransportersArrivalActionUtility.GetFloatMenuOptions(
            () => CanSupply(camp),
            () => new TransportersArrivalAction_SupplyRefugeeCamp(camp),
            "LastAutumn_RefugeeCampSupplyPodOption".Translate(camp.Label),
            launchAction,
            camp.Tile);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref camp, "camp");
    }
}
