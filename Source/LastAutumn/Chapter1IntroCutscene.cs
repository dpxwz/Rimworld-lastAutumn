using System.Collections.Generic;
using CutsceneFramework;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class ChapterIntroBriefingUtility
{
    internal const string SourceHanSansFont = "CF_SourceHanSans";

    private const float DefaultTemplateTypewriterSpeed = 32f;
    private const float WingmanStartTime = 0.2f;
    private const float WingmanFadeIn = 0.35f;
    private const float WingmanFadeOut = 0.5f;
    private const float WingmanHoldDuration = 3.5f;
    private const float MinWingmanDuration = 6.5f;
    private const float PostWingmanGap = 0.35f;
    private const float AceCombatFadeIn = 0.25f;
    private const float AceCombatFadeOut = 0.35f;

    internal static int GetContractDay()
    {
        return Find.TickManager != null ? Mathf.Max(1, GenDate.DaysPassed + 1) : 1;
    }

    internal static bool Play(
        Building_EnergyTower tower,
        string defName,
        string label,
        string heading,
        string projectLine,
        string contractDayLine,
        string speaker,
        AceCombatSubtitleColor commsColor,
        IReadOnlyList<string> radioLines)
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
            defName = defName,
            label = label,
            playbackMode = CutscenePlaybackMode.AceCombatOverlay,
            dialogueOverlaySpeed = DialogueOverlaySpeed.KeepCurrent,
            font = SourceHanSansFont,
            aceCombatKeepSameSpeaker = true,
            allowEscSkip = true
        };

        var wingmanLines = new List<ProjectWingmanLine>
        {
            new ProjectWingmanLine(ProjectWingmanSize.Large, heading),
            new ProjectWingmanLine(ProjectWingmanSize.Medium, projectLine),
            new ProjectWingmanLine(ProjectWingmanSize.Medium, contractDayLine),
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
        int speakerChars = RichTextTypewriter.CountVisibleCharacters(speaker);
        for (int i = 0; i < radioLines.Count; i++)
        {
            string line = radioLines[i];
            int bodyChars = CountVisibleChars(line);
            int typedChars = (i == 0 ? speakerChars : 0) + bodyChars;
            float typeTime = typedChars / (DefaultTemplateTypewriterSpeed * speedMultiplier);
            float readHold = Mathf.Clamp(1.8f + bodyChars * 0.06f, 2.2f, 3.6f);
            float duration = typeTime + readHold + AceCombatFadeOut;

            def.subtitles.Add(CutsceneSubtitle.CreateAceCombat(
                speaker: speaker,
                text: line,
                color: commsColor,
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
}

internal static class Chapter1IntroCutscene
{
    internal const string DefName = "LastAutumn_Chapter1Intro";

    internal static bool Play(Building_EnergyTower tower)
    {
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

        return ChapterIntroBriefingUtility.Play(
            tower,
            DefName,
            "chapter 1 intro",
            "LastAutumn_Ch1Intro_PW_Heading".Translate().ToString(),
            "LastAutumn_Ch1Intro_PW_Project".Translate().ToString(),
            "LastAutumn_Ch1Intro_PW_ContractDay".Translate().ToString(),
            "LastAutumn_Ch1Intro_AC_Speaker".Translate().ToString(),
            AceCombatSubtitleColor.Green,
            radioLines);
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
