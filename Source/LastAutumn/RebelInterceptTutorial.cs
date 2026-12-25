using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

internal enum TutorialHighlightTarget
{
    None = 0,
    NextButton,
    SpectrumTargetPeak,
    TunerControls,
    DemodRtty,
    CaptureProgress,
    LeadsPanel,
    Ch02Card2,
    Ch02ApplyKey,
    Ch02CardsAll,
    Ch02Submit,
    Ch05Card1,
    Ch05CardsAndPeer,
    Ch05BombeButton,
    Ch05RotorOrder2,
    Ch05KeyAndBoards,
    Ch05Submit,
    Ch07MatrixOverview,
    Ch07Col0SlotA,
    Ch07Col0Locked,
    Ch07Col1SlotB,
    Ch07Col1Locked,
    Ch07NextUnsolvedSlot,
    Ch07HintButton,
    Ch07Submit
}

internal sealed class RebelInterceptTutorialSession
{
    internal const float TextboxHeight = 132f;

    private static readonly Color BoxBgColor = new Color(0.032f, 0.056f, 0.068f, 0.99f);
    private static readonly Color ActionStripBg = new Color(0.11f, 0.09f, 0.035f, 0.96f);
    private static readonly Color CyanColor = new Color(0.32f, 0.90f, 0.88f);
    private static readonly Color GoldColor = new Color(0.98f, 0.80f, 0.36f);
    private static readonly Color GreenColor = new Color(0.45f, 0.92f, 0.56f);
    private static readonly Color NormalTextColor = new Color(0.90f, 0.95f, 0.94f);
    private static readonly Color MutedTextColor = new Color(0.60f, 0.69f, 0.72f);

    public readonly int Channel;
    public readonly InterceptMessage Message;
    public readonly List<InterceptMessage> Ch05Peers;
    public readonly int TotalSteps;

    public int StepIndex { get; private set; }
    public bool Completed { get; private set; }
    public string NudgeText { get; private set; }
    public bool NudgeIsWarning { get; private set; }

    private int ch07Step7WrongCol = -1;
    private int ch07Step7WrongCount;

    public RebelInterceptTutorialSession(int channel)
    {
        Channel = channel;
        if (channel == 2)
        {
            Message = InterceptMessage.CreateTutorialCh02();
            Ch05Peers = new List<InterceptMessage>(0);
            TotalSteps = 9;
        }
        else if (channel == 5)
        {
            Message = InterceptMessage.CreateTutorialCh05Main();
            Ch05Peers = new List<InterceptMessage>(1) { InterceptMessage.CreateTutorialCh05Peer() };
            TotalSteps = 8;
        }
        else
        {
            Channel = 7;
            Message = InterceptMessage.CreateTutorialCh07();
            Ch05Peers = new List<InterceptMessage>(0);
            TotalSteps = 8;
        }
    }

    public bool IsObservationStep => Channel switch
    {
        2 => StepIndex is 0 or 7,
        5 => StepIndex is 0 or 3 or 6,
        7 => StepIndex is 0 or 2 or 5,
        _ => false
    };

    public bool CanAdvanceManually(float currentFreqMHz, InterceptDemodMode currentMode, bool carrierLocked)
    {
        if (Completed)
            return false;
        if (IsObservationStep)
            return true;
        // Allow advancing manually if the player clicked "Previous" to re-read an already-completed action step.
        return StepIndex < TotalSteps - 1 && IsActionStepSatisfied(StepIndex, currentFreqMHz, currentMode, carrierLocked);
    }

