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
    private enum EntryKind
    {
        Text,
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
        public TextTone Tone;
        public string Text;
        public int GroupId;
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

    private const int ActionButtonCount = 5;
    private const float HeaderHeight = 32f;
    private const float ButtonBarHeight = 52f;
    private const float TerminalPadding = 14f;
    private const float EntryGap = 4f;
    private const float OptionVerticalPad = 4f;
    private const float TypewriterCharsPerSecond = 120f;

    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.96f);
    private static readonly Color TerminalBorderColor = new Color(0.32f, 0.40f, 0.44f, 0.90f);
    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextPromptColor = new Color(0.95f, 0.98f, 1.00f);
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextMutedColor = new Color(0.58f, 0.65f, 0.68f);
    private static readonly Color TextRedColor = new Color(0.96f, 0.32f, 0.32f);
    private static readonly Color ActiveOptionColor = new Color(0.36f, 0.72f, 1.00f);
    private static readonly Color ActiveOptionHoverColor = new Color(0.64f, 0.87f, 1.00f);
    private static readonly Color ActiveOptionHoverBgColor = new Color(0.16f, 0.42f, 0.72f, 0.28f);
    private static readonly Color ActiveOptionAccentColor = new Color(0.36f, 0.72f, 1.00f, 0.95f);
    private static readonly Color RedOptionColor = new Color(0.98f, 0.38f, 0.38f);
    private static readonly Color RedOptionHoverColor = new Color(1.00f, 0.66f, 0.66f);
    private static readonly Color RedOptionHoverBgColor = new Color(0.72f, 0.16f, 0.18f, 0.30f);
    private static readonly Color RedOptionAccentColor = new Color(0.98f, 0.38f, 0.38f, 0.95f);
    private static readonly Color RedExpiredOptionColor = new Color(0.54f, 0.34f, 0.34f);
    private static readonly Color RedExpiredChosenOptionColor = new Color(0.78f, 0.42f, 0.42f);
    private static readonly Color ExpiredOptionColor = new Color(0.40f, 0.45f, 0.50f);
    private static readonly Color ExpiredChosenOptionColor = new Color(0.46f, 0.63f, 0.78f);

    private readonly CompRebelRadio radioComp;
    private readonly List<TerminalEntry> entries = new List<TerminalEntry>();

    private Vector2 scrollPosition;
    private bool scrollToBottomPending;
    private int nextOptionGroupId = 1;
    private int activeOptionGroupId;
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
        if (LastAutumnCampaign.RebelsAreHostile)
        {
            AddText("LastAutumn_RebelRadioHostileDisconnected".Translate(), TextTone.Prompt);
            return;
        }

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        PendingRebelSpecialComms specialComms = campaign?.GetOrScheduleActiveRebelSpecialComms();
        if (specialComms != null)
        {
            PresentSpecialComms(campaign, specialComms);
            return;
        }

        AddText("LastAutumn_RebelRadioGreetingPlaceholder".Translate(), TextTone.Prompt);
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
                AddResumableCommsLines(campaign, comms, WhoIsTheMoleAlertLineKeys, TextTone.Normal, afterComms);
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
            AddText(lineKeys[i].Translate(), tone, () =>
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
            AddText("LastAutumn_Project144_RebelSwitchC1Unavailable".Translate(), TextTone.Warning);
            AppendProject144Options(campaign);
            return;
        }

        AddText("LastAutumn_Project144_RebelSwitchC1Prompt".Translate(), TextTone.Warning);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_Project144_RebelOptSwitchC1Confirm".Translate(), () =>
        {
            if (LastAutumnCampaign.RebelsAreHostile)
                return;

            if (questPart.SwitchToBetrayKingdom())
            {
                AddText("LastAutumn_Project144_RebelSwitchC1Reply1".Translate(), TextTone.Normal);
                AddText("LastAutumn_Project144_RebelSwitchC1Reply2".Translate(), TextTone.Success);
            }
            else
            {
                AddText("LastAutumn_Project144_RebelSwitchC1Unavailable".Translate(), TextTone.Warning);
            }

            AppendProject144Options(campaign);
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_Project144_RebelOptSwitchC1Cancel".Translate(), () =>
        {
            AddText("LastAutumn_Project144_RebelSwitchC1Cancelled".Translate(), TextTone.Muted);
            AppendProject144Options(campaign);
        });
    }

    private void HandlePromptDeclinePendingProject144(LastAutumnCampaign campaign, QuestPart_Project144Raid questPart)
    {
        if (campaign == null || LastAutumnCampaign.RebelsAreHostile)
            return;

        if (questPart == null || !questPart.CanExplicitlyDecline)
        {
            AddText("LastAutumn_Project144_RebelDeclineUnavailable".Translate(), TextTone.Warning);
            AppendProject144Options(campaign);
            return;
        }

        string confirmKey = questPart.EntryVariant == Project144EntryVariant.EntryC
            ? "LastAutumn_Project144DeclineConfirmEntryC"
            : "LastAutumn_Project144DeclineConfirmEntryB";
        AddText(confirmKey.Translate(), TextTone.Warning);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_Project144_RebelOptDeclineConfirm".Translate(), () =>
        {
            if (questPart.CanExplicitlyDecline)
            {
                questPart.ExecuteExplicitDecline();
                AddText("LastAutumn_Project144_RebelDeclineConfirmedReply".Translate(), TextTone.Muted);
            }
            else
            {
                AddText("LastAutumn_Project144_RebelDeclineUnavailable".Translate(), TextTone.Warning);
            }
        }, tone: TextTone.Red);

        AddOption(groupId, "LastAutumn_Project144_RebelOptDeclineCancel".Translate(), () =>
        {
            AddText("LastAutumn_Project144_RebelDeclineCancelledReply".Translate(), TextTone.Muted);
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
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(rect, "LastAutumn_RebelRadioTitle".Translate());
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private Action DrawTerminal(Rect outerRect)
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

        Action deferredOptionClick = null;
        float curY = 0f;
        int visibleCount = GetVisibleEntryCount();
        for (int i = 0; i < visibleCount; i++)
        {
            TerminalEntry entry = entries[i];
            bool isCurrentReveal = i == revealEntryIndex;

            if (entry.Kind == EntryKind.Option)
            {
                bool isLatest = entry.GroupId == activeOptionGroupId && activeOptionGroupId != 0;
                string fullDisplay = FormatOptionLine(entry, isLatest);
                string display = isCurrentReveal
                    ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                    : fullDisplay;
                float textPadLeft = 10f;
                float textWidth = Mathf.Max(40f, contentWidth - textPadLeft - 6f);
                float textHeight = Mathf.Max(22f, Text.CalcHeight(display, textWidth));
                float rowHeight = textHeight + OptionVerticalPad * 2f;
                Rect rowRect = new Rect(0f, curY, contentWidth, rowHeight);

                bool isRed = entry.Tone == TextTone.Red;
                bool hovered = isLatest && Mouse.IsOver(rowRect);
                if (hovered)
                {
                    Widgets.DrawBoxSolid(rowRect, isRed ? RedOptionHoverBgColor : ActiveOptionHoverBgColor);
                    Widgets.DrawBoxSolid(new Rect(rowRect.x, rowRect.y + 2f, 3f, rowRect.height - 4f),
                        isRed ? RedOptionAccentColor : ActiveOptionAccentColor);
                }

                if (isLatest)
                {
                    GUI.color = isRed
                        ? (hovered ? RedOptionHoverColor : RedOptionColor)
                        : (hovered ? ActiveOptionHoverColor : ActiveOptionColor);
                }
                else
                {
                    GUI.color = isRed
                        ? (entry.WasChosen ? RedExpiredChosenOptionColor : RedExpiredOptionColor)
                        : (entry.WasChosen ? ExpiredChosenOptionColor : ExpiredOptionColor);
                }

                Rect labelRect = new Rect(rowRect.x + textPadLeft, rowRect.y + OptionVerticalPad, textWidth, textHeight);
                Widgets.Label(labelRect, display);
                GUI.color = Color.white;

                if (isLatest)
                {
                    if (Widgets.ButtonInvisible(rowRect) && deferredOptionClick == null)
                    {
                        TerminalEntry clickedEntry = entry;
                        int expectedGroup = activeOptionGroupId;
                        deferredOptionClick = () => ExecuteOption(clickedEntry, expectedGroup);
                    }
                }
                else
                {
                    TooltipHandler.TipRegion(rowRect, "LastAutumn_KingdomRadioOptionExpired".Translate());
                }

                curY += rowHeight + EntryGap;
            }
            else
            {
                string fullDisplay = FormatTextLine(entry.Text);
                string display = isCurrentReveal
                    ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                    : fullDisplay;
                float h = Mathf.Max(22f, Text.CalcHeight(display, contentWidth));
                Rect lineRect = new Rect(0f, curY, contentWidth, h);
                GUI.color = entry.Tone switch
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
            activeOptionGroupId != expectedGroup || clickedEntry.GroupId != expectedGroup)
        {
            return;
        }

        CompletePendingReveal(notifyRevealCallbacks: true);
        clickedEntry.WasChosen = true;
        activeOptionGroupId = 0;
        SoundDefOf.Click.PlayOneShotOnCamera();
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
        if (LastAutumnCampaign.RebelsAreHostile)
            return;

        CompletePendingReveal(notifyRevealCallbacks: true);
        activeOptionGroupId = 0;

        LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        List<RebelQuestOfferKind> offerable = campaign?.GetOfferableRebelQuests();
        if (offerable != null && offerable.Count == 1)
        {
            PresentRebelQuestOffer(campaign, offerable[0]);
            return;
        }

        if (offerable != null && offerable.Count > 1)
        {
            AddText("LastAutumn_RebelRadioQueryingQuests".Translate(), TextTone.Normal);
            int groupId = BeginOptionGroup();
            for (int i = 0; i < offerable.Count; i++)
            {
                RebelQuestOfferKind kind = offerable[i];
                AddOption(groupId, GetRebelQuestOfferLabel(kind), () => PresentRebelQuestOffer(campaign, kind));
            }
            return;
        }

        AddText("LastAutumn_RebelRadioQueryingQuests".Translate(), TextTone.Normal);
        AddText("LastAutumn_RebelRadioNoQuest".Translate(), TextTone.Normal);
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
            AddText(GhostParcelOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_GhostParcel_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < GhostParcelAcceptLineKeys.Length; i++)
                AddText(GhostParcelAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartGhostParcelQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_GhostParcel_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < GhostParcelDeclineLineKeys.Length; i++)
                AddText(GhostParcelDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private void PresentBlindSpotRelayOffer(LastAutumnCampaign campaign)
    {
        for (int i = 0; i < BlindSpotRelayOfferLineKeys.Length; i++)
            AddText(BlindSpotRelayOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_BlindSpotRelay_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < BlindSpotRelayAcceptLineKeys.Length; i++)
                AddText(BlindSpotRelayAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartBlindSpotRelayQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_BlindSpotRelay_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < BlindSpotRelayDeclineLineKeys.Length; i++)
                AddText(BlindSpotRelayDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private void PresentSwitchThePrinceOffer(LastAutumnCampaign campaign)
    {
        for (int i = 0; i < SwitchThePrinceOfferLineKeys.Length; i++)
            AddText(SwitchThePrinceOfferLineKeys[i].Translate(), TextTone.Normal);

        int groupId = BeginOptionGroup();
        AddOption(groupId, "LastAutumn_SwitchThePrince_OptAccept".Translate(), () =>
        {
            for (int i = 0; i < SwitchThePrinceAcceptLineKeys.Length; i++)
                AddText(SwitchThePrinceAcceptLineKeys[i].Translate(), TextTone.Normal);

            campaign.TryStartSwitchThePrinceQuest(radioComp?.parent?.Map);
        });
        AddOption(groupId, "LastAutumn_SwitchThePrince_OptDecline".Translate(), () =>
        {
            for (int i = 0; i < SwitchThePrinceDeclineLineKeys.Length; i++)
                AddText(SwitchThePrinceDeclineLineKeys[i].Translate(), TextTone.Normal);
        });
    }

    private int BeginOptionGroup()
    {
        activeOptionGroupId = nextOptionGroupId++;
        return activeOptionGroupId;
    }

    private void AddOption(int groupId, string label, Action onClick, TextTone tone = TextTone.Normal)
    {
        if (label.NullOrEmpty())
            return;

        bool wasIdle = !IsRevealing;
        entries.Add(new TerminalEntry
        {
            Kind = EntryKind.Option,
            Tone = tone,
            Text = label,
            GroupId = groupId,
            OnClick = onClick
        });

        if (wasIdle)
        {
            revealCharProgress = 0f;
            lastRevealUpdateTime = Time.realtimeSinceStartup;
        }

        scrollToBottomPending = true;
    }

    private void AddText(string text, TextTone tone = TextTone.Normal, Action onRevealComplete = null)
    {
        if (text.NullOrEmpty())
            return;

        bool wasIdle = !IsRevealing;
        entries.Add(new TerminalEntry
        {
            Kind = EntryKind.Text,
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
            string fullText = current.Kind == EntryKind.Option
                ? FormatOptionLine(current, current.GroupId == activeOptionGroupId && activeOptionGroupId != 0)
                : FormatTextLine(current.Text);
            float targetCost = Mathf.Max(1, CountVisibleChars(fullText));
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

            if (entry.Kind == EntryKind.Option)
            {
                bool isLatest = entry.GroupId == activeOptionGroupId && activeOptionGroupId != 0;
                string fullDisplay = FormatOptionLine(entry, isLatest);
                string display = isCurrentReveal
                    ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                    : fullDisplay;
                float textWidth = Mathf.Max(40f, contentWidth - 16f);
                float textHeight = Mathf.Max(22f, Text.CalcHeight(display, textWidth));
                height += textHeight + OptionVerticalPad * 2f + EntryGap;
            }
            else
            {
                string fullDisplay = FormatTextLine(entry.Text);
                string display = isCurrentReveal
                    ? SliceRevealText(fullDisplay, (int)revealCharProgress)
                    : fullDisplay;
                height += Mathf.Max(22f, Text.CalcHeight(display, contentWidth)) + EntryGap;
            }
        }
        return height;
    }

    private static string FormatTextLine(string text) => ">> " + text;

    private static string FormatOptionLine(TerminalEntry entry, bool isLatest)
    {
        string prefix = isLatest ? ">> " : (entry.WasChosen ? "[x] " : "    ");
        return prefix + entry.Text;
    }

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
