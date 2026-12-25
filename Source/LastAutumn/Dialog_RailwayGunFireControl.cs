using System;
using RimWorld;
using UnityEngine;
using Verse;
using static LastAutumn.RailwayTuning;

namespace LastAutumn;

public sealed class Dialog_RailwayGunFireControl : Window
{
    private readonly RailwayGunUnit source, target;
    private readonly GameComponent_KingdomRailwayGunBoss boss;
    private Vector2 cardScroll, logScroll, panelScroll;
    private string bearingText, elevationText;
    private bool correction;
    private static readonly Color Paper = new(.75f, .89f, .85f), Mint = new(.36f, .93f, .77f),
        Amber = new(1f, .73f, .31f), Danger = new(1f, .4f, .26f), Grid = new(.16f, .32f, .33f),
        Panel = new(.045f, .095f, .11f);

    public override Vector2 InitialSize => new(1100, 706);
    internal Dialog_RailwayGunFireControl(RailwayGunUnit train)
    {
        source = train;
        boss = GameComponent_KingdomRailwayGunBoss.Instance;
        target = boss.Unit(!train.beta);
        doCloseX = true;
        forcePause = false;
        absorbInputAroundWindow = false;
        preventCameraMotion = false;
        draggable = true;
        bearingText = source.bearing.ToString();
        elevationText = source.elevation.ToString();
    }

    private static void Label(float x, float y, float w, string value, Color color, float h = 25)
    {
        GUI.color = color;
        Widgets.Label(new Rect(x, y, w, h), value);
        GUI.color = Color.white;
    }

    public override void DoWindowContents(Rect rect)
    {
        if (!boss.Active || !source.Ready || !source.HasCrew) { Close(); return; }
        GameFont old = Text.Font;
        var anchor = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleLeft;
        bool scroll = rect.width < 1040 || rect.height < 646;
        if (scroll) Widgets.BeginScrollView(rect, ref panelScroll, new Rect(0, 0, 1042, 646));
        Text.Font = GameFont.Medium;
        Label(4, 0, 690, source.Name + "   /   " + "LA_RG_Open".Translate(), Mint, 34);
        Text.Font = GameFont.Small;
        Label(748, 4, 280, "LA_RG_Card".Translate(), Amber);
        Widgets.DrawBoxSolidWithOutline(new Rect(0, 42, 402, 596), Panel, Grid);
        Widgets.DrawBoxSolidWithOutline(new Rect(412, 42, 316, 596), Panel, Grid);
        Widgets.DrawBoxSolidWithOutline(new Rect(738, 42, 301, 596), Panel, Grid);
        Radar();
        Instruments();
        Card();
        if (scroll) Widgets.EndScrollView();
        Text.Font = old;
        Text.Anchor = anchor;
    }

