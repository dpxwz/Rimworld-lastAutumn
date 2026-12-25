using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Dialog_RebelIntercept
{
    private InterceptMessage selected;
    private int tab, archivePage;
    private int ch05PeerIndex;
    private int ch00SelectedCol = -1;
    private int codebookFilter;
    private const int PageSize = 20;
    private Vector2 listScroll, workspaceScroll;
    private static string T(string key) => ("LastAutumn_" + key).Translate();

    private static void Line(Rect r, string text, Color color, TextAnchor align = TextAnchor.MiddleLeft)
    {
        GUI.color = color;
        Text.Anchor = align;
        Widgets.Label(r, text);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void ReturnToList()
    {
        tab = LastAutumnRebelIntel.Tab(selected);
        selected = null;
        highGainEnabled = false;
        codebookFilter = 0;
        ch05PeerIndex = 0;
        ch00SelectedCol = -1;
        listScroll = Vector2.zero;
    }

    private void DrawOverview(Rect r, LastAutumnRebelIntel intel)
    {
        float w = r.width / 4;
        for (int i = 0; i < 4; i++)
        {
            GUI.color = i == tab ? ActiveBlueColor : Color.white;
            if (Widgets.ButtonText(new Rect(r.x + i * w, r.y, w - 5, 34), T("Desk" + i) + (i == 3 ? "" : $"  ({intel.Count(i)})")))
            {
                tab = i;
                archivePage = 0;
                listScroll = codebookScroll = Vector2.zero;
            }
        }
        GUI.color = Color.white;
        var area = new Rect(r.x, r.y + 44, r.width, r.height - 84);
        if (intel.TotalDecryptedCount == 0 && intel.ShouldOfferFirstTimeTutorial(2))
        {
            Rect banner = new Rect(area.x, area.y, area.width, 40f);
            Widgets.DrawBoxSolidWithOutline(banner, BlueBgTint, TelemetryCyanColor);
            Text.Font = GameFont.Tiny;
            Line(new Rect(banner.x + 10f, banner.y, banner.width - 256f, banner.height),
                "LastAutumn_Tut_OverviewNewbieBanner".Translate(), TextPromptColor);
            GUI.color = TextSuccessColor;
            if (Widgets.ButtonText(new Rect(banner.xMax - 242f, banner.y + 6f, 154f, 28f),
                "LastAutumn_Tut_OverviewStartCh02".Translate()))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                StartTutorial(2, keepCurrentRealMessage: false);
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                return;
            }
            GUI.color = TextMutedColor;
            if (Widgets.ButtonText(new Rect(banner.xMax - 82f, banner.y + 6f, 74f, 28f),
                "LastAutumn_Tut_DismissPrompt".Translate()))
            {
                SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                intel.DismissTutorialPrompt(2);
            }
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            area.yMin += 48f;
        }

        if (tab == 3) DrawCodebookPanel(area, intel);
        else
        {
            int count = intel.Count(tab);
            int skip = 0;
            if (tab == 2 && count > PageSize)
            {
                int pages = (count + PageSize - 1) / PageSize;
                archivePage = Math.Clamp(archivePage, 0, pages - 1);
                float center = area.center.x;
                if (archivePage > 0 && Widgets.ButtonText(new Rect(center - 150, area.y, 80, 26), T("Newer")))
                {
                    archivePage--;
                    listScroll = Vector2.zero;
                }
                if (archivePage + 1 < pages && Widgets.ButtonText(new Rect(center + 70, area.y, 80, 26), T("Older")))
                {
                    archivePage++;
                    listScroll = Vector2.zero;
                }
                Line(new Rect(center - 64, area.y, 128, 26), $"{archivePage + 1} / {pages}", TextNormalColor, TextAnchor.MiddleCenter);
                area.yMin += 32;
                skip = archivePage * PageSize;
                count = Math.Min(PageSize, count - skip);
            }
            if (count == 0) Line(area, T("Empty" + tab), TextMutedColor, TextAnchor.MiddleCenter);
            float width = area.width - 18;
            Widgets.BeginScrollView(area, ref listScroll, new Rect(0, 0, width, count * 82));
            float y = 0;
            InterceptMessage open = null, discard = null;
            foreach (var p in intel.Packets)
            {
                if (LastAutumnRebelIntel.Tab(p) != tab) continue;
                if (skip > 0) { skip--; continue; }
                if (y >= count * 82) break;
                Color c = !p.Captured ? ActiveBlueColor
                    : p.channel == 0 ? TelemetryCyanColor
                    : p.channel == 7 ? TextRedColor
                    : p.channel == 5 ? TextWarningColor
                    : TextSuccessColor;
                Widgets.DrawBoxSolidWithOutline(new Rect(0, y, width, 74), PanelBgColor, SubBorderColor);
                string title, sub;
                Color subColor = TextNormalColor;
                if (!p.Captured)
                {
                    title = p.DiscoveryName;
                    sub = T("Left") + p.Remaining.ToStringTicksToPeriod() + "    " + "LastAutumn_RecordedBlocks".Translate(p.Recorded);
                }
                else
                {
                    string reward = p.channel == 0
                        ? T("Ch00RewardTag")
                        : p.Solved
                            ? $"+{p.credited} INTEL"
                            : "LastAutumn_RewardCap".Translate(p.RewardIntel).ToString();
                    string extraTag = p.channel == 5 && p.isBait ? "  [" + T("Ch05BaitTag") + "]" : "";
                    title = $"{p.Name}   #{p.InterceptId:000}{extraTag}    {T("Tier" + p.channel)}    {reward}";
                    if (p.Solved)
                    {
                        sub = intel.ReportStatus(p) + "   " + intel.Report(p);
                    }
                    else if (p.channel == 5)
                    {
                        bool cycleSolved = intel.TryGetSolvedCh05Cycle(p.cycleId, out _);
                        string cycleText;
                        if (cycleSolved)
                        {
                            cycleText = "LastAutumn_Ch05CycleSolvedTag".Translate(p.cycleId.ToString("00"));
                            subColor = TextSuccessColor;
                        }
                        else
                        {
                            int rem = intel.Ch05CycleRemainingTicks(p.cycleId);
                            cycleText = rem > 0
                                ? "LastAutumn_Ch05CycleActiveTag".Translate(p.cycleId.ToString("00"), rem.ToStringTicksToPeriod())
                                : "LastAutumn_Ch05CycleExpiredTag".Translate(p.cycleId.ToString("00"));
                        }
                        sub = $"DTG {p.DtgStamp}   {p.Band}   |   {cycleText}";
                    }
                    else
                    {
                        sub = $"DTG {p.DtgStamp}   {p.Band}";
                    }
                }
                Line(new Rect(12, y + 5, width - 220, 29), title, c);
                Text.Font = GameFont.Tiny;
                Line(new Rect(12, y + 33, width - 220, 38), sub, subColor);
                Text.Font = GameFont.Small;
                if (tab == 1 && p.channel != 0 && Widgets.ButtonText(new Rect(width - 205, y + 21, 70, 32), T("Drop"))) discard = p;
                bool full = tab == 0 && intel.Full && p.channel != 0;
                if (Widgets.ButtonText(new Rect(width - 127, y + 21, 116, 32), T(full ? "Full" : "Open" + tab)) && !full) open = p;
                y += 82;
            }
            Widgets.EndScrollView();
            if (discard != null) Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(T("ConfirmDrop"), () => intel.Discard(discard)));
            if (open != null)
            {
                selected = open;
                SyncStageWithActiveMessage();
            }
        }
        float tutBtnW = 228f;
        Line(new Rect(r.x, r.yMax - 34, r.width - tutBtnW - 10f, 32),
            $"{T("Desk1")} {intel.Count(1)}/5      {T("Desk3")} {intel.KnownCodeCount}      " +
            "LastAutumn_RebelIntercept_DecryptedCount".Translate(intel.TotalDecryptedCount), TextMutedColor);

        Rect tutBtnRect = new Rect(r.xMax - tutBtnW, r.yMax - 34, tutBtnW, 30f);
        GUI.color = TelemetryCyanColor;
        if (Widgets.ButtonText(tutBtnRect, "LastAutumn_Tut_OverviewButton".Translate(intel.CompletedTutorialCount)))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            var opts = new List<FloatMenuOption>(3);
            foreach (int ch in new[] { 2, 5, 7 })
            {
                int localCh = ch;
                bool done = intel.IsTutorialCompleted(ch);
                string tag = done ? "  ✓" : "";
                string label = $"LastAutumn_Tut_MenuCh0{ch}".Translate() + tag;
                opts.Add(new FloatMenuOption(label, () => StartTutorial(localCh, keepCurrentRealMessage: false)));
            }
            Find.WindowStack.Add(new FloatMenu(opts));
        }
        GUI.color = Color.white;
    }

    private void DrawFirstTimeTutorialOfferBanner(Rect rect, LastAutumnRebelIntel intel, int channel)
    {
        Widgets.DrawBoxSolidWithOutline(rect, BlueBgTint, TelemetryCyanColor);
        Text.Font = GameFont.Tiny;
        Line(new Rect(rect.x + 8f, rect.y, rect.width - 216f, rect.height),
            "LastAutumn_Tut_FirstTimeBanner".Translate($"CH-0{channel}"), TextPromptColor);
        GUI.color = TextSuccessColor;
        if (Widgets.ButtonText(new Rect(rect.xMax - 204f, rect.y + 6f, 122f, 28f),
            "LastAutumn_Tut_AcceptFirstTime".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            StartTutorial(channel, keepCurrentRealMessage: true);
        }
        GUI.color = TextMutedColor;
        if (Widgets.ButtonText(new Rect(rect.xMax - 76f, rect.y + 6f, 68f, 28f),
            "LastAutumn_Tut_DismissPrompt".Translate()))
        {
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
            intel.DismissTutorialPrompt(channel);
        }
        GUI.color = Color.white;
        Text.Font = GameFont.Small;
    }

    private void DrawTutorialResultStage(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, TextSuccessColor, 2);
        Rect inner = rect.ContractedBy(14f);
        float y = inner.y;

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextSuccessColor;
        Widgets.Label(new Rect(inner.x, y, inner.width * 0.65f, 28f),
            "LastAutumn_Tut_CompleteTitle".Translate($"CH-0{msg.channel}"));

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TelemetryCyanColor;
        Widgets.Label(new Rect(inner.x + inner.width * 0.65f, y, inner.width * 0.35f, 28f),
            "LastAutumn_Tut_OfflineBadge".Translate());
        y += 34f;

        // Operator congratulations speech box
        Rect speechBox = new Rect(inner.x, y, inner.width, 76f);
        Widgets.DrawBoxSolidWithOutline(speechBox, DeepBoxBgColor, TelemetryCyanColor);
        Rect si = speechBox.ContractedBy(10f, 6f);
        Text.Font = GameFont.Tiny;
        Line(new Rect(si.x, si.y, si.width, 18f), "LastAutumn_Tut_SpeakerCallsign".Translate(), TelemetryCyanColor);
        Text.Font = GameFont.Small;
        Line(new Rect(si.x, si.y + 20f, si.width, si.height - 20f),
            $"LastAutumn_Tut_Ch0{msg.channel}_WrapUpSpeech".Translate(), TextPromptColor, TextAnchor.UpperLeft);
        y = speechBox.yMax + 10f;

        // Decoded plaintext preview of the tutorial tape
        float previewH = msg.channel == 7 ? 110f : 72f;
        Rect previewBox = new Rect(inner.x, y, inner.width, previewH);
        Widgets.DrawBoxSolidWithOutline(previewBox, DeepBoxBgColor, TextSuccessColor);
        Rect pi = previewBox.ContractedBy(8f, 6f);
        Text.Font = GameFont.Tiny;
        Line(new Rect(pi.x, pi.y, pi.width, 18f),
            $"{msg.ChannelCode}  DTG {msg.DtgStamp}   " + "LastAutumn_Tut_DecodedSampleLabel".Translate(), TextSuccessColor);
        string FormatRow(IReadOnlyList<string> codes)
        {
            var words = new List<string>(codes.Count);
            foreach (string c in codes) words.Add($"[{c} {ReadGroupInView(intel, c)}]");
            return string.Join("  ", words);
        }
        Line(new Rect(pi.x, pi.y + 20f, pi.width, 38f),
            (msg.channel == 7 ? "A  " : "") + FormatRow(msg.PlainGroups), TextNormalColor, TextAnchor.UpperLeft);
        if (msg.channel == 7)
            Line(new Rect(pi.x, pi.y + 58f, pi.width, 38f),
                "B  " + FormatRow(msg.second), TextNormalColor, TextAnchor.UpperLeft);
        y = previewBox.yMax + 10f;

        // 3 Key takeaways
        Rect tipsBox = new Rect(inner.x, y, inner.width, 130f);
        Widgets.DrawBoxSolidWithOutline(tipsBox, DeepBoxBgColor, SubBorderColor);
        Rect ti = tipsBox.ContractedBy(10f, 6f);
        Text.Font = GameFont.Small;
        Line(new Rect(ti.x, ti.y, ti.width, 22f), "LastAutumn_Tut_TakeawaysTitle".Translate(), TextWarningColor);
        Text.Font = GameFont.Tiny;
        Line(new Rect(ti.x, ti.y + 24f, ti.width, 94f),
            $"LastAutumn_Tut_Ch0{msg.channel}_Takeaways".Translate(), TextNormalColor, TextAnchor.UpperLeft);
        y = tipsBox.yMax + 14f;

        // Action buttons row
        Text.Font = GameFont.Small;
        float bx = inner.x;
        const float btnH = 34f;
        const float gap = 8f;

        if (pausedRealMessage != null)
        {
            float w = 172f;
            GUI.color = TextSuccessColor;
            if (Widgets.ButtonText(new Rect(bx, y, w, btnH), "LastAutumn_Tut_BackToRealDispatch".Translate()))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                ExitTutorial(resumePausedReal: true);
                GUI.color = Color.white;
                return;
            }
            GUI.color = Color.white;
            bx += w + gap;
        }

        int nextCh = msg.channel == 2 ? 5 : msg.channel == 5 ? 7 : 0;
        if (nextCh != 0)
        {
            float w = 176f;
            GUI.color = TelemetryCyanColor;
            if (Widgets.ButtonText(new Rect(bx, y, w, btnH), "LastAutumn_Tut_NextChannelButton".Translate($"CH-0{nextCh}")))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                InterceptMessage saved = pausedRealMessage;
                StartTutorial(nextCh, keepCurrentRealMessage: false);
                pausedRealMessage = saved;
                GUI.color = Color.white;
                return;
            }
            GUI.color = Color.white;
            bx += w + gap;
        }

        float replayW = 118f;
        if (Widgets.ButtonText(new Rect(bx, y, replayW, btnH), "LastAutumn_Tut_BtnReset".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            InterceptMessage saved = pausedRealMessage;
            StartTutorial(msg.channel, keepCurrentRealMessage: false);
            pausedRealMessage = saved;
            return;
        }
        bx += replayW + gap;

        float overviewW = 126f;
        if (Widgets.ButtonText(new Rect(bx, y, overviewW, btnH), T("Overview")))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            ExitTutorial(resumePausedReal: false);
        }
    }

    private void DrawReport(Rect r, InterceptMessage p, LastAutumnRebelIntel intel)
    {
        Text.Font = GameFont.Tiny;
        Widgets.DrawBoxSolidWithOutline(new Rect(r.x, r.y, r.width, 150), DeepBoxBgColor, TextSuccessColor);
        float y = r.y + 6;
        void Row(string text, Color color, float h)
        {
            Line(new Rect(r.x + 8, y, r.width - 16, h), text, color);
            y += h;
        }
        Row($"{p.ChannelCode}  #{p.InterceptId:000}   DTG {p.DtgStamp}    {intel.ReportStatus(p)}", TextSuccessColor, 22);
        string TranslateRow(IReadOnlyList<string> codes)
        {
            var words = new List<string>();
            foreach (string k in codes) words.Add($"[{k} {intel.ReadGroup(k)}]");
            return string.Join("  ", words);
        }
        Row((p.channel == 7 ? "A  " : "") + TranslateRow(p.PlainGroups), TextNormalColor, 52);
        if (p.channel == 7) Row("B  " + TranslateRow(p.second), TextNormalColor, 52);
        y = r.y + 155;
        Text.Font = GameFont.Small;
        Row(T("ReportTitle"), TextWarningColor, 28);
        Row(intel.Report(p), TextNormalColor, 60);
        Row(T("ReportNote"), TextMutedColor, 56);
        Row(T("WatchStatus"), TextMutedColor, 32);
        if (Widgets.ButtonText(new Rect(r.x, y, 180, 32), T("Overview"))) ReturnToList();
        if (intel.Readable(p) < p.GroupTotal)
        {
            Rect request = new Rect(r.x + 190, y, r.width - 190, 32);
            TooltipHandler.TipRegion(request, T("ResearchHelp"));
            if (Widgets.ButtonText(request, "LastAutumn_Research".Translate(LastAutumnRebelIntel.ResearchCost)))
            {
                feedbackIsError = !intel.ResearchArchive(p);
                feedbackText = feedbackIsError ? T("NoIntel") : T("FileUpdated");
            }
        }
        if (!string.IsNullOrEmpty(feedbackText))
            RowFeedback(new Rect(r.x, y + 36, r.width, 36));
    }

    private void RowFeedback(Rect r)
    {
        Widgets.DrawBoxSolidWithOutline(
            r,
            feedbackIsError ? ErrorBgTint : BlueBgTint,
            feedbackIsError ? TextRedColor : ActiveBlueColor);
        Line(r.ContractedBy(6f, 2f), feedbackText, feedbackIsError ? TextRedColor : ActiveBlueColor);
    }

    private string Header(InterceptMessage p, LastAutumnRebelIntel intel)
    {
        if (p.channel == 0)
            return $"[ENG-00] DTG {p.DtgStamp}  {p.TargetFrequency:F2} MHz {p.TargetMode}  {p.Name}";
        if (p.channel == 5)
        {
            if (IsTutorialActive)
                return $"[ART-03] DTG {p.DtgStamp}  GRP 05  " + "LastAutumn_Tut_Ch05CycleTag".Translate();
            int rem = intel.Ch05CycleRemainingTicks(p.cycleId);
            string cycleInfo = rem > 0
                ? "LastAutumn_Ch05HeaderCycleActive".Translate(p.cycleId.ToString("00"), rem.ToStringTicksToPeriod())
                : "LastAutumn_Ch05HeaderCyclePast".Translate(p.cycleId.ToString("00"));
            return $"[ART-03] DTG {p.DtgStamp}  GRP 05  {cycleInfo}";
        }
        return $"[INT-99] DTG {p.DtgStamp}  GRP 05x2  IND V-99  MODE:BURST";
    }

    private void DrawBoard(Rect rect, InterceptMessage p)
    {
        LastAutumnRebelIntel intel = IntelTracker;
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect r = rect.ContractedBy(8);
        Text.Font = GameFont.Tiny;
        Line(new Rect(r.x, r.y, r.width * 0.68f, 22), Header(p, intel), p.channel == 0 ? TelemetryCyanColor : TextNormalColor);
        string badge = p.channel == 5 && p.isBait
            ? T("Badge5") + " · " + T("Ch05BaitTag")
            : T("Badge" + p.channel);
        Line(new Rect(r.x + r.width * 0.68f, r.y, r.width * 0.32f, 22), badge, TextWarningColor, TextAnchor.MiddleRight);

        Rect body = new Rect(r.x, r.y + 24, r.width, r.height - 24);
        if (p.channel == 0)
            DrawInterleaved(body, p, intel);
        else if (p.channel == 5)
            DrawRotors(body, p, intel);
        else
            DrawTwin(body, p, intel);

        Text.Font = GameFont.Small;
    }

    private string HintButton(InterceptMessage p)
    {
        if (p.hintUsed) return T("ReviewHint");
        if (IsTutorialActive) return "LastAutumn_Tut_HintFree".Translate().ToString();
        int price = IntelTracker.HintCost(p);
        return price == 0 ? T("FreeHint") : "LastAutumn_RebelIntercept_HintButton".Translate(price).ToString();
    }

    private string HintText(InterceptMessage p)
    {
        LastAutumnRebelIntel intel = IntelTracker;
        if (p.channel == 0)
            return p.BuildCh00HintText(intel);
        if (p.channel == 2 && p.routeSlip)
            return T(p.Site == "8119" || p.Site == "8120" || p.Site == "0740" || p.Site == "0619" ? "RouteStation" : "RouteField");
        if (p.channel == 2)
            return T(p.Order == "8123" || p.Order == "8124" ? "NightShift" : "DayShift");
        if (p.channel == 5)
        {
            if (p.isBait)
            {
                string firstWheel = InterceptMessage.RotorFirstWheelNames[Math.Clamp(p.rotorOrder, 0, InterceptMessage.RotorFirstWheelNames.Length - 1)];
                return "LastAutumn_Hint5Bait".Translate(firstWheel);
            }
            if (p.ch05FormatClue == 0)
                return p.BuildCh05OriginHint(intel);
            if (p.ch05FormatClue == 1)
            {
                bool station = p.Site == "8119" || p.Site == "8120" || p.Site == "0740" || p.Site == "0619";
                return (station ? "LastAutumn_Hint5SiteStation" : "LastAutumn_Hint5SiteField").Translate(p.SitePosition + 1);
            }
            bool night = p.Order == "8123" || p.Order == "8124";
            return (night ? "LastAutumn_Hint5OrderNight" : "LastAutumn_Hint5OrderDay").Translate(p.OrderPosition + 1);
        }
        return p.BuildCh07HintText(intel);
    }

    private void ShowHint(InterceptMessage p)
    {
        if (IsTutorialActive)
        {
            p.hintUsed = true;
            feedbackIsError = false;
            feedbackText = HintText(p);
            tutorialSession?.OnCh07HintViewed();
            return;
        }
        feedbackIsError = !IntelTracker.RequestHint(p);
        feedbackText = feedbackIsError ? T("NoIntel") : HintText(p);
    }

    private void ArchiveIntercept(InterceptMessage p)
    {
        if (!IntelTracker.TryComplete(p)) return;
        archivePage = 0;
        feedbackText = null;
        stage = InterceptStage.Result;
        SoundDefOf.Tick_High.PlayOneShotOnCamera();
    }

    private void Finish(InterceptMessage p, bool ok)
    {
        if (ok)
        {
            if (IsTutorialActive)
                CompleteTutorialSession(IntelTracker);
            else
                ArchiveIntercept(p);
        }
        else
        {
            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            feedbackIsError = true;
            feedbackText = T("Wrong" + p.channel);
        }
    }

    private static void LookupColors(CodebookLookupResult lk, out Color bg, out Color border, out Color textColor)
    {
        switch (lk.State)
        {
            case CodebookLookupState.Known:
                bg = SuccessBgTint;
                border = TextSuccessColor;
                textColor = TextSuccessColor;
                break;
            case CodebookLookupState.ValidUnknown:
                bg = WarningBgTint;
                border = TextWarningColor;
                textColor = TextWarningColor;
                break;
            default:
                bg = ErrorBgTint;
                border = TextRedColor;
                textColor = TextRedColor;
                break;
        }
    }

    private void SyncCh05DerivedKey(InterceptMessage p, LastAutumnRebelIntel intel)
    {
        if (p.channel != 5 || selectedCribPos < 0 || selectedCribPos >= p.CipherGroups.Count)
            return;
        if (!IsCodeKnownInView(intel, selectedCribCode))
            return;
        string derived = InterceptMessage.DeriveCh05BaseKey(
            p.CipherGroups[selectedCribPos], selectedCribCode, selectedCribPos, p.trialRotorOrder);
        if (derived != "----")
            keyInput = derived;
    }

    private void DrawRotors(Rect r, InterceptMessage p, LastAutumnRebelIntel intel)
    {
        float curY = r.y;

        // Solved-cycle one-click apply banner (real game only)
        if (!IsTutorialActive && intel.TryGetSolvedCh05Cycle(p.cycleId, out SolvedCh05Cycle solvedCycle))
        {
            Rect bannerRect = new Rect(r.x, curY, r.width, 28f);
            Widgets.DrawBoxSolidWithOutline(bannerRect, SuccessBgTint, TextSuccessColor);
            string label = "LastAutumn_Ch05ApplySolvedCycle".Translate(
                p.cycleId.ToString("00"),
                InterceptMessage.RotorOrderNames[Math.Clamp(solvedCycle.rotorOrder, 0, InterceptMessage.RotorOrderNames.Length - 1)],
                solvedCycle.baseKey);
            GUI.color = TextSuccessColor;
            Text.Font = GameFont.Tiny;
            if (Widgets.ButtonText(bannerRect, label))
            {
                p.trialRotorOrder = solvedCycle.rotorOrder;
                keyInput = solvedCycle.baseKey;
                ArchiveIntercept(p);
                GUI.color = Color.white;
                return;
            }
            GUI.color = Color.white;
            curY += 32f;
        }

        // 5 Cipher Group Cards
        float cardH = 108f;
        const float cardGap = 6f;
        float cardW = (r.width - cardGap * (InterceptMessage.GroupCount - 1)) / InterceptMessage.GroupCount;
        bool hasFullKey = keyInput.Length == InterceptMessage.GroupLength;
        int knownCount = 0, validUnknownCount = 0, invalidCount = 0;

        for (int i = 0; i < InterceptMessage.GroupCount; i++)
        {
            Rect cardRect = new Rect(r.x + i * (cardW + cardGap), curY, cardW, cardH);
            bool isSelected = i == selectedCribPos;
            bool isBaitAnchor = p.isBait && i == p.baitPos;
            string cipherGroup = p.CipherGroups[i];
            string decodedGroup = hasFullKey
                ? InterceptMessage.DecryptCh05Group(cipherGroup, i, p.trialRotorOrder, keyInput)
                : "----";

            Color bg = DeepBoxBgColor;
            Color border = isSelected ? ActiveBlueColor : (isBaitAnchor ? TextWarningColor : SubBorderColor);
            Color decColor = TextMutedColor;
            Color statusColor = TextMutedColor;
            string statusLabel = "LastAutumn_RebelIntercept_AwaitingKey".Translate();

            if (hasFullKey)
            {
                CodebookLookupResult lk = LookupCodeInView(intel, decodedGroup);
                LookupColors(lk, out bg, out Color stateBorder, out Color stateText);
                border = isSelected ? ActiveBlueColor : stateBorder;
                decColor = stateText;
                statusColor = stateText;
                statusLabel = lk.DisplayLabel;
                if (lk.IsKnown) knownCount++;
                else if (lk.IsValidUnknown) validUnknownCount++;
                else invalidCount++;
            }

            Widgets.DrawBoxSolidWithOutline(cardRect, bg, border, isSelected ? 2 : 1);
            if (Mouse.IsOver(cardRect))
                Widgets.DrawHighlight(cardRect);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = isSelected ? ActiveBlueColor : (isBaitAnchor ? TextWarningColor : TextMutedColor);
            string slotTitle = isSelected
                ? "LastAutumn_RebelIntercept_GroupAnchorSelected".Translate(i + 1)
                : isBaitAnchor
                    ? "LastAutumn_Ch05GroupBait".Translate(i + 1)
                    : "LastAutumn_RebelIntercept_GroupLabel".Translate(i + 1);
            Widgets.Label(new Rect(cardRect.x + 2f, cardRect.y + 3f, cardRect.width - 4f, 18f), slotTitle);

            GUI.color = TextNormalColor;
            Widgets.Label(
                new Rect(cardRect.x + 2f, cardRect.y + 22f, cardRect.width - 4f, 17f),
                "LastAutumn_RebelIntercept_CipherDigits".Translate(cipherGroup));

            Text.Font = GameFont.Medium;
            GUI.color = decColor;
            Widgets.Label(new Rect(cardRect.x + 2f, cardRect.y + 40f, cardRect.width - 4f, 26f), decodedGroup);

            Text.Font = GameFont.Tiny;
            GUI.color = statusColor;
            Widgets.Label(new Rect(cardRect.x + 3f, cardRect.y + 68f, cardRect.width - 6f, 36f), statusLabel);

            if (Widgets.ButtonInvisible(cardRect))
            {
                selectedCribPos = i;
                feedbackText = null;
                SyncCh05DerivedKey(p, intel);
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                tutorialSession?.OnCardSelected(i);
            }

            if (IsTutorialActive && i == 1 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05Card1))
                RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true);
        }
        curY += cardH + 6f;

        // Same-cycle peer comparison strip
        List<InterceptMessage> peers = IsTutorialActive ? tutorialSession.Ch05Peers : intel.GetSameCycleCh05InboxPeers(p);
        float peerH = peers.Count > 0 ? 46f : 36f;
        Rect peerRect = new Rect(r.x, curY, r.width, peerH);
        Widgets.DrawBoxSolidWithOutline(peerRect, DeepBoxBgColor, SubBorderColor);
        if (peers.Count > 0)
        {
            ch05PeerIndex = ((ch05PeerIndex % peers.Count) + peers.Count) % peers.Count;
            InterceptMessage peer = peers[ch05PeerIndex];
            float labelW = peers.Count > 1 ? 150f : 124f;
            Text.Font = GameFont.Tiny;
            Line(new Rect(peerRect.x + 6f, peerRect.y + 2f, labelW - 6f, 20f),
                "LastAutumn_Ch05PeerHeader".Translate(peer.InterceptId.ToString("000")), ActiveBlueColor);
            if (peers.Count > 1)
            {
                if (Widgets.ButtonText(new Rect(peerRect.x + 6f, peerRect.y + 22f, 84f, 20f),
                    "LastAutumn_Ch05PeerSwitch".Translate(ch05PeerIndex + 1, peers.Count)))
                {
                    ch05PeerIndex = (ch05PeerIndex + 1) % peers.Count;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }
            }
            else
            {
                Line(new Rect(peerRect.x + 6f, peerRect.y + 22f, labelW - 6f, 20f),
                    $"DTG {peer.DtgStamp}", TextMutedColor);
            }

            float miniAreaX = peerRect.x + labelW + 4f;
            float miniGap = 4f;
            float miniW = (peerRect.xMax - miniAreaX - 6f - miniGap * (InterceptMessage.GroupCount - 1)) / InterceptMessage.GroupCount;
            for (int i = 0; i < InterceptMessage.GroupCount; i++)
            {
                Rect cell = new Rect(miniAreaX + i * (miniW + miniGap), peerRect.y + 4f, miniW, peerH - 8f);
                string peerCipher = peer.CipherGroups[i];
                string peerDec = hasFullKey
                    ? InterceptMessage.DecryptCh05Group(peerCipher, i, p.trialRotorOrder, keyInput)
                    : "----";
                Color cBg = PanelBgColor, cBorder = SubBorderColor, cText = TextMutedColor;
                string cLabel = peerCipher;
                if (hasFullKey)
                {
                    CodebookLookupResult lk = LookupCodeInView(intel, peerDec);
                    LookupColors(lk, out cBg, out cBorder, out cText);
                    cLabel = lk.DisplayLabel;
                }
                Widgets.DrawBoxSolidWithOutline(cell, cBg, cBorder);
                Line(new Rect(cell.x + 2f, cell.y + 1f, cell.width - 4f, 17f), peerDec, cText, TextAnchor.MiddleCenter);
                Line(new Rect(cell.x + 2f, cell.y + 18f, cell.width - 4f, 18f), cLabel.Truncate(cell.width - 4f), cText, TextAnchor.MiddleCenter);
                TooltipHandler.TipRegion(cell, $"#{peer.InterceptId:000} #{i + 1} ({peerCipher}) → {peerDec} {cLabel}");
            }
        }
        else
        {
            Text.Font = GameFont.Tiny;
            Line(peerRect.ContractedBy(8f, 2f),
                "LastAutumn_Ch05NoPeerHint".Translate(p.cycleId.ToString("00")), TextMutedColor);
        }
        if (IsTutorialActive && (tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05CardsAndPeer) ||
                                 tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05KeyAndBoards)))
        {
            RebelInterceptTutorialSession.DrawPulseHighlight(peerRect);
        }
        curY += peerH + 8f;

        // Step A (Left) & Step B (Right)
        float toolsH = 204f;
        const float toolGap = 10f;
        float halfW = (r.width - toolGap) * 0.5f;
        Rect leftTool = new Rect(r.x, curY, halfW, toolsH);
        Rect rightTool = new Rect(leftTool.xMax + toolGap, curY, halfW, toolsH);

        // Step A: Rotor Order + Crib Derive + Bombes Sweep
        Widgets.DrawBoxSolidWithOutline(leftTool, DeepBoxBgColor, SubBorderColor);
        Rect li = leftTool.ContractedBy(8f);
        float ly = li.y;
        Text.Font = GameFont.Tiny;
        Line(new Rect(li.x, ly, li.width, 18f), T("StepA"), ActiveBlueColor);
        ly += 20f;

        // 6 Rotor order buttons (2 rows x 3 cols)
        const float rGap = 4f;
        float rBtnW = (li.width - rGap * 2f) / 3f;
        float rBtnH = 26f;
        for (int idx = 0; idx < InterceptMessage.RotorOrderNames.Length; idx++)
        {
            int row = idx / 3;
            int col = idx % 3;
            Rect btn = new Rect(li.x + col * (rBtnW + rGap), ly + row * (rBtnH + 4f), rBtnW, rBtnH);
            bool eliminated = p.IsRotorEliminated(idx);
            bool active = p.trialRotorOrder == idx;

            if (eliminated)
            {
                Widgets.DrawBoxSolidWithOutline(btn, PanelBgColor, SubBorderColor);
                Line(btn, InterceptMessage.RotorOrderNames[idx], new Color(0.36f, 0.40f, 0.44f), TextAnchor.MiddleCenter);
                TooltipHandler.TipRegion(btn, T("Ch05RotorEliminated"));
            }
            else
            {
                GUI.color = active ? ActiveBlueColor : Color.white;
                if (Widgets.ButtonText(btn, InterceptMessage.RotorOrderNames[idx]))
                {
                    if (IsTutorialActive && tutorialSession.BlockCh05RotorSwitchBeforeBombe())
                    {
                        SoundDefOf.ClickReject.PlayOneShotOnCamera();
                        tutorialSession.OnCh05RotorClicked(idx);
                    }
                    else
                    {
                        p.trialRotorOrder = idx;
                        feedbackText = null;
                        SyncCh05DerivedKey(p, intel);
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                        tutorialSession?.OnCh05RotorClicked(idx);
                    }
                }
                if (active)
                {
                    GUI.color = ActiveBlueColor;
                    Widgets.DrawBox(btn, 2);
                }
                if (IsTutorialActive && idx == 2 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05RotorOrder2))
                    RebelInterceptTutorialSession.DrawPulseHighlight(btn, showTag: true);
                GUI.color = Color.white;
            }
        }
        ly += 2 * rBtnH + 10f;

        // Crib dropdown picker
        CodebookLookupResult currentCrib = LookupCodeInView(intel, selectedCribCode);
        string pickerLabel = currentCrib.IsKnown ? $"{selectedCribCode} · {currentCrib.DisplayLabel}" : T("PickCode");
        if (selectedCribPos >= 0) pickerLabel += $" → #{selectedCribPos + 1}";
        if (Widgets.ButtonText(new Rect(li.x, ly, li.width, 26f), pickerLabel))
        {
            var options = new List<FloatMenuOption>();
            for (int i = 0; i < LastAutumnRebelIntel.AllCodebookEntries.Length; i++)
            {
                KingdomCodebookEntry entry = LastAutumnRebelIntel.AllCodebookEntries[i];
                if (!IsCodeKnownInView(intel, entry.Code))
                    continue;
                string localCode = entry.Code;
                options.Add(new FloatMenuOption($"{entry.Code} · {entry.Label}", () =>
                {
                    selectedCribCode = localCode;
                    feedbackText = null;
                    SyncCh05DerivedKey(p, intel);
                    SoundDefOf.Click.PlayOneShotOnCamera();
                    tutorialSession?.OnCodebookTermPicked(localCode);
                }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
        ly += 30f;

        // Derived BaseKey bar + Apply button
        bool cribReady = currentCrib.IsKnown && selectedCribPos >= 0 && selectedCribPos < p.CipherGroups.Count;
        string derivedBase = cribReady
            ? InterceptMessage.DeriveCh05BaseKey(p.CipherGroups[selectedCribPos], selectedCribCode, selectedCribPos, p.trialRotorOrder)
            : "----";
        Rect derBox = new Rect(li.x, ly, li.width, 28f);
        Widgets.DrawBoxSolidWithOutline(derBox, PanelBgColor, SubBorderColor);
        Line(new Rect(derBox.x + 6f, derBox.y, derBox.width - 144f, derBox.height), T("Ch05DerivedBaseKey"), TextMutedColor);
        Text.Font = GameFont.Small;
        Line(new Rect(derBox.xMax - 138f, derBox.y, 56f, derBox.height), derivedBase, TextWarningColor, TextAnchor.MiddleCenter);
        Text.Font = GameFont.Tiny;
        GUI.color = TextSuccessColor;
        if (cribReady && Widgets.ButtonText(new Rect(derBox.xMax - 78f, derBox.y + 2f, 74f, derBox.height - 4f),
            "LastAutumn_RebelIntercept_ApplyKeyButton".Translate()))
        {
            keyInput = derivedBase;
            feedbackText = null;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }
        GUI.color = Color.white;
        ly += 34f;

        // Bombes sweep button or completed status
        Rect sweepRect = new Rect(li.x, ly, li.width, 28f);
        if (!p.screened)
        {
            string sweepLabel = IsTutorialActive
                ? "LastAutumn_Tut_BombeFree".Translate().ToString()
                : "LastAutumn_Sweep".Translate(LastAutumnRebelIntel.SweepCost).ToString();
            if (Widgets.ButtonText(sweepRect, sweepLabel))
            {
                if (IsTutorialActive)
                {
                    p.ApplyTutorialBombesSweep();
                    feedbackIsError = false;
                    feedbackText = T("Swept");
                    SyncCh05DerivedKey(p, intel);
                    SoundDefOf.Tick_High.PlayOneShotOnCamera();
                    tutorialSession?.OnCh05BombesSwept();
                }
                else
                {
                    feedbackIsError = !intel.RequestSweep(p);
                    feedbackText = T(feedbackIsError ? "NoIntel" : "Swept");
                    if (!feedbackIsError)
                    {
                        SyncCh05DerivedKey(p, intel);
                        SoundDefOf.Tick_High.PlayOneShotOnCamera();
                    }
                    else
                    {
                        SoundDefOf.ClickReject.PlayOneShotOnCamera();
                    }
                }
            }
            if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05BombeButton))
                RebelInterceptTutorialSession.DrawPulseHighlight(sweepRect, showTag: true);
        }
        else
        {
            Widgets.DrawBoxSolidWithOutline(sweepRect, SuccessBgTint, TextSuccessColor);
            Line(sweepRect, T("Ch05SweepDone"), TextSuccessColor, TextAnchor.MiddleCenter);
        }

        // Step B: Lock Cycle Base Key & Submit
        Widgets.DrawBoxSolidWithOutline(rightTool, DeepBoxBgColor, SubBorderColor);
        Rect ri = rightTool.ContractedBy(8f);
        float ry = ri.y;
        Line(new Rect(ri.x, ry, ri.width, 18f), T("StepB"), TextWarningColor);
        ry += 22f;

        Line(new Rect(ri.x, ry, ri.width, 28f), T("Ch05StepBDesc"), TextMutedColor);
        ry += 32f;

        float fieldW = 86f;
        Rect fieldRect = new Rect(ri.x, ry, fieldW, 32f);
        Text.Font = GameFont.Medium;
        GUI.color = TextSuccessColor;
        string raw = Widgets.TextField(fieldRect, keyInput);
        keyInput = SanitizeDigits(raw, InterceptMessage.GroupLength);
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05KeyAndBoards))
            RebelInterceptTutorialSession.DrawPulseHighlight(fieldRect);

        Text.Font = GameFont.Tiny;
        bool allValid = hasFullKey && invalidCount == 0;
        GUI.color = allValid ? TextSuccessColor : Color.white;
        Rect submitRect = new Rect(fieldRect.xMax + 8f, ry, ri.width - fieldW - 8f, 32f);
        if (Widgets.ButtonText(submitRect, T("Submit5")))
        {
            if (keyInput.Length != InterceptMessage.GroupLength)
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                feedbackIsError = true;
                feedbackText = T("Incomplete");
            }
            else
            {
                Finish(p, p.MatchesCh05(p.trialRotorOrder, keyInput));
            }
        }
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch05Submit))
            RebelInterceptTutorialSession.DrawPulseHighlight(submitRect, showTag: true);
        GUI.color = Color.white;
        ry += 40f;

        // Live trial summary
        Rect sumBox = new Rect(ri.x, ry, ri.width, 40f);
        Widgets.DrawBoxSolidWithOutline(sumBox, PanelBgColor, allValid ? TextSuccessColor : SubBorderColor);
        string summary = hasFullKey
            ? "LastAutumn_Ch05TrialSummary".Translate(knownCount, validUnknownCount, invalidCount)
            : T("Ch05TrialAwaiting");
        Line(sumBox.ContractedBy(6f, 2f), summary, allValid ? TextSuccessColor : TextNormalColor);
        ry += 46f;

        Line(new Rect(ri.x, ry, ri.width, ri.yMax - ry),
            "LastAutumn_Ch05CycleBonusTip".Translate(p.cycleId.ToString("00")), TextMutedColor);

        curY += toolsH + 8f;

        // Footer controls: Back + Hint
        float btnH = 28f;
        if (Widgets.ButtonText(new Rect(r.x, curY, 125f, btnH), T("RebelIntercept_BackToSpectrum")))
        {
            stage = InterceptStage.Spectrum;
            captureProgress = p.RecordedFraction;
        }
        if (Widgets.ButtonText(new Rect(r.x + 132f, curY, 220f, btnH), HintButton(p)))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            ShowHint(p);
        }
        curY += btnH + 6f;

        if (!string.IsNullOrEmpty(feedbackText) && curY + 20f <= r.yMax)
            RowFeedback(new Rect(r.x, curY, r.width, Mathf.Max(26f, r.yMax - curY)));
    }

    private void DrawTwin(Rect r, InterceptMessage p, LastAutumnRebelIntel intel)
    {
        p.EnsureTrialPadsList();
        float curY = r.y;

        // Brief
        Text.Font = GameFont.Tiny;
        Line(new Rect(r.x, curY, r.width, 30f), T("Brief7"), TextMutedColor);
        curY += 32f;

        const float colGap = 6f;
        float colW = (r.width - colGap * (InterceptMessage.GroupCount - 1)) / InterceptMessage.GroupCount;

        // Column Semantic Headers
        for (int col = 0; col < InterceptMessage.GroupCount; col++)
        {
            Rect hdr = new Rect(r.x + col * (colW + colGap), curY, colW, 18f);
            bool activeCol = p.activeCol == col;
            Line(hdr, T("Ch07Col" + col), activeCol ? ActiveBlueColor : TextWarningColor, TextAnchor.MiddleCenter);
        }
        curY += 20f;

        int dualValidCount = 0;
        float cardH = 100f;
        float midH = 42f;

        for (int col = 0; col < InterceptMessage.GroupCount; col++)
        {
            float cx = r.x + col * (colW + colGap);
            string pad = p.GetTrialPad(col);
            bool hasPad = pad.Length == InterceptMessage.GroupLength;

            // Row A Card
            DrawTwinSlotCard(new Rect(cx, curY, colW, cardH), p, intel, row: 0, col: col, hasPad: hasPad);

            // Middle Connector Strip (Diff + Pad status)
            Rect midRect = new Rect(cx, curY + cardH + 3f, colW, midH);
            bool dualValid = hasPad && p.IsTwinColumnDualValid(col);
            if (dualValid) dualValidCount++;

            Color midBg = !hasPad ? DeepBoxBgColor : dualValid ? SuccessBgTint : ErrorBgTint;
            Color midBorder = !hasPad ? SubBorderColor : dualValid ? TextSuccessColor : TextRedColor;
            Color midText = !hasPad ? TextMutedColor : dualValid ? TextSuccessColor : TextRedColor;
            Widgets.DrawBoxSolidWithOutline(midRect, midBg, midBorder);
            Line(new Rect(midRect.x + 2f, midRect.y + 2f, midRect.width - 4f, 18f),
                $"Δ {p.TwinColumnDiff(col)}", TextNormalColor, TextAnchor.MiddleCenter);
            string padLine = !hasPad
                ? T("Ch07PadUnlocked")
                : dualValid ? $"PAD {pad} ✓" : $"PAD {pad} ✗";
            Line(new Rect(midRect.x + 2f, midRect.y + 21f, midRect.width - 4f, 18f),
                padLine, midText, TextAnchor.MiddleCenter);

            // Row B Card
            DrawTwinSlotCard(new Rect(cx, curY + cardH + 3f + midH + 3f, colW, cardH), p, intel, row: 1, col: col, hasPad: hasPad);

            if (IsTutorialActive)
            {
                Rect fullColRect = new Rect(cx, curY, colW, cardH * 2f + midH + 6f);
                if (col == 0 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07Col0Locked))
                    RebelInterceptTutorialSession.DrawPulseHighlight(fullColRect);
                else if (col == 1 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07Col1Locked))
                    RebelInterceptTutorialSession.DrawPulseHighlight(fullColRect);
            }
        }

        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07MatrixOverview))
            RebelInterceptTutorialSession.DrawPulseHighlight(new Rect(r.x, curY, r.width, cardH * 2f + midH + 6f));

        curY += cardH * 2f + midH + 14f;

        // Status & Clear Toolbar
        Rect statusRow = new Rect(r.x, curY, r.width, 28f);
        bool allDualValid = dualValidCount == InterceptMessage.GroupCount;
        Line(new Rect(statusRow.x, statusRow.y, statusRow.width - 236f, statusRow.height),
            "LastAutumn_Ch07DualValidCount".Translate(dualValidCount, InterceptMessage.GroupCount),
            allDualValid ? TextSuccessColor : TextNormalColor);

        if (Widgets.ButtonText(new Rect(statusRow.xMax - 230f, statusRow.y, 110f, statusRow.height), T("Ch07ClearCol")))
        {
            p.SetTrialPad(p.activeCol, "");
            feedbackText = null;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        if (Widgets.ButtonText(new Rect(statusRow.xMax - 114f, statusRow.y, 114f, statusRow.height), T("Ch07ClearAll")))
        {
            p.ClearAllTrialPads();
            feedbackText = null;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        curY += 36f;

        // Action Row: Back | Hint | Submit
        float btnH = 30f;
        if (Widgets.ButtonText(new Rect(r.x, curY, 122f, btnH), T("RebelIntercept_BackToSpectrum")))
        {
            stage = InterceptStage.Spectrum;
            captureProgress = p.RecordedFraction;
        }
        Rect hintBtnRect = new Rect(r.x + 128f, curY, 210f, btnH);
        if (Widgets.ButtonText(hintBtnRect, HintButton(p)))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            ShowHint(p);
        }
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07HintButton))
            RebelInterceptTutorialSession.DrawPulseHighlight(hintBtnRect);

        GUI.color = allDualValid ? TextSuccessColor : Color.white;
        Rect submit7Rect = new Rect(r.xMax - 204f, curY, 204f, btnH);
        if (Widgets.ButtonText(submit7Rect, T("Submit7")))
        {
            Finish(p, p.TwinMatch());
        }
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07Submit))
            RebelInterceptTutorialSession.DrawPulseHighlight(submit7Rect, showTag: true);
        GUI.color = Color.white;
        curY += btnH + 8f;

        if (!string.IsNullOrEmpty(feedbackText) && curY + 20f <= r.yMax)
            RowFeedback(new Rect(r.x, curY, r.width, Mathf.Max(28f, r.yMax - curY)));
    }

    private void DrawTwinSlotCard(Rect cardRect, InterceptMessage p, LastAutumnRebelIntel intel, int row, int col, bool hasPad)
    {
        bool isSelected = p.activeRow == row && p.activeCol == col;
        string cipher = row == 0 ? p.CipherGroups[col] : p.secondCipher[col];
        string decoded = hasPad ? p.DecryptTwinSlot(row, col) : "----";

        Color bg = isSelected ? BlueBgTint : DeepBoxBgColor;
        Color border = isSelected ? ActiveBlueColor : SubBorderColor;
        Color decColor = TextMutedColor;
        Color labelColor = TextMutedColor;
        string label = T("Ch07AwaitingTrial");

        if (hasPad)
        {
            CodebookLookupResult lk = LookupCodeInView(intel, decoded);
            LookupColors(lk, out Color stateBg, out Color stateBorder, out Color stateText);
            bg = stateBg;
            border = isSelected ? ActiveBlueColor : stateBorder;
            decColor = stateText;
            labelColor = stateText;
            label = lk.DisplayLabel;
        }

        Widgets.DrawBoxSolidWithOutline(cardRect, bg, border, isSelected ? 2 : 1);
        if (Mouse.IsOver(cardRect))
            Widgets.DrawHighlight(cardRect);

        Text.Font = GameFont.Tiny;
        string prefix = row == 0 ? "A" : "B";
        Color tagColor = isSelected ? ActiveBlueColor : (row == 0 ? ActiveBlueColor : TextWarningColor);
        Line(new Rect(cardRect.x + 4f, cardRect.y + 4f, cardRect.width - 8f, 18f),
            $"{prefix}  {cipher}", tagColor, TextAnchor.MiddleCenter);

        Text.Font = GameFont.Medium;
        Line(new Rect(cardRect.x + 2f, cardRect.y + 24f, cardRect.width - 4f, 28f),
            decoded, decColor, TextAnchor.MiddleCenter);

        Text.Font = GameFont.Tiny;
        Line(new Rect(cardRect.x + 3f, cardRect.y + 54f, cardRect.width - 6f, 42f),
            label, labelColor, TextAnchor.MiddleCenter);

        if (Widgets.ButtonInvisible(cardRect))
        {
            p.activeRow = row;
            p.activeCol = col;
            feedbackText = null;
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            tutorialSession?.OnCh07SlotSelected(row, col);
        }

        if (IsTutorialActive)
        {
            if (row == 0 && col == 0 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07Col0SlotA))
                RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true);
            else if (row == 1 && col == 1 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07Col1SlotB))
                RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true);
            else if (row == 0 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch07NextUnsolvedSlot) &&
                     col == tutorialSession.GetNextUnsolvedCh07Col() && p.activeCol != col)
                RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true);
        }
    }

    private void DrawInterleaved(Rect r, InterceptMessage p, LastAutumnRebelIntel intel)
    {
        p.EnsureCh00TrialLists();
        float curY = r.y;

        // Brief instructions
        Text.Font = GameFont.Tiny;
        Line(new Rect(r.x, curY, r.width, 30f), T("Brief0"), TextMutedColor);
        curY += 32f;

        // Layout metrics: [Row label] [Col 0..3] [Gap] [CHK Col 4] [Live Decode Result]
        const float rowLblW = 46f;
        const float colGap = 5f;
        const float chkExtraGap = 8f;
        const float decodeW = 196f;
        float matrixAvail = r.width - rowLblW - decodeW - chkExtraGap - colGap * 4f - 8f;
        float colW = Mathf.Floor(matrixAvail / InterceptMessage.Ch00ColCount);

        float ColX(int c) => r.x + rowLblW + c * (colW + colGap) + (c == 4 ? chkExtraGap : 0f);
        float decodeX = ColX(4) + colW + 8f;

        // Row 1: Column titles (click to select / swap two unlocked columns)
        const float hdrH = 24f;
        for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
        {
            Rect hdrRect = new Rect(ColX(c), curY, colW, hdrH);
            bool locked = p.IsCh00LogicalColLocked(c);
            bool isSel = ch00SelectedCol == c;
            string colTitle = c == 4 ? T("Ch00ChkHeader") : "LastAutumn_Ch00ColHeader".Translate(c + 1).ToString();
            Color bg = locked ? BlueBgTint : (isSel ? WarningBgTint : DeepBoxBgColor);
            Color border = locked ? ActiveBlueColor : (isSel ? TextWarningColor : (c == 4 ? TelemetryCyanColor : SubBorderColor));
            Color fg = locked ? ActiveBlueColor : (isSel ? TextWarningColor : (c == 4 ? TelemetryCyanColor : TextNormalColor));
            Widgets.DrawBoxSolidWithOutline(hdrRect, bg, border, isSel || locked ? 2 : 1);
            Line(hdrRect, colTitle, fg, TextAnchor.MiddleCenter);
            if (!locked)
            {
                Widgets.DrawHighlightIfMouseover(hdrRect);
                TooltipHandler.TipRegion(hdrRect, T("Ch00SwapColTip"));
                if (Widgets.ButtonInvisible(hdrRect))
                {
                    if (ch00SelectedCol < 0)
                    {
                        ch00SelectedCol = c;
                        SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    }
                    else if (ch00SelectedCol == c)
                    {
                        ch00SelectedCol = -1;
                        SoundDefOf.Tick_Low.PlayOneShotOnCamera();
                    }
                    else
                    {
                        if (p.SwapCh00LogicalCols(ch00SelectedCol, c))
                            SoundDefOf.Tick_High.PlayOneShotOnCamera();
                        ch00SelectedCol = -1;
                        feedbackText = null;
                    }
                }
            }
            else
            {
                TooltipHandler.TipRegion(hdrRect, T("Ch00LockedColTip"));
            }
        }
        Line(new Rect(decodeX, curY, r.xMax - decodeX, hdrH), T("Ch00DecodeHeader"), TextWarningColor, TextAnchor.MiddleCenter);
        curY += hdrH + 4f;

        // Row 2: [◀] [▶] swap buttons
        const float swapH = 22f;
        for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
        {
            float cx = ColX(c);
            bool locked = p.IsCh00LogicalColLocked(c);
            float half = (colW - 2f) * 0.5f;

            bool canLeft = !locked && c > 0 && !p.IsCh00LogicalColLocked(c - 1);
            GUI.color = canLeft ? Color.white : TextMutedColor;
            if (Widgets.ButtonText(new Rect(cx, curY, half, swapH), "◀") && canLeft)
            {
                p.SwapCh00LogicalCols(c, c - 1);
                ch00SelectedCol = -1;
                feedbackText = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }

            bool canRight = !locked && c < InterceptMessage.Ch00ColCount - 1 && !p.IsCh00LogicalColLocked(c + 1);
            GUI.color = canRight ? Color.white : TextMutedColor;
            if (Widgets.ButtonText(new Rect(cx + half + 2f, curY, half, swapH), "▶") && canRight)
            {
                p.SwapCh00LogicalCols(c, c + 1);
                ch00SelectedCol = -1;
                feedbackText = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
            GUI.color = Color.white;
        }
        curY += swapH + 4f;

        // Row 3: [ ▲ ] shift up buttons
        const float shiftH = 22f;
        for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
        {
            float cx = ColX(c);
            bool locked = p.IsCh00LogicalColLocked(c);
            int rx = p.ch00TrialOrder[c];
            bool shifted = p.IsCh00RxColShifted(rx);
            GUI.color = locked ? TextMutedColor : (shifted ? TextWarningColor : Color.white);
            if (Widgets.ButtonText(new Rect(cx, curY, colW, shiftH), "▲") && !locked)
            {
                p.AdjustCh00ColShift(c, -1);
                feedbackText = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
            GUI.color = Color.white;
        }
        curY += shiftH + 5f;

        // Rows 0..4: Digit matrix + live decoded result
        const float cellH = 34f;
        const float rowGap = 4f;
        int validCodeRows = 0;
        int validChkRows = 0;

        for (int row = 0; row < InterceptMessage.GroupCount; row++)
        {
            string trialCode = p.GetCh00TrialCode(row);
            CodebookLookupResult lk = intel.LookupCode(trialCode);
            bool chkOk = p.IsCh00RowChecksumValid(row);
            if (lk.IsValid) validCodeRows++;
            if (chkOk) validChkRows++;

            LookupColors(lk, out Color rowBg, out Color rowBorder, out Color rowFg);

            Text.Font = GameFont.Tiny;
            Line(new Rect(r.x, curY, rowLblW - 4f, cellH), "LastAutumn_Ch00RowLabel".Translate(row + 1), TextMutedColor, TextAnchor.MiddleRight);

            for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
            {
                Rect cell = new Rect(ColX(c), curY, colW, cellH);
                bool locked = p.IsCh00LogicalColLocked(c);
                int digit = p.GetCh00TrialDigit(row, c);

                Color cBg = c == 4 ? (chkOk ? SuccessBgTint : ErrorBgTint) : (locked ? BlueBgTint : DeepBoxBgColor);
                Color cBorder = c == 4 ? (chkOk ? TextSuccessColor : TextRedColor) : (locked ? ActiveBlueColor : SubBorderColor);
                Color cText = c == 4 ? (chkOk ? TextSuccessColor : TextRedColor) : (lk.IsValid ? rowFg : TextPromptColor);

                Widgets.DrawBoxSolidWithOutline(cell, cBg, cBorder);
                Text.Font = GameFont.Medium;
                Line(cell, digit.ToString(), cText, TextAnchor.MiddleCenter);
            }

            // Live decode status box
            Rect decRect = new Rect(decodeX, curY, r.xMax - decodeX, cellH);
            Widgets.DrawBoxSolidWithOutline(decRect, rowBg, chkOk && lk.IsValid ? TextSuccessColor : rowBorder);
            Text.Font = GameFont.Tiny;
            string chkMark = chkOk ? "✓" : "✗";
            string decLine = lk.IsValid ? $"{trialCode} {lk.DisplayLabel}" : $"{trialCode} {lk.DisplayLabel}";
            Line(new Rect(decRect.x + 6f, decRect.y, decRect.width - 28f, decRect.height),
                decLine.Truncate(decRect.width - 30f), rowFg, TextAnchor.MiddleLeft);
            Line(new Rect(decRect.xMax - 22f, decRect.y, 18f, decRect.height),
                chkMark, chkOk ? TextSuccessColor : TextRedColor, TextAnchor.MiddleCenter);
            TooltipHandler.TipRegion(decRect, $"{trialCode} · {lk.DisplayLabel}\nCHK: {(chkOk ? "OK" : "ERR")}");

            curY += cellH + rowGap;
        }

        // Row: [ ▼ ] shift down buttons
        curY += 1f;
        for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
        {
            float cx = ColX(c);
            bool locked = p.IsCh00LogicalColLocked(c);
            int rx = p.ch00TrialOrder[c];
            bool shifted = p.IsCh00RxColShifted(rx);
            GUI.color = locked ? TextMutedColor : (shifted ? TextWarningColor : Color.white);
            if (Widgets.ButtonText(new Rect(cx, curY, colW, shiftH), "▼") && !locked)
            {
                p.AdjustCh00ColShift(c, +1);
                feedbackText = null;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
            GUI.color = Color.white;
        }
        curY += shiftH + 4f;

        // RX column tags (* = shifted, LOCK = synced)
        const float rxTagH = 22f;
        Text.Font = GameFont.Tiny;
        for (int c = 0; c < InterceptMessage.Ch00ColCount; c++)
        {
            float cx = ColX(c);
            int rx = p.ch00TrialOrder[c];
            bool locked = p.IsCh00LogicalColLocked(c);
            bool shifted = p.IsCh00RxColShifted(rx);
            int curShift = p.ch00TrialShift[rx];
            string tag = locked
                ? $"RX#{rx + 1} [LOCK]"
                : shifted
                    ? $"RX#{rx + 1}* ({(curShift == 0 ? "0" : "+" + curShift)})"
                    : $"RX#{rx + 1}";
            Color tagColor = locked ? ActiveBlueColor : (shifted ? TextWarningColor : TextMutedColor);
            Line(new Rect(cx, curY, colW, rxTagH), tag, tagColor, TextAnchor.MiddleCenter);
        }
        Line(new Rect(decodeX, curY, r.xMax - decodeX, rxTagH), T("Ch00ShiftLegend"), TextMutedColor, TextAnchor.MiddleCenter);
        curY += rxTagH + 8f;

        // Summary + Energy Tower Sync Calibration button
        const float sumH = 30f;
        bool readyToSubmit = validCodeRows == InterceptMessage.GroupCount && validChkRows == InterceptMessage.GroupCount;
        Line(new Rect(r.x, curY, r.width - 236f, sumH),
            "LastAutumn_Ch00StatusSummary".Translate(validCodeRows, InterceptMessage.GroupCount, validChkRows, InterceptMessage.GroupCount),
            readyToSubmit ? TextSuccessColor : TextNormalColor);

        Rect syncRect = new Rect(r.xMax - 230f, curY, 230f, sumH);
        if (!p.ch00SyncUsed)
        {
            GUI.color = ActiveBlueColor;
            if (Widgets.ButtonText(syncRect, T("Ch00SyncButton")))
            {
                if (p.ApplyCh00TowerSync(out int lockedCol))
                {
                    ch00SelectedCol = -1;
                    feedbackIsError = false;
                    feedbackText = "LastAutumn_Ch00SyncSuccess".Translate(
                        lockedCol == 4 ? T("Ch00ChkHeader") : "LastAutumn_Ch00ColHeader".Translate(lockedCol + 1).ToString());
                    SoundDefOf.Tick_High.PlayOneShotOnCamera();
                }
            }
            GUI.color = Color.white;
        }
        else
        {
            Widgets.DrawBoxSolidWithOutline(syncRect, BlueBgTint, ActiveBlueColor);
            Line(syncRect, T("Ch00SyncUsed"), ActiveBlueColor, TextAnchor.MiddleCenter);
        }
        curY += sumH + 8f;

        // Action row: Back | Reset | Hint | Submit
        const float btnH = 30f;
        if (Widgets.ButtonText(new Rect(r.x, curY, 114f, btnH), T("RebelIntercept_BackToSpectrum")))
        {
            stage = InterceptStage.Spectrum;
            captureProgress = p.RecordedFraction;
        }
        if (Widgets.ButtonText(new Rect(r.x + 120f, curY, 90f, btnH), T("Ch00ResetButton")))
        {
            p.ResetCh00Trial();
            ch00SelectedCol = -1;
            feedbackText = null;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        if (Widgets.ButtonText(new Rect(r.x + 216f, curY, 168f, btnH), HintButton(p)))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            ShowHint(p);
        }

        GUI.color = readyToSubmit ? TextSuccessColor : Color.white;
        if (Widgets.ButtonText(new Rect(r.xMax - 210f, curY, 210f, btnH), T("Submit0")))
        {
            Finish(p, p.IsCh00Solved());
        }
        GUI.color = Color.white;
        curY += btnH + 8f;

        if (!string.IsNullOrEmpty(feedbackText) && curY + 20f <= r.yMax)
            RowFeedback(new Rect(r.x, curY, r.width, Mathf.Max(28f, r.yMax - curY)));
    }
}
