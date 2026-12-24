using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed class Dialog_RebelRadio : Window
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
        Warning,
        Success,
        Muted,
        Red
    }

    private sealed class TerminalEntry
    {
        public EntryKind Kind;
        public RadioEntrySource Source;
        public TextTone Tone;
        public string Timestamp;
        public string Text;
        public int GroupId;
        public int OptionIndex;
        public string DisabledReason;
        public Action OnClick;
        public bool WasChosen;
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

    private static readonly string[] GhostParcelOfferLineKeys =
    {
        "LastAutumn_GhostParcel_Offer_Line1",
        "LastAutumn_GhostParcel_Offer_Line2",
        "LastAutumn_GhostParcel_Offer_Line3",
        "LastAutumn_GhostParcel_Offer_Line4",
        "LastAutumn_GhostParcel_Offer_Line5",
        "LastAutumn_GhostParcel_Offer_Line6",
        "LastAutumn_GhostParcel_Offer_Line7",
        "LastAutumn_GhostParcel_Offer_Line8"
    };

    private static readonly string[] GhostParcelAcceptLineKeys =
    {
        "LastAutumn_GhostParcel_Accept_Line1",
        "LastAutumn_GhostParcel_Accept_Line2"
    };

    private static readonly string[] GhostParcelDeclineLineKeys =
    {
        "LastAutumn_GhostParcel_Decline_Line1",
        "LastAutumn_GhostParcel_Decline_Line2"
    };

    private static readonly string[] GhostParcelIntactLineKeys =
    {
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line1",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line2",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line3",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line4",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line5",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line6",
        "LastAutumn_RebelSpecialComms_GhostParcelIntact_Line7"
    };

    private static readonly string[] GhostParcelOpenedLineKeys =
    {
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line1",
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line2",
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line3",
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line4",
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line5",
        "LastAutumn_RebelSpecialComms_GhostParcelOpened_Line6"
    };

    private static readonly string[] GhostParcelIncompleteLineKeys =
    {
        "LastAutumn_RebelSpecialComms_GhostParcelIncomplete_Line1",
        "LastAutumn_RebelSpecialComms_GhostParcelIncomplete_Line2",
        "LastAutumn_RebelSpecialComms_GhostParcelIncomplete_Line3",
        "LastAutumn_RebelSpecialComms_GhostParcelIncomplete_Line4"
    };

    private static readonly string[] WhoIsTheMoleAlertLineKeys =
    {
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line1",
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line2",
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line3",
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line4",
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line5",
        "LastAutumn_RebelSpecialComms_WhoIsTheMole_Line6"
    };

    private static readonly string[] GrayAccompliceSucceededLineKeys =
    {
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line1",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line2",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line3",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line4",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line5",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line6",
        "LastAutumn_RebelSpecialComms_GrayAccompliceSucceeded_Line7"
    };

    private static readonly string[] WhoIsTheMoleSuccessLineKeys =
    {
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleSuccess_Line1",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleSuccess_Line2",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleSuccess_Line3",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleSuccess_Line4"
    };

    private static readonly string[] WhoIsTheMoleFailedLineKeys =
    {
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleFailed_Line1",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleFailed_Line2",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleFailed_Line3",
        "LastAutumn_RebelSpecialComms_WhoIsTheMoleFailed_Line4"
    };

    private static readonly string[] BlindSpotRelayOfferLineKeys =
    {
        "LastAutumn_BlindSpotRelay_Offer_Line1",
        "LastAutumn_BlindSpotRelay_Offer_Line2",
        "LastAutumn_BlindSpotRelay_Offer_Line3",
        "LastAutumn_BlindSpotRelay_Offer_Line4",
        "LastAutumn_BlindSpotRelay_Offer_Line5",
        "LastAutumn_BlindSpotRelay_Offer_Line6"
    };

    private static readonly string[] BlindSpotRelayAcceptLineKeys =
    {
        "LastAutumn_BlindSpotRelay_Accept_Line1",
        "LastAutumn_BlindSpotRelay_Accept_Line2"
    };

    private static readonly string[] BlindSpotRelayDeclineLineKeys =
    {
        "LastAutumn_BlindSpotRelay_Decline_Line1",
        "LastAutumn_BlindSpotRelay_Decline_Line2"
    };

    private static readonly string[] SwitchThePrinceOfferLineKeys =
    {
        "LastAutumn_SwitchThePrince_Offer_Line1",
        "LastAutumn_SwitchThePrince_Offer_Line2",
        "LastAutumn_SwitchThePrince_Offer_Line3",
        "LastAutumn_SwitchThePrince_Offer_Line4",
        "LastAutumn_SwitchThePrince_Offer_Line5",
        "LastAutumn_SwitchThePrince_Offer_Line6",
        "LastAutumn_SwitchThePrince_Offer_Line7",
        "LastAutumn_SwitchThePrince_Offer_Line8"
    };

    private static readonly string[] SwitchThePrinceAcceptLineKeys =
    {
        "LastAutumn_SwitchThePrince_Accept_Line1",
        "LastAutumn_SwitchThePrince_Accept_Line2"
    };

    private static readonly string[] SwitchThePrinceDeclineLineKeys =
    {
        "LastAutumn_SwitchThePrince_Decline_Line1",
        "LastAutumn_SwitchThePrince_Decline_Line2",
        "LastAutumn_SwitchThePrince_Decline_Line3"
    };

    private const int ActionButtonCount = 3;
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
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextMutedColor = new Color(0.58f, 0.65f, 0.68f);
    private static readonly Color TextRedColor = new Color(0.96f, 0.32f, 0.32f);
    private static readonly Color ActiveOptionColor = new Color(0.36f, 0.72f, 1.00f);
    private static readonly Color ActiveOptionDisabledColor = new Color(0.45f, 0.50f, 0.54f);
    private static readonly Color RedOptionColor = new Color(0.98f, 0.38f, 0.38f);
    private static readonly Color RedExpiredOptionColor = new Color(0.54f, 0.34f, 0.34f);
    private static readonly Color RedExpiredChosenOptionColor = new Color(0.78f, 0.42f, 0.42f);
    private static readonly Color ExpiredOptionColor = new Color(0.40f, 0.45f, 0.50f);
    private static readonly Color ExpiredChosenOptionColor = new Color(0.46f, 0.63f, 0.78f);

    private readonly CompRebelRadio radioComp;
    private readonly List<TerminalEntry> entries = new List<TerminalEntry>();
    private readonly List<RadioTelemetryItem> telemetryScratch = new List<RadioTelemetryItem>(4);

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

        boot = RadioBoot.Begin(rebel: true);
        lastRevealUpdateTime = Time.realtimeSinceStartup;
        PrintInitialContent();
    }

    private void PrintInitialContent()
    {
        if (LastAutumnCampaign.RebelsAreHostile)
        {
            AddSystem("LastAutumn_RebelRadioHostileDisconnected".Translate(), TextTone.Red);
            return;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        PendingRebelSpecialComms specialComms = campaign?.GetOrScheduleActiveRebelSpecialComms();
        if (specialComms != null)
        {
            PresentSpecialComms(campaign, specialComms);
            return;
        }

        AddRx("LastAutumn_RebelRadioGreetingPlaceholder".Translate(), TextTone.Prompt);
        AppendProject144Options(campaign);
    }

    private void PresentSpecialComms(LastAutumnCampaign campaign, PendingRebelSpecialComms comms)
    {
        if (comms == null)
            return;

        Action afterComms = () => AppendProject144Options(campaign);
        switch (comms.Kind)
        {
            case RebelSpecialCommsKind.IntroRebelRadio:
                AddResumableCommsLines(campaign, comms, IntroRebelRadioLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.GhostParcelIntact:
                AddResumableCommsLines(campaign, comms, GhostParcelIntactLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.GhostParcelOpened:
                AddResumableCommsLines(campaign, comms, GhostParcelOpenedLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.GhostParcelIncomplete:
                AddResumableCommsLines(campaign, comms, GhostParcelIncompleteLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.WhoIsTheMoleAlert:
                AddResumableCommsLines(campaign, comms, WhoIsTheMoleAlertLineKeys, TextTone.Normal, () =>
                {
                    if (WhoIsTheMoleUtility.HasActiveIntelDeliveredQuest())
                        AddSystem("LastAutumn_WhoIsTheMoleQuestUpdated".Translate(), TextTone.Warning);
                    afterComms();
                });
                break;

            case RebelSpecialCommsKind.GrayAccompliceSucceeded:
                AddResumableCommsLines(campaign, comms, GrayAccompliceSucceededLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.WhoIsTheMoleSuccess:
                AddResumableCommsLines(campaign, comms, WhoIsTheMoleSuccessLineKeys, TextTone.Normal, afterComms);
                break;

            case RebelSpecialCommsKind.WhoIsTheMoleFailed:
                AddResumableCommsLines(campaign, comms, WhoIsTheMoleFailedLineKeys, TextTone.Normal, afterComms);
                break;
        }
    }

    private void AddResumableCommsLines(LastAutumnCampaign campaign, PendingRebelSpecialComms comms,
        string[] lineKeys, TextTone tone, Action onAllComplete = null)
    {
        int startIndex = comms.ResumeLineIndex;
        if (startIndex >= lineKeys.Length)
        {
            campaign.CompleteRebelSpecialComms(comms);
            onAllComplete?.Invoke();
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
                    campaign.CompleteRebelSpecialComms(comms);
                    onAllComplete?.Invoke();
                }
            });
        }
    }

    private void AppendProject144Options(LastAutumnCampaign campaign)
    {
        if (campaign == null || LastAutumnCampaign.RebelsAreHostile)
            return;

        QuestPart_Project144Raid switchableC1 = campaign.FindSwitchableToC1Quest();
        QuestPart_Project144Raid declinablePending = campaign.FindDeclinablePendingRebelProject144Quest();
        if (switchableC1 == null && declinablePending == null)
            return;

        int groupId = BeginOptionGroup();
        if (switchableC1 != null)
        {
            AddOption(groupId, "LastAutumn_Project144_RebelOptSwitchC1".Translate(),
                () => HandlePromptSwitchToC1(campaign, switchableC1),
                tone: TextTone.Red);
        }

        if (declinablePending != null)
        {
            AddOption(groupId, "LastAutumn_Project144_RebelOptDeclinePending".Translate(),
                () => HandlePromptDeclinePendingProject144(campaign, declinablePending),
                tone: TextTone.Normal);
        }
    }

    private void HandlePromptSwitchToC1(LastAutumnCampaign campaign, QuestPart_Project144Raid questPart)
    {
        if (campaign == null || LastAutumnCampaign.RebelsAreHostile)
            return;

        if (questPart == null || !questPart.CanSwitchToC1)
        {
            AddSystem("LastAutumn_Project144_RebelSwitchC1Unavailable".Translate(), TextTone.Warning);
            AppendProject144Options(campaign);
            return;
        }

        AddSystem("LastAutumn_Project144_RebelSwitchC1Prompt".Translate(), TextTone.Warning);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_Project144_RebelOptSwitchC1Confirm".Translate(), () =>
        {
            if (LastAutumnCampaign.RebelsAreHostile)
                return;

            if (questPart.SwitchToBetrayKingdom())
            {
                AddRx("LastAutumn_Project144_RebelSwitchC1Reply1".Translate(), TextTone.Normal);
                AddRx("LastAutumn_Project144_RebelSwitchC1Reply2".Translate(), TextTone.Success);
            }
            else
            {
                AddSystem("LastAutumn_Project144_RebelSwitchC1Unavailable".Translate(), TextTone.Warning);
            }

            AppendProject144Options(campaign);
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_Project144_RebelOptSwitchC1Cancel".Translate(), () =>
        {
            AddSystem("LastAutumn_Project144_RebelSwitchC1Cancelled".Translate(), TextTone.Muted);
            AppendProject144Options(campaign);
        });
    }

    private void HandlePromptDeclinePendingProject144(LastAutumnCampaign campaign, QuestPart_Project144Raid questPart)
    {
        if (campaign == null || LastAutumnCampaign.RebelsAreHostile)
            return;

        if (questPart == null || !questPart.CanExplicitlyDecline)
        {
            AddSystem("LastAutumn_Project144_RebelDeclineUnavailable".Translate(), TextTone.Warning);
            AppendProject144Options(campaign);
            return;
        }

        string confirmKey = questPart.EntryVariant == Project144EntryVariant.EntryC
            ? "LastAutumn_Project144DeclineConfirmEntryC"
            : "LastAutumn_Project144DeclineConfirmEntryB";
        AddSystem(confirmKey.Translate(), TextTone.Warning);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_Project144_RebelOptDeclineConfirm".Translate(), () =>
        {
            if (questPart.CanExplicitlyDecline)
            {
                questPart.ExecuteExplicitDecline();
                AddRx("LastAutumn_Project144_RebelDeclineConfirmedReply".Translate(), TextTone.Muted);
            }
            else
            {
                AddSystem("LastAutumn_Project144_RebelDeclineUnavailable".Translate(), TextTone.Warning);
            }
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_Project144_RebelOptDeclineCancel".Translate(), () =>
        {
            AddRx("LastAutumn_Project144_RebelDeclineCancelledReply".Translate(), TextTone.Muted);
            AppendProject144Options(campaign);
        });
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f),
        Mathf.Min(640f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        if (radioComp?.parent == null || !radioComp.parent.Spawned ||
            KingdomCommissarUtility.AreCommissarsPresent(radioComp.parent.Map))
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

        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        DrawHeader(headerRect);

        Rect buttonBarRect = new Rect(inRect.x, inRect.yMax - ButtonBarHeight, inRect.width, ButtonBarHeight);

        float terminalTop = headerRect.yMax + 8f;
        float terminalHeight = buttonBarRect.y - terminalTop - 12f;
        Rect terminalRect = new Rect(inRect.x, terminalTop, inRect.width, Mathf.Max(120f, terminalHeight));

        Action deferredAction = DrawTerminal(terminalRect);
        DrawBottomButtons(buttonBarRect, ref deferredAction);

        if (deferredAction != null)
            deferredAction();

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawHeader(Rect rect)
    {
        Text.Font = GameFont.Small;
        float rightX = rect.xMax;

        LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
        if (intel != null)
        {
            string balanceText = "LastAutumn_RebelRadioIntelBalance".Translate(intel.RebelIntel);
            float badgeWidth = Text.CalcSize(balanceText).x + 18f;
            Rect badgeRect = new Rect(rightX - badgeWidth, rect.y + 3f, badgeWidth, rect.height - 6f);
            Widgets.DrawBoxSolidWithOutline(
                badgeRect,
                new Color(0.18f, 0.13f, 0.06f, 0.92f),
                new Color(0.75f, 0.58f, 0.25f, 0.88f));
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = TextWarningColor;
            Widgets.Label(badgeRect, balanceText);
            rightX = badgeRect.x - 10f;
        }

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(rect.x, rect.y, Mathf.Max(80f, rightX - rect.x), rect.height),
            "LastAutumn_RebelRadioTitle".Translate());
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawTelemetryStrip(Rect stripRect)
    {
        telemetryScratch.Clear();

        bool hostile = LastAutumnCampaign.RebelsAreHostile;
        telemetryScratch.Add(new RadioTelemetryItem(
            hostile
                ? "LastAutumn_RebelTelemetryLinkLost".Translate()
                : "LastAutumn_RebelTelemetryLinkOnline".Translate(),
            hostile ? TextRedColor : TextSuccessColor));

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RebelTelemetryChannel".Translate(),
            TextNormalColor));

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RebelTelemetrySweepClear".Translate(),
            TextSuccessColor));

        LastAutumnConcealment concealment = Current.Game?.GetComponent<LastAutumnConcealment>();
        string concealValue = concealment?.Enabled == true
            ? concealment.Concealment.ToStringPercent("F1")
            : "-";
        Color concealColor = concealment?.Enabled == true && concealment.Concealment < 0.5f
            ? TextWarningColor
            : TextNormalColor;
        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryConcealment".Translate(concealValue),
            concealColor));

        RadioTerminalHelper.DrawTelemetryStrip(stripRect, telemetryScratch);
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

            if (entry.Kind == EntryKind.Separator)
            {
                float progress = isCurrentReveal
                    ? Mathf.Clamp01(revealCharProgress / SeparatorRevealCharCost)
                    : 1f;
                RadioTerminalHelper.DrawDashedSeparator(
                    new Rect(0f, curY, contentWidth, SeparatorHeight),
                    SeparatorColor,
                    progress);
                curY += SeparatorHeight + EntryGap;
            }
            else if (entry.Kind == EntryKind.Option)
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

                bool isRed = entry.Tone == TextTone.Red;
                bool hovered = isClickable && Mouse.IsOver(rowRect);
                Color activeColor = isRed ? RedOptionColor : ActiveOptionColor;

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
                    textColor = isRed
                        ? (entry.WasChosen ? RedExpiredChosenOptionColor : RedExpiredOptionColor)
                        : (entry.WasChosen ? ExpiredChosenOptionColor : ExpiredOptionColor);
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
            }
            else
            {
                string fullDisplay = FormatTextEntry(entry);
                string display = isCurrentReveal
                    ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                    : fullDisplay;
                float h = Mathf.Max(22f, Text.CalcHeight(display, contentWidth));
                Rect lineRect = new Rect(0f, curY, contentWidth, h);
                GUI.color = entry.Source == RadioEntrySource.Tx
                    ? RadioTerminalHelper.TextTxColor
                    : entry.Tone switch
                    {
                        TextTone.Prompt => TextPromptColor,
                        TextTone.Warning => TextWarningColor,
                        TextTone.Success => TextSuccessColor,
                        TextTone.Muted => TextMutedColor,
                        TextTone.Red => TextRedColor,
                        _ => TextNormalColor
                    };
                Widgets.Label(lineRect, display);
                GUI.color = Color.white;
                curY += h + EntryGap;
            }
        }

        if (!IsRevealing)
        {
            Rect promptRect = new Rect(0f, curY + 2f, contentWidth, RadioTerminalHelper.IdlePromptHeight);
            RadioTerminalHelper.DrawIdlePrompt(promptRect, "GHOST # ");
        }

        Widgets.EndScrollView();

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
        if (LastAutumnCampaign.RebelsAreHostile || clickedEntry == null || expectedGroup == 0 ||
            activeOptionGroupId != expectedGroup || clickedEntry.GroupId != expectedGroup ||
            !clickedEntry.DisabledReason.NullOrEmpty())
        {
            return;
        }

        CompletePendingReveal(notifyRevealCallbacks: true);
        clickedEntry.WasChosen = true;
        activeOptionGroupId = 0;
        SoundDefOf.Click.PlayOneShotOnCamera();
        AddTx(clickedEntry.Text);
        clickedEntry.OnClick?.Invoke();
    }

    private void DrawBottomButtons(Rect rect, ref Action deferredAction)
    {
        int totalButtons = ActionButtonCount + 1;
        const float gap = 10f;
        float buttonWidth = (rect.width - gap * (totalButtons - 1)) / totalButtons;
        Text.Font = GameFont.Small;

        Rect acceptQuestRect = new Rect(rect.x, rect.y, buttonWidth, rect.height);
        if (Widgets.ButtonText(acceptQuestRect, "LastAutumn_RebelRadioAcceptQuest".Translate()) &&
            !LastAutumnCampaign.RebelsAreHostile)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            if (deferredAction == null)
                deferredAction = HandleAcceptQuest;
        }

        Rect interceptRect = new Rect(rect.x + (buttonWidth + gap), rect.y, buttonWidth, rect.height);
        if (Widgets.ButtonText(interceptRect, "LastAutumn_RebelRadioInterceptKingdom".Translate().ToString() + $" ({Current.Game.GetComponent<LastAutumnRebelIntel>().Count(0)})") &&
            !LastAutumnCampaign.RebelsAreHostile)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            if (deferredAction == null)
                deferredAction = OpenInterceptDialog;
        }

        Rect intelAnalysisRect = new Rect(rect.x + 2 * (buttonWidth + gap), rect.y, buttonWidth, rect.height);
        if (Widgets.ButtonText(intelAnalysisRect, "LastAutumn_RebelRadioIntelAnalysis".Translate()) &&
            !LastAutumnCampaign.RebelsAreHostile)
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            if (deferredAction == null)
                deferredAction = () => ShowIntelAnalysisMenu(echoCommand: true);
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

    private void OpenInterceptDialog()
    {
        if (LastAutumnCampaign.RebelsAreHostile || radioComp?.parent == null || !radioComp.parent.Spawned ||
            KingdomCommissarUtility.AreCommissarsPresent(radioComp.parent.Map))
        {
            return;
        }

        CompletePendingReveal(notifyRevealCallbacks: true);
        Map targetMap = radioComp.parent.Map;
        Close(doCloseSound: false);
        Find.WindowStack.Add(new Dialog_RebelIntercept(targetMap, radioComp.OpenComms));
    }

    private void HandleAcceptQuest()
    {
        if (LastAutumnCampaign.RebelsAreHostile)
            return;

        CompletePendingReveal(notifyRevealCallbacks: true);
        activeOptionGroupId = 0;
        activeOptionGroupCount = 0;
        AddSeparatorIfNeeded();
        AddTx("LastAutumn_RebelRadioAcceptQuest".Translate());

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        List<RebelQuestOfferKind> offerable = campaign?.GetOfferableRebelQuests();
        if (offerable != null && offerable.Count == 1)
        {
            PresentRebelQuestOffer(campaign, offerable[0]);
            return;
        }

        if (offerable != null && offerable.Count > 1)
        {
            AddRx("LastAutumn_RebelRadioQueryingQuests".Translate(), TextTone.Normal);
            int groupId = BeginOptionGroup();
            for (int i = 0; i < offerable.Count; i++)
            {
                RebelQuestOfferKind kind = offerable[i];
                AddOption(groupId, GetRebelQuestOfferLabel(kind), () => PresentRebelQuestOffer(campaign, kind));
            }
            return;
        }

        AddRx("LastAutumn_RebelRadioQueryingQuests".Translate(), TextTone.Normal);
        AddRx("LastAutumn_RebelRadioNoQuest".Translate(), TextTone.Normal);
        AppendProject144Options(campaign);
    }

    private static string GetRebelQuestOfferLabel(RebelQuestOfferKind kind) =>
        kind switch
        {
            RebelQuestOfferKind.GhostParcel => "LastAutumn_GhostParcelName".Translate(),
            RebelQuestOfferKind.BlindSpotRelay => "LastAutumn_BlindSpotRelayName".Translate(),
            RebelQuestOfferKind.SwitchThePrince => "LastAutumn_SwitchThePrinceName".Translate(),
            _ => string.Empty
        };

    private void PresentRebelQuestOffer(LastAutumnCampaign campaign, RebelQuestOfferKind kind)
    {
        switch (kind)
        {
            case RebelQuestOfferKind.GhostParcel:
                PresentGhostParcelOffer(campaign);
                break;

            case RebelQuestOfferKind.BlindSpotRelay:
                PresentBlindSpotRelayOffer(campaign);
                break;

            case RebelQuestOfferKind.SwitchThePrince:
                PresentSwitchThePrinceOffer(campaign);
                break;
        }
    }

    private void PresentGhostParcelOffer(LastAutumnCampaign campaign)
    {
        for (int i = 0; i < GhostParcelOfferLineKeys.Length; i++)
            AddRx(GhostParcelOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_GhostParcel_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < GhostParcelAcceptLineKeys.Length; i++)
                AddRx(GhostParcelAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartGhostParcelQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_GhostParcel_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < GhostParcelDeclineLineKeys.Length; i++)
                AddRx(GhostParcelDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private void PresentBlindSpotRelayOffer(LastAutumnCampaign campaign)
    {
        for (int i = 0; i < BlindSpotRelayOfferLineKeys.Length; i++)
            AddRx(BlindSpotRelayOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_BlindSpotRelay_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < BlindSpotRelayAcceptLineKeys.Length; i++)
                AddRx(BlindSpotRelayAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartBlindSpotRelayQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_BlindSpotRelay_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < BlindSpotRelayDeclineLineKeys.Length; i++)
                AddRx(BlindSpotRelayDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private void PresentSwitchThePrinceOffer(LastAutumnCampaign campaign)
    {
        for (int i = 0; i < SwitchThePrinceOfferLineKeys.Length; i++)
            AddRx(SwitchThePrinceOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SwitchThePrince_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < SwitchThePrinceAcceptLineKeys.Length; i++)
                AddRx(SwitchThePrinceAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartSwitchThePrinceQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_SwitchThePrince_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < SwitchThePrinceDeclineLineKeys.Length; i++)
                AddRx(SwitchThePrinceDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private int BeginOptionGroup()
    {
        activeOptionGroupId = nextOptionGroupId++;
        activeOptionGroupCount = 0;
        return activeOptionGroupId;
    }

    private void AddSeparatorIfNeeded()
    {
        if (entries.Count == 0 || entries[entries.Count - 1].Kind == EntryKind.Separator)
            return;

        AppendEntry(new TerminalEntry { Kind = EntryKind.Separator });
    }

    private void ShowIntelAnalysisMenu(bool echoCommand)
    {
        if (LastAutumnCampaign.RebelsAreHostile)
            return;

        LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
        if (intel == null)
            return;

        CompletePendingReveal(notifyRevealCallbacks: true);
        activeOptionGroupId = 0;
        activeOptionGroupCount = 0;

        if (echoCommand)
        {
            AddSeparatorIfNeeded();
            AddTx("LastAutumn_RebelRadioIntelAnalysis".Translate());
        }

        AddSystem("LastAutumn_RebelRadio_IntelAnalysisBalance".Translate(intel.RebelIntel), TextTone.Prompt);
        AddRx("LastAutumn_RebelRadio_IntelAnalysisPrompt".Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        string ch00Disabled = intel.GetCh00UnlockDisabledReason();
        string ch00Label = "LastAutumn_RebelRadio_OptUnlockCh00".Translate(LastAutumnRebelIntel.Ch00ChannelUnlockIntelCost);
        if (!ch00Disabled.NullOrEmpty())
            ch00Label += $" ({ch00Disabled})";

        AddOption(groupId, ch00Label, () =>
        {
            if (LastAutumnCampaign.RebelsAreHostile)
                return;

            if (intel.TryUnlockCh00Channel(out InterceptMessage spawned))
            {
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                AddRx("LastAutumn_RebelRadio_UnlockCh00Success1".Translate(), TextTone.Success);
                AddSystem("LastAutumn_RebelRadio_UnlockCh00Success2".Translate(
                    LastAutumnRebelIntel.Ch00ChannelUnlockIntelCost,
                    spawned?.DiscoveryName ?? "CH-00"), TextTone.Warning);
            }
            else
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                string reason = intel.GetCh00UnlockDisabledReason()
                    ?? "LastAutumn_NoIntel".Translate().ToString();
                AddSystem(reason, TextTone.Warning);
            }

            ShowIntelAnalysisMenu(echoCommand: false);
        }, disabledReason: ch00Disabled);

        const int cost = LastAutumnRebelIntel.OutpostIntelCost;
        const int days = LastAutumnRebelIntel.OutpostDays;
        string label = "LastAutumn_OutpostOption".Translate(cost, days);
        string disabled = intel.RebelIntel < cost ? "LastAutumn_NoIntel".Translate().ToString() : null;
        AddOption(groupId, label, () =>
        {
            if (LastAutumnCampaign.RebelsAreHostile)
                return;

            if (intel.TryLocateKingdomOutpost(radioComp?.parent?.Map))
            {
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                AddRx("LastAutumn_OutpostLocated".Translate(cost, days), TextTone.Success);
            }
            else
            {
                SoundDefOf.ClickReject.PlayOneShotOnCamera();
                AddSystem((intel.RebelIntel < cost ? "LastAutumn_NoIntel" : "LastAutumn_OutpostUnavailable").Translate(),
                    TextTone.Warning);
            }
            ShowIntelAnalysisMenu(echoCommand: false);
        }, disabledReason: disabled);

        AddConvoyOptions(intel, groupId);
    }

    private void AddConvoyOptions(LastAutumnRebelIntel intel, int groupId)
    {
        var convoy = QuestPart_KingdomConvoy.Active;
        if (convoy == null)
        {
            AddPurchase("Start", LastAutumnRebelIntel.ConvoyCost,
                () => intel.TryLocateConvoy(radioComp?.parent?.Map));
            return;
        }

        foreach (ConvoyReport report in Enum.GetValues(typeof(ConvoyReport)))
        {
            if (convoy.Available(report))
                AddPurchase(report.ToString(), convoy.Cost(report), () => intel.BuyConvoyReport(convoy, report));
        }
        AddOption(groupId, "LastAutumn_ConvoyView".Translate(), () =>
        {
            if (convoy != QuestPart_KingdomConvoy.Active)
                return;
            Close();
            CameraJumper.TryJump(new GlobalTargetInfo(convoy.SearchCenter));
        });

        void AddPurchase(string key, int price, Func<bool> purchase)
        {
            AddOption(groupId, ("LastAutumn_ConvoyOption" + key).Translate(price), () =>
            {
                bool ok = purchase();
                (ok ? SoundDefOf.Tick_High : SoundDefOf.ClickReject).PlayOneShotOnCamera();
                if (ok)
                    AddRx(("LastAutumn_ConvoyReceived" + key).Translate(price), TextTone.Success);
                else
                    AddSystem((intel.RebelIntel < price ? "LastAutumn_NoIntel" : "LastAutumn_ConvoyUnavailable").Translate(),
                        TextTone.Warning);
                ShowIntelAnalysisMenu(echoCommand: false);
            }, disabledReason: intel.RebelIntel < price ? "LastAutumn_NoIntel".Translate().ToString() : null);
        }
    }

    private void AddOption(int groupId, string label, Action onClick, TextTone tone = TextTone.Normal, string disabledReason = null)
    {
        if (label.NullOrEmpty())
            return;

        AppendEntry(new TerminalEntry
        {
            Kind = EntryKind.Option,
            Tone = tone,
            Text = label,
            DisabledReason = disabledReason,
            GroupId = groupId,
            OptionIndex = ++activeOptionGroupCount,
            OnClick = onClick
        });
    }

    private void AddRx(string text, TextTone tone = TextTone.Normal, Action onRevealComplete = null)
    {
        AddTextEntry(RadioEntrySource.Rx, text, tone, onRevealComplete);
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
        Action onRevealComplete = null)
    {
        if (text.NullOrEmpty())
            return;

        AppendEntry(new TerminalEntry
        {
            Kind = EntryKind.Text,
            Source = source,
            Tone = tone,
            Timestamp = RadioTerminalHelper.CaptureTimestamp(radioComp?.parent?.Map),
            Text = text,
            OnRevealComplete = onRevealComplete
        });
    }

    private void AppendEntry(TerminalEntry entry)
    {
        bool wasIdle = !IsRevealing;
        entries.Add(entry);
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

    private float GetEntryRevealCost(TerminalEntry entry)
    {
        switch (entry.Kind)
        {
            case EntryKind.Separator:
                return SeparatorRevealCharCost;

            case EntryKind.Option:
                return Mathf.Max(1, RadioTerminalHelper.CountVisibleChars(FormatOptionEntry(entry)));

            default:
                return Mathf.Max(1, RadioTerminalHelper.CountVisibleChars(FormatTextEntry(entry)));
        }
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

            if (entry.Kind == EntryKind.Separator)
            {
                height += SeparatorHeight + EntryGap;
            }
            else if (entry.Kind == EntryKind.Option)
            {
                string fullDisplay = FormatOptionEntry(entry);
                string display = isCurrentReveal
                    ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                    : fullDisplay;
                float textWidth = Mathf.Max(40f, contentWidth - RadioTerminalHelper.OptionGutterWidth - 8f);
                float textHeight = Mathf.Max(22f, Text.CalcHeight(display, textWidth));
                height += textHeight + OptionVerticalPad * 2f + EntryGap;
            }
            else
            {
                string fullDisplay = FormatTextEntry(entry);
                string display = isCurrentReveal
                    ? RadioTerminalHelper.SliceRevealText(fullDisplay, (int)revealCharProgress) + RadioTerminalHelper.TypingCursorGlyph
                    : fullDisplay;
                height += Mathf.Max(22f, Text.CalcHeight(display, contentWidth)) + EntryGap;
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
            isRed: entry.Tone == TextTone.Red);

    private static string FormatOptionEntry(TerminalEntry entry) =>
        RadioTerminalHelper.FormatOptionText(entry.OptionIndex, entry.Text);
}