    private void Radar()
    {
        static Rect Mark(Vector2 p, float size) => new(p.x - size / 2, p.y - size / 2, size, size);
        Vector2 origin = new(201, 246);
        const float scale = 174f / MaximumRange;
        Vector2 Screen(Vector2 p) => origin + new Vector2(p.x, -p.y) * scale;
        Vector2 At(float angle, float radius) => origin + Vector2.Scale(RailwayBallistics.Axis(angle), new Vector2(radius, -radius));
        for (int ring = 1; ring <= 4; ring++)
            for (int i = 0; i < 360; i += 5)
                Widgets.DrawLine(At(i, ring * 43.5f), At(i + 5, ring * 43.5f), Grid, 1);
        Text.Font = GameFont.Tiny;
        for (int i = 0; i < 360; i += 15)
        {
            Widgets.DrawLine(At(i, i % 90 == 0 ? 0 : 169), At(i, 178), Grid, 1);
            if (i % 30 != 0) continue;
            Vector2 p = At(i, 188);
            Label(p.x - 10, p.y - 10, 32, i.ToString("000"), Paper, 20);
        }
        for (int i = 1; i <= 4; i++) Label(205, origin.y - i * 43.5f, 52, $"{35 * i} km", Paper, 18);
        Vector2 Tile(int i) => Screen(RailwayGunUnit.Offset(source.Tile, target.route[i]));
        for (int i = 1; i < target.route.Count; i++) Widgets.DrawLine(Tile(i - 1), Tile(i), Amber, 2);
        foreach (int i in target.sidings) Widgets.DrawBoxSolid(Mark(Tile(i), 7), Amber);
        Widgets.DrawLine(origin, At(source.bearing, 174), Mint, 1);
        Vector2 fix = RailwayGunUnit.Offset(source.Tile, target.Fix);
        Widgets.DrawBoxSolid(Mark(Screen(fix), 10), Danger);
        if (target.Moving)
        {
            int index = target.route.IndexOf(target.Fix);
            int next = index + target.direction;
            if (index >= 0 && next >= 0 && next < target.route.Count)
            {
                Vector2 heading = (Tile(next) - Tile(index)).normalized;
                Vector2 tip = Screen(fix) + heading * 16;
                Vector2 wing = new(-heading.y * 4, heading.x * 4);
                Widgets.DrawLine(Screen(fix), tip, Danger, 2);
                Widgets.DrawLine(tip, tip - heading * 6 + wing, Danger, 2);
                Widgets.DrawLine(tip, tip - heading * 6 - wing, Danger, 2);
            }
        }
        for (int i = Math.Min(8, source.logs.Count) - 1; i >= 0; i--)
        {
            var report = source.logs[i];
            Vector2 mark = Screen(new Vector2(report.east, report.north));
            Vector2 aim = Screen(new Vector2(report.targetEast, report.targetNorth));
            if ((mark - origin).magnitude > 183) continue;
            Color color = i == 0 ? Mint : Paper;
            Widgets.DrawLine(mark, aim, color, 1);
            Widgets.DrawBoxSolid(Mark(mark, 5), color);
            Label(mark.x + 3, mark.y - 18, 40, "#" + report.number, color);
        }
        if (Event.current.type == EventType.Repaint)
            foreach (var flight in RailwayFlight.Active(boss))
            {
                if (flight.Origin.Layer != source.Tile.Layer) continue;
                var head = flight.RadarPoint(source.Tile, flight.Progress);
                var tail = flight.RadarPoint(source.Tile, Mathf.Max(0, flight.Progress - .12f));
                flight.DrawMarker(Screen(head), Screen(tail), true);
            }
        Text.Font = GameFont.Small;
        Label(14, 449, 375, target.Name + "  /  " + (target.Moving ? "LA_RG_Moving" : "LA_RG_Stop").Translate(), Amber);
        Label(14, 478, 375, "LA_RG_Fix".Translate(fix.magnitude.ToString("0"), RailwayBallistics.Bearing(fix).ToString("0.00")), Paper);
        if (source.gun.ShotAge is >= 0 and < 90)
            RailwayGunRendering.DrawDischarge(new Rect(14, 505, 374, 74), source.gun);
        else
        {
            Label(14, 506, 375, "LA_RG_Age".Translate((Find.TickManager.TicksGame - target.fixTick).ToStringTicksToPeriod()), Paper);
            Label(14, 537, 375, target.Moving ? "LA_RG_Speed".Translate() : "LA_RG_Sidings".Translate(), Paper, 42);
        }
        Widgets.CheckboxLabeled(new Rect(14, 590, 370, 32), "LA_RG_Watch".Translate(), ref source.autoWatch);
    }

    private void Instruments()
    {
        const float x = 423, width = 294;
        float temp = source.site.Map.mapTemperature.OutdoorTemp;
        boss.Measurement(source, out float speed, out float wind, out bool precise);
        RailwayTrajectory forecast = RailwayBallistics.Solve(source.charge, source.elevation, source.bearing,
            temp, source.heat, speed, wind);
        Label(x, 48, width, (target.retaliating ? "LA_RG_Under" : "LA_RG_Home").Translate() + "  " +
            target.Countdown, target.retaliating ? Danger : Amber);
        Vector2 dial = new(x + 13, 90);
        Vector2 arrow = Vector2.Scale(RailwayBallistics.Axis(wind), new Vector2(11, -11));
        Vector2 wing = new(-arrow.y * .38f, arrow.x * .38f);
        Widgets.DrawLine(dial - arrow, dial + arrow, Mint, 2);
        Widgets.DrawLine(dial + arrow, dial + arrow * .4f + wing, Mint, 2);
        Widgets.DrawLine(dial + arrow, dial + arrow * .4f - wing, Mint, 2);
        Label(x + 32, 78, width - 32, $"{speed:0.0} m/s   {wind:000.0}°   " + (precise ? "±5% / 5°" : "±12% / 10°"), Mint);
        Label(x, 105, width, "LA_RG_Cold".Translate(temp.ToString("0"), RailwayBallistics.Cold(temp).ToString("P1")), Paper);
        int crew = source.Crew;
        Label(x, 131, width, "LA_RG_Crew".Translate(crew, RailwayBallistics.Efficiency(crew).ToString("P0")), Paper);
        Label(x, 157, width, "LA_RG_Heat".Translate(source.heat.ToString("0"), source.azimuth.ToString("0.0")), Paper);
        Widgets.DrawBoxSolid(new Rect(x, 184, width, 5), Grid);
        Widgets.DrawBoxSolid(new Rect(x, 184, width * source.heat / 100, 5), source.heat > Hot ? Danger : Amber);
        bool busy = source.loadRemaining > 0;
        Widgets.DrawBoxSolid(new Rect(x, 197, width, 5), Grid);
        if (busy) Widgets.DrawBoxSolid(new Rect(x, 197, width * (1 - (float)source.loadRemaining / source.loadTotal), 5), Mint);
        bool enabled = GUI.enabled;
        GUI.enabled = !busy;
        for (int i = 1; i <= 4; i++)
            if (Choice(x + (i - 1) * 74, 217, 70, "LA_RG_Charge".Translate(i), source.charge == i)) source.charge = i;
        for (int i = 0; i < 3; i++)
            if (Choice(x + i * 99, 255, 95, ("LA_RG_" + (RailwayShellKind)i).Translate(), (int)source.kind == i))
                source.kind = (RailwayShellKind)i;
        Dial(301, "LA_RG_Azimuth".Translate(), ref source.bearing, ref bearingText, 0, 359.99f);
        Dial(373, "LA_RG_Elevation".Translate(), ref source.elevation, ref elevationText, 15, 65);
        GUI.enabled = enabled;
        Text.Font = GameFont.Tiny;
        Label(x, 447, width, "LA_RG_Forecast".Translate(forecast.Range.ToString("0"), forecast.Cross.ToString("+0;-0;0"),
            forecast.Spin.ToString("0.00"), (forecast.Ticks / 60f).ToString("0.0")), Paper, 41);
        if (source.lastCharge > 0 && Widgets.ButtonText(new Rect(x, 492, width, 30), "LA_RG_Adjust".Translate()))
            correction = !correction;
        if (correction && source.lastCharge > 0)
        {
            float slope = (RailwayBallistics.Solve(source.lastCharge, source.lastElevation + .1f, temperature: temp).Range -
                RailwayBallistics.Solve(source.lastCharge, source.lastElevation - .1f, temperature: temp).Range) * 5;
            string elevation = Math.Abs(slope) < 10 ? "—" : $"{-source.lastAlong / slope:+0.00;-0.00;0}";
            Label(x, 526, width, $"Δ AZ  {-Mathf.Atan2(source.lastRight, source.lastRange) * Mathf.Rad2Deg:+0.00;-0.00;0}°    Δ EL  {elevation}°", Mint);
        }
        else Label(x, 526, width, "LA_RG_Hint".Translate(), Paper, 38);
        Text.Font = GameFont.Small;
        GUI.enabled = !busy && !source.overheated;
        GUI.color = source.overheated ? Danger : Mint;
        if (Widgets.ButtonText(new Rect(x, 574, width, 50),
                (busy ? "LA_RG_Busy" : source.overheated ? "LA_RG_Cool" : "LA_RG_Fire").Translate()))
            source.terminal.OrderShot();
        GUI.color = Color.white;
        GUI.enabled = enabled;
    }

