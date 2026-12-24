using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Dialog_RebelIntercept
{
    private void DrawOverview(Rect rect, LastAutumnRebelIntel intel)
    {
        string[] tabs = { $"{T("Live")}  {intel.ActiveCount}", $"{T("Queue")}  {intel.PendingCount}/{LastAutumnRebelIntel.MaxPending}",
            T("History"), $"{T("Book")}  {intel.KnownCodeCount}/{LastAutumnRebelIntel.AllCodebookEntries.Length}" };
        float step = (rect.width + 8) / tabs.Length;
        for (int i = 0; i < tabs.Length; i++)
        {
            Rect tab = new Rect(rect.x + i * step, rect.y, step - 8, 34);
            if (Button(tab, tabs[i], i == (int)page ? TextSuccessColor : TextNormalColor))
            {
                page = (Page)i;
                pageScroll = codebookScroll = Vector2.zero;
            }
        }

        Rect area = Row(rect, 46, rect.height - 46);
        if (page == Page.Book)
        {
            DrawBook(area, intel, null);
            return;
        }
        bool full = page == Page.Live && intel.PendingCount >= LastAutumnRebelIntel.MaxPending;
        Label(Row(area, 0, 30), full ? T("Full") : page == Page.History
            ? "LastAutumn_RebelIntercept_DecryptedCount".Translate(intel.TotalDecryptedCount).ToString()
            : page == Page.Queue ? T("Stored") : T("LiveHelp"), full ? TextWarningColor : TextMutedColor);
        var filter = page == Page.Live ? InterceptStatus.Broadcasting :
            page == Page.Queue ? InterceptStatus.Captured : InterceptStatus.Solved;
        int count = 0;
        foreach (var msg in intel.MessagesList)
            if (msg.Status == filter) count++;
        if (count == 0)
        {
            Label(Row(area, 100, 68), T(page == Page.Live ? "Scanning" : "Empty"), ActiveBlueColor, true);
            return;
        }

        Rect pane = Row(area, 38, area.height - 38);
        Widgets.BeginScrollView(pane, ref pageScroll, new Rect(0, 0, pane.width - 18, count * 88));
        int row = 0;
        foreach (var msg in intel.MessagesList)
        {
            if (msg.Status != filter) continue;
            Rect card = new Rect(0, row++ * 88, pane.width - 18, 80);
            Color accent = msg.Channel == InterceptChannel.CH07 ? TextWarningColor :
                           msg.Channel == InterceptChannel.CH05 ? ActiveBlueColor : TextSuccessColor;
            Widgets.DrawBoxSolidWithOutline(card, PanelBgColor, SubBorderColor);
            Widgets.DrawBoxSolid(new Rect(card.x, card.y, 4, card.height), accent);
            Rect info = card.ContractedBy(14);
            Headline(new Rect(info.x, info.y - 5, info.width - 190, 32), msg.Subject, TextPromptColor);
            string subtitle = msg.Band;
            if (page == Page.Live)
                subtitle += "     /     " + "LastAutumn_RX_Remains".Translate((msg.Expires - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            if (page == Page.History)
                subtitle = $"{msg.Hour:00}:00     /     " +
                    "LastAutumn_RX_Age".Translate((Find.TickManager.TicksGame - msg.Completed).ToStringTicksToPeriod());
            string detail = msg.Title + "    /    " + (page == Page.Queue
                ? $"{T("Decoded")} {msg.ReadCount}/{msg.Words.Count}" : subtitle);
            Label(new Rect(info.x, info.y + 29, info.width - 175, 24), detail, accent);
            Label(new Rect(info.xMax - 160, info.y - 6, 160, 22), $"+{msg.Reward} INTEL", TextWarningColor, true);
            if (!full && Button(new Rect(info.xMax - 160, info.y + 20, 160, 34),
                T(page == Page.Live ? "Listen" : page == Page.Queue ? "Resume" : "Read"), accent))
                Open(msg);
        }
        Widgets.EndScrollView();
    }

    private void DrawBook(Rect area, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        bool ruler = m?.Channel == InterceptChannel.CH02 && m.Status == InterceptStatus.Captured;
        Widgets.DrawBoxSolidWithOutline(area, PanelBgColor, SubBorderColor);
        Rect rect = area.ContractedBy(8);
        var entries = LastAutumnRebelIntel.AllCodebookEntries;
        Label(Row(rect, 0), T("Book") + $"     {intel.KnownCodeCount}/{entries.Length}", TextWarningColor);
        bool compact = m != null;
        if (!compact) Label(Row(rect, 25, 28), T("BookHelp"), TextMutedColor);
        int top = compact ? 32 : 62;
        Rect pane = Row(rect, top, rect.height - top);
        int cols = Mathf.Max(1, Mathf.FloorToInt((pane.width - 18) / 214f));
        float width = (pane.width - 18) / cols;
        const int stride = 36;
        Rect content = new Rect(0, 0, pane.width - 18, stride * ((entries.Length + cols - 1) / cols));
        Widgets.BeginScrollView(pane, ref codebookScroll, content);
        // Put this dispatch's five stamps first, in book order (independent of slip order).
        int position = 0;
        for (int pass = 0; pass < (ruler ? 2 : 1); pass++)
        foreach (var entry in entries)
        {
            bool relevant = ruler && m.Words.Contains(entry.Code);
            if (ruler && relevant != (pass == 0)) continue;
            Rect cell = new Rect((position % cols) * width, position / cols * stride, width - 4, stride - 3);
            position++;
            bool known = intel.IsCodeKnown(entry.Code);
            bool chosen = ruler && entry.Code == m.SelectedWord;
            Widgets.DrawBoxSolidWithOutline(cell, chosen ? BlueBgTint : DeepBoxBgColor, chosen ? ActiveBlueColor : SubBorderColor);
            Rect number = new Rect(cell.x + 5, cell.y, 52, cell.height);
            Label(number, entry.Code, relevant ? ActiveBlueColor : TextWarningColor, true);
            Label(new Rect(number.xMax + 6, cell.y, cell.width - 68, cell.height),
                known ? entry.Label : "····", chosen ? ActiveBlueColor : TextNormalColor);
            if (known) TooltipHandler.TipRegion(cell, entry.Category + " / " + entry.Label);
            if (!ruler || !known) continue;
            Widgets.DrawHighlightIfMouseover(cell);
            if (Widgets.ButtonInvisible(cell))
            {
                m.SelectedWord = entry.Code;
                m.BatchInput = "";
                feedback = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
        }
        Widgets.EndScrollView();
    }

    private void DrawResult(Rect area, RebelInterceptMessage m)
    {
        Widgets.DrawBoxSolidWithOutline(area, PanelBgColor, SubBorderColor);
        Rect rect = area.ContractedBy(14);
        Headline(Row(rect, 0, 32), T("Archived") + $"      +{m.Reward} INTEL", TextSuccessColor);
        string groups = m.Channel == InterceptChannel.CH07
            ? "A   " + m.TapeLine(0) + "      B   " + m.TapeLine(5)
            : m.TapeLine(0);
        Label(Row(rect, 36), $"{m.Title}    /    {m.Hour:00}:00    /    {m.TargetFrequency:F2} MHz", TextMutedColor);
        Label(Row(rect, 65), groups, ActiveBlueColor);
        Widgets.DrawBoxSolidWithOutline(Row(rect, 102, 145), DeepBoxBgColor, TextSuccessColor);
        Label(Row(rect, 102, 145).ContractedBy(14), m.Dispatch, TextPromptColor);
        Widgets.DrawBoxSolid(Row(rect, 262, 1), SubBorderColor);
        Label(Row(rect, 275), T("Learned") + $"   +{m.Learned.Count}", TextWarningColor);
        var lines = new List<string>();
        foreach (string code in m.Learned)
            lines.Add(code + "  " + ("LastAutumn_Codebook_" + code).Translate());
        Label(Row(rect, 305, rect.height - 305), string.Join("     /     ", lines), TextNormalColor);
    }
}
