using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Dialog_RebelIntercept
{
    private float turnTime = -1;
    private int turnedWheel;

    private void DrawPuzzle(Rect area, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        Widgets.DrawBoxSolidWithOutline(area, PanelBgColor, SubBorderColor);
        Rect rect = area.ContractedBy(10);
        Label(Row(rect, 0, 48), T("Rules" + m.Channel), TextNormalColor, small: true);
        Rect board = Row(rect, 52, 234);
        string tip;
        switch (m.Channel)
        {
            case InterceptChannel.CH02: tip = DrawRuler(board, intel, m); break;
            case InterceptChannel.CH05: tip = DrawMachine(board, m); break;
            default: tip = DrawPair(board, intel, m); break;
        }
        Label(Row(rect, 290, 54), feedback ?? (m.Hint ? tip : T("Attempts")),
            feedback == null ? (m.Hint ? TextWarningColor : TextMutedColor) : TextRedColor, small: true);

        bool costs = Current.Game.GetComponent<LastAutumnConcealment>()?.Enabled == true;
        float step = (rect.width + 8) / 3;
        Rect control = new Rect(rect.x, rect.yMax - 38, step - 8, 36);
        if (Button(control, T("Reset"), TextNormalColor))
        {
            m.ResetBoard();
            feedback = null;
        }
        control.x += step;
        if (Button(control, T("Hint") + (m.Hint || !costs ? "" : " (-2%)"), TextWarningColor))
        {
            if (!m.Hint) LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.HintCost);
            m.Hint = true;
            feedback = null;
        }
        control.x += step;
        if (Button(control, T("Submit"), TextSuccessColor))
        {
            if (intel.Complete(m))
            {
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                page = Page.History;
            }
            else
            {
                LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.ErrorCost);
                feedback = T("Error") + (costs ? " (-2%)" : "");
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
            }
        }
    }

    private string DrawRuler(Rect rect, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        string target = m.Stamp(m.RequestedStamp);
        string requested = intel.LookupCode(target).DisplayLabel;
        Label(Row(rect, 0, 28), T("Stamp") + "   " + requested, TextWarningColor, true);
        float step = rect.width / 5;
        for (int i = 0; i < 5; i++)
        {
            Rect card = new Rect(rect.x + step * i + 2, rect.y + 36, step - 4, 66);
            bool active = m.Cursor == i;
            string word = m.Stamp(i);
            Widgets.DrawBoxSolidWithOutline(card, active ? BlueBgTint : DeepBoxBgColor, active ? ActiveBlueColor : SubBorderColor);
            Label(Row(card, 6), word.Substring(0, 2) + "·" + word[3], TextNormalColor, true);
            Label(Row(card, 34), active ? m.Batch(i) : "K-····", active ? TextWarningColor : TextMutedColor, true);
            Widgets.DrawHighlightIfMouseover(card);
            if (Widgets.ButtonInvisible(card)) { m.Cursor = i; feedback = null; }
        }
        Rect slider = new Rect(rect.x + step / 2, rect.y + 112, rect.width - step, 22);
        m.Cursor = Mathf.RoundToInt(Widgets.HorizontalSlider(slider, m.Cursor, 0, 4, middleAlignment: true));
        string chosen = m.SelectedWord.Length > 0 ? m.SelectedWord + "  " + intel.LookupCode(m.SelectedWord).DisplayLabel : "—";
        bool aligned = m.SelectedWord == m.Stamp(m.Cursor);
        Label(Row(rect, 140), T("Ruler") + "   " + chosen, aligned ? TextSuccessColor : ActiveBlueColor);
        if (aligned && Button(new Rect(rect.xMax - 166, rect.y + 137, 166, 30), T("Copy"), TextSuccessColor))
        {
            m.BatchInput = m.Batch(m.Cursor);
            feedback = null;
        }
        Widgets.DrawBoxSolid(Row(rect, 177, 1), SubBorderColor);
        Label(Row(rect, 188, 36), T("Batch") + "    " + (m.BatchInput.Length == 0 ? "K-····" : m.BatchInput), TextPromptColor);
        if (m.Manifest && Button(new Rect(rect.xMax - 220, rect.y + 188, 220, 36),
            T("Receipt") + "  " + m.Batch(m.RequestedStamp), TextSuccessColor))
        {
            m.BatchInput = m.Batch(m.RequestedStamp);
            feedback = null;
        }
        return "LastAutumn_RX_StampHint".Translate(target, m.RequestedStamp + 1);
    }

    private string DrawMachine(Rect rect, RebelInterceptMessage m)
    {
        float step = rect.width / 3;
        for (int i = 0; i < 3; i++)
        {
            Rect box = new Rect(rect.x + step * i + 3, rect.y, step - 6, 90);
            bool match = m.Wheels[i] == m.Tags[4 + i];
            Color color = match ? TextSuccessColor : TextWarningColor;
            Widgets.DrawBoxSolidWithOutline(box, DeepBoxBgColor, match ? color : SubBorderColor);
            Label(Row(box, 3), $"{new string('I', i + 1)}   /   {T("Target")} {m.Tags[4 + i]}", color, true, true);
            float lift = (i == turnedWheel || i == turnedWheel + 1)
                ? 6 * Mathf.Clamp01(1 - (Time.realtimeSinceStartup - turnTime) * 6) : 0;
            Label(Row(box, 35 - lift, 32), $"[  {m.Wheels[i]}  ]", color, true);
            for (int delta = -1; delta <= 1; delta += 2)
            {
                Rect button = new Rect(delta < 0 ? box.x + 8 : box.xMax - 44, box.y + 33, 36, 38);
                if (!Button(button, delta < 0 ? "−" : "+", TextNormalColor)) continue;
                m.Turn(i, delta);
                turnTime = Time.realtimeSinceStartup;
                turnedWheel = i;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                feedback = null;
            }
        }

        float pitch = rect.width / 10;
        for (int p = 0; p < 2; p++)
        {
            int a = m.Tags[p * 2], b = m.Tags[p * 2 + 1];
            Rect line = new Rect(rect.x + p * rect.width / 2, rect.y + 100, rect.width / 2, 28);
            Label(line, $"[{p + 1}]   {T("Sum")} {a + b}    /    {T("Gap")} {Math.Abs(a - b)}",
                m.Wired(p) ? TextSuccessColor : TextNormalColor, true);
            if (m.Cables.Count < p * 2 + 2) continue;
            float x1 = rect.x + pitch * (m.Cables[p * 2] + 0.5f);
            float x2 = rect.x + pitch * (m.Cables[p * 2 + 1] + 0.5f);
            float y = rect.y + 140 + p * 19;
            Color cable = p == 0 ? ActiveBlueColor : TextWarningColor;
            Widgets.DrawLine(new Vector2(x1, rect.y + 184), new Vector2(x1, y), cable, 3);
            Widgets.DrawLine(new Vector2(x1, y), new Vector2(x2, y), cable, 3);
            Widgets.DrawLine(new Vector2(x2, y), new Vector2(x2, rect.y + 184), cable, 3);
        }
        for (int i = 0; i < 10; i++)
        {
            Rect jack = new Rect(rect.x + i * pitch + 3, rect.y + 182, pitch - 6, 40);
            int index = m.Cables.IndexOf(i);
            Color color = m.Socket == i ? TextSuccessColor : index < 0 ? TextNormalColor : index < 2 ? ActiveBlueColor : TextWarningColor;
            if (Button(jack, i.ToString(), color))
            {
                m.Plug(i);
                SoundDefOf.Click.PlayOneShotOnCamera();
                feedback = null;
            }
        }
        return "LastAutumn_RX_WireHint".Translate(m.Tags[0], m.Tags[1]);
    }

    private string DrawPair(Rect rect, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        float step = rect.width / 5;
        int matched = 0;
        for (int i = 0; i < 5; i++)
            if (m.Tiles[i] == i && m.Tiles[i + 5] == i + 5) matched++;
        Label(Row(rect, 0), $"A  >  {m.Node(0)}       /       B  >  {m.Node(5)}               {T("Pairs")}  {matched}/5",
            TextWarningColor, true);
        for (int i = 0; i < 20; i++)
        {
            bool tray = i >= 10;
            int tile = tray ? m.Tags[15 + i - 10] : m.Tiles[i];
            float y = 28 + i / 5 * 48 + (tray ? 14 : 0);
            Rect cell = new Rect(rect.x + i % 5 * step + 2, rect.y + y, step - 4, 45);
            if (tray && m.Tiles.Contains(tile)) continue;
            bool selectedCell = !tray && m.Cursor == i;
            Color line = selectedCell ? ActiveBlueColor : SubBorderColor;
            Color ink = tray ? TextNormalColor : tile == i ? TextSuccessColor : tile < 0 ? TextMutedColor : TextWarningColor;
            Widgets.DrawBoxSolidWithOutline(cell, selectedCell ? BlueBgTint : DeepBoxBgColor, line, selectedCell ? 2 : 1);
            if (tile < 0) Label(cell, (i < 5 ? "A" : "B") + (i % 5 + 1), ink, true);
            else
            {
                Label(Row(cell, 2, 20), m.Route(tile), ink, true, true);
                Label(Row(cell, 21, 20), m.TileWord(tile), TextMutedColor, true, true);
                TooltipHandler.TipRegion(cell, intel.LookupCode(m.TileWord(tile)).DisplayLabel);
            }
            Widgets.DrawHighlightIfMouseover(cell);
            if (Widgets.ButtonInvisible(cell))
            {
                if (tray) m.Place(tile);
                else
                {
                    m.Cursor = i;
                    m.Tiles[i] = -1;
                }
                feedback = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
        }
        int missing = 0;
        while (missing < 10 && m.Tiles[missing] == missing) missing++;
        return missing == 10 ? T("Ready") : "LastAutumn_RX_PairHint".Translate(
            (missing < 5 ? "A" : "B") + (missing % 5 + 1), m.Route(missing));
    }
}
