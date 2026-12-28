using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(Caravan), nameof(Caravan.GetGizmos))]
internal static class ConvoyAmbushCommand
{
    static ConvoyAmbushCommand() =>
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(ConvoyAmbushCommand)).Patch();

    private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, Caravan __instance)
    {
        foreach (Gizmo gizmo in gizmos)
            yield return gizmo;
        if (__instance.IsPlayerControlled && Find.WorldSelector.SingleSelectedObject == __instance &&
            GameComponent_KingdomRailwayGunBoss.Instance?.AmbushCommand(__instance) is { } rail)
            yield return rail;
        if (__instance.IsPlayerControlled && Find.WorldSelector.SingleSelectedObject == __instance &&
            MapComponent_Project144Raid.ActiveBattery?.AmbushProjectTrain(__instance) is { } intercept)
            yield return intercept;
        if (!__instance.IsPlayerControlled || Find.WorldSelector.SingleSelectedObject != __instance ||
            QuestPart_KingdomConvoy.Active is not { } convoy || __instance.Tile.Layer != convoy.Position.Layer)
            yield break;
        yield return new Command_Toggle
        {
            defaultLabel = "LastAutumn_ConvoyWait".Translate(),
            defaultDesc = "LastAutumn_ConvoyWaitDesc".Translate(),
            icon = Settlement.AttackCommand,
            isActive = () => convoy.Waiting(__instance),
            toggleAction = () => convoy.ToggleAmbush(__instance)
        };
    }
}

public sealed class KingdomConvoyOverlay : WorldComponent
{
    private readonly List<Vector3> vertices = new(6);
    private static readonly Color Amber = new(1f, 0.78f, 0.23f);
    private static readonly Color Red = new(1f, 0.32f, 0.22f);
    private static readonly Color Cyan = new(0.3f, 0.93f, 1f);
    private Material search, sighting, report, road, corridor;

    public KingdomConvoyOverlay(World world) : base(world) { }

    private static QuestPart_KingdomConvoy Visible =>
        Current.ProgramState == ProgramState.Playing && WorldRendererUtility.WorldSelected &&
        QuestPart_KingdomConvoy.Active is { } convoy && convoy.Position.Layer.IsSelected ? convoy : null;

    private static Material Line(Color color) =>
        MaterialPool.MatFrom(GenDraw.LineTexPath, ShaderDatabase.WorldOverlayTransparent, color, 3590);

    private static Vector3 Lift(Vector3 v) => v + v.normalized * 0.09f;
    private static Vector3 Point(PlanetTile tile) => Lift(tile.Layer.GetTileCenter(tile));

    public override void WorldComponentUpdate()
    {
        if (Current.ProgramState == ProgramState.Playing && WorldRendererUtility.WorldSelected)
            DrawRailways(false);
        if (Visible is not { } convoy)
            return;

        if (convoy.itinerary || convoy.corridor)
            DrawRoute(convoy);
        if (convoy.fix.Valid)
            Outline(convoy.fix, report ??= Line(Cyan));
        if (convoy.Radius == 0)
            Outline(convoy.Position, sighting ??= Line(Red));
        else
            GenDraw.DrawWorldRadiusRing(convoy.SearchCenter, convoy.Radius, search ??= Line(Amber));
    }

    private void Outline(PlanetTile tile, Material material)
    {
        tile.Layer.GetTileVertices(tile, vertices);
        for (int i = 0; i < vertices.Count; i++)
            GenDraw.DrawWorldLineBetween(Lift(vertices[i]), Lift(vertices[(i + 1) % vertices.Count]), material, 1.1f);
    }

