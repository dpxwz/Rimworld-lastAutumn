using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed class Dialog_RebelRadio : Window
{
    private enum TextTone
    {
        Normal,
        Prompt
    }

    private sealed class TerminalEntry
    {
        public TextTone Tone;
        public string Text;
        public Action OnRevealComplete;
    }

    private static readonly string[] IntroRebelRadioLineKeys =
    {
        "LastAutumn_RebelSpecialComms_Intro_Line1",
        "LastAutumn_RebelSpecialComms_Intro_Line2",
        "LastAutumn_RebelSpecialComms_Intro_Line3",
        "LastAutumn_RebelSpecialComms_Intro_Line4",
        "LastAutumn_RebelSpecialComms_Intro_Line5",
        "LastAutumn_RebelSpecialComms_Intro_Line6",
        "LastAutumn_RebelSpecialComms_Intro_Line7"
    };

    private const int ActionButtonCount = 5;
    private const float HeaderHeight = 32f;
    private const float ButtonBarHeight = 52f;
    private const float TerminalPadding = 14f;
    private const float EntryGap = 4f;
    private const float TypewriterCharsPerSecond = 120f;

    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.96f);
    private static readonly Color TerminalBorderColor = new Color(0.32f, 0.40f, 0.44f, 0.90f);
    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextPromptColor = new Color(0.95f, 0.98f, 1.00f);

    private readonly CompRebelRadio radioComp;
    private readonly List<TerminalEntry> entries = new List<TerminalEntry>();

    private Vector2 scrollPosition;
    private bool scrollToBottomPending;
    private int revealEntryIndex;
    private float revealCharProgress;
    private float lastRevealUpdateTime;

    private bool IsRevealing => revealEntryIndex < entries.Count;

    public Dialog_RebelRadio(CompRebelRadio radioComp)
    {
        this.radioComp = radioComp;

        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnAccept = false;
        soundAppear = SoundDefOf.CommsWindow_Open;
        soundClose = SoundDefOf.CommsWindow_Close;

        lastRevealUpdateTime = Time.realtimeSinceStartup;
        PrintInitialContent();
    }

    private void PrintInitialContent()
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        PendingRebelSpecialComms specialComms = campaign?.GetOrScheduleActiveRebelSpecialComms();
        if (specialComms != null)
        {
            PresentSpecialComms(campaign, specialComms);
            return;
        }

        AddText("LastAutumn_RebelRadioGreetingPlaceholder".Translate(), TextTone.Prompt);
    }

    private void PresentSpecialComms(LastAutumnCampaign campaign, PendingRebelSpecialComms comms)
    {
        if (comms == null)
            return;

        switch (comms.Kind)
        {
            case RebelSpecialCommsKind.IntroRebelRadio:
                AddResumableCommsLines(campaign, comms, IntroRebelRadioLineKeys, TextTone.Normal);
                break;
        }
    }

    private void AddResumableCommsLines(LastAutumnCampaign campaign, PendingRebelSpecialComms comms,
        string[] lineKeys, TextTone tone)
    {
        int startIndex = comms.ResumeLineIndex;
        if (startIndex >= lineKeys.Length)
        {
            campaign.CompleteRebelSpecialComms(comms);
            return;
        }

        for (int i = startIndex; i < lineKeys.Length; i++)
        {
            int nextIndex = i + 1;
            bool isLast = nextIndex >= lineKeys.Length;
            AddText(lineKeys[i].Translate(), tone, () =>
            {
                if (comms.ResumeLineIndex < nextIndex)
                    comms.ResumeLineIndex = nextIndex;
                if (isLast)
                    campaign.CompleteRebelSpecialComms(comms);
            });
        }
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f),
        Mathf.Min(640f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        if (radioComp?.parent == null || !radioComp.parent.Spawned)
        {
            Close();
            return;
        }

        if (Event.current.type == EventType.Layout)
            AdvanceTypewriter();

        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        DrawHeader(headerRect);

        Rect buttonBarRect = new Rect(inRect.x, inRect.yMax - ButtonBarHeight, inRect.width, ButtonBarHeight);

        float terminalTop = headerRect.yMax + 8f;
        float terminalHeight = buttonBarRect.y - terminalTop - 12f;
        Rect terminalRect = new Rect(inRect.x, terminalTop, inRect.width, Mathf.Max(120f, terminalHeight));

        DrawTerminal(terminalRect);
        DrawBottomButtons(buttonBarRect);

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawHeader(Rect rect)
    {
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(rect, "LastAutumn_RebelRadioTitle".Translate());
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawTerminal(Rect outerRect)
    {
        Widgets.DrawBoxSolidWithOutline(outerRect, TerminalBgColor, TerminalBorderColor, 2);

        Rect viewRect = outerRect.ContractedBy(TerminalPadding);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;

        float contentWidth = viewRect.width;
        float totalHeight = MeasureEntriesHeight(contentWidth);
        if (totalHeight > viewRect.height)
        {
            contentWidth = viewRect.width - 18f;
            totalHeight = MeasureEntriesHeight(contentWidth);
        }

        if (scrollToBottomPending)
        {
            scrollPosition.y = Mathf.Max(0f, totalHeight - viewRect.height);
            if (Event.current.type == EventType.Repaint)
                scrollToBottomPending = false;
        }

        Rect contentRect = new Rect(0f, 0f, contentWidth, Mathf.Max(viewRect.height, totalHeight));
        Widgets.BeginScrollView(viewRect, ref scrollPosition, contentRect);

        float curY = 0f;
        int visibleCount = GetVisibleEntryCount();
        for (int i = 0; i < visibleCount; i++)
        {
            TerminalEntry entry = entries[i];
            bool isCurrentReveal = i == revealEntryIndex;
            string fullDisplay = FormatTextLine(entry.Text);
            string display = isCurrentReveal
                ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                : fullDisplay;
            float h = Mathf.Max(22f, Text.CalcHeight(display, contentWidth));
            Rect lineRect = new Rect(0f, curY, contentWidth, h);
            GUI.color = entry.Tone == TextTone.Prompt ? TextPromptColor : TextNormalColor;
            Widgets.Label(lineRect, display);
            GUI.color = Color.white;
            curY += h + EntryGap;
        }

        Widgets.EndScrollView();

        Rect skipRect = new Rect(viewRect.x, viewRect.y, contentWidth, viewRect.height);
        if (IsRevealing &&
            Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            skipRect.Contains(Event.current.mousePosition))
        {
            CompletePendingReveal(notifyRevealCallbacks: true);
            Event.current.Use();
        }

        GUI.color = Color.white;
    }

    private void DrawBottomButtons(Rect rect)
    {
        int totalButtons = ActionButtonCount + 1;
        const float gap = 10f;
        float buttonWidth = (rect.width - gap * (totalButtons - 1)) / totalButtons;
        Text.Font = GameFont.Small;

        Rect acceptQuestRect = new Rect(rect.x, rect.y, buttonWidth, rect.height);
        if (Widgets.ButtonText(acceptQuestRect, "LastAutumn_RebelRadioAcceptQuest".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            HandleAcceptQuest();
        }

        string wipLabel = "LastAutumn_RebelRadioWipButton".Translate();
        for (int i = 1; i < ActionButtonCount; i++)
        {
            Rect btnRect = new Rect(rect.x + i * (buttonWidth + gap), rect.y, buttonWidth, rect.height);
            // Placeholder button: intentionally has no effect when clicked.
            Widgets.ButtonText(btnRect, wipLabel);
        }

        Rect closeRect = new Rect(
            rect.x + ActionButtonCount * (buttonWidth + gap),
            rect.y,
            buttonWidth,
            rect.height);
        if (Widgets.ButtonText(closeRect, "LastAutumn_KingdomRadioEnd".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            Close();
        }
    }

    private void HandleAcceptQuest()
    {
        CompletePendingReveal(notifyRevealCallbacks: true);
        AddText("LastAutumn_RebelRadioQueryingQuests".Translate(), TextTone.Normal);

        if (!HasRegisteredRebelQuest())
            AddText("LastAutumn_RebelRadioNoQuest".Translate(), TextTone.Normal);
    }

    private bool HasRegisteredRebelQuest()
    {
        ModContentPack radioMod = radioComp?.parent?.def?.modContentPack;
        List<QuestScriptDef> allQuests = DefDatabase<QuestScriptDef>.AllDefsListForReading;
        for (int i = 0; i < allQuests.Count; i++)
        {
            QuestScriptDef def = allQuests[i];
            if (def.modContentPack == radioMod && def.HasModExtension<RebelQuest>())
                return true;
        }

        return false;
    }

    private void AddText(string text, TextTone tone = TextTone.Normal, Action onRevealComplete = null)
    {
        if (text.NullOrEmpty())
            return;

        bool wasIdle = !IsRevealing;
        entries.Add(new TerminalEntry
        {
            Tone = tone,
            Text = text,
            OnRevealComplete = onRevealComplete
        });

        if (wasIdle)
        {
            revealCharProgress = 0f;
            lastRevealUpdateTime = Time.realtimeSinceStartup;
        }

        scrollToBottomPending = true;
    }

    private void CompletePendingReveal(bool notifyRevealCallbacks = false)
    {
        if (notifyRevealCallbacks)
        {
            for (int i = revealEntryIndex; i < entries.Count; i++)
                FireRevealComplete(entries[i]);
        }

        revealEntryIndex = entries.Count;
        revealCharProgress = 0f;
        lastRevealUpdateTime = Time.realtimeSinceStartup;
        scrollToBottomPending = true;
    }

    private static void FireRevealComplete(TerminalEntry entry)
    {
        if (entry?.OnRevealComplete == null)
            return;

        Action callback = entry.OnRevealComplete;
        entry.OnRevealComplete = null;
        callback();
    }

    private void AdvanceTypewriter()
    {
        float now = Time.realtimeSinceStartup;
        float dt = Mathf.Clamp(now - lastRevealUpdateTime, 0f, 0.1f);
        lastRevealUpdateTime = now;

        if (revealEntryIndex >= entries.Count)
            return;

        float budget = dt * TypewriterCharsPerSecond;
        if (budget <= 0f)
            return;

        int prevEntry = revealEntryIndex;
        int prevChars = (int)revealCharProgress;

        while (revealEntryIndex < entries.Count && budget > 0f)
        {
            TerminalEntry current = entries[revealEntryIndex];
            float targetCost = Mathf.Max(1, CountVisibleChars(FormatTextLine(current.Text)));
            float remaining = targetCost - revealCharProgress;
            if (budget >= remaining)
            {
                budget -= remaining;
                revealEntryIndex++;
                revealCharProgress = 0f;
                FireRevealComplete(current);
            }
            else
            {
                revealCharProgress += budget;
                budget = 0f;
            }
        }

        if (revealEntryIndex != prevEntry || (int)revealCharProgress != prevChars)
            scrollToBottomPending = true;
    }

    private int GetVisibleEntryCount() =>
        entries.Count == 0 ? 0 : Mathf.Min(entries.Count, revealEntryIndex + 1);

    private float MeasureEntriesHeight(float contentWidth)
    {
        float height = 0f;
        int visibleCount = GetVisibleEntryCount();
        for (int i = 0; i < visibleCount; i++)
        {
            TerminalEntry entry = entries[i];
            bool isCurrentReveal = i == revealEntryIndex;
            string fullDisplay = FormatTextLine(entry.Text);
            string display = isCurrentReveal
                ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                : fullDisplay;
            height += Mathf.Max(22f, Text.CalcHeight(display, contentWidth)) + EntryGap;
        }
        return height;
    }

    private static string FormatTextLine(string text) => ">> " + text;

    private static int CountVisibleChars(string fullText)
    {
        if (fullText.NullOrEmpty())
            return 0;

        int count = 0;
        for (int i = 0; i < fullText.Length; i++)
        {
            if (char.IsHighSurrogate(fullText[i]) && i + 1 < fullText.Length)
                i++;
            count++;
        }
        return count;
    }

    private static string SliceRevealText(string fullText, int charCount)
    {
        if (fullText.NullOrEmpty() || charCount <= 0)
            return string.Empty;

        int visible = 0;
        var sb = new StringBuilder(fullText.Length);
        for (int i = 0; i < fullText.Length; i++)
        {
            if (visible >= charCount)
                break;

            sb.Append(fullText[i]);
            if (char.IsHighSurrogate(fullText[i]) && i + 1 < fullText.Length)
                sb.Append(fullText[++i]);
            visible++;
        }

        return sb.ToString();
    }
}
