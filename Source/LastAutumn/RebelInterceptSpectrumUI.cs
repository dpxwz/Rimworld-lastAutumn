using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed partial class Dialog_RebelIntercept
{
    private void UpdateRealtimeSimulation(RebelInterceptMessage msg)
    {
        float now = Time.realtimeSinceStartup;
        float dt = Mathf.Clamp(now - lastRealtime, 0f, 0.1f);
        lastRealtime = now;

        if (msg.Status != InterceptStatus.Broadcasting)
            return;

        bool whiteout = LastAutumnRebelIntel.IsWhiteoutActiveOn(map);
        bool relay = LastAutumnRebelIntel.IsBlindSpotRelayInstalled();

        if (whiteout && !relay)
            driftOffsetMHz = Mathf.Sin(now * 0.60f) * 0.24f;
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
        float gainBoost = highGainEnabled ? 0.22f : 0f;
        float targetEnv = Mathf.Exp(-Mathf.Pow(dist / 0.16f, 2f));
        float snrNorm = Mathf.Clamp01(targetEnv * (1f - baseNoise * 0.55f) + gainBoost * targetEnv);
        currentSnrDb = -8f + snrNorm * 28f + (relay ? 4f : 0f) + (highGainEnabled ? 6f : 0f) - (whiteout ? 5f : 0f);

        if (highGainEnabled)
        {
            highGainDrainAccum += dt * HighGainConcealmentDrainPerSec;
            if (highGainDrainAccum >= 0.002f)
            {
                LastAutumnRebelIntel.DrainConcealment(highGainDrainAccum);
                highGainDrainAccum = 0f;
            }
        }

        if (dist < 0.22f)
        {
            currentStationStatus = modeMatched
                ? "LastAutumn_RebelIntercept_StationTargetAligned".Translate()
                : "LastAutumn_RebelIntercept_StationWrongMode".Translate(msg.TargetMode.ToString());
        }
        else if (Mathf.Abs(currentFreqMHz - DecoyWeatherFreq) < 0.22f)
        {
            currentStationStatus = "LastAutumn_RebelIntercept_StationWeatherDecoy".Translate();
        }
        else if (Mathf.Abs(currentFreqMHz - DecoyJammerFreq) < 0.25f)
        {
            currentStationStatus = "LastAutumn_RebelIntercept_StationJammerDecoy".Translate();
        }
        else
        {
            currentStationStatus = "LastAutumn_RebelIntercept_StationNone".Translate();
        }

        currentCarrierLocked = dist <= 0.10f && modeMatched && currentSnrDb >= 8f;
        if (currentCarrierLocked)
        {
            float rate = relay ? 0.55f : 0.40f;
            captureProgress = Mathf.Clamp01(captureProgress + dt * rate);
            if (captureProgress >= 1f)
            {
                if (!IntelTracker.TryCapture(msg)) { ShowOverview(); return; }
                highGainEnabled = false;
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                bodyScroll = Vector2.zero;
                return;
            }
        }
        else
        {
            captureProgress = Mathf.Clamp01(captureProgress - dt * 0.22f);
        }

        streamRefreshAccum += dt;
        if (streamRefreshAccum >= 0.14f)
        {
            streamRefreshAccum = 0f;
            currentStreamLine = BuildLiveDemodStream(msg, dist, modeMatched);
        }
    }

    private string BuildLiveDemodStream(RebelInterceptMessage msg, float dist, bool modeMatched)
    {
        if (currentCarrierLocked)
        {
            int start = msg.Channel == InterceptChannel.CH07 && (int)Time.realtimeSinceStartup % 2 == 1 ? 5 : 0;
            return $"[{msg.TargetMode}]  " + msg.TapeLine(start);
        }

        if (dist < 0.22f && !modeMatched)
            return ":::::.SYNC_ERR_WRONG_DEMOD.:::.///..";

        if (Mathf.Abs(currentFreqMHz - DecoyWeatherFreq) < 0.20f)
            return "METEO -46C WIND 24KT VISIBILITY LOW // RAE-WX";

        const string junk = "#?%@!~.:/\\*098";
        var sb = new StringBuilder(38);
        for (int i = 0; i < 38; i++)
            sb.Append(junk[(i * 7 + (int)(Time.realtimeSinceStartup * 10f) + i * i) % junk.Length]);
        return sb.ToString();
    }

    private void DrawSpectrumStage(Rect rect, RebelInterceptMessage msg)
    {
        Widgets.DrawBoxSolidWithOutline(rect, PanelBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(10f);
        float curY = inner.y;

        // Top hint + freq & SNR readouts
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextWarningColor;
        Widgets.Label(new Rect(inner.x, curY, inner.width * 0.52f, 22f), msg.Band);

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = currentCarrierLocked ? TextSuccessColor : TextRedColor;
        string freqText = $"{currentFreqMHz:F2} MHz";
        string snrText = $"SNR {(currentSnrDb >= 0f ? "+" : string.Empty)}{currentSnrDb:F1} dB";
        Widgets.Label(new Rect(inner.x + inner.width * 0.52f, curY, inner.width * 0.48f, 22f), $"{freqText}   |   {snrText}");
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
        float gainBtnW = inner.width * 0.46f;
        Rect gainRect = new Rect(inner.x, bottomY, gainBtnW, 28f);
        Text.Font = GameFont.Tiny;
        string gainLabel = highGainEnabled
            ? "LastAutumn_RebelIntercept_HighGainOn".Translate()
            : "LastAutumn_RebelIntercept_HighGainOff".Translate();
        GUI.color = highGainEnabled ? TextRedColor : TextNormalColor;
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

    private void DrawSpectrumGraph(Rect rect, RebelInterceptMessage msg)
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

        // Clue band highlight: current channel
        float hx1 = plot.x + ((msg.BandMin - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
        float hx2 = plot.x + ((msg.BandMax - MinFreqMHz) / (MaxFreqMHz - MinFreqMHz)) * plot.width;
        Widgets.DrawBoxSolid(new Rect(hx1, plot.y, hx2 - hx1, plotHeight), SpectrumHintBandColor);

        // Dynamic spectrum bars
        bool whiteout = LastAutumnRebelIntel.IsWhiteoutActiveOn(map);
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

            // Decoy 1: Weather telemetry (CW pulse)
            float wxPulse = 0.65f + 0.35f * Mathf.Sin(now * 9f);
            amp += 0.62f * wxPulse * Mathf.Exp(-Mathf.Pow((f - DecoyWeatherFreq) / 0.16f, 2f));

            // Decoy 2: Kingdom broadband jammer
            float jamPulse = 0.72f + 0.28f * Mathf.Sin(now * 23f + i);
            amp += 0.58f * jamPulse * Mathf.Exp(-Mathf.Pow((f - DecoyJammerFreq) / 0.34f, 2f));

            // Target carrier
            float tPulse = 0.82f + 0.18f * Mathf.Sin(now * 14f);
            amp += (0.86f + (highGainEnabled ? 0.14f : 0f)) * tPulse * Mathf.Exp(-Mathf.Pow((f - targetFreq) / 0.14f, 2f));

            float h = Mathf.Clamp(amp * (plotHeight * 0.82f), 2f, plotHeight - 4f);
            Rect barRect = new Rect(plot.x + i * barStep, plotBottom - h, barW, h);
            Widgets.DrawBoxSolid(barRect, barColor);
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
            }
            if (active)
            {
                GUI.color = TextSuccessColor;
                Widgets.DrawBox(btnRect, 2);
            }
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
        if (captureProgress > 0.001f)
            Widgets.DrawBoxSolid(new Rect(barInner.x, barInner.y, barInner.width * captureProgress, barInner.height), TextSuccessColor);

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
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 16f), "LIVE DEMOD STREAM:");

        Text.Font = GameFont.Tiny;
        GUI.color = currentCarrierLocked ? TextSuccessColor : TextMutedColor;
        Widgets.Label(new Rect(inner.x, inner.y + 18f, inner.width, 24f), currentStreamLine);

        GUI.color = Color.white;
    }

}
