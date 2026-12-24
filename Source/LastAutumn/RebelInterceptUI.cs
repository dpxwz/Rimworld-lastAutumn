using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

[StaticConstructorOnStartup]
public sealed partial class Dialog_RebelIntercept : Window
{
    private enum Page { Live, Queue, History, Book }
    private Page page;
    private RebelInterceptMessage selected;
    private Vector2 bodyScroll, pageScroll, codebookScroll;
    private string feedback;

    private const float HeaderHeight = 32f;
    private const float FooterHeight = 34f;
    private const float MinFreqMHz = 3.00f;
    private const float MaxFreqMHz = 20.00f;
    private const float DecoyWeatherFreq = 5.40f;
    private const float DecoyJammerFreq = 11.20f;
    private const float HighGainConcealmentDrainPerSec = 0.0025f;

    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.97f);
    private static readonly Color PanelBgColor = new Color(0.039f, 0.058f, 0.070f, 0.96f);
    private static readonly Color DeepBoxBgColor = new Color(0.024f, 0.035f, 0.043f, 0.98f);
    private static readonly Color TerminalBorderColor = new Color(0.30f, 0.39f, 0.44f, 0.92f);
    private static readonly Color SubBorderColor = new Color(0.25f, 0.34f, 0.40f, 0.90f);

    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextPromptColor = new Color(0.95f, 0.98f, 1.00f);
    private static readonly Color TextMutedColor = new Color(0.71f, 0.78f, 0.81f);
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextRedColor = new Color(0.94f, 0.46f, 0.40f);
    private static readonly Color ActiveBlueColor = new Color(0.36f, 0.72f, 1.00f);

    private static readonly Color SuccessBgTint = new Color(0.07f, 0.16f, 0.10f, 0.95f);
    private static readonly Color BlueBgTint = new Color(0.07f, 0.14f, 0.20f, 0.95f);
    private static readonly Color SpectrumHintBandColor = new Color(0.98f, 0.78f, 0.36f, 0.10f);

    private readonly Map map;
    private readonly Action onBackToComms;
    private readonly List<RadioTelemetryItem> telemetryScratch = new List<RadioTelemetryItem>(5);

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
    private float highGainDrainAccum;

    public Dialog_RebelIntercept(Map map, Action onBackToComms = null)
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
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(1240f, UI.screenWidth - 20f),
        Mathf.Min(830f, UI.screenHeight - 20f));

    private LastAutumnRebelIntel IntelTracker => Current.Game?.GetComponent<LastAutumnRebelIntel>();

    private static string T(string key) => ("LastAutumn_RX_" + key).Translate();

    private void Open(RebelInterceptMessage msg)
    {
        selected = msg;
        bodyScroll = codebookScroll = Vector2.zero;
        feedback = null;
        currentFreqMHz = msg.Tuned;
        selectedMode = msg.SelectedMode;
        captureProgress = msg.Progress;
        currentStationStatus = currentStreamLine = "";
        highGainEnabled = currentCarrierLocked = false;
        lastRealtime = Time.realtimeSinceStartup;
    }

    private void ShowOverview()
    {
        if (selected != null)
            page = selected.Solved ? Page.History : selected.Status == InterceptStatus.Captured ? Page.Queue : Page.Live;
        selected = null;
        highGainEnabled = false;
        bodyScroll = pageScroll = codebookScroll = Vector2.zero;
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

        if (selected?.Status == InterceptStatus.Broadcasting && Event.current.type == EventType.Layout)
            UpdateRealtimeSimulation(selected);

        Rect headerRect = new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight);
        if (selected == null) DrawHeader(headerRect, intel);
        else DrawStages(headerRect, selected);

        Rect footerRect = new Rect(inRect.x, inRect.yMax - FooterHeight, inRect.width, FooterHeight);
        if (selected == null) DrawFooter(footerRect);
        else DrawActions(footerRect, intel, selected);

        float shellTop = headerRect.yMax + 8f;
        float shellHeight = footerRect.y - shellTop - 10f;
        Rect shellRect = new Rect(inRect.x, shellTop, inRect.width, Mathf.Max(200f, shellHeight));
        Widgets.DrawBoxSolidWithOutline(shellRect, TerminalBgColor, TerminalBorderColor, 2);

        Rect inner = shellRect.ContractedBy(2f);
        Rect telemetryRect = new Rect(inner.x, inner.y, inner.width, RadioTerminalHelper.TelemetryStripHeight);
        DrawTelemetryStrip(telemetryRect, intel);

        float bodyTop = telemetryRect.yMax + 10f;
        Rect bodyRect = new Rect(
            inner.x + 12f,
            bodyTop,
            inner.width - 24f,
            Mathf.Max(120f, inner.yMax - bodyTop - 12f));

        // Keep the controls usable at high UI scale, including on the two-row board.
        const float minWidth = 900, minHeight = 456;
        bool vertical = bodyRect.height < minHeight || (bodyRect.width < minWidth && bodyRect.height < minHeight + 18);
        float width = Mathf.Max(minWidth, bodyRect.width - (vertical ? 18 : 0));
        Rect content = new Rect(0, 0, width, Mathf.Max(minHeight, bodyRect.height - (width > bodyRect.width ? 18 : 0)));
        Widgets.BeginScrollView(bodyRect, ref bodyScroll, content);
        if (selected == null) DrawOverview(content, intel);
        else DrawWorkstation(content, intel, selected);
        Widgets.EndScrollView();
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
        GUI.color = Color.white;
    }

    private static Rect Row(Rect rect, float y, float height = 24f) =>
        new Rect(rect.x, rect.y + y, rect.width, height);

    private static void Label(Rect rect, string value, Color color, bool center = false)
    {
        Text.Font = GameFont.Small;
        Text.Anchor = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        GUI.color = color;
        Widgets.Label(rect, value);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    private static bool Button(Rect rect, string label, Color color)
    {
        GUI.color = color;
        bool hit = Widgets.ButtonText(rect, label);
        GUI.color = Color.white;
        return hit;
    }

    private static void Headline(Rect rect, string value, Color color, bool center = false)
    {
        Text.Font = GameFont.Medium;
        if (Text.CalcSize(value).x > rect.width - 2) Text.Font = GameFont.Small;
        Text.Anchor = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        GUI.color = color;
        Widgets.Label(rect, value);
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        Text.Font = GameFont.Small;
    }

    private static void DrawStages(Rect rect, RebelInterceptMessage m)
    {
        float w = Mathf.Clamp(rect.width * 0.135f, 106, 158);
        Headline(new Rect(rect.x, rect.y, rect.width - 3 * w - 12, rect.height),
            $"#{m.Id:000}   {m.Subject}", TextPromptColor);
        for (int i = 0; i < 3; i++)
        {
            Rect box = new Rect(rect.xMax - (3 - i) * w, rect.y, w - 5, rect.height);
            bool active = (int)m.Status == i, done = (int)m.Status > i;
            Color ink = done ? TextSuccessColor : active ? ActiveBlueColor : TextMutedColor;
            Widgets.DrawBoxSolidWithOutline(box, active ? BlueBgTint : DeepBoxBgColor, active ? ink : SubBorderColor);
            Label(box, $"{i + 1}   " + T("Stage" + i), ink, true);
        }
    }

    private void DrawWorkstation(Rect rect, LastAutumnRebelIntel intel, RebelInterceptMessage m)
    {
        float sideWidth = Mathf.Clamp(rect.width * 0.29f, 266, 340);
        Rect left = new Rect(rect.x, rect.y, rect.width - sideWidth - 12, rect.height);
        Rect right = new Rect(rect.xMax - sideWidth, rect.y, sideWidth, rect.height);
        if (m.Solved) DrawBook(right, intel, m);
        else DrawLeads(right, intel, m);
        if (m.Status == InterceptStatus.Broadcasting)
        {
            DrawSpectrumStage(left, m);
            m.Tuned = currentFreqMHz;
            m.SelectedMode = selectedMode;
            m.Progress = captureProgress;
        }
        else if (m.Solved) DrawResult(left, m);
        else DrawPuzzle(left, m);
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

        Text.Font = rect.width < 870 ? GameFont.Small : GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(
            new Rect(rect.x, rect.y, Mathf.Max(120f, badgeRect.x - rect.x - 10f), rect.height),
            "LastAutumn_RebelIntercept_WindowTitle".Translate());

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawTelemetryStrip(Rect stripRect, LastAutumnRebelIntel intel)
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

        telemetryScratch.Add(new RadioTelemetryItem(
            "LastAutumn_RebelIntercept_DecryptedCount".Translate(intel.TotalDecryptedCount),
            TextNormalColor));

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

    private void DrawFooter(Rect rect)
    {
        Text.Font = GameFont.Small;
        GUI.color = Color.white;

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

}
