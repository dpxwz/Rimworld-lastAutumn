using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class KingdomConvoyOverlay : WorldComponent
{
    private readonly List<Vector3> vertices = new(6);
    private static readonly Color Amber = new(1f, 0.78f, 0.23f);
    private static readonly Color Red = new(1f, 0.32f, 0.22f);
    private static readonly Color Cyan = new(0.3f, 0.93f, 1f);
    private const int CorridorStride = 4;
    private static readonly Color CorridorInk = new(0.02f, 0.1f, 0.05f, 0.95f);
    private static readonly Color CorridorHighlight = new(0.65f, 1f, 0.35f);
    private Material search, report, road, corridor;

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
        if (convoy.Radius > 0)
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
        int stride = precise ? 1 : CorridorStride;
        Material mat = precise ? road ??= Line(new Color(0.67f, 1f, 0.45f))
            : corridor ??= Line(new Color(0.23f, 1f, 0.38f, 0.58f));
        int last = path.Count - 2;
        for (int i = 0; i < last; i += stride)
        {
            Vector3 a = Point(path[i]);
            Vector3 b = Point(path[Mathf.Min(i + stride, last)]);
            GenDraw.DrawWorldLineBetween(a, b, mat, precise ? 1.25f : 18f);
            if (!precise || i % 6 != 0)
                continue;
            Vector3 back = (a - b).normalized * (Find.WorldGrid.AverageTileSize * 0.55f);
            Vector3 wing = Vector3.Cross(b.normalized, back) * 0.7f;
            GenDraw.DrawWorldLineBetween(b, b + back + wing, mat);
            GenDraw.DrawWorldLineBetween(b, b + back - wing, mat);
        }
    }

    // Keep the band on the globe, but size its markings in UI pixels so they
    // remain legible at different zoom levels. Use only the coarse waypoints.
    private static void DrawCorridorMarks(List<PlanetTile> path)
    {
        int last = path.Count - 2;
        Vector2? previous = ScreenPoint(path[0]);
        for (int i = 0; i < last; i += CorridorStride)
        {
            Vector2? next = ScreenPoint(path[Mathf.Min(i + CorridorStride, last)]);
            if (previous is { } a && next is { } b)
                DrawCorridorSegment(a, b);
            previous = next;
        }
    }

    private static void DrawCorridorSegment(Vector2 a, Vector2 b)
    {
        if (Mathf.Max(a.x, b.x) < -12 || Mathf.Min(a.x, b.x) > UI.screenWidth + 12 ||
            Mathf.Max(a.y, b.y) < -12 || Mathf.Min(a.y, b.y) > UI.screenHeight + 12)
            return;

        float length = (b - a).magnitude;
        if (length < 1f) return;
        Vector2 along = (b - a) / length;
        Vector2 wing = new Vector2(-along.y, along.x) * 7f;
        int count = Mathf.Max(1, Mathf.RoundToInt(length / 26f));
        float spacing = length / count;
        for (int i = 0; i < count; i++)
        {
            Vector2 center = a + along * ((i + 0.5f) * spacing);
            if (length >= 54f && i == count / 2)
            {
                Vector2 tip = center + along * 5f;
                Vector2 back = center - along * 4f;
                Widgets.DrawLine(back + wing, tip, CorridorInk, 7f);
                Widgets.DrawLine(back - wing, tip, CorridorInk, 7f);
                Widgets.DrawLine(back + wing, tip, CorridorHighlight, 3.5f);
                Widgets.DrawLine(back - wing, tip, CorridorHighlight, 3.5f);
            }
            else
            {
                Vector2 half = along * (spacing * 0.29f);
                Widgets.DrawLine(center - half - along, center + half + along, CorridorInk, 6f);
                Widgets.DrawLine(center - half, center + half, CorridorHighlight, 3f);
            }
        }
    }

    public override void WorldComponentOnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        var convoy = Visible;
        if (convoy is { corridor: true, itinerary: false })
            DrawCorridorMarks(convoy.route);
        if (Current.ProgramState == ProgramState.Playing && WorldRendererUtility.WorldSelected)
            DrawRailways(true);
        if (convoy == null) return;

        Vector2? searchPos = convoy.Radius > 0 ? ScreenPoint(convoy.SearchCenter) : null;
        Vector2? fixPos = convoy.fix.Valid ? ScreenPoint(convoy.fix) : null;
        // Put the captions on the outside even when both markers project to the same spot.
        bool fixAbove = fixPos?.y < searchPos?.y;
        if (searchPos is { } center)
            IntelLabel(center, "LastAutumn_ConvoySearch".Translate(), Amber, !fixAbove);
        if (fixPos is { } fix)
        {
            string age = (Find.TickManager.TicksGame - convoy.fixTick).ToStringTicksToPeriod();
            IntelLabel(fix, "LastAutumn_ConvoyFix".Translate(age), Cyan, fixAbove);
        }
    }

    private static Vector2? ScreenPoint(PlanetTile tile)
    {
        Vector3 point = Point(tile);
        return WorldRendererUtility.HiddenBehindTerrainNow(point) ? null : GenWorldUI.WorldToUIPosition(point);
    }

    private static void IntelLabel(Vector2 point, string text, Color color, bool above)
    {
        GameFont font = Text.Font;
        TextAnchor anchor = Text.Anchor;
        Color tint = GUI.color;
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        Vector2 size = Text.CalcSize(text) + new Vector2(14f, 3f);
        Rect rect = new(point.x - size.x / 2f, point.y + (above ? -16f - size.y : 16f), size.x, size.y);
        Widgets.DrawBoxSolid(rect, new Color(0.04f, 0.06f, 0.07f, 0.88f));
        GUI.color = color;
        Widgets.Label(rect, text);
        GUI.color = tint;
        Text.Anchor = anchor;
        Text.Font = font;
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
        if (train.radius > 0)
            GenDraw.DrawWorldRadiusRing(train.Fix, train.radius, line);
    }

    private static void Label(PlanetTile tile, string text, Color color, float offset)
    {
        if (ScreenPoint(tile) is not { } pos) return;
        pos.y += offset;
        GenMapUI.DrawThingLabel(pos, text, color);
    }
}
