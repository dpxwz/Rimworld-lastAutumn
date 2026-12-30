using System;
using System.Collections.Generic;
using System.Reflection;
using CutsceneFramework;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class Chapter1IntroCutscene
{
    internal const string DefName = "LastAutumn_Chapter1Intro";
    private const string SourceHanSansFont = ChapterTitleCardOverlay.FontDefName;

    private const float DefaultTemplateTypewriterSpeed = 32f;
    private const float WingmanStartTime = 0.2f;
    private const float WingmanFadeIn = 0.35f;
    private const float WingmanFadeOut = 0.5f;
    private const float WingmanHoldDuration = 3.5f;
    private const float MinWingmanDuration = 6.5f;
    private const float PostWingmanGap = 0.35f;
    private const float AceCombatFadeIn = 0.25f;
    private const float AceCombatFadeOut = 0.35f;

    internal static bool Play(Building_EnergyTower tower)
    {
        Map map = tower?.Map ?? Find.CurrentMap;
        if (map == null)
            return false;

        float speedMultiplier = CutsceneFrameworkMod.Settings?.typewriterSpeedMultiplier ?? 1f;
        if (!float.IsFinite(speedMultiplier) || speedMultiplier <= 0.01f)
            speedMultiplier = 1f;

        Vector2 longLat = GetLongLat(map);

        var def = new CutsceneDef
        {
            defName = DefName,
            label = "chapter 1 intro",
            playbackMode = CutscenePlaybackMode.AceCombatOverlay,
            dialogueOverlaySpeed = DialogueOverlaySpeed.KeepCurrent,
            font = SourceHanSansFont,
            aceCombatKeepSameSpeaker = true,
            allowEscSkip = true
        };

        var wingmanLines = new List<ProjectWingmanLine>
        {
            new ProjectWingmanLine(ProjectWingmanSize.Large, "LastAutumn_Ch1Intro_PW_Heading".Translate().ToString()),
            new ProjectWingmanLine(ProjectWingmanSize.Medium, "LastAutumn_Ch1Intro_PW_Project".Translate().ToString()),
            new ProjectWingmanLine(ProjectWingmanSize.Medium, "LastAutumn_Ch1Intro_PW_ContractDay".Translate().ToString()),
            new ProjectWingmanLine(
                ProjectWingmanSize.Small,
                FormatCoordinates(longLat),
                FormatWeather(map),
                FormatLocalTime(longLat)),
            new ProjectWingmanLine(ProjectWingmanSize.Small, ResolveLocationName(map))
        };

        var wingmanSubtitle = new CutsceneSubtitle
        {
            style = CutsceneSubtitleStyle.ProjectWingman,
            startTime = WingmanStartTime,
            fadeIn = WingmanFadeIn,
            fadeOut = WingmanFadeOut,
            lines = wingmanLines
        };

        int wingmanChars = CountProjectWingmanChars(wingmanLines, wingmanSubtitle.separator);
        float wingmanTypeTime = wingmanChars / (DefaultTemplateTypewriterSpeed * speedMultiplier);
        wingmanSubtitle.duration = Mathf.Max(MinWingmanDuration, wingmanTypeTime + WingmanHoldDuration + WingmanFadeOut);
        def.subtitles.Add(wingmanSubtitle);

        // Start Ace Combat radio subtitles only after the Project Wingman briefing has completely disappeared.
        float cursor = wingmanSubtitle.startTime + wingmanSubtitle.duration + PostWingmanGap;
        string speaker = "LastAutumn_Ch1Intro_AC_Speaker".Translate().ToString();
        int speakerChars = RichTextTypewriter.CountVisibleCharacters(speaker);
        string[] radioLines =
        {
            "LastAutumn_Ch1Intro_AC_Line1".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line2".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line3".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line4".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line5".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line6".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Line7".Translate().ToString()
        };

        for (int i = 0; i < radioLines.Length; i++)
        {
            int bodyChars = CountVisibleChars(radioLines[i]);
            int typedChars = (i == 0 ? speakerChars : 0) + bodyChars;
            float typeTime = typedChars / (DefaultTemplateTypewriterSpeed * speedMultiplier);
            float readHold = Mathf.Clamp(1.8f + bodyChars * 0.06f, 2.2f, 3.6f);
            float duration = typeTime + readHold + AceCombatFadeOut;

            def.subtitles.Add(CutsceneSubtitle.CreateAceCombat(
                speaker: speaker,
                text: radioLines[i],
                color: AceCombatSubtitleColor.Green,
                startTime: cursor,
                duration: duration,
                fadeIn: AceCombatFadeIn,
                fadeOut: AceCombatFadeOut));

            cursor += duration;
        }

        var context = new CutsceneContext { TargetMap = map };
        return CutsceneManager.Play(def, context);
    }

    private static Vector2 GetLongLat(Map map)
    {
        if (map != null && map.Tile.Valid && Find.WorldGrid != null)
            return Find.WorldGrid.LongLatOf(map.Tile);
        return Vector2.zero;
    }

    private static string FormatCoordinates(Vector2 longLat)
    {
        SplitDms(longLat.y, out int latDeg, out int latMin, out int latSec);
        SplitDms(longLat.x, out int lonDeg, out int lonMin, out int lonSec);
        string latDir = (longLat.y < 0f ? "LastAutumn_Ch1Intro_DirSouth" : "LastAutumn_Ch1Intro_DirNorth").Translate().ToString();
        string lonDir = (longLat.x < 0f ? "LastAutumn_Ch1Intro_DirWest" : "LastAutumn_Ch1Intro_DirEast").Translate().ToString();
        string latPart = $"{latDeg}°{latMin}′{latSec}″ {latDir}";
        string lonPart = $"{lonDeg}°{lonMin}′{lonSec}″ {lonDir}";
        return "LastAutumn_Ch1Intro_Coordinates".Translate(latPart, lonPart).ToString();
    }

    private static void SplitDms(float decimalDegrees, out int degrees, out int minutes, out int seconds)
    {
        int totalSeconds = Mathf.RoundToInt(Mathf.Abs(decimalDegrees) * 3600f);
        degrees = totalSeconds / 3600;
        minutes = (totalSeconds % 3600) / 60;
        seconds = totalSeconds % 60;
    }

    private static string FormatWeather(Map map)
    {
        string weatherLabel = map?.weatherManager?.curWeather?.LabelCap.ToString();
        if (string.IsNullOrWhiteSpace(weatherLabel))
            weatherLabel = WeatherDefOf.Clear?.LabelCap.ToString() ?? "LastAutumn_Ch1Intro_FallbackWeather".Translate().ToString();
        return "LastAutumn_Ch1Intro_Weather".Translate(weatherLabel).ToString();
    }

    private static string FormatLocalTime(Vector2 longLat)
    {
        int hour = 6;
        int minute = 0;
        if (Find.TickManager != null)
        {
            int dayTick = GenDate.DayTick(Find.TickManager.TicksAbs, longLat.x);
            int totalMinutes = Mathf.FloorToInt(dayTick / (float)GenDate.TicksPerDay * 1440f) % 1440;
            hour = totalMinutes / 60;
            minute = totalMinutes % 60;
        }
        return "LastAutumn_Ch1Intro_LocalTime".Translate($"{hour:00}{minute:00}").ToString();
    }

    private static string ResolveLocationName(Map map)
    {
        Tile tileInfo = map?.TileInfo;
        if (tileInfo != null)
        {
            string landmarkName = tileInfo.Landmark?.name;
            if (!string.IsNullOrWhiteSpace(landmarkName))
                return landmarkName;

            string featureName = tileInfo.feature?.name;
            if (!string.IsNullOrWhiteSpace(featureName))
                return featureName;
        }

        string biomeName = map?.Biome?.LabelCap.ToString();
        if (!string.IsNullOrWhiteSpace(biomeName))
            return biomeName;

        string parentName = map?.Parent?.LabelCap.ToString();
        if (!string.IsNullOrWhiteSpace(parentName))
            return parentName;

        return "LastAutumn_Ch1Intro_FallbackLocation".Translate().ToString();
    }

    private static int CountProjectWingmanChars(List<ProjectWingmanLine> lines, string separator)
    {
        int total = 0;
        foreach (ProjectWingmanLine line in lines)
        {
            if (line == null)
                continue;
            string rowText = line.parts?.Count > 0 ? string.Join(separator, line.parts) : line.text;
            if (!string.IsNullOrEmpty(rowText))
                total += RichTextTypewriter.CountVisibleCharacters(rowText);
        }
        return Mathf.Max(1, total);
    }

    private static int CountVisibleChars(string text)
    {
        return Mathf.Max(1, RichTextTypewriter.CountVisibleCharacters(text));
    }

    [DebugAction("The Last Autumn", "Play Chapter 1 intro cutscene", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static DebugActionNode DebugPlayChapter1Intro()
    {
        return new DebugActionNode
        {
            action = () =>
            {
                Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
                Play(tower);
            },
            labelGetter = () => "LastAutumn_DevPlayChapter1Intro".Translate()
        };
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(CutsceneSession), nameof(CutsceneSession.DrawOnGUI))]
internal static class ChapterTitleCardOverlay
{
    internal const string FontDefName = "CF_SourceHanSans";

    private const float HoldDuration = 2.6f;
    private const float FadeOutDuration = 0.8f;

    private sealed record TitleCardState(CutsceneDef Def, float StartTime, string Heading, string Subtitle, bool FitHeadingToScreen);

    private static readonly MethodInfo ResolveFontMethod = AccessTools.Method(
        typeof(CutsceneDef).Assembly.GetType("CutsceneFramework.CutsceneFontResolver"),
        "Resolve",
        new[] { typeof(string), typeof(string) });

    private static Font cachedArialBlack;
    private static bool arialBlackSearched;
    private static bool arialBlackFallbackBold;
    private static TitleCardState activeTitleCard;

    static ChapterTitleCardOverlay()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(ChapterTitleCardOverlay)).Patch();
    }

    internal static bool Play(CutsceneDef def, CutsceneContext context, float startTime, string heading, string subtitle,
        bool fitHeadingToScreen = false)
    {
        def.totalDuration = startTime + HoldDuration + FadeOutDuration;
        var state = new TitleCardState(def, startTime, heading, subtitle, fitHeadingToScreen);
        context.OnFinish(_ =>
        {
            if (activeTitleCard == state)
                activeTitleCard = null;
        });

        activeTitleCard = state;
        if (CutsceneManager.Play(def, context))
            return true;

        if (activeTitleCard == state)
            activeTitleCard = null;
        return false;
    }

    [HarmonyPostfix]
    private static void DrawTitleCard(CutsceneSession __instance)
    {
        TitleCardState state = activeTitleCard;
        if (state == null || __instance == null || !ReferenceEquals(__instance.Def, state.Def))
            return;

        if (Event.current != null && Event.current.type != EventType.Repaint)
            return;

        float time = __instance.CurrentTime;
        if (time < state.StartTime || time > state.Def.totalDuration)
            return;

        float remain = state.Def.totalDuration - time;
        float alpha = remain < FadeOutDuration
            ? CutsceneEasingUtility.Evaluate(CutsceneEasing.SmoothStep, Mathf.Clamp01(remain / FadeOutDuration))
            : 1f;

        if (alpha <= 0.005f)
            return;

        float sw = UI.screenWidth;
        float sh = UI.screenHeight;

        Font titleFont = ResolveSourceHanSans();
        Font referenceFont = titleFont;
        bool useBoldStyle = false;
        if (!state.FitHeadingToScreen)
            referenceFont = ResolveArialBlack(out useBoldStyle) ?? titleFont;

        var referenceHeading = new GUIContent(state.FitHeadingToScreen ? state.Heading : "CHAPTER  1");
        GUIStyle measureStyle = CreateStyle(referenceFont, 100, useBoldStyle ? FontStyle.Bold : FontStyle.Normal);
        Vector2 refHeadingSize = measureStyle.CalcSize(referenceHeading);
        float targetWidth = sw * 0.84f;
        int headingFontSize = refHeadingSize.x > 1f
            ? Mathf.RoundToInt(100f * (targetWidth / refHeadingSize.x))
            : Mathf.RoundToInt(sh * 0.2f);
        int maxHeadingFontSize = state.FitHeadingToScreen
            ? FitHeadingHeight(state.Subtitle, titleFont, refHeadingSize.y, sh)
            : Mathf.RoundToInt(sh * 0.34f);
        headingFontSize = Mathf.Clamp(headingFontSize, 48, Mathf.Max(48, maxHeadingFontSize));

        int subtitleFontSize = Mathf.Max(28, Mathf.RoundToInt(headingFontSize * 0.42f));
        if (!state.FitHeadingToScreen)
            subtitleFontSize = Mathf.Min(subtitleFontSize, Mathf.Max(28, Mathf.RoundToInt(sh * 0.14f)));

        GUIStyle headingStyle = CreateStyle(titleFont, headingFontSize, FontStyle.Normal);
        GUIStyle subtitleStyle = CreateStyle(titleFont, subtitleFontSize, FontStyle.Normal);

        Vector2 headingDims = headingStyle.CalcSize(new GUIContent(state.Heading));
        Vector2 subtitleDims = subtitleStyle.CalcSize(new GUIContent(state.Subtitle));

        measureStyle.fontSize = headingFontSize;
        float lineWidth = Mathf.Clamp(measureStyle.CalcSize(referenceHeading).x, sw * 0.45f, sw * 0.88f);
        float lineThickness = Mathf.Clamp(Mathf.Round(headingFontSize * 0.045f), 4f, 12f);
        float gapAboveLine = Mathf.Round(headingFontSize * 0.08f);
        float gapBelowLine = Mathf.Round(headingFontSize * 0.14f);

        float totalHeight = headingDims.y + gapAboveLine + lineThickness + gapBelowLine + subtitleDims.y;
        float topY = Mathf.Round((sh - totalHeight) * 0.5f);

        Rect headingRect = new Rect(0f, topY, sw, headingDims.y);
        Rect dividerRect = new Rect(Mathf.Round((sw - lineWidth) * 0.5f), Mathf.Round(headingRect.yMax + gapAboveLine), Mathf.Round(lineWidth), lineThickness);
        Rect subtitleRect = new Rect(0f, Mathf.Round(dividerRect.yMax + gapBelowLine), sw, subtitleDims.y);

        Color prevColor = GUI.color;

        // 1. Chapter heading in solid black.
        GUI.color = new Color(0f, 0f, 0f, alpha);
        GUI.Label(headingRect, state.Heading, headingStyle);

        // 2. Solid black divider bar.
        Widgets.DrawBoxSolid(dividerRect, new Color(0f, 0f, 0f, alpha));

        // 3. White subtitle with a subtle dark shadow for readability over terrain.
        Color shadowColor = new Color(0f, 0f, 0f, 0.6f * alpha);
        GUI.color = shadowColor;
        GUI.Label(new Rect(subtitleRect.x + 2f, subtitleRect.y + 2f, subtitleRect.width, subtitleRect.height), state.Subtitle, subtitleStyle);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.Label(subtitleRect, state.Subtitle, subtitleStyle);

        GUI.color = prevColor;
    }

    private static int FitHeadingHeight(string subtitle, Font font, float headingHeight, float screenHeight)
    {
        GUIStyle subtitleStyle = CreateStyle(font, 42, FontStyle.Normal);
        float subtitleHeight = subtitleStyle.CalcSize(new GUIContent(subtitle)).y;
        const float gapsAndDividerAtReferenceSize = 27f;
        return Mathf.FloorToInt(100f * screenHeight * 0.82f / (headingHeight + subtitleHeight + gapsAndDividerAtReferenceSize));
    }

    private static GUIStyle CreateStyle(Font font, int fontSize, FontStyle fontStyle)
    {
        GUIStyle template = Text.fontStyles != null && (int)GameFont.Medium < Text.fontStyles.Length
            ? Text.fontStyles[(int)GameFont.Medium]
            : GUI.skin.label;

        var style = new GUIStyle(template)
        {
            font = font ?? template?.font,
            fontSize = fontSize,
            fontStyle = fontStyle,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            richText = false,
            clipping = TextClipping.Overflow
        };
        style.normal.textColor = Color.white;
        return style;
    }

    private static Font ResolveArialBlack(out bool useBoldStyle)
    {
        if (!arialBlackSearched)
        {
            arialBlackSearched = true;
            cachedArialBlack = TryCreateOsFont("Arial Black");
            if (cachedArialBlack == null)
            {
                cachedArialBlack = TryCreateOsFont("Arial");
                arialBlackFallbackBold = true;
            }
        }

        useBoldStyle = arialBlackFallbackBold;
        return cachedArialBlack;
    }

    private static Font TryCreateOsFont(string fontName)
    {
        try
        {
            Font font = Font.CreateDynamicFontFromOSFont(fontName, 16);
            if (font != null && font.GameFontIndex != (int)GameFont.Small)
                return font;
        }
        catch (Exception ex)
        {
            Log.Warning($"[Last Autumn] Failed to load system font '{fontName}': {ex.Message}");
        }

        return null;
    }

    private static Font ResolveSourceHanSans()
    {
        if (ResolveFontMethod == null)
            return null;

        try
        {
            return ResolveFontMethod.Invoke(null, new object[] { FontDefName, null }) as Font;
        }
        catch (Exception ex)
        {
            Log.Warning($"[Last Autumn] Failed to resolve CF_SourceHanSans: {ex.Message}");
            return null;
        }
    }
}
