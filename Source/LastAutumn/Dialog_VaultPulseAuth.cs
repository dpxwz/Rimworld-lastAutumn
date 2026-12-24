using System;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace LastAutumn;

public sealed class Dialog_VaultPulseAuth : Window
{
    private static readonly Color TerminalBgColor = new Color(0.055f, 0.072f, 0.082f, 0.98f);
    private static readonly Color PanelBgColor = new Color(0.039f, 0.058f, 0.070f, 0.96f);
    private static readonly Color DeepBoxBgColor = new Color(0.020f, 0.032f, 0.040f, 0.98f);
    private static readonly Color TerminalBorderColor = new Color(0.30f, 0.39f, 0.44f, 0.92f);
    private static readonly Color SubBorderColor = new Color(0.18f, 0.25f, 0.29f, 0.90f);

    private static readonly Color TextNormalColor = new Color(0.86f, 0.91f, 0.90f);
    private static readonly Color TextMutedColor = new Color(0.56f, 0.64f, 0.68f);
    private static readonly Color TextWarningColor = new Color(0.98f, 0.78f, 0.36f);
    private static readonly Color TextSuccessColor = new Color(0.45f, 0.90f, 0.56f);
    private static readonly Color TextRedColor = new Color(0.95f, 0.38f, 0.34f);
    private static readonly Color ActiveBlueColor = new Color(0.36f, 0.72f, 1.00f);
    private static readonly Color TargetWaveColor = new Color(0.30f, 0.92f, 0.52f, 0.85f);
    private static readonly Color CurrentWaveColor = new Color(0.30f, 0.88f, 1.00f, 0.98f);
    private static readonly Color GridLineColor = new Color(0.12f, 0.20f, 0.23f, 0.75f);
    private static readonly Color ZeroLineColor = new Color(0.24f, 0.35f, 0.39f, 0.85f);

    private static readonly Color SuccessBgTint = new Color(0.07f, 0.16f, 0.10f, 0.95f);
    private static readonly Color WarningBgTint = new Color(0.19f, 0.14f, 0.05f, 0.95f);
    private static readonly Color ErrorBgTint = new Color(0.22f, 0.08f, 0.08f, 0.95f);
    private static readonly Color BlueBgTint = new Color(0.07f, 0.14f, 0.20f, 0.95f);

    private static readonly string[] ChannelCodes = { "CH-A", "CH-B", "CH-C", "CH-D", "CH-E", "CH-F" };
    private static readonly string[] ChannelNameKeys =
    {
        "LastAutumn_PulseCh0",
        "LastAutumn_PulseCh1",
        "LastAutumn_PulseCh2",
        "LastAutumn_PulseCh3",
        "LastAutumn_PulseCh4",
        "LastAutumn_PulseCh5"
    };

    private const float WaveAmplitudeLimit = 3.2f;
    private const float ApproachingRmsThreshold = 0.45f;

    private readonly Building_VaultAuthTerminal terminal;
    private readonly Pawn operatorPawn;
    private readonly float[] targetWave = new float[Building_VaultAuthTerminal.SampleCount];
    private readonly float[] currentWave = new float[Building_VaultAuthTerminal.SampleCount];

    private string feedbackText;
    private bool feedbackIsError;
    private float errorFlashUntilRealtime;

    public Dialog_VaultPulseAuth(Building_VaultAuthTerminal terminal, Pawn operatorPawn)
    {
        this.terminal = terminal;
        this.operatorPawn = operatorPawn;

        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnAccept = false;
        soundAppear = SoundDefOf.CommsWindow_Open;
        soundClose = SoundDefOf.CommsWindow_Close;

        terminal?.EnsureStateLists();
        RefreshWaves();
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(760f, UI.screenWidth - 40f),
        Mathf.Min(560f, UI.screenHeight - 40f));