    public bool IsActionStepSatisfied(int step, float currentFreqMHz, InterceptDemodMode currentMode, bool carrierLocked)
    {
        if (Channel == 2)
        {
            return step switch
            {
                1 => Message.Captured || Mathf.Abs(currentFreqMHz - Message.TargetFrequency) <= 0.10f,
                2 => Message.Captured || (currentMode == InterceptDemodMode.RTTY && carrierLocked),
                3 => Message.Captured,
                4 => Message.cribPos == 2,
                5 => Message.crib == "0740",
                6 => Message.MatchesKey(Message.input),
                8 => Completed,
                _ => false
            };
        }

        if (Channel == 5)
        {
            return step switch
            {
                1 => Message.cribPos == 1,
                2 => Message.crib == "8119",
                4 => Message.screened,
                5 => Message.trialRotorOrder == 2 && Message.MatchesCh05(Message.trialRotorOrder, Message.input),
                7 => Completed,
                _ => false
            };
        }

        return step switch
        {
            1 => Message.IsTwinColumnCorrect(0),
            3 => Message.activeCol == 1 && Message.activeRow == 1,
            4 => Message.IsTwinColumnCorrect(1),
            6 => Message.TwinMatch(),
            7 => Completed,
            _ => false
        };
    }

    public void AdvanceStep(bool playSound = true)
    {
        if (Completed || StepIndex >= TotalSteps - 1)
            return;
        StepIndex++;
        ClearNudge();
        if (playSound)
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
    }

    public void GoPreviousStep()
    {
        if (Completed || StepIndex <= 0)
            return;
        StepIndex--;
        ClearNudge();
        SoundDefOf.Tick_Low.PlayOneShotOnCamera();
    }

    public void ClearNudge()
    {
        NudgeText = null;
        NudgeIsWarning = false;
    }

    private void SetNudge(string text, bool isWarning = true)
    {
        NudgeText = text;
        NudgeIsWarning = isWarning;
    }

    public void MarkCompleted(LastAutumnRebelIntel intel)
    {
        Completed = true;
        ClearNudge();
        Message.MarkSolved();
        intel?.MarkTutorialCompleted(Channel);
    }

    public bool BlockCh05RotorSwitchBeforeBombe() =>
        Channel == 5 && !Completed && StepIndex < 5;

    public void OnSpectrumUpdated(float currentFreqMHz, InterceptDemodMode currentMode, bool carrierLocked, bool captured)
    {
        if (Completed || Channel != 2)
            return;

        if (StepIndex == 1 && Mathf.Abs(currentFreqMHz - Message.TargetFrequency) <= 0.10f)
        {
            AdvanceStep();
            // Cascade if player already switched to RTTY before tuning.
            if (StepIndex == 2 && currentMode == InterceptDemodMode.RTTY && carrierLocked)
                AdvanceStep(playSound: false);
            return;
        }

        if (StepIndex == 2 && currentMode == InterceptDemodMode.RTTY && carrierLocked)
        {
            AdvanceStep();
            return;
        }

        if (StepIndex == 3)
        {
            if (captured)
            {
                AdvanceStep();
            }
            else if (Mathf.Abs(currentFreqMHz - Message.TargetFrequency) > 0.12f)
            {
                SetNudge("LastAutumn_Tut_Ch02_NudgeDriftAway".Translate());
            }
            else if (currentMode != InterceptDemodMode.RTTY)
            {
                SetNudge("LastAutumn_Tut_Ch02_NudgeWrongMode".Translate());
            }
            else if (carrierLocked)
            {
                ClearNudge();
            }
        }
    }

    public void OnDemodModeClicked(InterceptDemodMode mode)
    {
        if (Completed || Channel != 2)
            return;
        if (StepIndex == 2 && mode != InterceptDemodMode.RTTY)
            SetNudge("LastAutumn_Tut_Ch02_NudgeWrongMode".Translate());
    }

    public void OnCardSelected(int groupIndex)
    {
        if (Completed)
            return;

        if (Channel == 2 && StepIndex == 4)
        {
            if (groupIndex == 2)
            {
                AdvanceStep();
                if (StepIndex == 5 && Message.crib == "0740")
                    AdvanceStep(playSound: false);
            }
            else
            {
                SetNudge("LastAutumn_Tut_Ch02_NudgeWrongCard".Translate(groupIndex + 1));
            }
            return;
        }

        if (Channel == 5 && StepIndex == 1)
        {
            if (groupIndex == 1)
            {
                AdvanceStep();
                if (StepIndex == 2 && Message.crib == "8119")
                    AdvanceStep(playSound: false);
            }
            else
            {
                SetNudge("LastAutumn_Tut_Ch05_NudgeWrongCard".Translate(groupIndex + 1));
            }
        }
    }

