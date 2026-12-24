using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed class Dialog_KingdomRadio : Window
{
    private enum EntryKind
    {
        Text,
        Separator,
        Option
    }

    private enum TextTone
    {
        Normal,
        Prompt,
        Muted,
        Success,
        Warning,
        Error,
        Purple,
        Red
    }

    private sealed class TerminalEntry
    {
        public EntryKind Kind;
        public RadioEntrySource Source;
        public TextTone Tone;
        public string Timestamp;
        public string SenderTag;
        public string Text;
        public int GroupId;
        public int OptionIndex;
        public string DisabledReason;
        public Action OnClick;
        public bool WasChosen;
        public Action OnRevealComplete;
    }

    private readonly struct BottomButtonSpec
    {
        public readonly string Label;
        public readonly string DisabledReason;
        public readonly bool IsUrgent;
        public readonly Action OnClick;

        public BottomButtonSpec(string label, Action onClick, string disabledReason = null, bool isUrgent = false)
        {
            Label = label;
            OnClick = onClick;
            DisabledReason = disabledReason;
            IsUrgent = isUrgent;
        }
    }

    private const int MaxEntries = 240;
    private const float HeaderHeight = 32f;
    private const float ButtonBarHeight = 52f;
    private const float TerminalPadding = 14f;
    private const float EntryGap = 4f;
    private const float SeparatorHeight = 16f;
    private const float OptionVerticalPad = 4f;
    private const float TypewriterCharsPerSecond = 120f;
    private const float SeparatorRevealCharCost = 6f;

    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.96f);
    private static readonly Color TerminalBorderColor = new Color(0.32f, 0.40f, 0.44f, 0.90f);
    private static readonly Color SeparatorColor = new Color(0.36f, 0.45f, 0.49f, 0.72f);

    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextPromptColor = new Color(0.95f, 0.98f, 1.00f);
    private static readonly Color TextMutedColor = new Color(0.58f, 0.65f, 0.68f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextErrorColor = new Color(0.96f, 0.44f, 0.42f);
    private static readonly Color TextPurpleColor = new Color(0.78f, 0.52f, 0.98f);
    private static readonly Color TextRedColor = new Color(0.96f, 0.32f, 0.32f);

    // Interactive latest printed options: bright terminal blue (or purple/red for special comms).
    private static readonly Color ActiveOptionColor = new Color(0.36f, 0.72f, 1.00f);
    private static readonly Color ActiveOptionDisabledColor = new Color(0.38f, 0.48f, 0.58f);

    private static readonly Color PurpleOptionColor = new Color(0.80f, 0.54f, 1.00f);
    private static readonly Color PurpleExpiredOptionColor = new Color(0.46f, 0.38f, 0.54f);
    private static readonly Color PurpleExpiredChosenOptionColor = new Color(0.62f, 0.46f, 0.76f);

    private static readonly Color RedOptionColor = new Color(0.98f, 0.38f, 0.38f);
    private static readonly Color RedExpiredOptionColor = new Color(0.54f, 0.34f, 0.34f);
    private static readonly Color RedExpiredChosenOptionColor = new Color(0.78f, 0.42f, 0.42f);

    // Older printed options: dimmed and strictly non-interactive.
    private static readonly Color ExpiredOptionColor = new Color(0.40f, 0.45f, 0.50f);
    private static readonly Color ExpiredChosenOptionColor = new Color(0.46f, 0.63f, 0.78f);

    private static readonly Color ButtonDisabledColor = new Color(0.62f, 0.62f, 0.62f);
    private static readonly Color UrgentButtonBorderColor = new Color(0.95f, 0.72f, 0.28f, 0.90f);

    private readonly CompKingdomRadio radioComp;
    private readonly Map map;
    private readonly List<TerminalEntry> entries = new List<TerminalEntry>();
    private readonly List<RadioTelemetryItem> telemetryScratch = new List<RadioTelemetryItem>(5);

    private Vector2 scrollPosition;
    private bool scrollToBottomPending;
    private int nextOptionGroupId = 1;
    private int activeOptionGroupId;
    private int activeOptionGroupCount;

    private int revealEntryIndex;
    private float revealCharProgress;
    private float lastRevealUpdateTime;
    private RadioBoot boot;

    private bool IsRevealing => revealEntryIndex < entries.Count;

    public Dialog_KingdomRadio(CompKingdomRadio radioComp)
    {
        this.radioComp = radioComp;
        map = radioComp.parent.Map;

        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnAccept = false;
        soundAppear = SoundDefOf.CommsWindow_Open;
        soundClose = SoundDefOf.CommsWindow_Close;

        boot = RadioBoot.Begin(rebel: false);
        lastRevealUpdateTime = Time.realtimeSinceStartup;
        PrintInitialStatus();
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f),
        Mathf.Min(640f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null || radioComp?.parent == null || !radioComp.parent.Spawned ||
            LastAutumnCampaign.KingdomIsHostile || KingdomGoodwillPenalties.AreAllContributionExchangesBlocked)
        {
            Close();
            return;
        }

        if (boot != null)
        {
            if (boot.Draw(inRect))
                return;
            boot = null;
            lastRevealUpdateTime = Time.realtimeSinceStartup;
            if (Event.current.type == EventType.Used)
                return;
        }

        if (Event.current.type == EventType.Layout)
            AdvanceTypewriter();

        Action deferredAction = null;
        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        DrawHeader(headerRect, campaign, ref deferredAction);

        Rect buttonBarRect = new Rect(inRect.x, inRect.yMax - ButtonBarHeight, inRect.width, ButtonBarHeight);

        float terminalTop = headerRect.yMax + 8f;
        float terminalHeight = buttonBarRect.y - terminalTop - 12f;
        Rect terminalRect = new Rect(inRect.x, terminalTop, inRect.width, Mathf.Max(120f, terminalHeight));

        Action terminalAction = DrawTerminal(terminalRect);
        if (deferredAction == null)
            deferredAction = terminalAction;
        DrawBottomButtons(buttonBarRect, campaign, ref deferredAction);

        if (deferredAction != null)
            deferredAction();

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawHeader(Rect rect, LastAutumnCampaign campaign, ref Action deferredAction)
    {
        Text.Font = GameFont.Small;
        float rightX = rect.xMax;

        string balanceText = "LastAutumn_KingdomRadioExchangeBalance".Translate(campaign.KingdomContribution);
        float badgeWidth = Text.CalcSize(balanceText).x + 18f;
        Rect badgeRect = new Rect(rightX - badgeWidth, rect.y + 3f, badgeWidth, rect.height - 6f);
        Widgets.DrawBoxSolidWithOutline(
            badgeRect,
            new Color(0.11f, 0.14f, 0.16f, 0.9f),
            new Color(0.32f, 0.42f, 0.48f, 0.85f));
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = TextNormalColor;
        Widgets.Label(badgeRect, balanceText);
        rightX = badgeRect.x - 8f;

        KingdomGoodwillPenaltyTier penaltyTier = KingdomGoodwillPenalties.GetCurrentTier();
        if (KingdomGoodwillPenalties.HasActivePenalty)
        {
            bool severe = penaltyTier >= KingdomGoodwillPenaltyTier.Tier2 ||
                KingdomGoodwillPenalties.IsCampaignTowerSelfDestructActive;
            string penaltyLabel = KingdomGoodwillPenalties.GetTierBadgeLabel(penaltyTier);
            float penaltyWidth = Text.CalcSize(penaltyLabel).x + 18f;
            Rect penaltyRect = new Rect(rightX - penaltyWidth, rect.y + 3f, penaltyWidth, rect.height - 6f);
            Color bgColor = severe
                ? new Color(0.32f, 0.10f, 0.10f, 0.92f)
                : new Color(0.30f, 0.22f, 0.08f, 0.90f);
            Color borderColor = severe
                ? new Color(0.96f, 0.40f, 0.38f, 0.92f)
                : new Color(0.95f, 0.72f, 0.28f, 0.90f);
            Widgets.DrawBoxSolidWithOutline(penaltyRect, bgColor, borderColor);
            if (Mouse.IsOver(penaltyRect))
                Widgets.DrawHighlight(penaltyRect);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = severe ? TextErrorColor : TextWarningColor;
            Widgets.Label(penaltyRect, penaltyLabel);
            TooltipHandler.TipRegion(penaltyRect, KingdomGoodwillPenalties.BuildRadioBadgeTooltip(penaltyTier));
            if (Widgets.ButtonInvisible(penaltyRect) && deferredAction == null)
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                string clickedLabel = penaltyLabel;
                deferredAction = () =>
                {
                    CompletePendingReveal();
                    InvalidateActiveOptions();
                    AddSeparatorIfNeeded();
                    AddTx(clickedLabel);
                    AppendActivePenalties(addSeparatorBefore: false);
                };
            }
            rightX = penaltyRect.x - 10f;
        }

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(rect.x, rect.y, Mathf.Max(80f, rightX - rect.x), rect.height),
            "LastAutumn_KingdomRadioTitle".Translate());

        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawTelemetryStrip(Rect stripRect)
    {
        CompKingdomRadio.KingdomRadioTelemetry telemetry = CompKingdomRadio.CollectTelemetry(map);
        telemetryScratch.Clear();

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryTemp".Translate(telemetry.TemperatureOffset.ToStringTemperatureOffset("F0")),
            TextNormalColor));

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryLight".Translate(telemetry.SkyLightLoss.ToStringPercent("F1")),
            TextNormalColor));

        string goodwillValue = telemetry.Goodwill.HasValue
            ? (telemetry.Goodwill.Value > 0 ? "+" + telemetry.Goodwill.Value : telemetry.Goodwill.Value.ToString())
            : "-";
        Color goodwillColor = TextNormalColor;
        if (telemetry.Goodwill.HasValue)
        {
            if (telemetry.Goodwill.Value <= -50)
                goodwillColor = TextErrorColor;
            else if (telemetry.Goodwill.Value <= -25)
                goodwillColor = TextWarningColor;
            else if (telemetry.Goodwill.Value > 0)
                goodwillColor = TextSuccessColor;
        }
        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryGoodwill".Translate(goodwillValue),
            goodwillColor));

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryContribution".Translate(telemetry.Contribution),
            TextPromptColor));

        string concealValue = telemetry.ConcealmentEnabled
            ? telemetry.Concealment.ToStringPercent("F1")
            : "-";
        Color concealColor = telemetry.ConcealmentEnabled && telemetry.Concealment < 0.5f
            ? TextWarningColor
            : TextNormalColor;
        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryConcealment".Translate(concealValue),
            concealColor));

        RadioTerminalHelper.DrawTelemetryStrip(stripRect, telemetryScratch, CompKingdomRadio.BuildStatusText(map));
    }

    private Action DrawTerminal(Rect outerRect)
    {
        Widgets.DrawBoxSolidWithOutline(outerRect, TerminalBgColor, TerminalBorderColor, 2);

        Rect innerBox = outerRect.ContractedBy(2f);
        Rect telemetryRect = new Rect(innerBox.x, innerBox.y, innerBox.width, RadioTerminalHelper.TelemetryStripHeight);
        DrawTelemetryStrip(telemetryRect);

        float pad = TerminalPadding - 2f;
        Rect viewRect = new Rect(
            innerBox.x + pad,
            telemetryRect.yMax + 8f,
            innerBox.width - pad * 2f,
            Mathf.Max(60f, innerBox.yMax - telemetryRect.yMax - 8f - pad));
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;

        // Measure total content height first (accounting for scrollbar width if needed).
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

        Action deferredOptionClick = null;
        float curY = 0f;
        int visibleCount = GetVisibleEntryCount();

        for (int i = 0; i < visibleCount; i++)
        {
            TerminalEntry entry = entries[i];
            bool isCurrentReveal = i == revealEntryIndex;

            switch (entry.Kind)
            {
                case EntryKind.Separator:
                {
                    float progress = isCurrentReveal
                        ? Mathf.Clamp01(revealCharProgress / SeparatorRevealCharCost)
                        : 1f;
                    RadioTerminalHelper.DrawDashedSeparator(
                        new Rect(0f, curY, contentWidth, SeparatorHeight),
                        SeparatorColor,
                        progress);
                    curY += SeparatorHeight + EntryGap;
                    break;
                }

                case EntryKind.Text:
                {
                    string fullDisplay = FormatTextEntry(entry);
                    string display = isCurrentReveal
                        ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                        : fullDisplay;
                    float h = Mathf.Max(22f, Text.CalcHeight(display, contentWidth));
                    Rect lineRect = new Rect(0f, curY, contentWidth, h);
                    GUI.color = entry.Source == RadioEntrySource.Tx
                        ? RadioTerminalHelper.TextTxColor
                        : GetToneColor(entry.Tone);
                    Widgets.Label(lineRect, display);
                    GUI.color = Color.white;
                    curY += h + EntryGap;
                    break;
                }

                case EntryKind.Option:
                {
                    bool isLatest = entry.GroupId == activeOptionGroupId && activeOptionGroupId != 0;
                    bool isClickable = isLatest && entry.DisabledReason.NullOrEmpty();

                    string fullDisplay = FormatOptionEntry(entry);
                    string display = isCurrentReveal
                        ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                        : fullDisplay;
                    float textPadLeft = RadioTerminalHelper.OptionGutterWidth;
                    float textWidth = Mathf.Max(40f, contentWidth - textPadLeft - 8f);
                    float textHeight = Mathf.Max(22f, Text.CalcHeight(display, textWidth));
                    float rowHeight = textHeight + OptionVerticalPad * 2f;
                    Rect rowRect = new Rect(0f, curY, contentWidth, rowHeight);

                    bool isPurple = entry.Tone == TextTone.Purple;
                    bool isRed = entry.Tone == TextTone.Red;
                    bool hovered = isClickable && Mouse.IsOver(rowRect);
                    Color activeColor = isPurple
                        ? PurpleOptionColor
                        : (isRed ? RedOptionColor : ActiveOptionColor);

                    Color textColor;
                    string gutterGlyph = null;
                    if (hovered)
                    {
                        Widgets.DrawBoxSolid(rowRect, new Color(activeColor.r, activeColor.g, activeColor.b, 0.92f));
                        textColor = RadioTerminalHelper.InvertedOptionTextColor;
                        gutterGlyph = "<b>></b>";
                    }
                    else if (isClickable)
                    {
                        textColor = activeColor;
                    }
                    else if (isLatest)
                    {
                        textColor = ActiveOptionDisabledColor;
                        gutterGlyph = "×";
                    }
                    else
                    {
                        if (isPurple)
                            textColor = entry.WasChosen ? PurpleExpiredChosenOptionColor : PurpleExpiredOptionColor;
                        else if (isRed)
                            textColor = entry.WasChosen ? RedExpiredChosenOptionColor : RedExpiredOptionColor;
                        else
                            textColor = entry.WasChosen ? ExpiredChosenOptionColor : ExpiredOptionColor;

                        if (entry.WasChosen)
                            gutterGlyph = "✓";
                    }

                    GUI.color = textColor;
                    if (!gutterGlyph.NullOrEmpty())
                    {
                        Rect gutterRect = new Rect(rowRect.x + 4f, rowRect.y + OptionVerticalPad, textPadLeft - 4f, textHeight);
                        Widgets.Label(gutterRect, gutterGlyph);
                    }

                    Rect labelRect = new Rect(rowRect.x + textPadLeft, rowRect.y + OptionVerticalPad, textWidth, textHeight);
                    Widgets.Label(labelRect, display);
                    GUI.color = Color.white;

                    if (isClickable)
                    {
                        if (Widgets.ButtonInvisible(rowRect) && deferredOptionClick == null)
                        {
                            TerminalEntry clickedEntry = entry;
                            int expectedGroup = activeOptionGroupId;
                            deferredOptionClick = () => ExecuteOption(clickedEntry, expectedGroup);
                        }
                    }
                    else if (isLatest && !entry.DisabledReason.NullOrEmpty())
                    {
                        TooltipHandler.TipRegion(rowRect, entry.DisabledReason);
                    }
                    else if (!isLatest)
                    {
                        TooltipHandler.TipRegion(rowRect, "LastAutumn_KingdomRadioOptionExpired".Translate());
                    }

                    curY += rowHeight + EntryGap;
                    break;
                }
            }
        }

        if (!IsRevealing)
        {
            Rect promptRect = new Rect(0f, curY + 2f, contentWidth, RadioTerminalHelper.IdlePromptHeight);
            RadioTerminalHelper.DrawIdlePrompt(promptRect, "PROJ-143 > ");
        }

        Widgets.EndScrollView();

        // Clicking inside the terminal content area while typing immediately reveals pending text.
        Rect skipRect = new Rect(viewRect.x, viewRect.y, contentWidth, viewRect.height);
        if (IsRevealing && deferredOptionClick == null &&
            Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            skipRect.Contains(Event.current.mousePosition))
        {
            CompletePendingReveal(notifyRevealCallbacks: true);
            Event.current.Use();
        }

        GUI.color = Color.white;
        return deferredOptionClick;
    }

    private void ExecuteOption(TerminalEntry clickedEntry, int expectedGroup)
    {
        // Strict guard: only the latest active printed option group can ever fire, and at most once.
        if (clickedEntry == null || expectedGroup == 0 || activeOptionGroupId != expectedGroup ||
            clickedEntry.GroupId != expectedGroup || !clickedEntry.DisabledReason.NullOrEmpty())
        {
            return;
        }

        CompletePendingReveal();
        clickedEntry.WasChosen = true;
        activeOptionGroupId = 0;
        SoundDefOf.Click.PlayOneShotOnCamera();

        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        AddTx(clickedEntry.Text);
        clickedEntry.OnClick?.Invoke();
    }

    private void DrawBottomButtons(Rect rect, LastAutumnCampaign campaign, ref Action deferredAction)
    {
        var buttons = new List<BottomButtonSpec>(7);

        // 1. Exchange supplies (submenu)
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioExchangeSupplies".Translate(),
            () => ShowExchangeMenu(campaign, echoCommand: true)));

        // 2. Accept a quest (direct action)
        string questDisabled = campaign.KingdomQuestCooldownRemaining > 0
            ? (string)"LastAutumn_KingdomRadioCooldown".Translate(
                campaign.KingdomQuestCooldownRemaining.ToStringTicksToPeriod())
            : null;
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioAcceptQuest".Translate(),
            () => HandleAcceptQuest(campaign),
            questDisabled));

        // 3. Submit supplies (submenu)
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioSubmitSupplies".Translate(),
            () => ShowSubmitSupplyTypeMenu(echoCommand: true)));

        // 4. Talent recruitment (opens dedicated recruitment window)
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioRecruitTalent".Translate(),
            OpenRecruitmentDialog));

        // 5. Call Kingdom trade caravan (submenu; disabled after Chapter 3)
        string caravanDisabled = campaign.IsKingdomCaravanDisabledByChapter
            ? (string)"LastAutumn_KingdomRadioCallCaravanDisabledAfterChapter3".Translate()
            : null;
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioCallCaravan".Translate(),
            () => ShowCallCaravanMenu(campaign),
            caravanDisabled));

        // 6. Logistics & dispatches (coal manifest batch inquiry & covert codebook copying)
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioLogisticsDocs".Translate(),
            () => ShowLogisticsAndDocsMenu(echoCommand: true)));

        // 7. Conditional: Explain auditor's cause of death (submenu)
        QuestPart_WinterTax activeAudit = WinterTax.FindAuditorAwaitingExplanation();
        if (activeAudit != null)
        {
            buttons.Add(new BottomButtonSpec(
                "LastAutumn_KingdomRadioExplainAuditorDeath".Translate(),
                () => ShowExplainAuditorDeathMenu(activeAudit, echoCommand: true),
                isUrgent: true));
        }

        // 7. End communications
        buttons.Add(new BottomButtonSpec(
            "LastAutumn_KingdomRadioEnd".Translate(),
            () => Close()));

        const float gap = 10f;
        float buttonWidth = (rect.width - gap * (buttons.Count - 1)) / buttons.Count;
        Text.Font = GameFont.Small;

        for (int i = 0; i < buttons.Count; i++)
        {
            BottomButtonSpec spec = buttons[i];
            Rect btnRect = new Rect(rect.x + i * (buttonWidth + gap), rect.y, buttonWidth, rect.height);
            bool disabled = !spec.DisabledReason.NullOrEmpty();

            if (disabled)
                GUI.color = ButtonDisabledColor;

            bool clicked = Widgets.ButtonText(btnRect, spec.Label);
            GUI.color = Color.white;

            if (spec.IsUrgent && !disabled)
            {
                GUI.color = UrgentButtonBorderColor;
                Widgets.DrawBox(btnRect, 2);
                GUI.color = Color.white;
            }

            if (disabled)
                TooltipHandler.TipRegion(btnRect, spec.DisabledReason);

            if (clicked && deferredAction == null)
            {
                if (disabled)
                {
                    SoundDefOf.ClickReject.PlayOneShotOnCamera();
                    string label = spec.Label;
                    string reason = spec.DisabledReason;
                    deferredAction = () =>
                    {
                        CompletePendingReveal();
                        InvalidateActiveOptions();
                        AddSeparatorIfNeeded();
                        AddTx(label);
                        AddSystem(reason, TextTone.Warning);
                    };
                }
                else
                {
                    SoundDefOf.Click.PlayOneShotOnCamera();
                    Action action = spec.OnClick;
                    deferredAction = () =>
                    {
                        CompletePendingReveal();
                        action();
                    };
                }
            }
        }
    }

    private void PrintInitialStatus()
    {
        AppendActivePenalties(addSeparatorBefore: false);

        if (entries.Count > 0)
            AddSeparator();

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        PendingKingdomSpecialComms specialComms = campaign?.GetOrScheduleActiveSpecialComms();
        if (specialComms != null)
        {
            PresentSpecialComms(campaign, specialComms, isOpening: true);
            return;
        }

        AddRx(CompKingdomRadio.PickDailyGreeting(), TextTone.Prompt);
        AppendRoyalHearingOptions(campaign);
    }

    private void AppendActivePenalties(bool addSeparatorBefore)
    {
        KingdomGoodwillPenaltyTier tier = KingdomGoodwillPenalties.GetCurrentTier();
        List<string> penaltyLines = KingdomGoodwillPenalties.GetActivePenaltyLines(tier);
        if (penaltyLines.Count == 0)
            return;

        if (addSeparatorBefore)
            AddSeparatorIfNeeded();

        TextTone tone = tier >= KingdomGoodwillPenaltyTier.Tier2 ||
            KingdomGoodwillPenalties.IsCampaignTowerSelfDestructActive
            ? TextTone.Error
            : TextTone.Warning;
        AddSystem(KingdomGoodwillPenalties.GetTierTitle(tier), tone);
        for (int i = 0; i < penaltyLines.Count; i++)
            AddSystem("· " + penaltyLines[i], tone);
    }

    private void AppendRoyalHearingOptions(LastAutumnCampaign campaign)
    {
        if (campaign == null)
            return;

        QuestPart_Project144Raid switchableC2 = campaign.FindSwitchableToC2Quest();
        bool hasApplyBlueprint = campaign.CanShowApplyBoilerBlueprintOption;
        bool hasDepartmentOptions = !hasApplyBlueprint && campaign.CanShowRoyalHearingDepartmentOptions;

        if (!hasApplyBlueprint && !hasDepartmentOptions && switchableC2 == null)
            return;

        int groupId = BeginOptionGroup();

        if (hasApplyBlueprint)
        {
            AddOption(groupId, "LastAutumn_RoyalHearing_OptApplyBlueprint".Translate(),
                () => HandleApplyBoilerBlueprint(campaign));
        }
        else if (hasDepartmentOptions)
        {
            if (!campaign.RoyalHearingInteriorIssued)
            {
                AddOption(groupId, "LastAutumn_RoyalHearing_OptContactInterior".Translate(),
                    () => HandleContactRoyalHearingDepartment(campaign, RoyalHearingDepartment.Interior));
            }
            if (!campaign.RoyalHearingInspectorateIssued)
            {
                AddOption(groupId, "LastAutumn_RoyalHearing_OptContactInspectorate".Translate(),
                    () => HandleContactRoyalHearingDepartment(campaign, RoyalHearingDepartment.Inspectorate));
            }
            if (!campaign.RoyalHearingEngineeringIssued)
            {
                AddOption(groupId, "LastAutumn_RoyalHearing_OptContactEngineering".Translate(),
                    () => HandleContactRoyalHearingDepartment(campaign, RoyalHearingDepartment.Engineering));
            }
        }

        if (switchableC2 != null)
        {
            AddOption(groupId, "LastAutumn_Project144_KingdomOptSwitchC2".Translate(),
                () => HandlePromptSwitchToC2(campaign, switchableC2),
                tone: TextTone.Red);
        }
    }

    private void HandlePromptSwitchToC2(LastAutumnCampaign campaign, QuestPart_Project144Raid questPart)
    {
        if (campaign == null || !CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        if (questPart == null || !questPart.CanSwitchToC2)
        {
            AddSystem("LastAutumn_Project144_KingdomSwitchC2Unavailable".Translate(), TextTone.Warning);
            AppendRoyalHearingOptions(campaign);
            return;
        }

        AddRx("LastAutumn_Project144_KingdomSwitchC2Prompt1".Translate(), TextTone.Warning);
        AddSystem("LastAutumn_Project144_KingdomSwitchC2Prompt2".Translate(), TextTone.Warning);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_Project144_KingdomOptSwitchC2Confirm".Translate(), () =>
        {
            if (!CompKingdomRadio.CheckCanContactKingdom())
            {
                Close();
                return;
            }

            if (questPart.SwitchToBetrayRebels())
            {
                AddRx("LastAutumn_Project144_KingdomSwitchC2Reply1".Translate(), TextTone.Normal);
                AddRx("LastAutumn_Project144_KingdomSwitchC2Reply2".Translate(), TextTone.Success);
            }
            else
            {
                AddSystem("LastAutumn_Project144_KingdomSwitchC2Unavailable".Translate(), TextTone.Warning);
            }

            AppendRoyalHearingOptions(campaign);
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_Project144_KingdomOptSwitchC2Cancel".Translate(), () =>
        {
            AddSystem("LastAutumn_Project144_KingdomSwitchC2Cancelled".Translate(), TextTone.Muted);
            AppendRoyalHearingOptions(campaign);
        });
    }

    private void HandleApplyBoilerBlueprint(LastAutumnCampaign campaign)
    {
        if (campaign == null || !CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        campaign.MarkRoyalHearingAppliedForBlueprint();
        AddRx("LastAutumn_RoyalHearing_ApplyReply1".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RoyalHearing_ApplyReply2".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RoyalHearing_ApplyReply3".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RoyalHearing_ApplyReply4".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RoyalHearing_ApplyReply5".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RoyalHearing_ApplyReply6".Translate(), TextTone.Normal);

        AppendRoyalHearingOptions(campaign);
    }

    private void HandleContactRoyalHearingDepartment(LastAutumnCampaign campaign, RoyalHearingDepartment department)
    {
        if (campaign == null || !CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        Quest quest = campaign.TryStartRoyalHearingSubQuest(department, map);
        if (quest == null)
        {
            AddSystem("LastAutumn_KingdomRadioNoQuest".Translate(), TextTone.Warning);
        }
        else
        {
            string replyKey = department switch
            {
                RoyalHearingDepartment.Interior => "LastAutumn_RoyalHearing_InteriorChannelReply",
                RoyalHearingDepartment.Inspectorate => "LastAutumn_RoyalHearing_InspectorateChannelReply",
                RoyalHearingDepartment.Engineering => "LastAutumn_RoyalHearing_EngineeringChannelReply",
                _ => null
            };
            if (!string.IsNullOrEmpty(replyKey))
                AddSystem(replyKey.Translate(), TextTone.Normal);
            AddSystem("LastAutumn_KingdomRadioQuestReceived".Translate(quest.name), TextTone.Success);
        }

        AppendRoyalHearingOptions(campaign);
    }

    private void PresentSpecialComms(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms, bool isOpening)
    {
        if (comms == null)
            return;

        switch (comms.Kind)
        {
            case KingdomSpecialCommsKind.IntroHazelnut:
                ShowIntroHazelnut(campaign, comms);
                break;

            case KingdomSpecialCommsKind.IntroMetaHints:
                if (comms.ResumeNodeId == PendingKingdomSpecialComms.IntroMetaHintsDetailNodeId)
                    ShowIntroMetaHintsDetail(campaign, comms);
                else
                    ShowIntroMetaHintsStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.DeserterCompleted:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                if (comms.ResumeNodeId == PendingKingdomSpecialComms.DeserterCompletedRetryNodeId)
                    ShowDeserterCompletedRetry(campaign, comms, isResume: true);
                else
                    ShowDeserterCompletedStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.DeserterFailed:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                ShowDeserterFailedStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.DeserterExpired:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                ShowDeserterExpiredStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.RebelContact:
                if (comms.ResumeNodeId == PendingKingdomSpecialComms.RebelContactOfferNodeId)
                    ShowRebelContactOffer(campaign, comms);
                else
                    ShowRebelContactStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.RoyalHearingHints:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                AddResumableCommsLines(campaign, comms, RoyalHearingHintsLineKeys, TextTone.Normal,
                    () => AppendRoyalHearingOptions(campaign));
                break;

            case KingdomSpecialCommsKind.SnowpiercerCompleted:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                AddResumableCommsLines(campaign, comms, SnowpiercerCompletedLineKeys, TextTone.Normal,
                    () => AppendRoyalHearingOptions(campaign));
                break;

            case KingdomSpecialCommsKind.ConcealmentBelowHalf:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                AddResumableCommsLines(campaign, comms, ConcealmentBelowHalfLineKeys, TextTone.Normal,
                    () => AppendRoyalHearingOptions(campaign));
                break;

            case KingdomSpecialCommsKind.DoubleAgentProbe:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                ShowDoubleAgentProbeStart(campaign, comms);
                break;

            case KingdomSpecialCommsKind.Chapter4DeadManSwitch:
                if (isOpening)
                    AddRx("LastAutumn_KingdomRadioGreeting3".Translate(), TextTone.Prompt);
                AddResumableCommsLines(campaign, comms, Chapter4DeadManSwitchLineKeys, TextTone.Normal,
                    () => AppendRoyalHearingOptions(campaign));
                break;
        }
    }

    private static readonly string[] IntroHazelnutLineKeys =
    {
        "LastAutumn_SpecialComms_IntroHazelnut_Line1",
        "LastAutumn_SpecialComms_IntroHazelnut_Line2",
        "LastAutumn_SpecialComms_IntroHazelnut_Line3",
        "LastAutumn_SpecialComms_IntroHazelnut_Line4",
        "LastAutumn_SpecialComms_IntroHazelnut_Line5"
    };

    private static readonly string[] IntroMetaHintsDetailKeys =
    {
        "LastAutumn_SpecialComms_IntroMetaHints_Detail1",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail2",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail3",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail4",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail5",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail6",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail7",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail8",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail9",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail10",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail11",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail12",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail13",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail14",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail15",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail16",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail17",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail18",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail19",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail20",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail21",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail22",
        "LastAutumn_SpecialComms_IntroMetaHints_Detail23"
    };

    private static readonly string[] RoyalHearingHintsLineKeys =
    {
        "LastAutumn_SpecialComms_RoyalHearingHints_Line1",
        "LastAutumn_SpecialComms_RoyalHearingHints_Line2",
        "LastAutumn_SpecialComms_RoyalHearingHints_Line3",
        "LastAutumn_SpecialComms_RoyalHearingHints_Line4",
        "LastAutumn_SpecialComms_RoyalHearingHints_Line5",
        "LastAutumn_SpecialComms_RoyalHearingHints_Line6"
    };

    private static readonly string[] SnowpiercerCompletedLineKeys =
    {
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line1",
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line2",
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line3",
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line4",
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line5",
        "LastAutumn_SpecialComms_SnowpiercerCompleted_Line6"
    };

    private static readonly string[] ConcealmentBelowHalfLineKeys =
    {
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line1",
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line2",
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line3",
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line4",
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line5",
        "LastAutumn_SpecialComms_ConcealmentBelowHalf_Line6"
    };

    private static readonly string[] Chapter4DeadManSwitchLineKeys =
    {
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line1",
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line2",
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line3",
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line4",
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line5",
        "LastAutumn_SpecialComms_Chapter4DeadManSwitch_Line6"
    };

    private void ShowIntroHazelnut(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddResumableCommsLines(campaign, comms, IntroHazelnutLineKeys, TextTone.Normal);
    }

    private void ShowIntroMetaHintsStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddRx("LastAutumn_SpecialComms_IntroMetaHints_Intro1".Translate(), TextTone.Purple, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_IntroMetaHints_Intro2".Translate(), TextTone.Purple, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_IntroMetaHints_Intro3".Translate(), TextTone.Purple, senderTag: "???");

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_IntroMetaHints_Opt1".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_IntroMetaHints_Opt1_Reply1".Translate(), TextTone.Purple, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_IntroMetaHints_Opt1_Reply2".Translate(), TextTone.Purple, senderTag: "???");
        }, tone: TextTone.Purple);

        AddOption(groupId, "LastAutumn_SpecialComms_IntroMetaHints_Opt2".Translate(), () =>
        {
            comms.ResumeNodeId = PendingKingdomSpecialComms.IntroMetaHintsDetailNodeId;
            ShowIntroMetaHintsDetail(campaign, comms);
        }, tone: TextTone.Purple);
    }

    private void ShowIntroMetaHintsDetail(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddResumableCommsLines(campaign, comms, IntroMetaHintsDetailKeys, TextTone.Purple, senderTag: "???");
    }

    private void AddResumableCommsLines(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms,
        string[] lineKeys, TextTone tone, Action onCompleted = null, string senderTag = null)
    {
        int startIndex = comms.ResumeLineIndex;
        if (startIndex >= lineKeys.Length)
        {
            campaign.CompleteSpecialComms(comms);
            onCompleted?.Invoke();
            return;
        }

        for (int i = startIndex; i < lineKeys.Length; i++)
        {
            int nextIndex = i + 1;
            bool isLast = nextIndex >= lineKeys.Length;
            AddRx(lineKeys[i].Translate(), tone, () =>
            {
                if (comms.ResumeLineIndex < nextIndex)
                    comms.ResumeLineIndex = nextIndex;
                if (isLast)
                {
                    campaign.CompleteSpecialComms(comms);
                    onCompleted?.Invoke();
                }
            }, senderTag);
        }
    }

    private void ShowDoubleAgentProbeStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Intro1".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Intro2".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Intro3".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Intro4".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Intro5".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_DoubleAgentProbe_Opt1".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt1_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt1_Reply2".Translate(), TextTone.Normal);
            AppendRoyalHearingOptions(campaign);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DoubleAgentProbe_Opt2".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt2_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt2_Reply2".Translate(), TextTone.Normal);
            AppendRoyalHearingOptions(campaign);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DoubleAgentProbe_Opt3".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt3_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt3_Reply2".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DoubleAgentProbe_Opt3_Reply3".Translate(), TextTone.Normal);
            AppendRoyalHearingOptions(campaign);
        });
    }

    private void ShowDeserterCompletedStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        string name = comms.SubjectName;
        string obj = comms.ObjectivePronoun;

        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Intro1".Translate(name), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Intro2".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Intro3".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Intro4".Translate(name), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Intro5".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_DeserterCompleted_Opt1".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt1_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt1_Reply2".Translate(), TextTone.Normal);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DeserterCompleted_Opt2".Translate(name, obj), () =>
        {
            comms.ResumeNodeId = PendingKingdomSpecialComms.DeserterCompletedRetryNodeId;
            ShowDeserterCompletedRetry(campaign, comms, isResume: false);
        });
    }

    private void ShowDeserterCompletedRetry(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms, bool isResume)
    {
        string name = comms.SubjectName;
        string obj = comms.ObjectivePronoun;

        if (!isResume)
            AddSystem("LastAutumn_SpecialComms_StaticInterference".Translate(), TextTone.Warning);

        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2_Reply1".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2_Reply2".Translate(name), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2_Reply3".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_DeserterCompleted_Opt2a".Translate(name), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt1_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt1_Reply2".Translate(), TextTone.Normal);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DeserterCompleted_Opt2b".Translate(name, obj), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply2".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply3".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply4".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply5".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterCompleted_Opt2b_Reply6".Translate(), TextTone.Normal);
        });
    }

    private void ShowDeserterFailedStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        string name = comms.SubjectName;
        string subj = comms.SubjectPronoun;
        string subjCap = comms.SubjectPronounCap;

        AddRx("LastAutumn_SpecialComms_DeserterFailed_Intro1".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterFailed_Intro2".Translate(name), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterFailed_Intro3".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_DeserterFailed_Opt1".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt1_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt1_Reply2".Translate(), TextTone.Normal);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DeserterFailed_Opt2".Translate(subjCap, subj), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt2_Reply1".Translate(subjCap), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt2_Reply2".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt2_Reply3".Translate(), TextTone.Normal);
        });

        AddOption(groupId, "LastAutumn_SpecialComms_DeserterFailed_Opt3".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddSystem("LastAutumn_SpecialComms_StaticInterference".Translate(), TextTone.Warning);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt3_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt3_Reply2".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt3_Reply3".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt3_Reply4".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterFailed_Opt3_Reply5".Translate(), TextTone.Normal);
        });
    }

    private void ShowDeserterExpiredStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        string name = comms.SubjectName;

        AddRx("LastAutumn_SpecialComms_DeserterExpired_Intro1".Translate(), TextTone.Normal);
        AddRx("LastAutumn_SpecialComms_DeserterExpired_Intro2".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_DeserterExpired_Opt1".Translate(), () =>
        {
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_DeserterExpired_Opt1_Reply1".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterExpired_Opt1_Reply2".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterExpired_Opt1_Reply3".Translate(), TextTone.Normal);
            AddRx("LastAutumn_SpecialComms_DeserterExpired_Opt1_Reply4".Translate(name), TextTone.Normal);
        });
    }

    private void ShowRebelContactStart(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro1".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro2".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro3".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro4".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro5".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro6".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro7".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro8".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro9".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro10".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro11".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Intro12".Translate(), TextTone.Red, senderTag: "???");

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_RebelContact_OptCut".Translate(), () =>
        {
            campaign.SetRebelContactChoice(RebelContactChoice.CutOff);
            campaign.CompleteSpecialComms(comms);
            Close();
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_SpecialComms_RebelContact_OptListen".Translate(), () =>
        {
            comms.ResumeNodeId = PendingKingdomSpecialComms.RebelContactOfferNodeId;
            ShowRebelContactOffer(campaign, comms);
        }, tone: TextTone.Red);
    }

    private void ShowRebelContactOffer(LastAutumnCampaign campaign, PendingKingdomSpecialComms comms)
    {
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer1".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer2".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer3".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer4".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer5".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer6".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer7".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer8".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer9".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer10".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer11".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer12".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer13".Translate(), TextTone.Red, senderTag: "???");
        AddRx("LastAutumn_SpecialComms_RebelContact_Offer14".Translate(), TextTone.Red, senderTag: "???");

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SpecialComms_RebelContact_OptAccept".Translate(), () =>
        {
            campaign.SetRebelContactChoice(RebelContactChoice.Accepted);
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_RebelContact_Accept1".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Accept2".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Accept3".Translate(), TextTone.Red, senderTag: "???");
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_SpecialComms_RebelContact_OptDecline".Translate(), () =>
        {
            campaign.SetRebelContactChoice(RebelContactChoice.Declined);
            campaign.CompleteSpecialComms(comms);
            AddRx("LastAutumn_SpecialComms_RebelContact_Decline1".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Decline2".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Decline3".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Decline4".Translate(), TextTone.Red, senderTag: "???");
            AddRx("LastAutumn_SpecialComms_RebelContact_Decline5".Translate(), TextTone.Red, senderTag: "???");
        }, tone: TextTone.Red);
    }

    private void ShowExchangeMenu(LastAutumnCampaign campaign, bool echoCommand = true)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        if (echoCommand)
            AddTx("LastAutumn_KingdomRadioExchangeSupplies".Translate());
        AddSystem("LastAutumn_KingdomRadioExchangeBalance".Translate(campaign.KingdomContribution), TextTone.Muted);

        KingdomGoodwillPenaltyTier penaltyTier = KingdomGoodwillPenalties.GetCurrentTier();
        if (penaltyTier == KingdomGoodwillPenaltyTier.Tier1)
        {
            AddSystem("LastAutumn_KingdomRadioExchangePenaltyTier1".Translate(
                KingdomGoodwillPenalties.Tier1ContributionSurchargePercent), TextTone.Warning);
        }
        else if (penaltyTier == KingdomGoodwillPenaltyTier.Tier2)
        {
            AddSystem("LastAutumn_KingdomRadioExchangePenaltyTier2".Translate(
                KingdomGoodwillPenalties.Tier2ContributionSurchargePercent), TextTone.Error);
        }

        AddOffer(LastAutumnDefs.LastAutumn_PrefabricatedMaterial, amount: 100, baseCost: 10);
        AddOffer(LastAutumnDefs.ResolvePrefabricatedMaterialTechprintDef(), amount: 1, baseCost: 200);
        AddOffer(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler, amount: 1, baseCost: 100);
        if (LastAutumnCampaign.KingdomIsAlly)
            AddOffer(LastAutumnDefs.ResolveEnergyTowerDecoderTechprintDef(), amount: 1, baseCost: 100, requireAlly: true);
        AddGoodwillOffer();

        void AddOffer(ThingDef supply, int amount, int baseCost, bool requireAlly = false)
        {
            if (supply == null)
                return;

            int effectiveCost = KingdomGoodwillPenalties.AdjustContributionCost(baseCost);
            string label = "LastAutumn_KingdomRadioExchangeOffer".Translate(effectiveCost, amount, supply.label);
            string disabled;
            if (KingdomGoodwillPenalties.IsSupplyExchangeBlocked(supply, out string blockedReason))
                disabled = blockedReason;
            else if (requireAlly && !LastAutumnCampaign.KingdomIsAlly)
                disabled = "LastAutumn_RequiresAllyKingdom".Translate();
            else if (campaign.KingdomContribution < effectiveCost)
                disabled = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            else
                disabled = null;

            AddOption(groupId, label, () =>
            {
                bool ok = CompKingdomRadio.TryExchangeSupplies(
                    map, campaign, supply, amount, baseCost, out string feedback, requireAlly);
                AddSystem(feedback, ok ? TextTone.Success : TextTone.Error);
                if (CompKingdomRadio.CheckCanContactKingdom())
                    ShowExchangeMenu(campaign, echoCommand: false);
            }, disabled);
        }

        void AddGoodwillOffer()
        {
            Faction kingdom = LastAutumnCampaign.FindKingdom();
            int effectiveCost = CompKingdomRadio.EffectiveGoodwillExchangeCost;
            int baseGain = CompKingdomRadio.GoodwillExchangeBaseGain;
            int expectedGain = CompKingdomRadio.EstimateGoodwillExchangeGain(kingdom);

            string disabled;
            if (kingdom == null || Faction.OfPlayer == null)
                disabled = "LastAutumn_KingdomRadioGoodwillUnavailable".Translate();
            else if (!Faction.OfPlayer.CanChangeGoodwillFor(kingdom, baseGain))
                disabled = "LastAutumn_KingdomRadioExchangeGoodwillLocked".Translate();
            else if (Faction.OfPlayer.GoodwillWith(kingdom) >= CompKingdomRadio.GetMaxKingdomGoodwill(kingdom))
                disabled = "LastAutumn_KingdomRadioExchangeGoodwillAtMax".Translate();
            else if (campaign.KingdomContribution < effectiveCost)
                disabled = "LastAutumn_KingdomRadioInsufficientContribution".Translate();
            else
                disabled = null;

            string label = expectedGain > 0 && expectedGain != baseGain
                ? "LastAutumn_KingdomRadioExchangeGoodwillOfferAdjusted".Translate(effectiveCost, baseGain, expectedGain)
                : "LastAutumn_KingdomRadioExchangeGoodwillOffer".Translate(effectiveCost, baseGain);

            AddOption(groupId, label, () =>
            {
                bool ok = CompKingdomRadio.TryExchangeGoodwill(campaign, out string feedback);
                AddSystem(feedback, ok ? TextTone.Success : TextTone.Error);
                if (CompKingdomRadio.CheckCanContactKingdom())
                    ShowExchangeMenu(campaign, echoCommand: false);
            }, disabled);
        }
    }

    private void HandleAcceptQuest(LastAutumnCampaign campaign)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        InvalidateActiveOptions();
        AddSeparatorIfNeeded();
        AddTx("LastAutumn_KingdomRadioAcceptQuest".Translate());

        if (campaign.KingdomQuestCooldownRemaining > 0)
        {
            AddSystem("LastAutumn_KingdomRadioCooldown".Translate(
                campaign.KingdomQuestCooldownRemaining.ToStringTicksToPeriod()), TextTone.Warning);
            return;
        }

        Quest quest = campaign.RequestKingdomQuest(map, radioComp.parent.def.modContentPack);
        if (quest == null)
        {
            AddSystem("LastAutumn_KingdomRadioNoQuest".Translate(), TextTone.Warning);
            return;
        }

        AddSystem("LastAutumn_KingdomRadioQuestReceived".Translate(quest.name), TextTone.Success);
    }

    private void ShowSubmitSupplyTypeMenu(bool echoCommand = true)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        if (echoCommand)
            AddTx("LastAutumn_KingdomRadioSubmitSupplies".Translate());
        AddSystem("LastAutumn_KingdomRadioChooseSupply".Translate(), TextTone.Prompt);

        AddOption(groupId, "LastAutumn_KingdomRadioSubmitSilver".Translate(),
            () => ShowSubmitSupplyAmountMenu(ThingDefOf.Silver, CompKingdomRadio.SilverUnitsPerPoint));
        AddOption(groupId, "LastAutumn_KingdomRadioSubmitMeals".Translate(),
            () => ShowSubmitSupplyAmountMenu(ThingDefOf.MealSurvivalPack, CompKingdomRadio.MealSurvivalPackUnitsPerPoint));

        if (LastAutumnDefs.RK_Food_Hardtack != null)
        {
            AddOption(groupId, "LastAutumn_KingdomRadioSubmitHardtack".Translate(),
                () => ShowSubmitSupplyAmountMenu(LastAutumnDefs.RK_Food_Hardtack, CompKingdomRadio.HardtackUnitsPerPoint));
        }
    }

    private void ShowSubmitSupplyAmountMenu(ThingDef supply, int unitsPerPoint)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        OrbitalQuestDelivery.FindCargo(map, supply, int.MaxValue, out int available);

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();

        string prompt = "LastAutumn_KingdomRadioChooseAmount".Translate(supply.label, available);
        AddMultilineSystem(prompt, TextTone.Prompt, TextTone.Muted);

        foreach (int points in CompKingdomRadio.ContributionTiers)
        {
            int amount = points * unitsPerPoint;
            string label = "LastAutumn_KingdomRadioSupplyOffer".Translate(amount, points);
            string disabled = available < amount
                ? (string)"LastAutumn_KingdomRadioInsufficientSupply".Translate()
                : null;

            AddOption(groupId, label, () =>
            {
                bool ok = CompKingdomRadio.TrySubmitSupplies(map, supply, amount, points, out string feedback);
                AddSystem(feedback, ok ? TextTone.Success : TextTone.Error);
                if (CompKingdomRadio.CheckCanContactKingdom())
                    ShowSubmitSupplyAmountMenu(supply, unitsPerPoint);
            }, disabled);
        }

        AddOption(groupId, "LastAutumn_KingdomRadioBack".Translate(), () => ShowSubmitSupplyTypeMenu(echoCommand: false));
    }

    private void OpenRecruitmentDialog()
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        Close(doCloseSound: false);
        Find.WindowStack.Add(new Dialog_KingdomRecruitment(map, radioComp.OpenComms));
    }

    private void ShowCallCaravanMenu(LastAutumnCampaign campaign)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        if (campaign.IsKingdomCaravanDisabledByChapter)
        {
            InvalidateActiveOptions();
            AddSeparatorIfNeeded();
            AddTx("LastAutumn_KingdomRadioCallCaravan".Translate());
            AddSystem("LastAutumn_KingdomRadioCallCaravanDisabledAfterChapter3".Translate(), TextTone.Warning);
            return;
        }

        if (map == null || !map.IsPlayerHome)
        {
            InvalidateActiveOptions();
            AddSeparatorIfNeeded();
            AddTx("LastAutumn_KingdomRadioCallCaravan".Translate());
            AddSystem("LastAutumn_KingdomRadioNoMap".Translate(), TextTone.Warning);
            return;
        }

        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (kingdom == null)
        {
            InvalidateActiveOptions();
            AddSeparatorIfNeeded();
            AddTx("LastAutumn_KingdomRadioCallCaravan".Translate());
            AddSystem("LastAutumn_KingdomRadioGoodwillUnavailable".Translate(), TextTone.Error);
            return;
        }

        List<TraderKindDef> traderKinds = CompKingdomRadio.GetRequestableCaravanTraderKinds(kingdom);
        if (traderKinds.Count == 0)
        {
            InvalidateActiveOptions();
            AddSeparatorIfNeeded();
            AddTx("LastAutumn_KingdomRadioCallCaravan".Translate());
            AddSystem("LastAutumn_KingdomRadioNoCaravanKinds".Translate(), TextTone.Warning);
            return;
        }

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        AddTx("LastAutumn_KingdomRadioCallCaravan".Translate());
        AddSystem("LastAutumn_KingdomRadioCallCaravanPrompt".Translate(), TextTone.Prompt);

        bool isFree = campaign.IsKingdomCaravanFree;
        int caravanCost = CompKingdomRadio.EffectiveCallCaravanCost;
        int surchargePercent = KingdomGoodwillPenalties.ContributionSurchargePercent;
        if (surchargePercent > 0)
        {
            TextTone surchargeTone = KingdomGoodwillPenalties.GetCurrentTier() >= KingdomGoodwillPenaltyTier.Tier2
                ? TextTone.Error
                : TextTone.Warning;
            AddSystem("LastAutumn_KingdomRadioServiceSurchargeNotice".Translate(
                surchargePercent, CompKingdomRadio.CallCaravanCost, caravanCost), surchargeTone);
        }

        string costStatus = isFree
            ? "LastAutumn_KingdomRadioCallCaravanFreeReady".Translate(caravanCost)
            : "LastAutumn_KingdomRadioCallCaravanFreeCooldown".Translate(
                campaign.FreeKingdomCaravanCooldownRemaining.ToStringTicksToPeriod(),
                caravanCost);
        AddSystem(costStatus, TextTone.Muted);

        string disabled = !isFree && campaign.KingdomContribution < caravanCost
            ? (string)"LastAutumn_KingdomRadioInsufficientContribution".Translate()
            : null;

        for (int i = 0; i < traderKinds.Count; i++)
        {
            TraderKindDef localKind = traderKinds[i];
            string label = isFree
                ? "LastAutumn_KingdomRadioCallCaravanOptionFree".Translate(localKind.LabelCap)
                : "LastAutumn_KingdomRadioCallCaravanOptionPaid".Translate(localKind.LabelCap, caravanCost);

            AddOption(groupId, label, () =>
            {
                bool ok = CompKingdomRadio.TryRequestKingdomCaravan(map, campaign, localKind, out string feedback);
                AddSystem(feedback, ok ? TextTone.Success : TextTone.Error);
            }, disabled);
        }
    }

    private void ShowExplainAuditorDeathMenu(QuestPart_WinterTax audit, bool echoCommand = true)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        if (audit == null || !audit.ShouldShowRadioExplanationOption)
        {
            InvalidateActiveOptions();
            return;
        }

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        if (echoCommand)
            AddTx("LastAutumn_KingdomRadioExplainAuditorDeath".Translate());

        string prompt = "LastAutumn_WinterTaxRadioExplainPrompt".Translate(
            WinterTax.AuditorName(audit.Auditor),
            audit.ResponseTicksRemaining.ToStringTicksToPeriod());
        AddMultilineSystem(prompt, TextTone.Warning, TextTone.Muted);

        AddOption(groupId, "LastAutumn_WinterTaxRadioRefuseExplain".Translate(), () =>
        {
            if (!CompKingdomRadio.CheckCanContactKingdom() || !audit.ShouldShowRadioExplanationOption)
                return;

            string auditorName = WinterTax.AuditorName(audit.Auditor);
            audit.RefuseToExplainDeath(map);
            if (!audit.ShouldShowRadioExplanationOption)
                AddSystem("LastAutumn_KingdomRadioAuditorRefused".Translate(auditorName), TextTone.Warning);
        });

        AddOption(groupId, "LastAutumn_WinterTaxRadioFakeDeath".Translate(),
            () => ShowFakeAuditorDeathMenu(audit));
    }

    private void ShowFakeAuditorDeathMenu(QuestPart_WinterTax audit)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        if (audit == null || !audit.ShouldShowRadioExplanationOption)
        {
            InvalidateActiveOptions();
            return;
        }

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();

        string prompt = "LastAutumn_WinterTaxRadioFakePrompt".Translate(
            WinterTax.AuditorName(audit.Auditor),
            audit.ResponseTicksRemaining.ToStringTicksToPeriod());
        AddMultilineSystem(prompt, TextTone.Warning, TextTone.Muted);

        AddOption(groupId, "LastAutumn_WinterTaxRadioClaimRoofCollapse".Translate(), () =>
        {
            if (!CompKingdomRadio.CheckCanContactKingdom() || !audit.ShouldShowRadioExplanationOption)
                return;

            string auditorName = WinterTax.AuditorName(audit.Auditor);
            audit.FabricateDeathCause(map, ClaimedDeathCause.RoofCollapse);
            if (!audit.ShouldShowRadioExplanationOption)
            {
                string causeLabel = "LastAutumn_WinterTaxDeathCauseRoofCollapse".Translate();
                AddSystem("LastAutumn_KingdomRadioAuditorReported".Translate(auditorName, causeLabel), TextTone.Success);
            }
        });

        AddOption(groupId, "LastAutumn_WinterTaxRadioClaimHypothermia".Translate(), () =>
        {
            if (!CompKingdomRadio.CheckCanContactKingdom() || !audit.ShouldShowRadioExplanationOption)
                return;

            string auditorName = WinterTax.AuditorName(audit.Auditor);
            audit.FabricateDeathCause(map, ClaimedDeathCause.Hypothermia);
            if (!audit.ShouldShowRadioExplanationOption)
            {
                string causeLabel = "LastAutumn_WinterTaxDeathCauseHypothermia".Translate();
                AddSystem("LastAutumn_KingdomRadioAuditorReported".Translate(auditorName, causeLabel), TextTone.Success);
            }
        });

        AddOption(groupId, "LastAutumn_KingdomRadioBack".Translate(),
            () => ShowExplainAuditorDeathMenu(audit, echoCommand: false));
    }

    private void ShowLogisticsAndDocsMenu(bool echoCommand)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
        if (intel == null)
            return;

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        if (echoCommand)
            AddTx("LastAutumn_KingdomRadioLogisticsDocs".Translate());

        AddSystem("LastAutumn_KingdomRadioLogisticsPrompt".Translate(), TextTone.Prompt);

        AddOption(groupId, "LastAutumn_KingdomRadioQueryCoalManifest".Translate(), () =>
        {
            if (!CompKingdomRadio.CheckCanContactKingdom())
            {
                Close();
                return;
            }

            string receipt = intel.QueryManifest();
            AddRx(receipt ?? "LastAutumn_KingdomRadioCoalManifestSettled".Translate().ToString(),
                receipt == null ? TextTone.Muted : TextTone.Normal);

            ShowLogisticsAndDocsMenu(echoCommand: false);
        });

        if (!LastAutumnCampaign.RebelsAreHostile)
        {
            string copyDisabled = intel.AppendixDisabled;
            string copyLabel = "LastAutumn_KingdomRadioCopyCodebookDocs".Translate(
                LastAutumnRebelIntel.CopyKingdomDocsConcealmentPenalty.ToStringPercent("F0"));

            AddOption(groupId, copyLabel, () =>
            {
                if (!CompKingdomRadio.CheckCanContactKingdom())
                {
                    Close();
                    return;
                }

                if (intel.TryCopyKingdomCodebookAppendix(out List<string> newlyUnlocked))
                {
                    AddSystem(
                        "LastAutumn_KingdomRadioCopyCodebookSuccess".Translate(
                            newlyUnlocked.Count,
                            LastAutumnRebelIntel.CopyKingdomDocsConcealmentPenalty.ToStringPercent("F0")),
                        TextTone.Success);
                }
                else
                {
                    AddSystem("LastAutumn_KingdomRadioCopyCodebookDone".Translate(), TextTone.Muted);
                }

                ShowLogisticsAndDocsMenu(echoCommand: false);
            }, copyDisabled);

            intel.CanLaunchGardening(out string gardeningDisabled);
            string gardeningLabel = "LastAutumn_KingdomRadioGardeningOption".Translate(
                LastAutumnRebelIntel.GardeningConcealmentPenalty.ToStringPercent("F0"));
            AddOption(groupId, gardeningLabel, () => ShowGardeningMenu(echoCommand: true), gardeningDisabled);
        }
    }

    private void ShowGardeningMenu(bool echoCommand)
    {
        if (!CompKingdomRadio.CheckCanContactKingdom())
        {
            Close();
            return;
        }

        LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
        if (intel == null || LastAutumnCampaign.RebelsAreHostile)
            return;

        int groupId = BeginOptionGroup();
        AddSeparatorIfNeeded();
        if (echoCommand)
        {
            AddTx("LastAutumn_KingdomRadioGardeningOption".Translate(
                LastAutumnRebelIntel.GardeningConcealmentPenalty.ToStringPercent("F0")));
        }

        AddSystem("LastAutumn_KingdomRadioGardeningPrompt".Translate(), TextTone.Prompt);

        var templates = new (string labelKey, string code)[]
        {
            ("LastAutumn_KingdomRadioGardeningBait8119", "8119"),
            ("LastAutumn_KingdomRadioGardeningBait0881", "0881"),
            ("LastAutumn_KingdomRadioGardeningBait8123", "8123")
        };

        for (int i = 0; i < templates.Length; i++)
        {
            string labelKey = templates[i].labelKey;
            string code = templates[i].code;
            AddOption(groupId, labelKey.Translate(), () =>
            {
                if (!CompKingdomRadio.CheckCanContactKingdom())
                {
                    Close();
                    return;
                }

                AddTx(labelKey.Translate());
                if (intel.TryLaunchGardening(code))
                {
                    AddRx("LastAutumn_KingdomRadioGardeningReply".Translate(), TextTone.Normal);
                    AddSystem(
                        "LastAutumn_KingdomRadioGardeningSuccess".Translate(
                            code,
                            intel.ReadGroup(code),
                            LastAutumnRebelIntel.GardeningConcealmentPenalty.ToStringPercent("F0")),
                        TextTone.Success);
                }
                else
                {
                    intel.CanLaunchGardening(out string reason);
                    AddSystem(reason ?? "LastAutumn_GardeningAlreadyUsed".Translate().ToString(), TextTone.Muted);
                }

                ShowLogisticsAndDocsMenu(echoCommand: false);
            });
        }

        AddOption(groupId, "LastAutumn_KingdomRadioBack".Translate(),
            () => ShowLogisticsAndDocsMenu(echoCommand: false));
    }

    private int BeginOptionGroup()
    {
        activeOptionGroupId = ++nextOptionGroupId;
        activeOptionGroupCount = 0;
        return activeOptionGroupId;
    }

    private void InvalidateActiveOptions()
    {
        activeOptionGroupId = 0;
        activeOptionGroupCount = 0;
    }

    private void AddSeparatorIfNeeded()
    {
        if (entries.Count == 0 || entries[entries.Count - 1].Kind == EntryKind.Separator)
            return;

        AddSeparator();
    }

    private void AddSeparator()
    {
        AppendEntry(new TerminalEntry { Kind = EntryKind.Separator });
    }

    private void AddRx(string text, TextTone tone = TextTone.Normal, Action onRevealComplete = null,
        string senderTag = null)
    {
        AddTextEntry(RadioEntrySource.Rx, text, tone, onRevealComplete, senderTag);
    }

    private void AddSystem(string text, TextTone tone = TextTone.Normal, Action onRevealComplete = null)
    {
        AddTextEntry(RadioEntrySource.System, text, tone, onRevealComplete);
    }

    private void AddTx(string text)
    {
        AddTextEntry(RadioEntrySource.Tx, text, TextTone.Prompt);
    }

    private void AddTextEntry(RadioEntrySource source, string text, TextTone tone = TextTone.Normal,
        Action onRevealComplete = null, string senderTag = null)
    {
        if (text.NullOrEmpty())
            return;

        AppendEntry(new TerminalEntry
        {
            Kind = EntryKind.Text,
            Source = source,
            Tone = tone,
            Timestamp = RadioTerminalHelper.CaptureTimestamp(map),
            SenderTag = senderTag,
            Text = text,
            OnRevealComplete = onRevealComplete
        });
    }

    private void AddMultilineSystem(string text, TextTone firstLineTone, TextTone subsequentLineTone)
    {
        if (text.NullOrEmpty())
            return;

        string[] lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].Trim();
            if (trimmed.Length == 0)
                continue;

            AddSystem(trimmed, i == 0 ? firstLineTone : subsequentLineTone);
        }
    }

    private void AddOption(int groupId, string label, Action onClick, string disabledReason = null,
        TextTone tone = TextTone.Normal)
    {
        AppendEntry(new TerminalEntry
        {
            Kind = EntryKind.Option,
            Tone = tone,
            GroupId = groupId,
            OptionIndex = ++activeOptionGroupCount,
            Text = label,
            OnClick = onClick,
            DisabledReason = disabledReason
        });
    }

    private void AppendEntry(TerminalEntry entry)
    {
        bool wasIdle = !IsRevealing;
        entries.Add(entry);
        if (entries.Count > MaxEntries)
        {
            int removed = entries.Count - MaxEntries;
            entries.RemoveRange(0, removed);
            revealEntryIndex = Mathf.Max(0, revealEntryIndex - removed);
        }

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
            float targetCost = GetEntryRevealCost(current);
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

    private int GetVisibleEntryCount()
    {
        if (entries.Count == 0)
            return 0;

        return Mathf.Min(entries.Count, revealEntryIndex + 1);
    }

    private float GetEntryRevealCost(TerminalEntry entry)
    {
        switch (entry.Kind)
        {
            case EntryKind.Separator:
                return SeparatorRevealCharCost;

            case EntryKind.Text:
                return Mathf.Max(1, RadioTerminalHelper.CountVisibleChars(FormatTextEntry(entry)));

            case EntryKind.Option:
                return Mathf.Max(1, RadioTerminalHelper.CountVisibleChars(FormatOptionEntry(entry)));

            default:
                return 1f;
        }
    }

    private float MeasureEntriesHeight(float contentWidth)
    {
        float height = 0f;
        int visibleCount = GetVisibleEntryCount();
        for (int i = 0; i < visibleCount; i++)
        {
            TerminalEntry entry = entries[i];
            bool isCurrentReveal = i == revealEntryIndex;
            switch (entry.Kind)
            {
                case EntryKind.Separator:
                    height += SeparatorHeight + EntryGap;
                    break;

                case EntryKind.Text:
                {
                    string fullDisplay = FormatTextEntry(entry);
                    string display = isCurrentReveal
                        ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                        : fullDisplay;
                    height += Mathf.Max(22f, Text.CalcHeight(display, contentWidth)) + EntryGap;
                    break;
                }

                case EntryKind.Option:
                {
                    string fullDisplay = FormatOptionEntry(entry);
                    string display = isCurrentReveal
                        ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                        : fullDisplay;
                    float textWidth = Mathf.Max(40f, contentWidth - RadioTerminalHelper.OptionGutterWidth - 8f);
                    float textHeight = Mathf.Max(22f, Text.CalcHeight(display, textWidth));
                    height += textHeight + OptionVerticalPad * 2f + EntryGap;
                    break;
                }
            }
        }

        if (!IsRevealing)
            height += RadioTerminalHelper.IdlePromptHeight + 2f;

        return height;
    }

    private static string FormatTextEntry(TerminalEntry entry) =>
        RadioTerminalHelper.FormatMessageLine(
            entry.Timestamp,
            entry.Source,
            entry.Text,
            entry.SenderTag,
            isPurple: entry.Tone == TextTone.Purple,
            isRed: entry.Tone == TextTone.Red);

    private static string FormatOptionEntry(TerminalEntry entry) =>
        RadioTerminalHelper.FormatOptionText(
            entry.OptionIndex,
            entry.Text,
            entry.DisabledReason);

    private static Color GetToneColor(TextTone tone) => tone switch
    {
        TextTone.Prompt => TextPromptColor,
        TextTone.Muted => TextMutedColor,
        TextTone.Success => TextSuccessColor,
        TextTone.Warning => TextWarningColor,
        TextTone.Error => TextErrorColor,
        TextTone.Purple => TextPurpleColor,
        TextTone.Red => TextRedColor,
        _ => TextNormalColor
    };
}
