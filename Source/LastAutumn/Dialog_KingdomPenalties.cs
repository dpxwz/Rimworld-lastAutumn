using UnityEngine;
using Verse;
using static LastAutumn.KingdomGoodwillPenalties;

namespace LastAutumn;

internal sealed class Dialog_KingdomPenalties : Window
{
    private const int Minimum = -100;
    private const int Maximum = 100;
    private const float RangeWidth = 126f;
    private static readonly Color Marker = new Color(0.55f, 0.86f, 1f);

    // The window pauses the game. Resolve the descriptions once, independently of the live effects.
    private readonly int? goodwill = LastAutumnCampaign.FindKingdom()?.PlayerGoodwill;
    private readonly (int upper, Color color, string description)[] bands =
    {
        (HostileGoodwillThreshold, new Color(0.97f, 0.37f, 0.37f), GetTierPreview(KingdomGoodwillPenaltyTier.Hostile)),
        (Tier2GoodwillThreshold, new Color(1f, 0.58f, 0.32f), GetTierPreview(KingdomGoodwillPenaltyTier.Tier2)),
        (Tier1GoodwillThreshold, new Color(0.98f, 0.80f, 0.39f), GetTierPreview(KingdomGoodwillPenaltyTier.Tier1)),
        (Maximum, new Color(0.60f, 0.72f, 0.76f), GetTierPreview(KingdomGoodwillPenaltyTier.None))
    };
    private readonly string status;
    private readonly string note = "LastAutumn_KingdomPenaltyCommissarsNote".Translate();
    private Vector2 scroll;

    public Dialog_KingdomPenalties()
    {
        forcePause = true;
        absorbInputAroundWindow = true;
        doCloseX = true;
        closeOnCancel = true;
        closeOnClickedOutside = true;

        // Without a goodwill tier, only ongoing inspections and countdowns remain.
        var ongoing = GetActivePenaltyLines(KingdomGoodwillPenaltyTier.None);
        if (Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.IsRemoteLockoutDisabled == true)
            ongoing.Add("LastAutumn_KingdomPenaltyLockoutDisabled".Translate());
        status = string.Join("\n", ongoing);
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f), Mathf.Min(640f, UI.screenHeight - 40f));

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 32f, 34f),
            "LastAutumn_KingdomPenaltyOverview".Translate());
        Text.Font = GameFont.Small;
        DrawAxis(new Rect(inRect.x, inRect.y + 40f, inRect.width, 82f));
        DrawLegend(new Rect(inRect.x, inRect.y + 132f, inRect.width, inRect.height - 132f));
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
    }

    private static string Signed(int value) => value > 0 ? "+" + value : value.ToString();

    private void DrawAxis(Rect rect)
    {
        Widgets.DrawBoxSolid(rect, RadioTerminalHelper.TelemetryBgColor);
        Rect bar = new Rect(rect.x + 34f, rect.y + 35f, rect.width - 68f, 10f);
        float Position(int value) => bar.x + bar.width * Mathf.InverseLerp(Minimum, Maximum, value);

        float start = bar.x;
        foreach (var band in bands)
        {
            float end = Position(band.upper);
            Widgets.DrawBoxSolid(new Rect(start, bar.y, end - start, bar.height), band.color);
            start = end;
        }

        Text.Anchor = TextAnchor.MiddleCenter;
        for (int value = Minimum; value <= Maximum; value += 25)
        {
            float x = Position(value);
            Widgets.DrawBoxSolid(new Rect(x - 1f, bar.yMax, 2f, 6f), Color.white);
            Widgets.Label(new Rect(x - 30f, bar.yMax + 6f, 60f, 26f), Signed(value));
        }

        if (goodwill.HasValue)
        {
            float x = Position(goodwill.Value);
            Widgets.DrawBoxSolid(new Rect(x - 2f, bar.y - 8f, 4f, bar.height + 8f), Marker);
            string label = "LastAutumn_KingdomPenaltyCurrentGoodwill".Translate(Signed(goodwill.Value));
            float width = Text.CalcSize(label).x + 16f;
            float left = Mathf.Clamp(x - width / 2f, rect.x + 4f, rect.xMax - width - 4f);
            Rect tag = new Rect(left, rect.y + 3f, width, 24f);
            Widgets.DrawBoxSolid(tag, Marker);
            GUI.color = RadioTerminalHelper.InvertedOptionTextColor;
            Widgets.Label(tag, label);
            GUI.color = Color.white;
        }
        else
        {
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 30f), "LastAutumn_KingdomRadioGoodwillUnavailable".Translate());
        }
    }

    private void DrawLegend(Rect rect)
    {
        float width = rect.width - 18f;
        float textWidth = width - RangeWidth - 12f;
        float statusHeight = status.NullOrEmpty() ? 0f : Text.CalcHeight(status, width) + 8f;
        float height = statusHeight + Text.CalcHeight(note, width);
        foreach (var band in bands)
            height += Text.CalcHeight(band.description, textWidth) + 22f;

        Widgets.BeginScrollView(rect, ref scroll, new Rect(0f, 0f, width, height));
        Text.Anchor = TextAnchor.UpperLeft;
        if (statusHeight > 0f)
        {
            GUI.color = Marker;
            Widgets.Label(new Rect(0f, 0f, width, statusHeight), status);
            GUI.color = Color.white;
        }

        float y = statusHeight;
        int lower = Minimum;
        foreach (var band in bands)
        {
            float rowHeight = Text.CalcHeight(band.description, textWidth) + 16f;
            Rect row = new Rect(0f, y, width, rowHeight);
            if (goodwill >= lower && goodwill <= band.upper)
                Widgets.DrawBoxSolidWithOutline(row, new Color(0.13f, 0.22f, 0.27f), Marker);
            else
                Widgets.DrawBoxSolid(row, RadioTerminalHelper.TelemetryBgColor);
            Widgets.DrawBoxSolid(new Rect(0f, y, 5f, rowHeight), band.color);
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = band.color;
            Widgets.Label(new Rect(5f, y, RangeWidth - 10f, rowHeight), $"{Signed(lower)} … {Signed(band.upper)}");
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Widgets.Label(new Rect(RangeWidth, y + 8f, textWidth, rowHeight - 16f), band.description);
            lower = band.upper + 1;
            y += rowHeight + 6f;
        }

        GUI.color = RadioTerminalHelper.IdlePromptTextColor;
        Widgets.Label(new Rect(0f, y, width, height - y), note);
        GUI.color = Color.white;
        Widgets.EndScrollView();
    }
}
