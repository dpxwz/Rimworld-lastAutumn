using System;
using System.Collections.Generic;
using System.Reflection;
using CutsceneFramework;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class Chapter1IntroCutscene
{
    internal const string DefName = "LastAutumn_Chapter1Intro";
    private const string SourceHanSansFont = ChapterTitleCardOverlay.FontDefName;
    private const string TypewriterSound = "CF_TypewriterTick";

    private const float Act1TypewriterSpeed = 12f;
    private const float Act2TypewriterSpeed = 11f;
    private const float Act3TypewriterSpeed = 18f;
    private const float CameraStartNorthOffset = 26f;
    private const float CameraStartSize = 18f;
    private const float CameraEndSize = 16f;

    internal static bool Play(Building_EnergyTower tower)
    {
        Map map = tower?.Map ?? Find.CurrentMap;
        if (map == null)
            return false;

        float speedMultiplier = CutsceneFrameworkMod.Settings?.typewriterSpeedMultiplier ?? 1f;
        if (!float.IsFinite(speedMultiplier) || speedMultiplier <= 0.01f)
            speedMultiplier = 1f;

        List<Pawn> colonists = CollectColonists(map);
        Pawn protagonist = colonists.Count > 0 ? colonists.RandomElement() : null;
        PickDialogueSpeakers(colonists, out Pawn colonistA, out Pawn colonistB);

        string protagonistName = protagonist?.LabelShortCap ?? "LastAutumn_Ch1Intro_FallbackColonist".Translate().ToString();
        bool isFemale = protagonist?.gender == Gender.Female;
        string subjectPronoun = (isFemale ? "LastAutumn_Ch1Intro_PronounFemale" : "LastAutumn_Ch1Intro_PronounMale").Translate().ToString();
        string possessivePronoun = (isFemale ? "LastAutumn_Ch1Intro_PossessiveFemale" : "LastAutumn_Ch1Intro_PossessiveMale").Translate().ToString();

        var def = new CutsceneDef
        {
            defName = DefName,
            label = "chapter 1 intro",
            playbackMode = CutscenePlaybackMode.Cinematic,
            font = SourceHanSansFont,
            independentDialogueTimeline = true,
            pauseGame = true,
            restoreCameraOnEnd = false,
            restoreTimeSpeedOnEnd = true,
            allowEscSkip = true,
            showEscHint = true,
            showLetterbox = true,
            letterboxHeightRatio = 0.075f,
            trajectoryMode = CameraTrajectoryMode.Keyframes
        };

        // Act 1: Opening black screen, classified directive lines revealed right-aligned with typewriter sound.
        string[] act1Lines =
        {
            "LastAutumn_Ch1Intro_Act1_Line1".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line2".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line3".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line4".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line5".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line6".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act1_Line7".Translate().ToString()
        };

        float cursor = 0.6f;
        float[] act1Starts = new float[act1Lines.Length];
        for (int i = 0; i < act1Lines.Length; i++)
        {
            act1Starts[i] = cursor;
            float typingTime = CountVisibleChars(act1Lines[i]) / (Act1TypewriterSpeed * speedMultiplier);
            float pauseAfter = i == 1 ? 0.55f : 0.45f;
            cursor += typingTime + pauseAfter;
        }

        const float act1Hold = 1.6f;
        const float act1FadeOut = 0.8f;
        float act1End = cursor + act1Hold + act1FadeOut;

        for (int i = 0; i < act1Lines.Length; i++)
        {
            def.subtitles.Add(new CutsceneSubtitle
            {
                startTime = act1Starts[i],
                duration = act1End - act1Starts[i],
                fadeIn = 0.05f,
                fadeOut = act1FadeOut,
                text = act1Lines[i],
                anchor = CutsceneScreenAnchor.Center,
                pixelOffset = new Vector2(0f, (i - 3) * 42f),
                maxWidth = 0.74f,
                font = SourceHanSansFont,
                fontSize = 24,
                alignment = TextAnchor.MiddleRight,
                color = Color.white,
                shadowColor = new Color(0f, 0f, 0f, 0f),
                typewriterCharsPerSec = Act1TypewriterSpeed,
                tickSoundDefName = TypewriterSound
            });
        }

        // Act 2: Still on black screen, right-aligned narration about a random colonist.
        string act2Line1 = "LastAutumn_Ch1Intro_Act2_Line1".Translate(protagonistName, possessivePronoun, subjectPronoun).ToString();
        string act2Line2 = "LastAutumn_Ch1Intro_Act2_Line2".Translate(subjectPronoun.CapitalizeFirst()).ToString();

        float act2Line1Start = act1End + 0.6f;
        float act2Line1TypeTime = CountVisibleChars(act2Line1) / (Act2TypewriterSpeed * speedMultiplier);
        float act2Line2Start = act2Line1Start + act2Line1TypeTime + 0.8f;
        float act2Line2TypeTime = CountVisibleChars(act2Line2) / (Act2TypewriterSpeed * speedMultiplier);
        const float act2Hold = 1.8f;
        const float act2FadeOut = 0.8f;
        float act2End = act2Line2Start + act2Line2TypeTime + act2Hold + act2FadeOut;

        def.subtitles.Add(new CutsceneSubtitle
        {
            startTime = act2Line1Start,
            duration = act2End - act2Line1Start,
            fadeIn = 0.05f,
            fadeOut = act2FadeOut,
            text = act2Line1,
            anchor = CutsceneScreenAnchor.Center,
            pixelOffset = new Vector2(0f, -28f),
            maxWidth = 0.84f,
            font = SourceHanSansFont,
            fontSize = 25,
            alignment = TextAnchor.MiddleRight,
            color = Color.white,
            shadowColor = new Color(0f, 0f, 0f, 0f),
            typewriterCharsPerSec = Act2TypewriterSpeed,
            tickSoundDefName = TypewriterSound
        });

        def.subtitles.Add(new CutsceneSubtitle
        {
            startTime = act2Line2Start,
            duration = act2End - act2Line2Start,
            fadeIn = 0.05f,
            fadeOut = act2FadeOut,
            text = act2Line2,
            anchor = CutsceneScreenAnchor.Center,
            pixelOffset = new Vector2(0f, 34f),
            maxWidth = 0.84f,
            font = SourceHanSansFont,
            fontSize = 25,
            alignment = TextAnchor.MiddleRight,
            color = Color.white,
            shadowColor = new Color(0f, 0f, 0f, 0f),
            typewriterCharsPerSec = Act2TypewriterSpeed,
            tickSoundDefName = TypewriterSound
        });

        // Continuous black screen covering Acts 1 & 2, then fading out smoothly into Act 3.
        def.blackouts.Add(new CutsceneBlackout
        {
            startTime = 0f,
            fadeIn = 0f,
            holdDuration = act2End,
            fadeOut = 2.0f,
            coverOverlays = false,
            easing = CutsceneEasing.SmoothStep
        });

        // Act 3: Five non-interactive RPG dialogues (timeout-only) while the camera pans down to the tower.
        float act3Start = act2End + 0.4f;
        var dialogueSpecs = new (string speakerKey, DialoguePortraitSide side, string text, float timeout)[]
        {
            ("colonistA", DialoguePortraitSide.Left, "LastAutumn_Ch1Intro_Act3_Line1".Translate().ToString(), 2.2f),
            ("colonistB", DialoguePortraitSide.Right, "LastAutumn_Ch1Intro_Act3_Line2".Translate().ToString(), 2.2f),
            ("colonistB", DialoguePortraitSide.Right, "LastAutumn_Ch1Intro_Act3_Line3".Translate().ToString(), 2.3f),
            ("colonistB", DialoguePortraitSide.Right, "LastAutumn_Ch1Intro_Act3_Line4".Translate().ToString(), 2.3f),
            ("colonistA", DialoguePortraitSide.Left, "LastAutumn_Ch1Intro_Act3_Line5".Translate().ToString(), 2.8f)
        };

        float totalDialogueRealTime = 0f;
        foreach (var spec in dialogueSpecs)
        {
            def.dialogues.Add(new CutsceneDialogue
            {
                startTime = act3Start,
                duration = 0f,
                waitForInput = true,
                allowInteraction = false,
                autoAdvanceTimeout = spec.timeout,
                speakerKey = spec.speakerKey,
                portraitSide = spec.side,
                anchor = CutsceneScreenAnchor.BottomCenter,
                font = SourceHanSansFont,
                text = spec.text,
                typewriterCharsPerSec = Act3TypewriterSpeed,
                tickSoundDefName = TypewriterSound
            });

            totalDialogueRealTime += (CountVisibleChars(spec.text) / (Act3TypewriterSpeed * speedMultiplier)) + spec.timeout + 0.02f;
        }

        CutsceneTargetSpec towerStartSpec = tower != null
            ? CutsceneTargetSpec.FromKey("energyTower", new Vector3(0f, 0f, CameraStartNorthOffset))
            : CutsceneTargetSpec.FromCell(map.Center, new Vector3(0f, 0f, CameraStartNorthOffset));
        CutsceneTargetSpec towerEndSpec = tower != null
            ? CutsceneTargetSpec.FromKey("energyTower")
            : CutsceneTargetSpec.FromCell(map.Center);

        // Instant camera placement north of the energy tower during the opening blackout.
        def.cameraTrack.Add(new CameraKeyframe
        {
            startTime = 0f,
            duration = 0f,
            cut = true,
            to = towerStartSpec,
            size = CameraStartSize
        });

        // Ease to a stop over the energy tower as the final dialogue times out.
        def.cameraTrack.Add(new CameraKeyframe
        {
            startTime = act3Start,
            duration = totalDialogueRealTime,
            from = towerStartSpec,
            to = towerEndSpec,
            fromSize = CameraStartSize,
            size = CameraEndSize,
            easing = CutsceneEasing.EaseInOutSine
        });

        var context = new CutsceneContext { TargetMap = map };
        if (tower != null)
            context.WithTarget("energyTower", tower);

        if (colonistA != null)
            context.WithSpeaker("colonistA", colonistA);
        else
            context.WithSpeaker("colonistA", "LastAutumn_Ch1Intro_FallbackWorkerA".Translate().ToString());

        if (colonistB != null)
            context.WithSpeaker("colonistB", colonistB);
        else
            context.WithSpeaker("colonistB", "LastAutumn_Ch1Intro_FallbackWorkerB".Translate().ToString());

        return ChapterTitleCardOverlay.Play(def, context, act3Start + totalDialogueRealTime,
            "LastAutumn_Ch1Intro_Act4_Heading".Translate().ToString(),
            "LastAutumn_Ch1Intro_Act4_Subtitle".Translate().ToString());
    }

    private static int CountVisibleChars(string text)
    {
        return Mathf.Max(1, RichTextTypewriter.CountVisibleCharacters(text));
    }

    private static List<Pawn> CollectColonists(Map map)
    {
        var result = new List<Pawn>();
        if (map?.mapPawns != null)
        {
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                if (pawn != null && !pawn.Dead)
                    result.Add(pawn);
            }

            if (result.Count == 0)
            {
                foreach (Pawn pawn in map.mapPawns.FreeColonists)
                {
                    if (pawn != null && !pawn.Dead)
                        result.Add(pawn);
                }
            }
        }

        if (result.Count == 0)
        {
            foreach (Pawn pawn in PawnsFinder.AllMaps_FreeColonists)
            {
                if (pawn != null && !pawn.Dead)
                    result.Add(pawn);
            }
        }

        return result;
    }

    private static void PickDialogueSpeakers(List<Pawn> colonists, out Pawn colonistA, out Pawn colonistB)
    {
        colonistA = null;
        colonistB = null;
        if (colonists.Count == 0)
            return;

        colonistA = colonists.RandomElement();
        if (colonists.Count < 2)
            return;

        var others = new List<Pawn>(colonists.Count - 1);
        for (int i = 0; i < colonists.Count; i++)
        {
            if (colonists[i] != colonistA)
                others.Add(colonists[i]);
        }

        if (others.Count > 0)
            colonistB = others.RandomElement();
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