    private static bool Choice(float x, float y, float w, string text, bool selected)
    {
        GUI.color = selected ? Mint : Color.white;
        bool clicked = Widgets.ButtonText(new Rect(x, y, w, 32), text, active: GUI.enabled);
        GUI.color = Color.white;
        return clicked;
    }

    private static void Dial(float y, string title, ref float value, ref string buffer, float min, float max)
    {
        Label(423, y, 75, title, Paper);
        Widgets.TextFieldNumeric(new Rect(498, y, 78, 28), ref value, ref buffer, min, max);
        float next = value;
        for (int i = 0; i < 4; i++)
        {
            float step = i switch { 0 => -1, 1 => -.1f, 2 => .1f, _ => 1 };
            if (Widgets.ButtonText(new Rect(579 + i * 35, y, 34, 28), step.ToString("+0.#;-0.#"), active: GUI.enabled)) next += step;
        }
        float slide = Widgets.HorizontalSlider(new Rect(423, y + 34, 294, 26), value, min, max, middleAlignment: true);
        if (!GUI.enabled) return;
        if (Math.Abs(slide - value) > .0001f) next = Mathf.Round(slide * 10) / 10;
        if (next == value) return;
        value = Mathf.Clamp(next, min, max);
        buffer = value.ToString("0.##");
    }

    private void Card()
    {
        Text.Font = GameFont.Tiny;
        Label(749, 49, 277, "LA_RG_Columns".Translate(), Mint);
        Widgets.BeginScrollView(new Rect(746, 78, 285, 298), ref cardScroll, new Rect(0, 0, 263, 26 * 24));
        for (int i = 0; i < 26; i++)
        {
            int el = 15 + i * 2;
            int y = i * 24;
            var row = RailwayBallistics.Solve(source.charge, el);
            float step = RailwayBallistics.Solve(source.charge, el + .1f).Range - row.Range;
            if (Math.Abs(source.elevation - el) <= 1) Widgets.DrawBoxSolid(new Rect(0, y, 263, 24), Grid);
            Label(4, y, 40, el + "°", Mint);
            Label(46, y, 60, row.Range.ToString("0"), Paper);
            Label(110, y, 51, row.Seconds.ToString("0.0"), Paper);
            Label(164, y, 49, row.Spin.ToString("0.00") + "°", Paper);
            Label(216, y, 47, step.ToString("+0;-0;0"), Amber);
        }
        Widgets.EndScrollView();
        Text.Font = GameFont.Small;
        Label(749, 388, 276, "LA_RG_Reports".Translate(), Amber);
        Text.Font = GameFont.Tiny;
        Widgets.BeginScrollView(new Rect(746, 420, 285, 206), ref logScroll, new Rect(0, 0, 263, source.logs.Count * 51 + 1));
        for (int i = 0; i < source.logs.Count; i++)
            Label(4, i * 51, 259, source.logs[i].Text, i == 0 ? Mint : Paper, 50);
        Widgets.EndScrollView();
    }
}