    private void DrawRoute(QuestPart_KingdomConvoy convoy)
    {
        // Keep the plan static. A disappearing tail would give away the current tile.
        List<PlanetTile> path = convoy.route;
        bool precise = convoy.itinerary;
        int stride = precise ? 1 : 4;
        Material mat = precise ? road ??= Line(new Color(0.67f, 1f, 0.45f))
            : corridor ??= Line(new Color(0.67f, 1f, 0.45f, 0.23f));
        int last = path.Count - 2;
        for (int i = 0; i < last; i += stride)
        {
            Vector3 a = Point(path[i]);
            Vector3 b = Point(path[Mathf.Min(i + stride, last)]);
            GenDraw.DrawWorldLineBetween(a, b, mat, precise ? 1.25f : 24f);
            if (i % 6 != 0)
                continue;
            Vector3 back = (a - b).normalized * (Find.WorldGrid.AverageTileSize * 0.55f);
            Vector3 wing = Vector3.Cross(b.normalized, back) * 0.7f;
            GenDraw.DrawWorldLineBetween(b, b + back + wing, mat);
            GenDraw.DrawWorldLineBetween(b, b + back - wing, mat);
        }
    }

    public override void WorldComponentOnGUI()
    {
        if (Event.current.type == EventType.Repaint && Current.ProgramState == ProgramState.Playing &&
            WorldRendererUtility.WorldSelected)
            DrawRailways(true);
        if (Event.current.type != EventType.Repaint || Visible is not { } convoy)
            return;
        bool seen = convoy.Radius == 0;
        Label(convoy.SearchCenter, seen ? "LastAutumn_ConvoySighted".Translate() :
            "LastAutumn_ConvoySearch".Translate(), seen ? Red : Amber, -28f);
        if (convoy.fix.Valid)
        {
            string age = (Find.TickManager.TicksGame - convoy.fixTick).ToStringTicksToPeriod();
            Label(convoy.fix, "LastAutumn_ConvoyFix".Translate(age), Cyan, 12f);
        }
    }

    private Material alphaLine, betaLine;

    private void DrawRailways(bool labels)
    {
        var boss = GameComponent_KingdomRailwayGunBoss.Instance;
        if (labels)
            foreach (var flight in RailwayFlight.Active(boss))
            {
                if (!flight.Origin.Layer.IsSelected) continue;
                Vector3 head = flight.WorldPoint(flight.Progress);
                if (WorldRendererUtility.HiddenBehindTerrainNow(head)) continue;
                Vector3 trail = flight.WorldPoint(Mathf.Max(0, flight.Progress - .12f));
                flight.DrawMarker(GenWorldUI.WorldToUIPosition(head), GenWorldUI.WorldToUIPosition(trail), false);
            }
        if (MapComponent_Project144Raid.ActiveBattery?.ProjectTrain is { } nuclear)
            DrawTrain(nuclear, labels);
        if (boss?.Active != true) return;
        foreach (var train in boss.Trains) DrawTrain(train, labels);
    }

    private void DrawTrain(RailwayGunUnit train, bool labels)
    {
        if (!train.Hostile || !train.Tile.Layer.IsSelected)
            return;
        Color color = train.beta || train.Nuclear ? Red : Cyan;
        if (labels)
        {
            string status = train.Moving ? "LA_RG_Moving".Translate() : train.Countdown;
            Label(train.Fix, train.Name + " · " + status, color, -26);
            return;
        }
        Material line = train.beta || train.Nuclear ? betaLine ??= Line(Red) : alphaLine ??= Line(Cyan);
        for (int i = 1; i < train.route.Count; i++)
            GenDraw.DrawWorldLineBetween(Point(train.route[i - 1]), Point(train.route[i]), line, 2);
        foreach (int i in train.sidings)
            Outline(train.route[i], line);
        if (train.radius == 0)
            Outline(train.Tile, sighting ??= Line(Amber));
        else
            GenDraw.DrawWorldRadiusRing(train.Fix, train.radius, line);
    }

    private static void Label(PlanetTile tile, string text, Color color, float offset)
    {
        Vector3 point = Point(tile);
        if (WorldRendererUtility.HiddenBehindTerrainNow(point))
            return;
        Vector2 pos = GenWorldUI.WorldToUIPosition(point);
        pos.y += offset;
        GenMapUI.DrawThingLabel(pos, text, color);
    }
}
