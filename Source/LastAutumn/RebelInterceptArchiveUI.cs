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
            Label(Row(info, 0), msg.Title + $"     /     +{msg.Reward} INTEL", accent);
            string subtitle = msg.Band;
            if (page == Page.Live)
                subtitle += "     /     " + "LastAutumn_RX_Remains".Translate((msg.Expires - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            if (page == Page.History)
                subtitle = ("LastAutumn_Codebook_" + msg.Words[0]).Translate() + $"     /     {msg.Hour:00}:00     /     " +
                    "LastAutumn_RX_Age".Translate((Find.TickManager.TicksGame - msg.Completed).ToStringTicksToPeriod());
            Label(Row(info, 27), subtitle, TextNormalColor);
            if (!full && Button(new Rect(info.xMax - 160, info.y + 8, 160, 36),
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
        Label(Row(rect, 24, 36), T(ruler ? "PickWord" : "BookHelp"), TextMutedColor, small: true);
        Rect pane = Row(rect, 66, rect.height - 66);
        int cols = Mathf.Max(1, Mathf.FloorToInt((pane.width - 16) / 178f));
        float width = (pane.width - 18) / cols;
        Rect content = new Rect(0, 0, pane.width - 18, 32 * ((entries.Length + cols - 1) / cols));
        Widgets.BeginScrollView(pane, ref codebookScroll, content);
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            Rect cell = new Rect((i % cols) * width, i / cols * 32, width - 4, 28);
            bool known = intel.IsCodeKnown(entry.Code);
            bool chosen = ruler && entry.Code == m.SelectedWord;
            Widgets.DrawBoxSolidWithOutline(cell, chosen ? BlueBgTint : DeepBoxBgColor, chosen ? ActiveBlueColor : SubBorderColor);
            string line = entry.Code + "   " + (known ? entry.Label : "····");
            Rect inner = cell.ContractedBy(4);
            Label(inner, line, known ? TextNormalColor : TextMutedColor, small: true);
            if (known) TooltipHandler.TipRegion(cell, entry.Category + " / " + entry.Label);
            if (!ruler || !known) continue;
            Widgets.DrawHighlightIfMouseover(cell);
            if (Widgets.ButtonInvisible(cell))
            {
                m.SelectedWord = entry.Code;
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
        Label(Row(rect, 0), T("Archived") + $"      +{m.Reward} INTEL", TextSuccessColor);
        string groups = m.Channel == InterceptChannel.CH07
            ? "A   " + m.Stream + "      B   " + string.Join("  ", m.Words.GetRange(5, 5))
            : m.Stream;
        Label(Row(rect, 30), $"{m.Hour:00}:00    /    {m.TargetFrequency:F2} MHz", TextMutedColor);
        Label(Row(rect, 57), groups, ActiveBlueColor, small: true);
        Label(Row(rect, 88, 116), m.Dispatch, TextPromptColor);
        Widgets.DrawBoxSolid(Row(rect, 210, 1), SubBorderColor);
        Label(Row(rect, 224), T("Learned") + $"   +{m.Learned.Count}", TextWarningColor);
        var lines = new List<string>();
        foreach (string code in m.Learned)
            lines.Add(code + "  " + ("LastAutumn_Codebook_" + code).Translate());
        Label(Row(rect, 252, rect.height - 252), string.Join("     /     ", lines), TextNormalColor);
    }
}