    public void OnCodebookTermPicked(string code)
    {
        if (Completed)
            return;

        if (Channel == 2)
        {
            if (StepIndex == 4)
            {
                SetNudge("LastAutumn_Tut_Ch02_NudgeSelectCardFirst".Translate());
                return;
            }
            if (StepIndex == 5)
            {
                if (code == "0740")
                    AdvanceStep();
                else
                    SetNudge("LastAutumn_Tut_Ch02_NudgeWrongTerm".Translate(code, LastAutumnRebelIntel.ReadGroupTutorialSnapshot(code)));
            }
            return;
        }

        if (Channel == 5)
        {
            if (StepIndex == 1)
            {
                SetNudge("LastAutumn_Tut_Ch05_NudgeSelectCardFirst".Translate());
                return;
            }
            if (StepIndex == 2)
            {
                if (code == "8119")
                    AdvanceStep();
                else
                    SetNudge("LastAutumn_Tut_Ch05_NudgeWrongTerm".Translate(code, LastAutumnRebelIntel.ReadGroupTutorialSnapshot(code)));
            }
            return;
        }

        if (Channel == 7)
        {
            if (StepIndex == 1)
            {
                if (Message.IsTwinColumnCorrect(0))
                    AdvanceStep();
                else
                    SetNudge("LastAutumn_Tut_Ch07_NudgeCol1Wrong".Translate(code));
                return;
            }
            if (StepIndex == 3)
            {
                SetNudge("LastAutumn_Tut_Ch07_NudgePickCol2BFirst".Translate());
                return;
            }
            if (StepIndex == 4)
            {
                if (Message.IsTwinColumnCorrect(1))
                    AdvanceStep();
                else
                    SetNudge("LastAutumn_Tut_Ch07_NudgeCol2Wrong".Translate(code));
                return;
            }
            if (StepIndex == 6)
            {
                if (Message.TwinMatch())
                {
                    AdvanceStep();
                    return;
                }
                int col = Message.activeCol;
                if (Message.IsTwinColumnDualValid(col))
                {
                    ch07Step7WrongCol = -1;
                    ch07Step7WrongCount = 0;
                    SetNudge("LastAutumn_Tut_Ch07_Step7ColLockedGood".Translate(col + 1), isWarning: false);
                }
                else
                {
                    if (ch07Step7WrongCol == col)
                        ch07Step7WrongCount++;
                    else
                    {
                        ch07Step7WrongCol = col;
                        ch07Step7WrongCount = 1;
                    }

                    if (ch07Step7WrongCount >= 3 && col >= 2 && col <= 4)
                    {
                        string answerA = Message.PlainGroups[col];
                        string labelA = LastAutumnRebelIntel.ReadGroupTutorialSnapshot(answerA);
                        SetNudge("LastAutumn_Tut_Ch07_Step7DirectTip".Translate(col + 1, answerA, labelA));
                    }
                    else
                    {
                        SetNudge("LastAutumn_Tut_Ch07_Step7WrongTry".Translate(col + 1));
                    }
                }
            }
        }
    }

    public void OnCh02KeyChanged(string keyInput)
    {
        if (Completed || Channel != 2)
            return;
        if (StepIndex == 6 && Message.MatchesKey(keyInput))
            AdvanceStep();
    }

    public void OnCh05BombesSwept()
    {
        if (Completed || Channel != 5)
            return;
        if (StepIndex == 4)
            AdvanceStep();
    }

    public void OnCh05RotorClicked(int rotorOrder)
    {
        if (Completed || Channel != 5)
            return;

        if (StepIndex < 5)
        {
            SetNudge("LastAutumn_Tut_Ch05_NudgeWaitForBombe".Translate());
            return;
        }

        if (StepIndex == 5)
        {
            if (rotorOrder == 2)
                AdvanceStep();
            else
                SetNudge("LastAutumn_Tut_Ch05_NudgeWrongRotor".Translate(InterceptMessage.RotorOrderNames[rotorOrder]));
        }
    }

