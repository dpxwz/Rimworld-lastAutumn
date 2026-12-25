using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed partial class Dialog_RebelIntercept : Window
{
    private enum InterceptStage
    {
        Spectrum,
        Decrypt,
        Result
    }

    private const float HeaderHeight = 32f;
    private const float FooterHeight = 34f;
    private const float MinFreqMHz = 3.00f;
    private const float MaxFreqMHz = 20.00f;

    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.97f);
    private static readonly Color PanelBgColor = new Color(0.039f, 0.058f, 0.070f, 0.96f);
    private static readonly Color DeepBoxBgColor = new Color(0.024f, 0.035f, 0.043f, 0.98f);
    private static readonly Color TerminalBorderColor = new Color(0.30f, 0.39f, 0.44f, 0.92f);
    private static readonly Color SubBorderColor = new Color(0.18f, 0.25f, 0.29f, 0.90f);

    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextPromptColor = new Color(0.95f, 0.98f, 1.00f);
    private static readonly Color TextMutedColor = new Color(0.56f, 0.64f, 0.68f);
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextRedColor = new Color(0.94f, 0.46f, 0.40f);
    private static readonly Color ActiveBlueColor = new Color(0.36f, 0.72f, 1.00f);
    private static readonly Color TelemetryCyanColor = new Color(0.32f, 0.90f, 0.88f);

    private static readonly Color SuccessBgTint = new Color(0.07f, 0.16f, 0.10f, 0.95f);
    private static readonly Color WarningBgTint = new Color(0.19f, 0.14f, 0.05f, 0.95f);
    private static readonly Color ErrorBgTint = new Color(0.20f, 0.08f, 0.08f, 0.95f);
    private static readonly Color BlueBgTint = new Color(0.07f, 0.14f, 0.20f, 0.95f);

    private readonly Map map;
    private readonly Action onBackToComms;
    private readonly List<RadioTelemetryItem> telemetryScratch = new List<RadioTelemetryItem>(4);

    private InterceptStage stage;
    private float currentFreqMHz = 10.00f;
    private InterceptDemodMode selectedMode = InterceptDemodMode.RTTY;
    private bool highGainEnabled;
    private float captureProgress;
    private float driftOffsetMHz;
    private float currentSnrDb = -8f;
    private bool currentCarrierLocked;
    private string currentStationStatus = string.Empty;
    private string currentStreamLine = "~#?%..STATIC..@!~";
    private float lastRealtime;
    private float streamRefreshAccum;

    private int selectedCribPos { get => selected.cribPos; set => selected.cribPos=value; }
    private string selectedCribCode { get => selected.crib; set => selected.crib=value; }
    private string keyInput { get => selected.input; set => selected.input=value; }
    private string feedbackText;
    private bool feedbackIsError;

    private Vector2 leadsScroll;
    private Vector2 codebookScroll;

    private RebelInterceptTutorialSession tutorialSession;
    private InterceptMessage pausedRealMessage;
    private bool IsTutorialActive => tutorialSession != null;

    public Dialog_RebelIntercept(Map map, Action onBackToComms = null, int initialTutorialChannel = 0)
    {
        this.map = map;
        this.onBackToComms = onBackToComms;

        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnAccept = false;
        soundAppear = SoundDefOf.CommsWindow_Open;
        soundClose = SoundDefOf.CommsWindow_Close;
        soundAmbient = SoundDefOf.RadioComms_Ambience;

        lastRealtime = Time.realtimeSinceStartup;
        if (initialTutorialChannel is 2 or 5 or 7)
            StartTutorial(initialTutorialChannel, keepCurrentRealMessage: false);
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(1080f, UI.screenWidth - 40f),
        Mathf.Min(780f, UI.screenHeight - 30f));

    private LastAutumnRebelIntel IntelTracker => Current.Game?.GetComponent<LastAutumnRebelIntel>();

    private bool IsCodeKnownInView(LastAutumnRebelIntel intel, string code) =>
        IsTutorialActive ? LastAutumnRebelIntel.IsCodeTutorialKnown(code) : intel.IsCodeKnown(code);

    private CodebookLookupResult LookupCodeInView(LastAutumnRebelIntel intel, string code) =>
        IsTutorialActive ? LastAutumnRebelIntel.LookupCodeTutorialSnapshot(code) : intel.LookupCode(code);

    private string ReadGroupInView(LastAutumnRebelIntel intel, string code) =>
        IsTutorialActive ? LastAutumnRebelIntel.ReadGroupTutorialSnapshot(code) : intel.ReadGroup(code);

    private int KnownCodeCountInView(LastAutumnRebelIntel intel) =>
        IsTutorialActive ? LastAutumnRebelIntel.TutorialKnownCodeCount : intel.KnownCodeCount;

    private void StartTutorial(int channel, bool keepCurrentRealMessage)
    {
        if (keepCurrentRealMessage && !IsTutorialActive && selected != null)
            pausedRealMessage = selected;
        else if (!keepCurrentRealMessage)
            pausedRealMessage = null;

        tutorialSession = new RebelInterceptTutorialSession(channel);
        selected = tutorialSession.Message;
        SyncStageWithActiveMessage();
    }

    private void ExitTutorial(bool resumePausedReal)
    {
        InterceptMessage toResume = resumePausedReal ? pausedRealMessage : null;
        tutorialSession = null;
        pausedRealMessage = null;
        if (toResume != null)
        {
            selected = toResume;
            SyncStageWithActiveMessage();
        }
        else
        {
            selected = null;
            highGainEnabled = false;
            codebookFilter = 0;
            ch05PeerIndex = 0;
            ch00SelectedCol = -1;
            listScroll = Vector2.zero;
        }
    }

    private void CompleteTutorialSession(LastAutumnRebelIntel intel)
    {
        if (tutorialSession == null)
            return;
        tutorialSession.MarkCompleted(intel);
        feedbackText = null;
        stage = InterceptStage.Result;
        SoundDefOf.Tick_High.PlayOneShotOnCamera();
    }

    private void SyncStageWithActiveMessage()
    {
        LastAutumnRebelIntel intel = IntelTracker;
        if (intel == null)
        {
            stage = InterceptStage.Spectrum;
            return;
        }

        InterceptMessage msg = selected;
        intel.EnsureActiveCh05Cycle();
        if ((msg.channel == 2 || msg.channel == 5) && !IsCodeKnownInView(intel, msg.crib)) msg.crib = "";
        if (!IsTutorialActive && msg.channel == 5 && msg.isBait && msg.cribPos < 0 && msg.baitPos >= 0 && intel.IsCodeKnown(msg.baitCode))
        {
            msg.cribPos = msg.baitPos;
            msg.crib = msg.baitCode;
        }
        ch05PeerIndex = 0;
        ch00SelectedCol = -1;
        codebookFilter = 0;
        if (msg.Solved)
            stage = InterceptStage.Result;
        else if (msg.Captured)
            stage = InterceptStage.Decrypt;
        else
            stage = InterceptStage.Spectrum;

        captureProgress = msg.RecordedFraction;
        currentCarrierLocked = false;
        currentStationStatus = "";
        currentSnrDb = -8f;
        driftOffsetMHz = streamRefreshAccum = 0f;
        lastRealtime = Time.realtimeSinceStartup;
        feedbackText = null;
        highGainEnabled = false;
        if (IsTutorialActive && msg.channel == 2)
        {
            currentFreqMHz = 8.00f;
            selectedMode = InterceptDemodMode.CW;
        }
        else
        {
            currentFreqMHz = 10f;
            selectedMode = InterceptDemodMode.RTTY;
        }
        currentStreamLine = "";
        leadsScroll = codebookScroll = workspaceScroll = Vector2.zero;
    }

    public override void DoWindowContents(Rect inRect)
    {
        LastAutumnRebelIntel intel = IntelTracker;
        if (intel == null || map == null || LastAutumnCampaign.RebelsAreHostile ||
            KingdomCommissarUtility.AreCommissarsPresent(map))
        {
            Close();
            return;
        }

        intel.EnsureActiveCh05Cycle();

        InterceptMessage msg = selected;
        if (msg != null && Event.current.type == EventType.Layout)
            UpdateRealtimeSimulation(msg);

        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        DrawHeader(headerRect, intel);

        Rect footerRect = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
        DrawFooter(footerRect);

        float shellTop = headerRect.yMax + 8f;
        float shellHeight = footerRect.y - shellTop - 10f;
        Rect shellRect = new Rect(inRect.x, shellTop, inRect.width, Mathf.Max(200f, shellHeight));
        Widgets.DrawBoxSolidWithOutline(shellRect, TerminalBgColor, TerminalBorderColor, 2);

        Rect inner = shellRect.ContractedBy(2f);
        Rect telemetryRect = new Rect(inner.x, inner.y, inner.width, RadioTerminalHelper.TelemetryStripHeight);
        DrawTelemetryStrip(telemetryRect);

        float bodyTop = telemetryRect.yMax + 10f;
        Rect bodyRect = new Rect(
            inner.x + 12f,
            bodyTop,
            inner.width - 24f,
            Mathf.Max(120f, inner.yMax - bodyTop - 12f));

        if (selected == null)
        {
            DrawOverview(bodyRect,intel);
            return;
        }

        if (IsTutorialActive && !tutorialSession.Completed)
        {
            Rect tutRect = new Rect(bodyRect.x, bodyRect.y, bodyRect.width, RebelInterceptTutorialSession.TextboxHeight);
            tutorialSession.DrawTextbox(
                tutRect,
                currentFreqMHz,
                selectedMode,
                currentCarrierLocked,
                onReset: () =>
                {
                    InterceptMessage saved = pausedRealMessage;
                    StartTutorial(tutorialSession.Channel, keepCurrentRealMessage: false);
                    pausedRealMessage = saved;
                },
                onExit: () => ExitTutorial(resumePausedReal: pausedRealMessage != null));
            if (selected == null)
                return;
            bodyRect.yMin = tutRect.yMax + 8f;
        }

        float height = Mathf.Max(600f, bodyRect.height);
        Rect content = new Rect(0,0,Mathf.Max(984f,bodyRect.width - 18f),height);
        Widgets.BeginScrollView(bodyRect,ref workspaceScroll,content);
        bodyRect = content;
        const float columnGap = 12f;
        float leftWidth = Mathf.Floor((bodyRect.width - columnGap) * 0.64f);
        float rightWidth = bodyRect.width - columnGap - leftWidth;

        Rect leftRect = new Rect(bodyRect.x, bodyRect.y, leftWidth, bodyRect.height);
        Rect rightRect = new Rect(leftRect.xMax + columnGap, bodyRect.y, rightWidth, bodyRect.height);

        DrawLeftWorkspace(leftRect, intel, msg);
        DrawRightSidebar(rightRect, intel, msg);
        Widgets.EndScrollView();

        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawHeader(Rect rect, LastAutumnRebelIntel intel)
    {
        Text.Font = GameFont.Small;
        string intelBadge = "LastAutumn_RebelRadioIntelBalance".Translate(intel.RebelIntel);
        float badgeWidth = Text.CalcSize(intelBadge).x + 20f;
        Rect badgeRect = new Rect(rect.xMax - badgeWidth, rect.y + 3f, badgeWidth, rect.height - 6f);
        Widgets.DrawBoxSolidWithOutline(
            badgeRect,
            new Color(0.18f, 0.13f, 0.06f, 0.94f),
            new Color(0.75f, 0.58f, 0.25f, 0.90f));
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = TextWarningColor;
        Widgets.Label(badgeRect, intelBadge);

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(
            new Rect(rect.x, rect.y, Mathf.Max(120f, badgeRect.x - rect.x - 10f), rect.height),
            "LastAutumn_RebelIntercept_WindowTitle".Translate());

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawTelemetryStrip(Rect stripRect)
    {
        telemetryScratch.Clear();

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RebelIntercept_TelemetryUnit".Translate(),
            TextSuccessColor));

        bool whiteout = LastAutumnRebelIntel.IsWhiteoutActiveOn(map);
        telemetryScratch.Add(new RadioTelemetryItem(
            whiteout
                ? "LastAutumn_RebelIntercept_TelemetryWhiteout".Translate()
                : "LastAutumn_RebelIntercept_TelemetryNormalWeather".Translate(),
            whiteout ? TextRedColor : ActiveBlueColor));

        bool relay = LastAutumnRebelIntel.IsBlindSpotRelayInstalled();
        telemetryScratch.Add(new RadioTelemetryItem(
            relay
                ? "LastAutumn_RebelIntercept_TelemetryAfcOnline".Translate()
                : "LastAutumn_RebelIntercept_TelemetryAfcOffline".Translate(),
            relay ? TextSuccessColor : TextMutedColor));

        LastAutumnConcealment concealment = Current.Game?.GetComponent<LastAutumnConcealment>();
        string concealText = concealment?.Enabled == true
            ? concealment.Concealment.ToStringPercent("F1")
            : "-";
        Color concealColor = concealment?.Enabled == true && concealment.Concealment < 0.5f
            ? TextWarningColor
            : TextNormalColor;
        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RadioTelemetryConcealment".Translate(concealText),
            concealColor));

        RadioTerminalHelper.DrawTelemetryStrip(stripRect, telemetryScratch);
    }

    private void DrawLeftWorkspace(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        float curY = rect.y;

        // Top CH-02 status & step bar
        float topBarHeight = 58f;
        Rect topBarRect = new Rect(rect.x, curY, rect.width, topBarHeight);
        DrawChannelStatusBar(topBarRect, intel, msg);
        curY = topBarRect.yMax + 8f;

        if (!IsTutorialActive && !msg.Solved && intel.ShouldOfferFirstTimeTutorial(msg.channel))
        {
            Rect offerRect = new Rect(rect.x, curY, rect.width, 40f);
            DrawFirstTimeTutorialOfferBanner(offerRect, intel, msg.channel);
            curY = offerRect.yMax + 8f;
        }

        Rect stageRect = new Rect(rect.x, curY, rect.width, Mathf.Max(120f, rect.yMax - curY));
        switch (stage)
        {
            case InterceptStage.Spectrum:
                DrawSpectrumStage(stageRect, msg);
                break;

            case InterceptStage.Decrypt:
                if (msg.channel==2) DrawDecryptStage(stageRect, intel, msg);
                else DrawBoard(stageRect,msg);
                break;

            case InterceptStage.Result:
                DrawResultStage(stageRect, intel, msg);
                break;
        }
    }

    private void DrawChannelStatusBar(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(8f);

        // Row 1: Channel label + total decrypted
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextPromptColor;
        string channelTitle = IsTutorialActive
            ? "LastAutumn_Tut_TapeChannelTitle".Translate(msg.Name).ToString()
            : !msg.Captured ? msg.DiscoveryName : msg.channel!=2 ? msg.Name + $" #{msg.InterceptId:000}" : "LastAutumn_RebelIntercept_Ch02Title".Translate(msg.InterceptId.ToString("000"));
        Widgets.Label(new Rect(inner.x, inner.y, inner.width * 0.65f, 20f), channelTitle);

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = IsTutorialActive ? TelemetryCyanColor : TextSuccessColor;
        Widgets.Label(
            new Rect(inner.x + inner.width * 0.65f, inner.y, inner.width * 0.35f, 20f),
            IsTutorialActive
                ? "LastAutumn_Tut_OfflineBadge".Translate()
                : "LastAutumn_RebelIntercept_DecryptedCount".Translate(intel.TotalDecryptedCount));

        // Row 2: Step badges + Skip RF button (in Spectrum stage) + Quick tutorial button
        float row2Y = inner.y + 23f;
        float row2H = 21f;
        Text.Font = GameFont.Tiny;
        float x = inner.x;
        x = DrawStepChip(x, row2Y, row2H,
            "LastAutumn_RebelIntercept_Step1".Translate(),
            active: stage == InterceptStage.Spectrum,
            done: msg.Captured);
        x = DrawStepArrow(x, row2Y, row2H);
        x = DrawStepChip(x, row2Y, row2H,
            T("RebelIntercept_Step2"),
            active: stage == InterceptStage.Decrypt,
            done: msg.Solved);
        x = DrawStepArrow(x, row2Y, row2H);
        DrawStepChip(x, row2Y, row2H,
            "LastAutumn_RebelIntercept_Step3".Translate(),
            active: stage == InterceptStage.Result,
            done: msg.Solved);

        float rightBtnX = inner.xMax;
        if ((Prefs.DevMode || msg.Captured) && stage == InterceptStage.Spectrum && !msg.Solved)
        {
            string skipLabel = "LastAutumn_RebelIntercept_SkipSpectrum".Translate();
            float skipW = Mathf.Max(110f, Text.CalcSize(skipLabel).x + 18f);
            Rect skipRect = new Rect(rightBtnX - skipW, row2Y - 1f, skipW, row2H + 2f);
            if (Widgets.ButtonText(skipRect, skipLabel))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                msg.MarkCaptured();
                captureProgress = 1f;
                highGainEnabled = false;
                stage = InterceptStage.Decrypt;
            }
            rightBtnX = skipRect.x - 6f;
        }

        if (!IsTutorialActive && !msg.Solved && msg.channel is 2 or 5 or 7)
        {
            string helpLabel = "LastAutumn_Tut_QuickHelpButton".Translate();
            float helpW = Mathf.Max(104f, Text.CalcSize(helpLabel).x + 16f);
            Rect helpRect = new Rect(rightBtnX - helpW, row2Y - 1f, helpW, row2H + 2f);
            GUI.color = TelemetryCyanColor;
            if (Widgets.ButtonText(helpRect, helpLabel))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                StartTutorial(msg.channel, keepCurrentRealMessage: true);
            }
            GUI.color = Color.white;
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private static float DrawStepChip(float x, float y, float h, string label, bool active, bool done)
    {
        float w = Text.CalcSize(label).x + 14f;
        Rect r = new Rect(x, y, w, h);
        Color bg = active ? BlueBgTint : (done ? SuccessBgTint : DeepBoxBgColor);
        Color border = active ? ActiveBlueColor : (done ? TextSuccessColor : SubBorderColor);
        Color fg = active ? ActiveBlueColor : (done ? TextSuccessColor : TextMutedColor);
        Widgets.DrawBoxSolidWithOutline(r, bg, border);
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = fg;
        Widgets.Label(r, label);
        return r.xMax + 4f;
    }

    private static float DrawStepArrow(float x, float y, float h)
    {
        Rect r = new Rect(x, y, 14f, h);
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = TextMutedColor;
        Widgets.Label(r, "→");
        return r.xMax + 4f;
    }

    private void UpdateRealtimeSimulation(InterceptMessage msg)
    {
        float now = Time.realtimeSinceStartup;
        float dt = Mathf.Clamp(now - lastRealtime, 0f, 0.1f);
        lastRealtime = now;

        if (stage != InterceptStage.Spectrum || msg.Solved)
            return;

        bool whiteout = !IsTutorialActive && LastAutumnRebelIntel.IsWhiteoutActiveOn(map);
        bool relay = LastAutumnRebelIntel.IsBlindSpotRelayInstalled();

        if (whiteout && !relay)
            driftOffsetMHz = Mathf.Sin(now * 0.85f) * 0.32f;
        else if (whiteout && relay)
            driftOffsetMHz = Mathf.Sin(now * 0.85f) * 0.025f;
        else
            driftOffsetMHz = 0f;

        float effectiveTarget = msg.TargetFrequency + driftOffsetMHz;
        float dist = Mathf.Abs(currentFreqMHz - effectiveTarget);
        bool modeMatched = selectedMode == msg.TargetMode;

        float baseNoise = whiteout ? 0.42f : 0.20f;
        if (relay)
            baseNoise *= 0.55f;
        float civilDist = Mathf.Abs(currentFreqMHz - msg.PublicFrequency);
        float noiseDist = Mathf.Abs(currentFreqMHz - msg.InterferenceFrequency);
        float target = Mathf.Exp(-Mathf.Pow(dist / 0.16f, 2f));
        float civil = .83f * Mathf.Exp(-Mathf.Pow(civilDist / .16f, 2f));
        float noise = .78f * Mathf.Exp(-Mathf.Pow(noiseDist / .34f, 2f));
        float signal = Mathf.Max(target, Mathf.Max(civil, noise));
        currentSnrDb = -8f + signal * (1f - baseNoise * .55f) * 28f
            + (relay ? 4f : 0f) + (highGainEnabled ? 6f : 0f) - (whiteout ? 5f : 0f);

        if (dist < 0.22f)
            currentStationStatus = T(modeMatched ? "RebelIntercept_StationTargetAligned" : "RebelIntercept_StationWrongMode");
        else if (civilDist < 0.22f)
            currentStationStatus = msg.Station;
        else if (noiseDist < 0.32f)
            currentStationStatus = msg.Interference;
        else
            currentStationStatus = T("RebelIntercept_StationNone");

        currentCarrierLocked = dist <= 0.10f && modeMatched && currentSnrDb >= 8f;
        if (!msg.Captured)
        {
            float recordDt = IsTutorialActive ? dt * 1.55f : dt;
            captureProgress = msg.AdvanceRecording(captureProgress, currentCarrierLocked, recordDt, relay);
            if (msg.Captured)
            {
                highGainEnabled = false;
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                stage = InterceptStage.Decrypt;
                tutorialSession?.OnSpectrumUpdated(currentFreqMHz, selectedMode, currentCarrierLocked, captured: true);
                return;
            }
        }

        tutorialSession?.OnSpectrumUpdated(currentFreqMHz, selectedMode, currentCarrierLocked, msg.Captured);

        streamRefreshAccum += dt;
        if (streamRefreshAccum >= 0.14f)
        {
            streamRefreshAccum = 0f;
            currentStreamLine = BuildLiveDemodStream(msg, dist, modeMatched);
        }
    }

    private string BuildLiveDemodStream(InterceptMessage msg, float dist, bool modeMatched)
    {
        if (currentCarrierLocked) return msg.RecordingPreview();
        if (dist < .22f && !modeMatched) return ":::::.SYNC_ERR.:::.///..";
        if (Mathf.Abs(currentFreqMHz - msg.PublicFrequency) < .22f) return msg.PublicTraffic;
        if (Mathf.Abs(currentFreqMHz - msg.InterferenceFrequency) < .32f)
            return "////  " + msg.Interference + "  ////";

        const string junk = "#?%@!~.:/\\*098";
        int nowSeed = (int)(Time.realtimeSinceStartup * 7f);
        var sb = new StringBuilder(38);
        for (int i = 0; i < 38; i++)
            sb.Append(junk[(int)((i * 131 + i * i * 7 + nowSeed * (i+3)) & 0x7fffffff) % junk.Length]);
        return sb.ToString();
    }

    private void DrawSpectrumStage(Rect rect, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(10f);
        float curY = inner.y;

        // Top hint + freq & SNR readouts
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(inner.x, curY, inner.width * 0.62f, 22f), msg.Captured ? msg.Band : T("SearchPeaks"));

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = currentCarrierLocked ? TextSuccessColor : TextRedColor;
        string freqText = $"{currentFreqMHz:F2} MHz";
        string snrText = $"SNR {(currentSnrDb >= 0f ? "+" : string.Empty)}{currentSnrDb:F1} dB";
        Widgets.Label(new Rect(inner.x + inner.width * 0.62f, curY, inner.width * 0.38f, 22f), $"{freqText}   |   {snrText}");
        curY += 26f;

        // Spectrum Analyzer Canvas
        float spectrumHeight = 164f;
        Rect spectrumRect = new Rect(inner.x, curY, inner.width, spectrumHeight);
        DrawSpectrumGraph(spectrumRect, msg);
        curY = spectrumRect.yMax + 12f;

        // Tuner Slider + Demod Mode Selector
        float controlRowHeight = 62f;
        float tunerWidth = inner.width * 0.58f;
        Rect tunerArea = new Rect(inner.x, curY, tunerWidth, controlRowHeight);
        Rect modeArea = new Rect(tunerArea.xMax + 12f, curY, inner.width - tunerWidth - 12f, controlRowHeight);

        DrawTunerControls(tunerArea);
        DrawDemodModeControls(modeArea);
        curY += controlRowHeight + 12f;

        // Capture Progress + Live Demod Stream
        float streamRowHeight = 56f;
        float progWidth = inner.width * 0.42f;
        Rect progRect = new Rect(inner.x, curY, progWidth, streamRowHeight);
        Rect streamRect = new Rect(progRect.xMax + 12f, curY, inner.width - progWidth - 12f, streamRowHeight);

        DrawCaptureProgress(progRect);
        DrawLiveStreamBox(streamRect);
        curY += streamRowHeight + 12f;

        // Bottom RF toolbar: High-Gain toggle + Station readout
        float bottomY = Mathf.Min(curY, inner.yMax - 30f);
        float gainBtnW = Mathf.Min(280f, inner.width * 0.50f);
        Rect gainRect = new Rect(inner.x, bottomY, gainBtnW, 28f);
        string gainLabel = highGainEnabled
            ? "LastAutumn_RebelIntercept_HighGainOn".Translate()
            : "LastAutumn_RebelIntercept_HighGainOff".Translate();
        GUI.color = highGainEnabled ? ActiveBlueColor : TextNormalColor;
        if (Widgets.ButtonText(gainRect, gainLabel))
        {
            highGainEnabled = !highGainEnabled;
            (highGainEnabled ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff).PlayOneShotOnCamera();
        }
        GUI.color = Color.white;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = currentCarrierLocked ? TextSuccessColor : TextMutedColor;
        Widgets.Label(
            new Rect(gainRect.xMax + 8f, bottomY, inner.xMax - gainRect.xMax - 8f, 28f),
            "LastAutumn_RebelIntercept_CurrentStation".Translate(currentStationStatus));

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawSpectrumGraph(Rect rect, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect plot = rect.ContractedBy(2f);
        float plotBottom = plot.yMax - 16f;
        float plotHeight = plotBottom - plot.y;

        // Background grid lines
        Color gridColor = new Color(0.11f, 0.17f, 0.20f, 0.70f);
        for (int i = 1; i < 4; i++)
        {
            float gy = plot.y + plotHeight * (i / 4f);
            Widgets.DrawBoxSolid(new Rect(plot.x, gy, plot.width, 1f), gridColor);
        }
        for (float f = 4f; f <= 19f; f += 3f)
        {
            float gx = plot.x + ((f - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
            Widgets.DrawBoxSolid(new Rect(gx, plot.y, 1f, plotHeight), gridColor);
        }

        // Dynamic spectrum bars
        bool whiteout = !IsTutorialActive && LastAutumnRebelIntel.IsWhiteoutActiveOn(map);
        bool relay = LastAutumnRebelIntel.IsBlindSpotRelayInstalled();
        float baseNoise = whiteout ? 0.38f : 0.18f;
        if (relay)
            baseNoise *= 0.55f;

        float now = Time.realtimeSinceStartup;
        float targetFreq = msg.TargetFrequency + driftOffsetMHz;
        const int binCount = 112;
        float barStep = plot.width / binCount;
        float barW = Mathf.Max(1.5f, barStep - 1f);
        Color barColor = currentCarrierLocked ? TextSuccessColor : ActiveBlueColor;

        for (int i = 0; i < binCount; i++)
        {
            float f = MinFreqMHz + ((i + 0.5f) / binCount) * (MaxFreqMHz - MinFreqMHz);
            // Deterministic pseudo-jitter per bin & time slice so repainting is crisp and lively.
            float jitter = 0.5f + 0.5f * Mathf.Sin(i * 19.37f + now * 16f) * Mathf.Cos(i * 7.13f - now * 11f);
            float amp = baseNoise * (0.45f + jitter * 0.55f);

            // Public traffic
            float wxPulse = 0.65f + 0.35f * Mathf.Sin(now * msg.PulseRate);
            amp += 0.62f * wxPulse * Mathf.Exp(-Mathf.Pow((f - msg.PublicFrequency) / 0.16f, 2f));

            // Wideband interference
            float jamPulse = 0.72f + 0.28f * Mathf.Sin(now * (msg.PulseRate + 9f) + i);
            amp += 0.58f * jamPulse * Mathf.Exp(-Mathf.Pow((f - msg.InterferenceFrequency) / 0.34f, 2f));

            // Recorded carrier
            float tPulse = 0.82f + 0.18f * Mathf.Sin(now * 14f);
            amp += (0.86f + (highGainEnabled ? 0.14f : 0f)) * tPulse * Mathf.Exp(-Mathf.Pow((f - targetFreq) / 0.14f, 2f));

            float h = Mathf.Clamp(amp * (plotHeight * 0.82f), 2f, plotHeight - 4f);
            Rect barRect = new Rect(plot.x + i * barStep, plotBottom - h, barW, h);
            Widgets.DrawBoxSolid(barRect, barColor);
        }

        // Tutorial target peak guide marker
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.SpectrumTargetPeak))
        {
            float guideX = plot.x + ((targetFreq - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.realtimeSinceStartup * 6.5f);
            Color guideCol = Color.Lerp(TelemetryCyanColor, TextWarningColor, pulse);
            for (float dy = plot.y + 18f; dy < plotBottom - 4f; dy += 8f)
                Widgets.DrawBoxSolid(new Rect(guideX - 1f, dy, 2f, 4f), guideCol);

            string marker = $"▼ {targetFreq:F2} MHz";
            Text.Font = GameFont.Tiny;
            float mw = Text.CalcSize(marker).x + 10f;
            Rect tagR = new Rect(Mathf.Clamp(guideX - mw * 0.5f, plot.x + 2f, plot.xMax - mw - 2f), plot.y + 3f, mw, 18f);
            Widgets.DrawBoxSolidWithOutline(tagR, DeepBoxBgColor, guideCol);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = guideCol;
            Widgets.Label(tagR, marker);
            GUI.color = Color.white;
        }

        // Tuning cursor + bandwidth window
        float cursorX = plot.x + ((currentFreqMHz - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
        Color cursorColor = currentCarrierLocked ? TextSuccessColor : TextRedColor;
        Widgets.DrawBoxSolid(
            new Rect(Mathf.Clamp(cursorX - 9f, plot.x, plot.xMax - 18f), plot.y, 18f, plotHeight),
            new Color(cursorColor.r, cursorColor.g, cursorColor.b, 0.18f));
        Widgets.DrawBoxSolid(new Rect(cursorX - 1f, plot.y, 2f, plotHeight), cursorColor);

        // Allow clicking directly on the spectrum graph to jump frequency!
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && plot.Contains(Event.current.mousePosition))
        {
            float t = Mathf.Clamp01((Event.current.mousePosition.x - plot.x) / plot.width);
            float snapped = Mathf.Round((MinFreqMHz + t * (MaxFreqMHz - MinFreqMHz)) * 20f) / 20f;
            currentFreqMHz = Mathf.Clamp(snapped, MinFreqMHz, MaxFreqMHz);
            SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            Event.current.Use();
        }

        // Frequency axis labels
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = TextMutedColor;
        for (float f = 4f; f <= 19f; f += 3f)
        {
            float lx = plot.x + ((f - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
            Widgets.Label(new Rect(lx - 18f, plotBottom, 36f, 16f), $"{f:F0}M");
        }

        // Locked badge
        if (currentCarrierLocked)
        {
            string lockLabel = "LastAutumn_RebelIntercept_CarrierLocked".Translate();
            float lockW = Text.CalcSize(lockLabel).x + 16f;
            Rect lockRect = new Rect(plot.xMax - lockW - 6f, plot.y + 6f, lockW, 20f);
            Widgets.DrawBoxSolidWithOutline(lockRect, SuccessBgTint, TextSuccessColor);
            GUI.color = TextSuccessColor;
            Widgets.Label(lockRect, lockLabel);
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawTunerControls(Rect rect)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, 18f), "LastAutumn_RebelIntercept_TunerTip".Translate());

        float rowY = rect.y + 24f;
        float btnW = 54f;
        Rect downBtn = new Rect(rect.x, rowY, btnW, 28f);
        Rect upBtn = new Rect(rect.xMax - btnW, rowY, btnW, 28f);
        Rect sliderRect = new Rect(downBtn.xMax + 8f, rowY + 6f, upBtn.x - downBtn.xMax - 16f, 20f);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;
        if (Widgets.ButtonText(downBtn, "-0.05"))
        {
            currentFreqMHz = Mathf.Max(MinFreqMHz, Mathf.Round((currentFreqMHz - 0.05f) * 20f) / 20f);
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }
        if (Widgets.ButtonText(upBtn, "+0.05"))
        {
            currentFreqMHz = Mathf.Min(MaxFreqMHz, Mathf.Round((currentFreqMHz + 0.05f) * 20f) / 20f);
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
        }

        float slid = Widgets.HorizontalSlider(sliderRect, currentFreqMHz, MinFreqMHz, MaxFreqMHz, middleAlignment: true);
        float snapped = Mathf.Clamp(Mathf.Round(slid * 20f) / 20f, MinFreqMHz, MaxFreqMHz);
        if (Mathf.Abs(snapped - currentFreqMHz) > 0.001f)
            currentFreqMHz = snapped;

        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.TunerControls))
            RebelInterceptTutorialSession.DrawPulseHighlight(new Rect(rect.x, rowY - 2f, rect.width, 32f));
    }

    private void DrawDemodModeControls(Rect rect)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width, 18f), "LastAutumn_RebelIntercept_DemodLabel".Translate());

        float rowY = rect.y + 24f;
        const float gap = 6f;
        float btnW = (rect.width - gap * 2f) / 3f;
        InterceptDemodMode[] modes = { InterceptDemodMode.CW, InterceptDemodMode.RTTY, InterceptDemodMode.BURST };

        Text.Font = GameFont.Small;
        for (int i = 0; i < modes.Length; i++)
        {
            InterceptDemodMode m = modes[i];
            Rect btnRect = new Rect(rect.x + i * (btnW + gap), rowY, btnW, 28f);
            bool active = selectedMode == m;
            GUI.color = active ? TextSuccessColor : TextNormalColor;
            if (Widgets.ButtonText(btnRect, m.ToString()))
            {
                selectedMode = m;
                SoundDefOf.Click.PlayOneShotOnCamera();
                tutorialSession?.OnDemodModeClicked(m);
            }
            if (active)
            {
                GUI.color = TextSuccessColor;
                Widgets.DrawBox(btnRect, 2);
            }
            if (m == InterceptDemodMode.RTTY && IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.DemodRtty))
                RebelInterceptTutorialSession.DrawPulseHighlight(btnRect, showTag: true);
        }
        GUI.color = Color.white;
    }

    private void DrawCaptureProgress(Rect rect)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(rect.x, rect.y, rect.width * 0.65f, 18f), "LastAutumn_RebelIntercept_CaptureProgress".Translate());

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TextSuccessColor;
        Widgets.Label(new Rect(rect.x + rect.width * 0.65f, rect.y, rect.width * 0.35f, 18f), $"{Mathf.FloorToInt(captureProgress * 100f)}%");

        Rect barOuter = new Rect(rect.x, rect.y + 24f, rect.width, 22f);
        Widgets.DrawBoxSolidWithOutline(barOuter, DeepBoxBgColor, SubBorderColor);
        Rect barInner = barOuter.ContractedBy(2f);
        for (int i = 0; i < InterceptMessage.GroupCount; i++)
        {
            float width = barInner.width / InterceptMessage.GroupCount;
            float fill = Mathf.Clamp01(captureProgress * InterceptMessage.GroupCount - i);
            Rect segment = new Rect(barInner.x+i*width,barInner.y,width-2,barInner.height);
            Widgets.DrawBoxSolid(segment, SubBorderColor);
            segment.width *= fill;
            if (fill > 0) Widgets.DrawBoxSolid(segment, fill >= 1f ? TextSuccessColor : ActiveBlueColor);
        }

        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.CaptureProgress))
            RebelInterceptTutorialSession.DrawPulseHighlight(barOuter);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawLiveStreamBox(Rect rect)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(6f);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 16f), T("DemodStream"));

        Text.Font = GameFont.Small;
        if (Text.CalcSize(currentStreamLine).x > inner.width)
            Text.Font = GameFont.Tiny;
        GUI.color = currentCarrierLocked ? TextSuccessColor : TextMutedColor;
        Widgets.Label(new Rect(inner.x, inner.y + 17f, inner.width, 28f), currentStreamLine);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawDecryptStage(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(10f);
        float curY = inner.y;

        // Dispatch header box
        Rect headerBox = new Rect(inner.x, curY, inner.width, 54f);
        Widgets.DrawBoxSolidWithOutline(headerBox, DeepBoxBgColor, SubBorderColor);
        Rect hi = headerBox.ContractedBy(7f);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextWarningColor;
        string rawHeader = $"[LOG] DTG {msg.DtgStamp}   GRP 05   IND LOG-{msg.InterceptId:000}   MODE:{msg.TargetMode}";
        Widgets.Label(new Rect(hi.x, hi.y, hi.width * 0.68f, 18f), rawHeader);

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = ActiveBlueColor;
        Widgets.Label(new Rect(hi.x + hi.width * 0.68f, hi.y, hi.width * 0.32f, 18f), "LastAutumn_RebelIntercept_CipherBadgeCh02".Translate());

        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(hi.x, hi.y + 20f, hi.width, 22f), "LastAutumn_RebelIntercept_Ch02Brief".Translate());
        curY = headerBox.yMax + 10f;

        // 5 Cipher Group Cards
        float cardH = 116f;
        const float cardGap = 6f;
        float cardW = (inner.width - cardGap * (InterceptMessage.GroupCount - 1)) / InterceptMessage.GroupCount;
        bool hasFullKey = keyInput.Length == InterceptMessage.GroupLength;

        for (int i = 0; i < InterceptMessage.GroupCount; i++)
        {
            Rect cardRect = new Rect(inner.x + i * (cardW + cardGap), curY, cardW, cardH);
            bool isSelected = i == selectedCribPos;
            string cipherGroup = msg.CipherGroups[i];
            string decodedGroup = hasFullKey ? InterceptMessage.DecryptGroup(cipherGroup, keyInput) : "----";

            Color bg = DeepBoxBgColor;
            Color border = isSelected ? ActiveBlueColor : SubBorderColor;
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
            }

            Widgets.DrawBoxSolidWithOutline(cardRect, bg, border, isSelected ? 2 : 1);
            if (Mouse.IsOver(cardRect))
                Widgets.DrawHighlight(cardRect);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = isSelected ? ActiveBlueColor : TextMutedColor;
            string slotTitle = isSelected
                ? "LastAutumn_RebelIntercept_GroupAnchorSelected".Translate(i + 1)
                : "LastAutumn_RebelIntercept_GroupLabel".Translate(i + 1);
            Widgets.Label(new Rect(cardRect.x + 2f, cardRect.y + 4f, cardRect.width - 4f, 18f), slotTitle);

            GUI.color = TextNormalColor;
            Widgets.Label(
                new Rect(cardRect.x + 2f, cardRect.y + 24f, cardRect.width - 4f, 18f),
                "LastAutumn_RebelIntercept_CipherDigits".Translate(cipherGroup));

            Text.Font = GameFont.Medium;
            GUI.color = decColor;
            Widgets.Label(new Rect(cardRect.x + 2f, cardRect.y + 44f, cardRect.width - 4f, 28f), decodedGroup);

            Text.Font = GameFont.Tiny;
            GUI.color = statusColor;
            Widgets.Label(new Rect(cardRect.x + 3f, cardRect.y + 74f, cardRect.width - 6f, 39f), statusLabel);

            if (Widgets.ButtonInvisible(cardRect))
            {
                selectedCribPos = i;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                tutorialSession?.OnCardSelected(i);
            }

            if (IsTutorialActive)
            {
                if (i == 2 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch02Card2))
                    RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true);
                else if (i == 1 && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch02CardsAll))
                    RebelInterceptTutorialSession.DrawPulseHighlight(cardRect, showTag: true, tagText: "LastAutumn_Tut_AmberTag".Translate());
            }
        }
        curY += cardH + 12f;

        // Two Tools Side-by-Side: Tool A (Crib Drag) | Tool B (4-digit Key Submit)
        float toolsH = 148f;
        const float toolGap = 10f;
        float toolW = (inner.width - toolGap) * 0.5f;
        Rect cribPanel = new Rect(inner.x, curY, toolW, toolsH);
        Rect keyPanel = new Rect(cribPanel.xMax + toolGap, curY, toolW, toolsH);

        DrawCribToolPanel(cribPanel, intel, msg);
        DrawKeySubmitPanel(keyPanel, msg);
        curY += toolsH + 10f;

        // Utility buttons row
        float utilH = 28f;
        float backW = 112f;
        float hintW = 235f;

        Text.Font = GameFont.Small;
        GUI.color = Color.white;
        if (Widgets.ButtonText(new Rect(inner.x, curY, backW, utilH), "LastAutumn_RebelIntercept_BackToSpectrum".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            captureProgress = msg.RecordedFraction;
            stage = InterceptStage.Spectrum;
            return;
        }

        if (Widgets.ButtonText(new Rect(inner.x + backW + 8f, curY, hintW, utilH), HintButton(msg)))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            ShowHint(msg);
        }
        curY += utilH + 8f;

        // Feedback line
        if (!feedbackText.NullOrEmpty() && curY + 24f <= inner.yMax)
        {
            Rect fbRect = new Rect(inner.x, curY, inner.width, inner.yMax - curY);
            Widgets.DrawBoxSolidWithOutline(
                fbRect,
                feedbackIsError ? ErrorBgTint : BlueBgTint,
                feedbackIsError ? TextRedColor : ActiveBlueColor);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = feedbackIsError ? TextRedColor : ActiveBlueColor;
            Widgets.Label(fbRect.ContractedBy(6f, 2f), feedbackText);
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawCribToolPanel(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(8f);
        float y = inner.y;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = ActiveBlueColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, 20f), "LastAutumn_RebelIntercept_CribToolTitle".Translate());
        y += 22f;

        Text.Font = GameFont.Tiny;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, 32f), "LastAutumn_RebelIntercept_CribToolDesc".Translate());
        y += 34f;

        // Crib selector dropdown button
        CodebookLookupResult currentCrib = LookupCodeInView(intel, selectedCribCode);
        string pickerLabel = currentCrib.IsKnown ? $"{selectedCribCode} · {currentCrib.DisplayLabel}" : T("PickCode");
        if (selectedCribPos >= 0) pickerLabel += $" → #{selectedCribPos + 1}";
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
        if (Widgets.ButtonText(new Rect(inner.x, y, inner.width, 28f), pickerLabel))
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
                    SoundDefOf.Click.PlayOneShotOnCamera();
                    tutorialSession?.OnCodebookTermPicked(localCode);
                }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
        y += 36f;

        // Derived key box + Apply button
        bool ready = currentCrib.IsKnown && selectedCribPos >= 0 && selectedCribPos < msg.CipherGroups.Count;
        string derived = ready ? InterceptMessage.DeriveKeyFromCrib(msg.CipherGroups[selectedCribPos], selectedCribCode) : "----";
        Rect derivedRect = new Rect(inner.x, y, inner.width, 32f);
        Widgets.DrawBoxSolidWithOutline(derivedRect, PanelBgColor, SubBorderColor);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(derivedRect.x + 8f, derivedRect.y, derivedRect.width - 180f, derivedRect.height), "LastAutumn_RebelIntercept_DerivedKeyLabel".Translate());

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(derivedRect.xMax - 168f, derivedRect.y, 76f, derivedRect.height), derived);

        Text.Font = GameFont.Small;
        GUI.color = TextSuccessColor;
        Rect applyBtnRect = new Rect(derivedRect.xMax - 86f, derivedRect.y + 3f, 82f, derivedRect.height - 6f);
        if (ready && Widgets.ButtonText(applyBtnRect, "LastAutumn_RebelIntercept_ApplyKeyButton".Translate()))
        {
            keyInput = derived;
            feedbackText = null;
            SoundDefOf.Tick_High.PlayOneShotOnCamera();
            tutorialSession?.OnCh02KeyChanged(keyInput);
        }
        if (ready && IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch02ApplyKey))
            RebelInterceptTutorialSession.DrawPulseHighlight(applyBtnRect, showTag: true);
        GUI.color = Color.white;
    }

    private void DrawKeySubmitPanel(Rect rect, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(8f);
        float y = inner.y;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, 20f), "LastAutumn_RebelIntercept_KeyToolTitle".Translate());
        y += 22f;

        Text.Font = GameFont.Tiny;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, 32f), "LastAutumn_RebelIntercept_KeyToolDesc".Translate());
        y += 36f;

        // 4-digit key input + submit button
        float fieldW = 108f;
        Rect fieldRect = new Rect(inner.x, y, fieldW, 34f);
        Text.Font = GameFont.Medium;
        GUI.color = TextSuccessColor;
        string raw = Widgets.TextField(fieldRect, keyInput);
        string sanitized = SanitizeDigits(raw, InterceptMessage.GroupLength);
        if (sanitized != keyInput)
        {
            keyInput = sanitized;
            tutorialSession?.OnCh02KeyChanged(keyInput);
        }

        Text.Font = GameFont.Small;
        GUI.color = TextSuccessColor;
        Rect submitRect = new Rect(fieldRect.xMax + 8f, y, inner.width - fieldW - 8f, 34f);
        if (Widgets.ButtonText(submitRect, "LastAutumn_RebelIntercept_SubmitKeyButton".Translate()))
            TrySubmitKey(msg);
        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.Ch02Submit))
            RebelInterceptTutorialSession.DrawPulseHighlight(submitRect, showTag: true);
        GUI.color = Color.white;
        y += 42f;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, y, inner.width, 32f), "LastAutumn_RebelIntercept_KeyToolTip".Translate());
    }

    private void TrySubmitKey(InterceptMessage msg)
    {
        if (keyInput.Length != 4)
        {
            feedbackIsError = true;
            feedbackText = T("Incomplete");
            return;
        }
        if (msg.MatchesKey(keyInput))
        {
            if (IsTutorialActive)
                CompleteTutorialSession(IntelTracker);
            else
                ArchiveIntercept(msg);
            return;
        }

        SoundDefOf.ClickReject.PlayOneShotOnCamera();
        feedbackIsError = true;
        feedbackText = T("RebelIntercept_WrongKeyFeedback");
    }

    private void DrawResultStage(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        if (IsTutorialActive)
        {
            DrawTutorialResultStage(rect, intel, msg);
            return;
        }

        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, TextSuccessColor, 2);
        Rect inner = rect.ContractedBy(14f);
        float y = inner.y;

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextSuccessColor;
        Widgets.Label(new Rect(inner.x, y, inner.width * 0.65f, 28f), "LastAutumn_RebelIntercept_ResultTitle".Translate());

        string badgeText = msg.channel == 0
            ? T("Ch00RewardTag")
            : "LastAutumn_RebelIntercept_ResultBadgeManual".Translate(msg.credited).ToString();
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(inner.x + inner.width * 0.65f, y, inner.width * 0.35f, 28f), badgeText);
        y += 38f;

        DrawReport(new Rect(inner.x,y,inner.width,inner.yMax-y),msg,intel);
    }

    private void DrawRightSidebar(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        const float gap = 10f;
        float leadsH = Mathf.Floor(rect.height * 0.42f);
        Rect leadsRect = new Rect(rect.x, rect.y, rect.width, leadsH);
        Rect codebookRect = new Rect(rect.x, leadsRect.yMax + gap, rect.width, rect.height - leadsH - gap);

        DrawLeadsPanel(leadsRect, intel, msg);
        DrawCodebookPanel(codebookRect, intel);
    }

    private void DrawLeadsPanel(Rect rect, LastAutumnRebelIntel intel, InterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(8f);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextRedColor;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 22f), "LastAutumn_RebelIntercept_LeadsTitle".Translate());
        Widgets.DrawBoxSolid(new Rect(inner.x, inner.y + 24f, inner.width, 1f), SubBorderColor);

        var leads = new List<(string text, Color border, Color fg)>(5);

        if (IsTutorialActive)
        {
            if (msg.channel == 2)
            {
                if (msg.Captured)
                {
                    leads.Add(("LastAutumn_Tut_Ch02_LeadReceipt".Translate(), TextWarningColor, TextWarningColor));
                    leads.Add(("LastAutumn_RouteForm".Translate(msg.SitePosition + 1).ToString(), SubBorderColor, TextNormalColor));
                }
                else
                {
                    leads.Add((T("ReceptionHelp"), SubBorderColor, TextNormalColor));
                    leads.Add(("LastAutumn_RecordedBlocks".Translate(msg.Recorded), ActiveBlueColor, ActiveBlueColor));
                }
            }
            else if (msg.channel == 5)
            {
                leads.Add(("LastAutumn_Ch05BaitClue".Translate(msg.baitPos + 1, msg.baitCode, ReadGroupInView(intel, msg.baitCode)),
                    TextWarningColor, TextWarningColor));
                leads.Add((T("Brief5"), SubBorderColor, TextMutedColor));
            }
            else if (msg.channel == 7)
            {
                leads.Add((T("Ch07ColumnGuide"), TextWarningColor, TextNormalColor));
                leads.Add((T("Brief7"), SubBorderColor, TextMutedColor));
            }
            if (msg.hintUsed) leads.Add((HintText(msg), ActiveBlueColor, TextWarningColor));
        }
        else
        {
            if (msg.BatchClueRevealed && msg.Captured && !msg.Solved)
            {
                leads.Add((
                    intel.Manifest(msg),
                    TextWarningColor,
                    TextWarningColor));
            }

            if (intel.KingdomDocsCopied)
            {
                leads.Add((
                    "LastAutumn_RebelIntercept_LeadDocsCopied".Translate(),
                    TextSuccessColor,
                    TextSuccessColor));
            }

            if (msg.Captured)
                leads.Add((msg.Name + "  " + msg.Band, SubBorderColor, TextNormalColor));
            else
            {
                leads.Add((T("ReceptionHelp"), SubBorderColor, TextNormalColor));
                leads.Add(("LastAutumn_RecordedBlocks".Translate(msg.Recorded), ActiveBlueColor, ActiveBlueColor));
            }

            if (msg.Captured && !msg.Solved)
            {
                if (msg.channel == 0)
                {
                    msg.GetCh00ShiftedRxCols(out int s1, out int s2);
                    leads.Add((
                        "LastAutumn_Ch00StructuralLead".Translate(s1 + 1, s2 + 1),
                        TelemetryCyanColor,
                        TextWarningColor));
                    leads.Add((T("Brief0"), SubBorderColor, TextMutedColor));
                }
                else if (msg.channel == 2)
                {
                    string clue = msg.routeSlip
                        ? "LastAutumn_RouteForm".Translate(msg.SitePosition + 1).ToString()
                        : "LastAutumn_DispatchForm".Translate(msg.OrderPosition + 1).ToString();
                    leads.Add((clue, SubBorderColor, TextNormalColor));
                }
                else if (msg.channel == 5)
                {
                    if (msg.isBait && msg.baitPos >= 0)
                    {
                        leads.Add((
                            "LastAutumn_Ch05BaitClue".Translate(msg.baitPos + 1, msg.baitCode, intel.ReadGroup(msg.baitCode)),
                            TextWarningColor,
                            TextWarningColor));
                    }
                    else
                    {
                        string formatClue = msg.ch05FormatClue switch
                        {
                            0 => "LastAutumn_Ch05ClueOrigin".Translate(msg.Ch05OriginPosition + 1),
                            1 => "LastAutumn_Ch05ClueSite".Translate(msg.SitePosition + 1),
                            _ => "LastAutumn_Ch05ClueOrder".Translate(msg.OrderPosition + 1)
                        };
                        leads.Add((formatClue, TextWarningColor, TextNormalColor));
                    }
                    leads.Add((T("Brief5"), SubBorderColor, TextMutedColor));
                }
                else if (msg.channel == 7)
                {
                    leads.Add((T("Ch07ColumnGuide"), TextWarningColor, TextNormalColor));
                    leads.Add((T("Brief7"), SubBorderColor, TextMutedColor));
                }
                if (msg.hintUsed) leads.Add((HintText(msg), ActiveBlueColor, TextWarningColor));
            }
            if (msg.Captured) leads.Add((T("RebelIntercept_LeadKingdomTip"), ActiveBlueColor, TextMutedColor));
        }

        Rect viewRect = new Rect(inner.x, inner.y + 30f, inner.width, Mathf.Max(40f, inner.yMax - (inner.y + 30f)));
        float contentW = viewRect.width - 16f;
        Text.Font = GameFont.Tiny;
        float totalH = 0f;
        for (int i = 0; i < leads.Count; i++)
            totalH += Mathf.Max(34f, Text.CalcHeight(leads[i].text, contentW - 12f) + 12f) + 6f;

        Rect contentRect = new Rect(0f, 0f, contentW, Mathf.Max(viewRect.height, totalH));
        Widgets.BeginScrollView(viewRect, ref leadsScroll, contentRect);
        float y = 0f;
        Text.Anchor = TextAnchor.UpperLeft;
        for (int i = 0; i < leads.Count; i++)
        {
            var lead = leads[i];
            float h = Mathf.Max(34f, Text.CalcHeight(lead.text, contentW - 12f) + 12f);
            Rect box = new Rect(0f, y, contentW, h);
            Widgets.DrawBoxSolidWithOutline(box, DeepBoxBgColor, lead.border);
            GUI.color = lead.fg;
            Widgets.Label(box.ContractedBy(6f, 5f), lead.text);
            y += h + 6f;
        }
        Widgets.EndScrollView();

        if (IsTutorialActive && tutorialSession.ShouldHighlight(TutorialHighlightTarget.LeadsPanel))
            RebelInterceptTutorialSession.DrawPulseHighlight(rect);

        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private void DrawCodebookPanel(Rect rect, LastAutumnRebelIntel intel)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(8f);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width * 0.65f, 22f), "LastAutumn_RebelIntercept_CodebookTitle".Translate());

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TextMutedColor;
        Widgets.Label(
            new Rect(inner.x + inner.width * 0.65f, inner.y, inner.width * 0.35f, 22f),
            "LastAutumn_RebelIntercept_CodebookProgress".Translate(KnownCodeCountInView(intel)));
        Widgets.DrawBoxSolid(new Rect(inner.x, inner.y + 24f, inner.width, 1f), SubBorderColor);

        bool canPick = selected != null && stage == InterceptStage.Decrypt;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = TextMutedColor;
        string descText = selected == null
            ? T("BookHelp")
            : canPick && selected.channel == 0
                ? T("CodebookDesc0")
                : canPick && selected.channel == 7
                    ? T("CodebookDesc7")
                    : canPick
                        ? T("RebelIntercept_CodebookDesc")
                        : T("SourceHelp");
        Widgets.Label(new Rect(inner.x, inner.y + 27f, inner.width, 26f), descText);

        // Category Filter Chips (6 groups: 1 row on wide overview, 2 rows of 3 in sidebar)
        float filterY = inner.y + 54f;
        const int filterCount = 6;
        bool singleRow = inner.width >= 480f;
        int chipsPerRow = singleRow ? filterCount : 3;
        int filterRows = singleRow ? 1 : 2;
        const float chipGap = 3f;
        float chipH = 20f;
        float chipW = (inner.width - chipGap * (chipsPerRow - 1)) / chipsPerRow;

        Text.Font = GameFont.Tiny;
        for (int f = 0; f < filterCount; f++)
        {
            int fr = f / chipsPerRow;
            int fc = f % chipsPerRow;
            Rect chipRect = new Rect(inner.x + fc * (chipW + chipGap), filterY + fr * (chipH + 2f), chipW, chipH);
            bool activeFilter = codebookFilter == f;
            GUI.color = activeFilter ? ActiveBlueColor : Color.white;
            if (Widgets.ButtonText(chipRect, T("CodeFilter" + f)))
            {
                codebookFilter = f;
                codebookScroll = Vector2.zero;
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
            }
            if (activeFilter)
            {
                GUI.color = ActiveBlueColor;
                Widgets.DrawBox(chipRect, 1);
            }
            if (IsTutorialActive && tutorialSession.RecommendedCodebookFilter == f && codebookFilter != f)
                RebelInterceptTutorialSession.DrawPulseHighlight(chipRect);
        }
        GUI.color = Color.white;

        float listTop = filterY + filterRows * (chipH + 2f) + 4f;
        Rect viewRect = new Rect(inner.x, listTop, inner.width, Mathf.Max(60f, inner.yMax - listTop));
        const int cols = 2;
        const float cellGap = 5f;
        const float cellH = 26f;
        float contentW = viewRect.width - 16f;
        float cellW = (contentW - cellGap) / cols;

        var filteredEntries = new List<KingdomCodebookEntry>(LastAutumnRebelIntel.AllCodebookEntries.Length);
        for (int i = 0; i < LastAutumnRebelIntel.AllCodebookEntries.Length; i++)
        {
            var entry = LastAutumnRebelIntel.AllCodebookEntries[i];
            if (IsCodeKnownInView(intel, entry.Code) && LastAutumnRebelIntel.MatchesCodebookFilter(entry, codebookFilter))
                filteredEntries.Add(entry);
        }

        int rows = Mathf.CeilToInt(filteredEntries.Count / (float)cols);
        float totalH = rows * (cellH + cellGap);

        Rect contentRect = new Rect(0f, 0f, contentW, Mathf.Max(viewRect.height, totalH));
        Widgets.BeginScrollView(viewRect, ref codebookScroll, contentRect);

        string activeTwinCode = canPick && selected.channel == 7
            ? selected.DecryptTwinSlot(selected.activeRow, selected.activeCol)
            : null;

        for (int idx = 0; idx < filteredEntries.Count; idx++)
        {
            var entry = filteredEntries[idx];
            int row = idx / cols, col = idx % cols;
            Rect cell = new Rect(col * (cellW + cellGap), row * (cellH + cellGap), cellW, cellH);
            bool highlighted = canPick && (selected.channel == 7
                ? activeTwinCode == entry.Code
                : selectedCribCode == entry.Code);
            Widgets.DrawBoxSolidWithOutline(cell, DeepBoxBgColor, highlighted ? ActiveBlueColor : SubBorderColor);
            Text.Font = GameFont.Tiny;
            Line(new Rect(cell.x + 5, cell.y, 38, cell.height), entry.Code, TextWarningColor);
            string label = entry.Label;
            if (selected == null) label += " · " + intel.Provenance(entry.Code);
            Line(new Rect(cell.x + 43, cell.y, cell.width - 48, cell.height), label.Truncate(cell.width - 48),
                TextNormalColor, TextAnchor.MiddleRight);
            TooltipHandler.TipRegion(cell, $"{entry.Code} {entry.Label} ({entry.Category})\n{intel.Provenance(entry.Code)}");
            if (!canPick) continue;
            if (IsTutorialActive && tutorialSession.TargetCodebookCode == entry.Code)
                RebelInterceptTutorialSession.DrawPulseHighlight(cell, showTag: true);
            Widgets.DrawHighlightIfMouseover(cell);
            if (Widgets.ButtonInvisible(cell))
            {
                feedbackText = null;
                if (selected.channel == 0)
                {
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                    continue;
                }
                if (selected.channel == 7)
                {
                    selected.ApplyTwinTrialCode(selected.activeRow, selected.activeCol, entry.Code);
                }
                else if (selected.channel == 5)
                {
                    selectedCribCode = entry.Code;
                    SyncCh05DerivedKey(selected, intel);
                }
                else
                {
                    selectedCribCode = entry.Code;
                }
                SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                tutorialSession?.OnCodebookTermPicked(entry.Code);
            }
        }

        Widgets.EndScrollView();
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawFooter(Rect rect)
    {
        Text.Font = GameFont.Small;
        GUI.color = Color.white;

        if (IsTutorialActive)
        {
            string backBtn = pausedRealMessage != null
                ? "LastAutumn_Tut_BackToRealDispatch".Translate()
                : T("Overview");
            if (Widgets.ButtonText(new Rect(rect.x + 190f, rect.y, 184f, rect.height), backBtn))
                ExitTutorial(resumePausedReal: pausedRealMessage != null);
        }
        else if (selected != null && Widgets.ButtonText(new Rect(rect.x+190f,rect.y,152f,rect.height),T("Overview")))
            ReturnToList();
        if (onBackToComms != null)
        {
            if (Widgets.ButtonText(new Rect(rect.x, rect.y, 180f, rect.height), "LastAutumn_RebelIntercept_BackToRebelRadio".Translate()))
            {
                SoundDefOf.Click.PlayOneShotOnCamera();
                Action back = onBackToComms;
                Close(doCloseSound: false);
                back();
                return;
            }
        }

        if (Widgets.ButtonText(new Rect(rect.xMax - 120f, rect.y, 120f, rect.height), "LastAutumn_KingdomRadioEnd".Translate()))
        {
            SoundDefOf.Click.PlayOneShotOnCamera();
            Close();
        }
    }

    private static string SanitizeDigits(string input, int maxLen)
    {
        if (input.NullOrEmpty())
            return string.Empty;

        var sb = new StringBuilder(maxLen);
        for (int i = 0; i < input.Length && sb.Length < maxLen; i++)
        {
            char c = input[i];
            if (c >= '0' && c <= '9')
                sb.Append(c);
        }
        return sb.ToString();
    }
}