    private void RefreshWaves()
    {
        if (terminal == null)
            return;
        Building_VaultAuthTerminal.ComputeWave(terminal.TargetStates, targetWave);
        Building_VaultAuthTerminal.ComputeWave(terminal.TrialStates, currentWave);
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (terminal == null || terminal.Destroyed || terminal.Authenticated || terminal.LockedOut)
        {
            Close();
            return;
        }

        Widgets.DrawBoxSolidWithOutline(inRect, TerminalBgColor, TerminalBorderColor, 2);
        Rect r = inRect.ContractedBy(12f);
        float curY = r.y;

        RefreshWaves();
        bool exactMatch = terminal.IsExactMatch();
        float rmsError = Building_VaultAuthTerminal.ComputeRmsError(terminal.TrialStates, terminal.TargetStates);

        // 1. Header Row 1: Title + Operator info
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextNormalColor;
        Widgets.Label(new Rect(r.x, curY, r.width * 0.66f, 28f), "LastAutumn_PulseAuthTitle".Translate());

        int intelLevel = operatorPawn?.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
        string opName = operatorPawn?.LabelShortCap ?? "—";
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = ActiveBlueColor;
        Widgets.Label(
            new Rect(r.x + r.width * 0.66f, curY, r.width * 0.34f, 28f),
            "LastAutumn_PulseAuthOperator".Translate(opName, intelLevel));
        curY += 30f;

        // 2. Header Row 2: Security attempt slots + Tri-state status lamp
        Rect statusRow = new Rect(r.x, curY, r.width, 26f);
        DrawSecuritySlots(new Rect(statusRow.x, statusRow.y, statusRow.width * 0.62f, statusRow.height));
        DrawStatusLamp(new Rect(statusRow.x + statusRow.width * 0.62f, statusRow.y, statusRow.width * 0.38f, statusRow.height), exactMatch, rmsError);
        curY += 32f;

        // 3. Oscilloscope Plot + Residual Bar
        float scopeH = 204f;
        Rect scopeRect = new Rect(r.x, curY, r.width, scopeH);
        DrawOscilloscope(scopeRect);
        curY += scopeH + 10f;

        // 4. 6 Channel Cards (2 rows x 3 cols)
        const float colGap = 10f;
        const float rowGap = 8f;
        float cardW = (r.width - colGap * 2f) / 3f;
        float cardH = 88f;

        for (int k = 0; k < Building_VaultAuthTerminal.ChannelCount; k++)
        {
            int row = k / 3;
            int col = k % 3;
            Rect cardRect = new Rect(r.x + col * (cardW + colGap), curY + row * (cardH + rowGap), cardW, cardH);
            DrawChannelCard(cardRect, k);
        }
        curY += cardH * 2f + rowGap + 10f;

        // 5. Bottom Toolbar: Diagnosis | Reset | Inject Pulse
        float toolbarH = 34f;
        int remDiag = terminal.RemainingDiagnosesFor(operatorPawn);
        int maxDiag = Building_VaultAuthTerminal.MaxDiagnosesFor(operatorPawn);

        Rect diagRect = new Rect(r.x, curY, 210f, toolbarH);
        string diagLabel = remDiag > 0
            ? "LastAutumn_PulseAuthDiagBtn".Translate(remDiag)
            : "LastAutumn_PulseAuthDiagNone".Translate(maxDiag);
        GUI.color = remDiag > 0 ? ActiveBlueColor : TextMutedColor;
        if (Widgets.ButtonText(diagRect, diagLabel) && remDiag > 0)
        {
            if (terminal.TryRunDiagnosis(operatorPawn, out int ch))
            {
                feedbackIsError = false;
                feedbackText = "LastAutumn_PulseAuthDiagDone".Translate(ChannelCodes[ch], ChannelNameKeys[ch].Translate());
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
            }
        }
        TooltipHandler.TipRegion(diagRect, "LastAutumn_PulseAuthDiagTip".Translate());
        GUI.color = Color.white;

        Rect resetRect = new Rect(diagRect.xMax + 10f, curY, 118f, toolbarH);
        if (Widgets.ButtonText(resetRect, "LastAutumn_PulseAuthResetBtn".Translate()))
        {
            terminal.ResetUnlockedTrials();
            feedbackText = null;
            SoundDefOf.Tick_Low.PlayOneShotOnCamera();
        }

        Rect injectRect = new Rect(r.xMax - 250f, curY, 250f, toolbarH);
        GUI.color = exactMatch ? TextSuccessColor : TextWarningColor;
        if (Widgets.ButtonText(injectRect, "LastAutumn_PulseAuthInjectBtn".Translate()))
        {
            if (terminal.TryInjectPulse(out string bandKey))
            {
                SoundDefOf.Tick_High.PlayOneShotOnCamera();
                Close();
                return;
            }

            SoundDefOf.ClickReject.PlayOneShotOnCamera();
            errorFlashUntilRealtime = Time.realtimeSinceStartup + 0.55f;
            if (terminal.LockedOut)
            {
                Close();
                return;
            }

            feedbackIsError = true;
            feedbackText = "LastAutumn_PulseAuthMismatchFeedback".Translate(
                bandKey.Translate(),
                terminal.RemainingAttempts,
                Building_VaultAuthTerminal.MaxAuthAttempts);
        }
        GUI.color = Color.white;
        curY += toolbarH + 6f;

        // 6. Feedback line
        if (!feedbackText.NullOrEmpty() && curY + 18f <= r.yMax)
        {
            Rect fbRect = new Rect(r.x, curY, r.width, r.yMax - curY);
            Widgets.DrawBoxSolidWithOutline(
                fbRect,
                feedbackIsError ? ErrorBgTint : BlueBgTint,
                feedbackIsError ? TextRedColor : ActiveBlueColor);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = feedbackIsError ? TextRedColor : ActiveBlueColor;
            Widgets.Label(fbRect.ContractedBy(6f, 1f), feedbackText);
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private void DrawSecuritySlots(Rect rect)
    {
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TextMutedColor;
        string prefix = "LastAutumn_PulseAuthSlotsLabel".Translate();
        float prefixW = Text.CalcSize(prefix).x + 8f;
        Widgets.Label(new Rect(rect.x, rect.y, prefixW, rect.height), prefix);

        float x = rect.x + prefixW;
        int rem = terminal.RemainingAttempts;
        for (int i = 0; i < Building_VaultAuthTerminal.MaxAuthAttempts; i++)
        {
            Rect slot = new Rect(x + i * 24f, rect.y + 5f, 18f, 16f);
            bool alive = i < rem;
            Widgets.DrawBoxSolidWithOutline(
                slot,
                alive ? (rem == 1 ? TextRedColor : TextSuccessColor) : DeepBoxBgColor,
                alive ? TextNormalColor : SubBorderColor);
        }

        float countX = x + Building_VaultAuthTerminal.MaxAuthAttempts * 24f + 8f;
        GUI.color = rem == 1 ? TextRedColor : TextNormalColor;
        Widgets.Label(
            new Rect(countX, rect.y, rect.xMax - countX, rect.height),
            "LastAutumn_PulseAuthSlotsRemaining".Translate(rem, Building_VaultAuthTerminal.MaxAuthAttempts));
    }

    private void DrawStatusLamp(Rect rect, bool exactMatch, float rmsError)
    {
        Color bg, border, fg;
        string text;
        if (exactMatch)
        {
            bg = SuccessBgTint;
            border = TextSuccessColor;
            fg = TextSuccessColor;
            text = "LastAutumn_PulseLampMatch".Translate();
        }
        else if (rmsError <= ApproachingRmsThreshold)
        {
            bg = WarningBgTint;
            border = TextWarningColor;
            fg = TextWarningColor;
            text = "LastAutumn_PulseLampApproaching".Translate();
        }
        else
        {
            bg = ErrorBgTint;
            border = TextRedColor;
            fg = TextRedColor;
            text = "LastAutumn_PulseLampUnlocked".Translate();
        }

        float lampW = Mathf.Min(190f, rect.width);
        Rect lampRect = new Rect(rect.xMax - lampW, rect.y + 1f, lampW, rect.height - 2f);
        Widgets.DrawBoxSolidWithOutline(lampRect, bg, border);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = fg;
        Widgets.Label(lampRect, text);
    }

    private void DrawOscilloscope(Rect rect)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect inner = rect.ContractedBy(6f);

        // Residual bar at bottom
        const float residualH = 18f;
        const float axisLabelW = 36f;
        Rect plotRect = new Rect(inner.x + axisLabelW, inner.y + 16f, inner.width - axisLabelW - 4f, inner.height - residualH - 22f);
        Rect residualRect = new Rect(plotRect.x, inner.yMax - residualH, plotRect.width, residualH);

        // Legend top bar
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = TargetWaveColor;
        Widgets.Label(new Rect(plotRect.x, inner.y, 220f, 16f), "LastAutumn_PulseLegendTarget".Translate());
        GUI.color = CurrentWaveColor;
        Widgets.Label(new Rect(plotRect.x + 224f, inner.y, 220f, 16f), "LastAutumn_PulseLegendCurrent".Translate());

        // Horizontal grid & Y axis labels (+3.0, 0.0, -3.0)
        float midY = plotRect.y + plotRect.height * 0.5f;
        float topY = plotRect.y + 6f;
        float botY = plotRect.yMax - 6f;

        Widgets.DrawBoxSolid(new Rect(plotRect.x, topY, plotRect.width, 1f), GridLineColor);
        Widgets.DrawBoxSolid(new Rect(plotRect.x, midY, plotRect.width, 1f), ZeroLineColor);
        Widgets.DrawBoxSolid(new Rect(plotRect.x, botY, plotRect.width, 1f), GridLineColor);

        for (int q = 1; q < 4; q++)
        {
            float gx = plotRect.x + plotRect.width * (q / 4f);
            Widgets.DrawBoxSolid(new Rect(gx, plotRect.y, 1f, plotRect.height), GridLineColor);
        }

        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, topY - 8f, axisLabelW - 4f, 16f), "+3.0");
        Widgets.Label(new Rect(inner.x, midY - 8f, axisLabelW - 4f, 16f), "0.0");
        Widgets.Label(new Rect(inner.x, botY - 8f, axisLabelW - 4f, 16f), "-3.0");

