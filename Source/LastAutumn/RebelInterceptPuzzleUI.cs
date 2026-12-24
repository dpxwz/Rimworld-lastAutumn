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
    private static readonly string[] DialNames = { "I", "II", "III" };

    private static Rect Column(Rect rect, int i, int count, float gap = 6)
    {
        float pitch = (rect.width + gap) / count;
        return new Rect(rect.x + pitch * i, rect.y, pitch - gap, rect.height);
    }

    private static string Word(string code) => ("LastAutumn_Codebook_" + code).Translate();
    private static string Slot(int i) => (i < 5 ? "A" : "B") + (i % 5 + 1);

    private static string NextMove(RebelInterceptMessage m)
    {
        if (m.Status == InterceptStatus.Broadcasting)
            return "LastAutumn_RX_Tune".Translate(m.Band);
        if (m.Correct) return T("Ready");
        switch (m.Channel)
        {
            case InterceptChannel.CH02:
                string target = m.Stamp(m.RequestedStamp);
                if (m.Hint && (m.SelectedWord != target || m.Cursor != m.RequestedStamp))
                    return "LastAutumn_RX_StampHint".Translate(target, m.RequestedStamp + 1);
                if (m.SelectedWord != target) return "LastAutumn_RX_Choose".Translate(Word(target));
                if (m.Cursor != m.RequestedStamp) return "LastAutumn_RX_Slide".Translate(target);
                return "LastAutumn_RX_Aligned".Translate(m.Batch(m.Cursor));
            case InterceptChannel.CH05:
                for (int i = 0; i < 3; i++)
                    if (m.Wheels[i] != m.Tags[4 + i] && !m.Hint)
                        return "LastAutumn_RX_Turn".Translate(DialNames[i], m.Tags[4 + i], i + 1);
                if (m.Wired(0) && m.Wired(1))
                    return "LastAutumn_RX_DialHint".Translate(m.Tags[4], m.Tags[5], m.Tags[6]);
                int pair = m.Wired(0) ? 1 : 0;
                if (m.Cables.Count == 4) return T("Unplug");
                if (m.Hint) return "LastAutumn_RX_WireHint".Translate(m.Tags[2 * pair], m.Tags[2 * pair + 1]);
                if (m.Socket >= 0) return "LastAutumn_RX_Socket".Translate(m.Socket);
                return "LastAutumn_RX_Connect".Translate(pair + 1, pair + 4);
            default:
                int iSlot = m.Cursor;
                if (m.Hint)
                {
                    int i = 0;
                    while (i < 10 && m.Revealed(i)) i++;
                    if (i < 10) return "LastAutumn_RX_PairHint".Translate(Slot(i), m.Route(i));
                }
                if (m.Tiles[iSlot] >= 0 || !m.Tiles.Contains(-1)) return T("RetryTile");
                if (iSlot % 5 == 0) return "LastAutumn_RX_Start".Translate(Slot(iSlot), m.Node(iSlot).ToString());
                int mate = iSlot < 5 ? iSlot + 5 : iSlot - 5;
                if (m.Revealed(mate)) return "LastAutumn_RX_Mate".Translate(Slot(iSlot), m.Seal(mate));
                return "LastAutumn_RX_Follow".Translate(Slot(iSlot));
        }
    }

    private void DrawLeads(Rect rect, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        // The briefing and the current action remain visible when the operator scrolls the dictionary.
        float questionHeight = Mathf.Max(52, Text.CalcHeight(m.Question, rect.width - 24) + 4);
        Rect briefing = Row(rect, 0, questionHeight + 42);
        Widgets.DrawBoxSolidWithOutline(briefing, PanelBgColor, SubBorderColor);
        Rect inner = briefing.ContractedBy(10);
        Label(Row(inner, 0), T("Brief") + $"      +{m.Reward} INTEL", TextWarningColor);
        Label(Row(inner, 24, questionHeight), m.Question, TextPromptColor);

        string move = NextMove(m);
        float h = Mathf.Max(54, Text.CalcHeight(move, rect.width - 24) + 6);
        Rect action = Row(rect, briefing.height + 8, h + 42);
        Color accent = m.Status == InterceptStatus.Captured && m.Correct ? TextSuccessColor : ActiveBlueColor;
        Widgets.DrawBoxSolidWithOutline(action, BlueBgTint, accent);
        inner = action.ContractedBy(10);
        Label(Row(inner, 0), feedback ?? T("Next"), feedback == null ? accent : TextRedColor);
        Label(Row(inner, 24, h), move, TextPromptColor);
        float y = action.yMax - rect.y + 10;
        DrawBook(Row(rect, y, rect.height - y), intel, m);
    }

    private void DrawActions(Rect rect, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        float side = Mathf.Min(166, rect.width * 0.18f);
        if (Button(new Rect(rect.x, rect.y, side, rect.height), T("Overview"), ActiveBlueColor))
        {
            ShowOverview();
            return;
        }
        if (Button(new Rect(rect.xMax - 94, rect.y, 94, rect.height), "LastAutumn_KingdomRadioEnd".Translate(), TextNormalColor))
        {
            Close();
            return;
        }

        Rect middle = new Rect(rect.x + side + 10, rect.y, rect.width - side - 114, rect.height);
        if (m.Status != InterceptStatus.Captured)
        {
            Label(middle, m.Solved ? T("Archived") : m.Title + "    /    " + m.Band, TextMutedColor, true);
            return;
        }
        bool costs = Current.Game.GetComponent<LastAutumnConcealment>()?.Enabled == true;
        if (Button(Column(middle, 0, 3), T("Reset"), TextNormalColor))
        {
            m.ResetBoard();
            feedback = null;
        }
        if (Button(Column(middle, 1, 3), T(m.Hint ? "Guided" : "Hint") + (m.Hint || !costs ? "" : " (-2%)"), TextWarningColor))
        {
            if (!m.Hint) LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.HintCost);
            m.Hint = true;
            feedback = null;
        }
        Rect submit = Column(middle, 2, 3);
        string verify = T("Submit") + (!m.Correct && costs ? "  (-2%)" : "");
        TooltipHandler.TipRegion(submit, T("Attempts"));
        if (Button(submit, verify, m.Correct ? TextSuccessColor : TextNormalColor))
        {
            if (intel.Complete(m))
            {
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                feedback = null;
                page = Page.History;
                bodyScroll = codebookScroll = Vector2.zero;
            }
            else
            {
                LastAutumnRebelIntel.DrainConcealment(LastAutumnRebelIntel.ErrorCost);
                feedback = T("Rejected") + (costs ? " (-2%)" : "");
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
            }
        }
    }

    private void DrawPuzzle(Rect rect, RebelInterceptMessage m)
    {
        bool dual = m.Channel == InterceptChannel.CH07;
        Rect header = Row(rect, 0, 32);
        Widgets.DrawBoxSolidWithOutline(header, PanelBgColor, SubBorderColor);
        Rect meta = new Rect(rect.x + 10, rect.y, rect.width - 144, 32);
        Label(meta, Fit(meta, $"{m.Title}   /   {m.TargetFrequency:F2} MHz   /   {m.TargetMode}"), TextWarningColor);
        Label(new Rect(rect.xMax - 132, rect.y, 128, 32), $"{T("Decoded")}  {m.ReadCount} / {m.Words.Count}", TextSuccessColor, true);

        float extra = rect.height - 456;
        float groupHeight = (dual ? 166 : 112) + extra * 0.25f;
        Rect groups = Row(rect, 40, groupHeight);
        if (dual) DrawDoubleTape(groups, m);
        else DrawTape(groups, m);

        float previewHeight = (dual ? 94 : 78) + extra * 0.25f;
        Rect preview = new Rect(rect.x, groups.yMax + 8, rect.width, previewHeight);
        Widgets.DrawBoxSolidWithOutline(preview, m.Correct ? SuccessBgTint : DeepBoxBgColor, m.Correct ? TextSuccessColor : SubBorderColor);
        Rect title = new Rect(preview.x, preview.y, 86, preview.height);
        Label(title, T("Preview"), TextSuccessColor, true);
        Widgets.DrawBoxSolid(new Rect(title.xMax, title.y + 9, 1, title.height - 18), SubBorderColor);
        Rect body = new Rect(title.xMax + 10, preview.y + 2, preview.width - 105, preview.height - 4);
        string copy = m.Translation;
        Label(body, copy, TextPromptColor);
        TooltipHandler.TipRegion(body, copy);

        Rect board = new Rect(rect.x, preview.yMax + 8, rect.width, rect.yMax - preview.yMax - 8);
        switch (m.Channel)
        {
            case InterceptChannel.CH02: DrawRuler(board, m); break;
            case InterceptChannel.CH05: DrawMachine(board, m); break;
            default: DrawTray(board, m); break;
        }
    }

    private static string Fit(Rect rect, string value)
    {
        float width = rect.width - 8;
        if (Text.CalcSize(value).x <= width) return value;
        TooltipHandler.TipRegion(rect, value);
        return value.Truncate(width);
    }

    private void DrawTape(Rect rect, RebelInterceptMessage m)
    {
        bool ruler = m.Channel == InterceptChannel.CH02;
        for (int i = 0; i < 5; i++)
        {
            Rect card = Column(rect, i, 5);
            bool cursor = ruler && m.Cursor == i;
            bool revealed = m.Revealed(i);
            Color outline = cursor ? ActiveBlueColor : revealed ? TextSuccessColor : SubBorderColor;
            Widgets.DrawBoxSolidWithOutline(card, revealed ? SuccessBgTint : cursor ? BlueBgTint : PanelBgColor, outline, cursor ? 2 : 1);
            string code = ruler ? m.Stamp(i) : "";
            string source = ruler ? (cursor ? T("Slider") : T("Group")) + " " + (i + 1)
                : i < 3 ? T("Dial") + " " + DialNames[i] : T("Lead") + " " + (i - 2);
            Label(Row(card, 3), ruler ? source : $"[{i + 1}]  {source}", cursor ? ActiveBlueColor : TextMutedColor, true);
            Label(Row(card, 26), T("Raw") + "  " + m.Tape[i], TextPromptColor, true);
            string restored = ruler ? code : i switch
            {
                0 => Word(m.Words[1]),
                1 => $"{m.Hour:00}:00",
                2 => Word(m.Words[0]),
                _ => T((i == 3 ? "Order" : "Detail") + m.Template)
            };
            Rect result = Row(card, card.height * 0.46f, 32);
            if (revealed) Headline(result, Fit(result, restored), TextSuccessColor, true);
            else Label(result, "—  —  —", TextMutedColor, true);
            string meaning = ruler ? (revealed ? Word(code) : T("Locked")) : T("Field" + i);
            Label(Row(card, card.height - 30, 28), Fit(card, meaning), revealed ? TextSuccessColor : TextMutedColor, true);
            if (!ruler) continue;
            Widgets.DrawHighlightIfMouseover(card);
            if (Widgets.ButtonInvisible(card)) { m.Cursor = i; feedback = null; }
        }
    }

    private static Rect Instrument(Rect panel, string title, Color color)
    {
        Widgets.DrawBoxSolidWithOutline(panel, PanelBgColor, SubBorderColor);
        Rect inner = panel.ContractedBy(10);
        Label(Row(inner, 0), title, color);
        Widgets.DrawBoxSolid(Row(inner, 30, 1), SubBorderColor);
        return Row(inner, 38, inner.height - 38);
    }

    private void DrawRuler(Rect rect, RebelInterceptMessage m)
    {
        Rect left = Instrument(Column(rect, 0, 2, 10), T("Ruler"), ActiveBlueColor);
        Rect right = Instrument(Column(rect, 1, 2, 10), T("Batch"), TextWarningColor);
        string target = m.Stamp(m.RequestedStamp);
        Label(Row(left, 0), T("Stamp") + "    " + Word(target), TextPromptColor);
        bool aligned = m.SelectedWord == m.Stamp(m.Cursor);
        Label(Row(left, 30), T("Chosen") + "    " + (m.SelectedWord.Length == 0 ? "—" : m.SelectedWord + "   " + Word(m.SelectedWord)),
            aligned ? TextSuccessColor : TextNormalColor);
        int slot = Mathf.RoundToInt(Widgets.HorizontalSlider(Row(left, left.height - 82, 28), m.Cursor, 0, 4, middleAlignment: true));
        if (slot != m.Cursor) { m.Cursor = slot; feedback = null; aligned = m.SelectedWord == m.Stamp(slot); }
        Label(Row(left, left.height - 46, 42), $"{T("Group")} {m.Cursor + 1}    /    {m.Tape[m.Cursor]}",
            ActiveBlueColor, true);
        Headline(Row(right, 0, 32), m.BatchInput.Length > 0 ? m.BatchInput : "K-····", TextWarningColor, true);
        Rect copy = Row(right, 42, 36);
        if (aligned)
        {
            if (Button(copy, T("Copy") + "  " + m.Batch(m.Cursor), TextSuccessColor))
            {
                m.BatchInput = m.Batch(m.Cursor);
                feedback = null;
            }
        }
        else Label(copy, T("AwaitStamp"), TextMutedColor, true);
        Rect receipt = Row(right, right.height - 55, 54);
        if (!m.Manifest) Label(receipt, T("AskManifest"), TextMutedColor);
        else if (Button(receipt, T("Receipt") + "  " + m.Batch(m.RequestedStamp), TextSuccessColor))
        {
            m.BatchInput = m.Batch(m.RequestedStamp);
            feedback = null;
        }
    }

    private void DrawMachine(Rect rect, RebelInterceptMessage m)
    {
        Rect dials = Instrument(Column(rect, 0, 2, 10), T("Dials"), ActiveBlueColor);
        Rect leads = Instrument(Column(rect, 1, 2, 10), T("Jacks"), TextWarningColor);
        for (int i = 0; i < 3; i++)
        {
            Rect box = Column(dials, i, 3);
            bool matched = m.Wheels[i] == m.Tags[4 + i];
            Color color = matched ? TextSuccessColor : TextWarningColor;
            Label(Row(box, 0), $"{DialNames[i]}   >   {m.Tags[4 + i]}", color, true);
            float lift = (i == turnedWheel || i == turnedWheel + 1)
                ? 5 * Mathf.Clamp01(1 - (Time.realtimeSinceStartup - turnTime) * 6) : 0;
            float y = (dials.height - 144) * 0.5f + 28;
            Rect digit = Row(box, y + 29, 36);
            Widgets.DrawBoxSolidWithOutline(digit, matched ? SuccessBgTint : DeepBoxBgColor, color);
            Headline(Row(digit, -lift, 36), m.Wheels[i].ToString(), color, true);
            for (int delta = -1; delta <= 1; delta += 2)
            {
                if (!Button(Row(box, delta == 1 ? y : y + 66, 28), delta == 1 ? "▲" : "▼", TextNormalColor)) continue;
                m.Turn(i, delta);
                turnTime = Time.realtimeSinceStartup;
                turnedWheel = i;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                feedback = null;
            }
        }
        Label(Row(dials, dials.height - 26, 26), T("Gear"), TextMutedColor, true);
        float pitch = leads.width / 10;
        float jackY = leads.height - 66;
        for (int p = 0; p < 2; p++)
        {
            int a = m.Tags[p * 2], b = m.Tags[p * 2 + 1];
            string state = m.Wired(p) ? T("Linked") : T("Lead") + " " + (p + 1);
            Label(Row(leads, p * 25), $"{state}     {T("Sum")} {a + b}     /     {T("Gap")} {Math.Abs(a - b)}",
                m.Wired(p) ? TextSuccessColor : TextNormalColor, true);
            if (m.Cables.Count < p * 2 + 2) continue;
            float x1 = leads.x + pitch * (m.Cables[p * 2] + 0.5f);
            float x2 = leads.x + pitch * (m.Cables[p * 2 + 1] + 0.5f);
            float y = leads.y + jackY - 28 + p * 15;
            Color cable = p == 0 ? ActiveBlueColor : TextWarningColor;
            Widgets.DrawLine(new Vector2(x1, leads.y + jackY), new Vector2(x1, y), cable, 3);
            Widgets.DrawLine(new Vector2(x1, y), new Vector2(x2, y), cable, 3);
            Widgets.DrawLine(new Vector2(x2, y), new Vector2(x2, leads.y + jackY), cable, 3);
        }
        for (int i = 0; i < 10; i++)
        {
            Rect jack = new Rect(leads.x + pitch * i + 1, leads.y + jackY, pitch - 2, 34);
            int index = m.Cables.IndexOf(i);
            Color color = m.Socket == i ? TextSuccessColor : index < 0 ? TextNormalColor : index < 2 ? ActiveBlueColor : TextWarningColor;
            if (Button(jack, i.ToString(), color))
            {
                m.Plug(i);
                SoundDefOf.Click.PlayOneShotOnCamera();
                feedback = null;
            }
        }
        Label(Row(leads, leads.height - 26), T("Unwire"), TextMutedColor, true);
    }

    private void DrawDoubleTape(Rect rect, RebelInterceptMessage m)
    {
        string[] fragments = m.Fragments;
        float height = (rect.height - 6) / 2;
        for (int i = 0; i < 10; i++)
        {
            Rect cell = Column(Row(rect, i / 5 * (height + 6), height), i % 5, 5);
            int tile = m.Tiles[i];
            bool selectedCell = m.Cursor == i && tile < 0;
            bool placed = tile >= 0;
            Color tint = !placed ? TextMutedColor : tile == i ? TextSuccessColor : TextRedColor;
            Color row = i < 5 ? ActiveBlueColor : TextWarningColor;
            Widgets.DrawBoxSolidWithOutline(cell, tile == i ? SuccessBgTint : selectedCell ? BlueBgTint : PanelBgColor,
                selectedCell ? row : placed ? tint : SubBorderColor, selectedCell ? 2 : 1);
            Label(Row(cell, 2), $"{Slot(i)}   {T("Raw")} {m.Tape[i]}", row, true);
            string track = placed ? m.Route(tile) : i % 5 == 0 ? $"{m.Node(i)}   >   ?" : "— — —";
            Label(Row(cell, cell.height / 2 - 12), track, TextPromptColor, true);
            string gloss = tile == i && i < fragments.Length ? fragments[i].Trim().TrimEnd('。', '，', '.', ',')
                : placed ? T("Conflict") : selectedCell ? T("Insert") : T("Locked");
            Label(Row(cell, cell.height - 26), Fit(cell, gloss), selectedCell ? row : tint, true);
            Widgets.DrawHighlightIfMouseover(cell);
            if (!Widgets.ButtonInvisible(cell)) continue;
            m.Cursor = i;
            m.Tiles[i] = -1;
            feedback = null;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
        }
    }

    private void DrawTray(Rect rect, RebelInterceptMessage m)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(7);
        Label(Row(inner, 0), T("Tray") + $"     A1 > {m.Node(0)}      B1 > {m.Node(5)}", TextWarningColor);
        Label(Row(inner, 25), Fit(inner, T("PairRules")), TextNormalColor);
        float height = (inner.height - 57) / 2;
        for (int i = 0; i < 10; i++)
        {
            int tile = m.Tags[15 + i];
            Rect cell = Column(Row(inner, 53 + (i / 5) * (height + 4), height), i % 5, 5);
            int slot = m.Tiles.IndexOf(tile);
            if (slot >= 0)
            {
                Widgets.DrawBoxSolid(cell, DeepBoxBgColor);
                Label(cell, Slot(slot), TextMutedColor, true);
                continue;
            }
            if (Button(cell, m.Route(tile), TextNormalColor))
            {
                m.Place(tile);
                feedback = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
        }
    }
}