    public void OnCh07SlotSelected(int row, int col)
    {
        if (Completed || Channel != 7)
            return;

        if (StepIndex == 3)
        {
            if (col == 1 && row == 1)
            {
                AdvanceStep();
                if (StepIndex == 4 && Message.IsTwinColumnCorrect(1))
                    AdvanceStep(playSound: false);
            }
            else if (col == 1 && row == 0)
            {
                SetNudge("LastAutumn_Tut_Ch07_NudgeCol2A".Translate());
            }
            else
            {
                SetNudge("LastAutumn_Tut_Ch07_NudgePickCol2BFirst".Translate());
            }
        }
    }

    public void OnCh07HintViewed()
    {
        if (Completed || Channel != 7 || StepIndex != 6)
            return;
        SetNudge("LastAutumn_Tut_Ch07_HintNoted".Translate(), isWarning: false);
    }

    public int GetNextUnsolvedCh07Col()
    {
        if (Channel != 7)
            return -1;
        for (int c = 0; c < InterceptMessage.GroupCount; c++)
        {
            if (!Message.IsTwinColumnCorrect(c))
                return c;
        }
        return -1;
    }

    public int RecommendedCodebookFilter
    {
        get
        {
            if (Completed) return -1;
            if (Channel == 2 && StepIndex == 5) return 2; // Site / Sector
            if (Channel == 5 && StepIndex == 2) return 2; // Site / Sector
            if (Channel == 7)
            {
                if (StepIndex == 1) return 1; // Callsign / Clearance
                if (StepIndex == 4) return 4; // Tactical / Action / Force
                if (StepIndex == 6)
                {
                    int col = Message.IsTwinColumnCorrect(Message.activeCol)
                        ? GetNextUnsolvedCh07Col()
                        : Message.activeCol;
                    return col switch
                    {
                        2 => 2, // Site
                        3 => 3, // Schedule
                        4 => 1, // Format (3099)
                        _ => -1
                    };
                }
            }
            return -1;
        }
    }

    public string TargetCodebookCode
    {
        get
        {
            if (Completed) return null;
            if (Channel == 2 && StepIndex == 5) return "0740";
            if (Channel == 5 && StepIndex == 2) return "8119";
            if (Channel == 7 && StepIndex == 1) return "5502";
            if (Channel == 7 && StepIndex == 4) return "0520";
            return null;
        }
    }

    public bool ShouldHighlight(TutorialHighlightTarget target)
    {
        if (Completed || target == TutorialHighlightTarget.None)
            return false;

        if (Channel == 2)
        {
            return StepIndex switch
            {
                0 => target == TutorialHighlightTarget.NextButton,
                1 => target is TutorialHighlightTarget.SpectrumTargetPeak or TutorialHighlightTarget.TunerControls,
                2 => target == TutorialHighlightTarget.DemodRtty,
                3 => target == TutorialHighlightTarget.CaptureProgress,
                4 => target is TutorialHighlightTarget.LeadsPanel or TutorialHighlightTarget.Ch02Card2,
                6 => target == TutorialHighlightTarget.Ch02ApplyKey,
                7 => target is TutorialHighlightTarget.Ch02CardsAll or TutorialHighlightTarget.NextButton,
                8 => target == TutorialHighlightTarget.Ch02Submit,
                _ => false
            };
        }

        if (Channel == 5)
        {
            return StepIndex switch
            {
                0 => target == TutorialHighlightTarget.NextButton,
                1 => target is TutorialHighlightTarget.LeadsPanel or TutorialHighlightTarget.Ch05Card1,
                3 => target is TutorialHighlightTarget.Ch05CardsAndPeer or TutorialHighlightTarget.NextButton,
                4 => target == TutorialHighlightTarget.Ch05BombeButton,
                5 => target == TutorialHighlightTarget.Ch05RotorOrder2,
                6 => target is TutorialHighlightTarget.Ch05KeyAndBoards or TutorialHighlightTarget.NextButton,
                7 => target == TutorialHighlightTarget.Ch05Submit,
                _ => false
            };
        }

        return StepIndex switch
        {
            0 => target is TutorialHighlightTarget.Ch07MatrixOverview or TutorialHighlightTarget.NextButton,
            1 => target == TutorialHighlightTarget.Ch07Col0SlotA,
            2 => target is TutorialHighlightTarget.Ch07Col0Locked or TutorialHighlightTarget.NextButton,
            3 => target == TutorialHighlightTarget.Ch07Col1SlotB,
            5 => target is TutorialHighlightTarget.Ch07Col1Locked or TutorialHighlightTarget.NextButton,
            6 => target == TutorialHighlightTarget.Ch07NextUnsolvedSlot ||
                 (!Message.hintUsed && target == TutorialHighlightTarget.Ch07HintButton),
            7 => target == TutorialHighlightTarget.Ch07Submit,
            _ => false
        };
    }

