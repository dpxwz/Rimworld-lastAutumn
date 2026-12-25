using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

// Both views sample the same horizontal trajectory. Never use the intended target
// as the destination of a normal shot: a miss must fly past the sound fix.
internal readonly struct RailwayFlight(PlanetTile origin, Vector2 endpoint, float progress, int remaining,
    int number, bool hostile)
{
    internal readonly PlanetTile Origin = origin;
    internal readonly Vector2 End = endpoint;
    internal readonly float Progress = Mathf.Clamp01(progress);
    internal readonly bool Hostile = hostile;
    internal readonly int Number = number;
    internal readonly int Remaining = remaining;
    internal bool Visible => Origin.Valid && Remaining > 0 && End.sqrMagnitude > 0;
    internal Color Tint => Hostile ? new Color(1f, .39f, .24f) : new Color(1f, .87f, .38f);
    internal string Caption => (Hostile ? "▼" : "#") + Number +
        (!Hostile && Progress >= 1f ? "  ↓" : $"  {Remaining / 60f:0.0}s");

    internal static RailwayFlight Pending(PendingRailwayShell shell, RailwayGunUnit source, RailwayGunUnit other, int now)
    {
        PlanetTile from = shell.origin.Valid ? shell.origin : source.Tile;
        int launch = shell.launchTick;
        // Shots saved before the launch tick was recorded still have their impact deadline.
        if (launch < 0)
            launch = shell.impactTick - RailwayBallistics.Solve(shell.charge, shell.elevation).Ticks;
        Vector2 end = shell.guaranteed ? other.PositionFrom(from) : new Vector2(shell.east, shell.north);
        return new RailwayFlight(from, end, (now - launch) / (float)Math.Max(1, shell.impactTick - launch),
            shell.impactTick - now, shell.number, false);
    }

    internal static IEnumerable<RailwayFlight> Active(GameComponent_KingdomRailwayGunBoss boss)
    {
        if (boss?.alpha == null) yield break;
        foreach (var shell in boss.shells)
            yield return Pending(shell, boss.Unit(shell.fromBeta), boss.Unit(!shell.fromBeta), Find.TickManager.TicksGame);

        var def = DefDatabase<ThingDef>.GetNamed("LastAutumn_RailwayIncoming");
        foreach (Map map in Find.Maps)
        {
            if (map != boss.home && map.Parent is not Site_KingdomRailwayGun) continue;
            foreach (Thing t in map.listerThings.ThingsOfDef(def))
                if (t is RailwayGunIncomingShell incoming && incoming.Flight is { Visible: true } flight)
                    yield return flight;
        }
    }

    // Inverse of RailwayGunUnit.Offset, using the same heading convention as PlanetLayer.
    internal Vector3 WorldPoint(float fraction)
    {
        var layer = Origin.Layer;
        Vector3 radial = layer.GetTileCenter(Origin).normalized;
        WorldRendererUtility.GetTangentialVectorFacing(radial * layer.Radius, layer.NorthPolePos,
            out Vector3 north, out Vector3 east);
        return Project(radial, north, east, End * fraction, layer.AverageTileSize / layer.Radius)
            * (layer.Radius + .12f);
    }

    internal static Vector3 Project(Vector3 radial, Vector3 north, Vector3 east, Vector2 offset, float radiansPerTile)
    {
        Vector3 tangent = (north * offset.y + east * offset.x).normalized;
        float arc = offset.magnitude / MetersPerWorldTile * radiansPerTile;
        return radial * Mathf.Cos(arc) + tangent * Mathf.Sin(arc);
    }

    internal Vector2 RadarPoint(PlanetTile observer, float fraction)
    {
        if (observer == Origin) return End * fraction;
        var layer = observer.Layer;
        Vector3 from = layer.GetTileCenter(observer);
        Vector3 point = WorldPoint(fraction);
        // atan2 stays accurate at the end of a salvo when the dot product rounds to 1.
        float arc = Mathf.Atan2(Vector3.Cross(from, point).magnitude, Vector3.Dot(from, point));
        if (arc < 1e-6f) return Vector2.zero;
        float distance = layer.ApproxDistanceInTiles(arc);
        return RailwayBallistics.Axis(layer.GetHeadingFromTo(from, point)) * (distance * MetersPerWorldTile);
    }

    internal void DrawMarker(Vector2 head, Vector2 trail, bool radar)
    {
        if (Event.current.type != EventType.Repaint) return;
        Vector2 direction = (head - trail).normalized;
        if (direction.sqrMagnitude < .1f) direction = new Vector2(0, -1);
        Vector2 side = new(-direction.y, direction.x);
        var color = Tint;
        int size = radar ? 5 : 7;
        if ((head - trail).sqrMagnitude > 1)
        {
            Widgets.DrawLine(trail, head, new Color(0, 0, 0, .75f), 4);
            Widgets.DrawLine(trail, head, color, 2);
        }
        Widgets.DrawBoxSolid(new Rect(head.x - size, head.y - size, size * 2, size * 2), new Color(.08f, .09f, .1f, .9f));
        Widgets.DrawLine(head - direction * size, head + direction * size, color, size);
        Widgets.DrawLine(head + direction * size, head - direction * 2f + side * size, color, 2);
        Widgets.DrawLine(head + direction * size, head - direction * 2f - side * size, color, 2);
        Widgets.DrawBoxSolid(new Rect(head.x - 1.5f, head.y - 1.5f, 3, 3), Color.white);

        var previousFont = Text.Font;
        var previousAnchor = Text.Anchor;
        var previousColor = GUI.color;
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        string caption = Caption;
        float width = Text.CalcSize(caption).x + 10;
        float x = head.x + 9;
        if (x + width > (radar ? 397 : UI.screenWidth)) x = head.x - width - 9;
        float y = head.y - 20 + (Hostile ? Number - 1 : (Number - 1) % 2) * 20;
        if (radar) y = Mathf.Clamp(y, 44, 425);
        var label = new Rect(x, y, width, 19);
        Widgets.DrawBoxSolid(label, new Color(.03f, .06f, .07f, .9f));
        GUI.color = color;
        Widgets.Label(label, caption);
        GUI.color = previousColor;
        Text.Font = previousFont;
        Text.Anchor = previousAnchor;
    }
}