        // Helper mapping sample (n, val) -> screen point
        Vector2 SamplePoint(int n, float val)
        {
            float x = plotRect.x + (n / (float)(Building_VaultAuthTerminal.SampleCount - 1)) * plotRect.width;
            float norm = Mathf.Clamp(val / WaveAmplitudeLimit, -1f, 1f);
            float y = midY - norm * (plotRect.height * 0.45f);
            return new Vector2(x, y);
        }

        // Draw target wave as dashed green line (every odd segment skipped for crisp dashed look)
        for (int n = 0; n < Building_VaultAuthTerminal.SampleCount - 1; n++)
        {
            if (n % 2 == 0)
            {
                Widgets.DrawLine(
                    SamplePoint(n, targetWave[n]),
                    SamplePoint(n + 1, targetWave[n + 1]),
                    TargetWaveColor,
                    2.4f);
            }
        }

        // Draw current synthesized wave as solid bright cyan line
        for (int n = 0; n < Building_VaultAuthTerminal.SampleCount - 1; n++)
        {
            Widgets.DrawLine(
                SamplePoint(n, currentWave[n]),
                SamplePoint(n + 1, currentWave[n + 1]),
                CurrentWaveColor,
                2.0f);
        }

        // Residual bar along bottom
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = TextMutedColor;
        Widgets.Label(new Rect(inner.x, residualRect.y, axisLabelW - 4f, residualRect.height), "LastAutumn_PulseResidualLabel".Translate());