    public string StepTitle => $"LastAutumn_Tut_Ch0{Channel}_S{StepIndex + 1}_Title".Translate();
    public string StepSpeech => $"LastAutumn_Tut_Ch0{Channel}_S{StepIndex + 1}_Speech".Translate();

    public string StepActionLine
    {
        get
        {
            if (Channel == 7 && StepIndex == 6)
            {
                int solved = 0;
                for (int c = 0; c < InterceptMessage.GroupCount; c++)
                    if (Message.IsTwinColumnDualValid(c)) solved++;
                int nextCol = GetNextUnsolvedCh07Col();
                string filterName = nextCol switch
                {
                    2 => "LastAutumn_CodeFilter2".Translate(),
                    3 => "LastAutumn_CodeFilter3".Translate(),
                    4 => "LastAutumn_CodeFilter1".Translate(),
                    _ => "LastAutumn_CodeFilter0".Translate()
                };
                return "LastAutumn_Tut_Ch07_S7_Action".Translate(solved, InterceptMessage.GroupCount, nextCol >= 0 ? nextCol + 1 : 5, filterName);
            }
            return $"LastAutumn_Tut_Ch0{Channel}_S{StepIndex + 1}_Action".Translate();
        }
    }

    public void DrawTextbox(Rect rect, float currentFreqMHz, InterceptDemodMode currentMode, bool carrierLocked,
        Action onReset, Action onExit)
    {
        if (Completed)
            return;

        bool canNext = CanAdvanceManually(currentFreqMHz, currentMode, carrierLocked);
        Color frameColor = canNext ? GreenColor : CyanColor;
        Widgets.DrawBoxSolidWithOutline(rect, BoxBgColor, frameColor, 2);

        Rect inner = rect.ContractedBy(8f, 5f);
        float y = inner.y;

        // Row 1: Speaker callsign + Step progress + Reset / Exit buttons
        const float headerH = 22f;
        const float exitW = 84f;
        const float resetW = 94f;
        Rect exitRect = new Rect(inner.xMax - exitW, y, exitW, headerH);
        Rect resetRect = new Rect(exitRect.x - resetW - 6f, y, resetW, headerH);

        Text.Font = GameFont.Tiny;
        GUI.color = NormalTextColor;
        if (Widgets.ButtonText(resetRect, "LastAutumn_Tut_BtnReset".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            onReset?.Invoke();
            return;
        }
        if (Widgets.ButtonText(exitRect, "LastAutumn_Tut_BtnExit".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            onExit?.Invoke();
            return;
        }

        string speaker = "LastAutumn_Tut_SpeakerCallsign".Translate();
        string progress = "LastAutumn_Tut_StepProgress".Translate($"CH-0{Channel}", StepIndex + 1, TotalSteps, StepTitle);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        float speakerW = Text.CalcSize(speaker).x + 12f;
        GUI.color = CyanColor;
        Widgets.Label(new Rect(inner.x, y - 1f, speakerW, headerH + 2f), speaker);
        GUI.color = GoldColor;
        Widgets.Label(new Rect(inner.x + speakerW, y - 1f, resetRect.x - (inner.x + speakerW) - 8f, headerH + 2f), progress);

        y += headerH + 3f;
        Widgets.DrawBoxSolid(new Rect(inner.x, y, inner.width, 1f), new Color(0.24f, 0.36f, 0.42f, 0.9f));
        y += 4f;

        // Row 2: In-character spoken dialogue from the Rebel operator (GameFont.Small, falls back to Tiny only if long)
        const float speechH = 42f;
        string speech = StepSpeech;
        Text.Font = GameFont.Small;
        if (Text.CalcHeight(speech, inner.width) > speechH + 2f)
            Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = NormalTextColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, speechH), speech);
        y += speechH + 2f;

        // Row 3: Highlighted explicit action instruction strip ("▶ ...")
        const float actionH = 24f;
        Rect actionRect = new Rect(inner.x, y, inner.width, actionH);
        Widgets.DrawBoxSolidWithOutline(actionRect, ActionStripBg, GoldColor);
        string actionText = "▶ " + StepActionLine;
        Text.Font = GameFont.Small;
        if (Text.CalcSize(actionText).x > actionRect.width - 14f)
            Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = GoldColor;
        Widgets.Label(new Rect(actionRect.x + 7f, actionRect.y, actionRect.width - 14f, actionRect.height), actionText);
        y += actionH + 4f;

        // Row 4: Live status / operator mistake nudge + Prev / Next buttons
        float footerH = Mathf.Max(22f, inner.yMax - y);
        const float nextW = 122f;
        const float prevW = 104f;
        Rect nextRect = new Rect(inner.xMax - nextW, y, nextW, footerH);
        Rect prevRect = new Rect(nextRect.x - prevW - 6f, y, prevW, footerH);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        Rect statusRect = new Rect(inner.x, y, prevRect.x - inner.x - 8f, footerH);
        if (!NudgeText.NullOrEmpty())
        {
            GUI.color = NudgeIsWarning ? GoldColor : GreenColor;
            Widgets.Label(statusRect, NudgeText);
        }
        else if (canNext)
        {
            GUI.color = GreenColor;
            Widgets.Label(statusRect, "LastAutumn_Tut_StatusReadyNext".Translate());
        }
        else
        {
            GUI.color = MutedTextColor;
            Widgets.Label(statusRect, "LastAutumn_Tut_StatusWatching".Translate());
        }

        // Prev button
        GUI.color = StepIndex > 0 ? NormalTextColor : MutedTextColor;
        if (Widgets.ButtonText(prevRect, "LastAutumn_Tut_BtnPrev".Translate()) && StepIndex > 0)
            GoPreviousStep();

        // Next button
        GUI.color = canNext ? GreenColor : MutedTextColor;
        if (Widgets.ButtonText(nextRect, "LastAutumn_Tut_BtnNext".Translate()) && canNext)
            AdvanceStep();
        if (canNext && ShouldHighlight(TutorialHighlightTarget.NextButton))
            DrawPulseHighlight(nextRect, showTag: false);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    public static void DrawPulseHighlight(Rect rect, bool showTag = false, string tagText = null)
    {
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.realtimeSinceStartup * 6.5f);
        Color glow = Color.Lerp(CyanColor, GoldColor, pulse);
        GUI.color = new Color(glow.r, glow.g, glow.b, 0.20f * pulse);
        Widgets.DrawBoxSolid(rect, GUI.color);
        GUI.color = glow;
        Widgets.DrawBox(rect.ExpandedBy(1f), 2);

        if (showTag)
        {
            string label = tagText.NullOrEmpty() ? "LastAutumn_Tut_PointHere".Translate().ToString() : tagText;
            Text.Font = GameFont.Tiny;
            float w = Text.CalcSize(label).x + 10f;
            float h = 17f;
            float tagY = rect.y >= h + 2f ? rect.y - h - 1f : rect.y + 2f;
            Rect tagRect = new Rect(Mathf.Clamp(rect.center.x - w * 0.5f, rect.x, rect.xMax - w), tagY, w, h);
            Widgets.DrawBoxSolidWithOutline(tagRect, BoxBgColor, glow);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = glow;
            Widgets.Label(tagRect, label);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }
        GUI.color = Color.white;
    }
}