        Widgets.DrawBoxSolidWithOutline(residualRect, PanelBgColor, SubBorderColor);
        Rect resInner = residualRect.ContractedBy(2f);
        float segW = resInner.width / Building_VaultAuthTerminal.SampleCount;
        for (int n = 0; n < Building_VaultAuthTerminal.SampleCount; n++)
        {
            float err = Mathf.Abs(currentWave[n] - targetWave[n]);
            Color segColor = err < 0.04f
                ? new Color(0.16f, 0.55f, 0.28f, 0.85f)
                : err < 0.55f
                    ? new Color(0.92f, 0.72f, 0.24f, 0.90f)
                    : new Color(0.92f, 0.28f, 0.24f, 0.95f);
            Widgets.DrawBoxSolid(
                new Rect(resInner.x + n * segW, resInner.y, Mathf.Max(1f, segW - 1f), resInner.height),
                segColor);
        }

        // Error flash overlay
        float flashRem = errorFlashUntilRealtime - Time.realtimeSinceStartup;
        if (flashRem > 0f)
        {
            float alpha = Mathf.Clamp01(flashRem / 0.55f) * 0.30f;
            Widgets.DrawBoxSolid(rect, new Color(0.95f, 0.15f, 0.15f, alpha));
        }

        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
    }

    private void DrawChannelCard(Rect rect, int ch)
    {
        bool diagnosed = terminal.IsChannelDiagnosed(ch);
        int state = terminal.TrialStates[ch];

        Color cardBg = diagnosed ? BlueBgTint : PanelBgColor;
        Color cardBorder = diagnosed ? ActiveBlueColor : (state != 0 ? TextWarningColor : SubBorderColor);
        Widgets.DrawBoxSolidWithOutline(rect, cardBg, cardBorder, diagnosed ? 2 : 1);

        Rect inner = rect.ContractedBy(6f);

        // Title + LOCKED badge
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = diagnosed ? ActiveBlueColor : TextNormalColor;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width - 52f, 18f),
            $"{ChannelCodes[ch]}  {ChannelNameKeys[ch].Translate()}");

        if (diagnosed)
        {
            Text.Anchor = TextAnchor.MiddleRight;
            GUI.color = ActiveBlueColor;
            Widgets.Label(new Rect(inner.xMax - 52f, inner.y, 52f, 18f), "LOCKED");
        }

        // Three-state toggle buttons: [-1] [ 0 ] [+1]
        float btnY = inner.y + 20f;
        float btnH = 24f;
        const float gap = 4f;
        float btnW = (inner.width - gap * 2f) / 3f;
        int[] values = { -1, 0, 1 };
        string[] labels = { "-1", "0", "+1" };

        for (int i = 0; i < 3; i++)
        {
            int val = values[i];
            Rect btn = new Rect(inner.x + i * (btnW + gap), btnY, btnW, btnH);
            bool active = state == val;
            if (diagnosed)
            {
                Widgets.DrawBoxSolidWithOutline(
                    btn,
                    active ? BlueBgTint : DeepBoxBgColor,
                    active ? ActiveBlueColor : SubBorderColor);
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = active ? ActiveBlueColor : TextMutedColor;
                Widgets.Label(btn, labels[i]);
            }
            else
            {
                GUI.color = active
                    ? (val == 0 ? TextNormalColor : (val > 0 ? CurrentWaveColor : TextWarningColor))
                    : TextMutedColor;
                if (Widgets.ButtonText(btn, labels[i]))
                {
                    terminal.SetTrialState(ch, val);
                    feedbackText = null;
                    SoundDefOf.Tick_Tiny.PlayOneShotOnCamera();
                }
                if (active)
                {
                    Widgets.DrawBox(btn, 2);
                }
            }
        }
        GUI.color = Color.white;

        // Mini waveform preview thumbnail (width ~ inner.width, height 26)
        Rect previewRect = new Rect(inner.x, btnY + btnH + 5f, inner.width, inner.yMax - (btnY + btnH + 5f));
        DrawMiniWavePreview(previewRect, ch, state, diagnosed);
    }

    private static void DrawMiniWavePreview(Rect rect, int ch, int state, bool diagnosed)
    {
        Widgets.DrawBoxSolidWithOutline(rect, DeepBoxBgColor, SubBorderColor);
        Rect plot = rect.ContractedBy(3f);
        float midY = plot.y + plot.height * 0.5f;
        Widgets.DrawBoxSolid(new Rect(plot.x, midY, plot.width, 1f), GridLineColor);

        const int previewSteps = 32;
        Color waveColor = state == 0
            ? new Color(0.38f, 0.44f, 0.48f, 0.70f)
            : diagnosed
                ? ActiveBlueColor
                : state > 0
                    ? CurrentWaveColor
                    : TextWarningColor;

        float scale = state == 0 ? 0f : state;
        for (int i = 0; i < previewSteps; i++)
        {
            float t0 = i / (float)previewSteps;
            float t1 = (i + 1) / (float)previewSteps;
            float y0 = midY - scale * Building_VaultAuthTerminal.EvaluateBasis(ch, t0) * (plot.height * 0.42f);
            float y1 = midY - scale * Building_VaultAuthTerminal.EvaluateBasis(ch, t1) * (plot.height * 0.42f);
            float x0 = plot.x + t0 * plot.width;
            float x1 = plot.x + t1 * plot.width;
            Widgets.DrawLine(new Vector2(x0, y0), new Vector2(x1, y1), waveColor, state == 0 ? 1.0f : 1.7f);
        }
    }
}
