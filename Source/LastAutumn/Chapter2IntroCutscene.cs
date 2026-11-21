using System.Collections.Generic;
using CutsceneFramework;
using LudeonTK;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

internal static class Chapter2IntroCutscene
{
    internal const string DefName = "LastAutumn_Chapter2Intro";

    private const string TowerKey = "energyTower";
    private const string SpeakerKey = "builder";

    internal static bool Play(Building_EnergyTower tower)
    {
        Map map = tower?.Map ?? Find.CurrentMap;
        if (map == null)
            return false;

        CutsceneTargetSpec towerTarget = tower != null
            ? CutsceneTargetSpec.FromKey(TowerKey)
            : CutsceneTargetSpec.FromCell(map.Center);
        CutsceneDef def = CreateDefinition(towerTarget, out float titleStart);

        var context = new CutsceneContext { TargetMap = map };
        if (tower != null)
            context.WithTarget(TowerKey, tower);

        Pawn builder = map.mapPawns == null ? null : PickBuilder(map.mapPawns.FreeColonists);
        if (builder != null)
            context.WithSpeaker(SpeakerKey, builder);
        else
            context.WithSpeaker(SpeakerKey, "LastAutumn_Ch2Intro_FallbackBuilder".Translate().ToString());

        return ChapterTitleCardOverlay.Play(def, context, titleStart,
            "LastAutumn_Ch2Intro_Heading".Translate().ToString(),
            "LastAutumn_Ch2Intro_Subtitle".Translate().ToString(), fitHeadingToScreen: true);
    }

    private static CutsceneDef CreateDefinition(CutsceneTargetSpec towerTarget, out float titleStart)
    {
        var def = new CutsceneDef
        {
            defName = DefName,
            label = "chapter 2 intro",
            playbackMode = CutscenePlaybackMode.Cinematic,
            font = ChapterTitleCardOverlay.FontDefName,
            restoreCameraOnEnd = false
        };

        float multiplier = CutsceneFrameworkMod.Settings?.typewriterSpeedMultiplier ?? 1f;
        if (!float.IsFinite(multiplier) || multiplier <= 0.01f)
            multiplier = 1f;

        int fontSize = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(UI.screenWidth * 0.019f, UI.screenHeight * 0.034f)), 16, 26);
        const float blackFadeIn = 0.65f;
        const float towerRevealDuration = 2.4f;
        float directiveEnd = AddSubtitleBlock(def, "Act1", lineCount: 7, startTime: blackFadeIn + 0.2f,
            top: 0.20f, fontSize, typingSpeed: 16f, multiplier, hold: 1.6f, shadowColor: Color.clear);
        float narrationEnd = AddSubtitleBlock(def, "Act2", lineCount: 3, startTime: directiveEnd + 0.45f,
            top: 0.63f, fontSize, typingSpeed: 14f, multiplier, hold: 2f,
            shadowColor: new Color(0f, 0f, 0f, 0.92f));

        float towerRevealStart = def.subtitles[def.subtitles.Count - 1].startTime;
        def.blackouts.Add(new CutsceneBlackout
        {
            startTime = 0f,
            fadeIn = blackFadeIn,
            holdDuration = towerRevealStart - blackFadeIn,
            fadeOut = towerRevealDuration,
            coverOverlays = false,
            easing = CutsceneEasing.SmoothStep,
            cameraTo = towerTarget,
            cameraSize = 16f
        });

        // Both lines pause the presentation at the same time, then time continues into the title card.
        float dialogueStart = Mathf.Max(narrationEnd, towerRevealStart + towerRevealDuration) + 0.25f;
        def.dialogues.Add(CreateDialogue(dialogueStart, "LastAutumn_Ch2Intro_Act3_Line1".Translate().ToString(), 1.7f));
        def.dialogues.Add(CreateDialogue(dialogueStart, "LastAutumn_Ch2Intro_Act3_Line2".Translate().ToString(), 2.5f));
        titleStart = dialogueStart + 0.2f;
        return def;
    }

    private static float AddSubtitleBlock(CutsceneDef def, string act, int lineCount, float startTime, float top,
        int fontSize, float typingSpeed, float multiplier, float hold, Color shadowColor)
    {
        const float fadeOut = 0.75f;
        float cursor = startTime;
        for (int i = 0; i < lineCount; i++)
        {
            string text = $"LastAutumn_Ch2Intro_{act}_Line{i + 1}".Translate().ToString();
            def.subtitles.Add(new CutsceneSubtitle
            {
                startTime = cursor,
                fadeIn = 0.05f,
                fadeOut = fadeOut,
                text = text,
                screenPos = new Vector2(0.5f, top + i * 0.1f),
                maxWidth = 0.88f,
                fontSize = fontSize,
                alignment = TextAnchor.MiddleRight,
                shadowColor = shadowColor,
                typewriterCharsPerSec = typingSpeed,
                tickSoundDefName = CutsceneSounds.TypewriterTick
            });
            cursor += RichTextTypewriter.CountVisibleCharacters(text) / (typingSpeed * multiplier) + 0.45f;
        }

        float endTime = cursor + hold + fadeOut;
        for (int i = def.subtitles.Count - lineCount; i < def.subtitles.Count; i++)
            def.subtitles[i].duration = endTime - def.subtitles[i].startTime;
        return endTime;
    }

    private static CutsceneDialogue CreateDialogue(float startTime, string text, float hold)
    {
        return new CutsceneDialogue
        {
            startTime = startTime,
            waitForInput = true,
            allowInteraction = false,
            autoAdvanceTimeout = hold,
            speakerKey = SpeakerKey,
            text = text,
            typewriterCharsPerSec = 18f,
            tickSoundDefName = CutsceneSounds.TypewriterTick
        };
    }

    private static Pawn PickBuilder(IEnumerable<Pawn> colonists)
    {
        int highestLevel = -1;
        var bestBuilders = new List<Pawn>();
        foreach (Pawn colonist in colonists)
        {
            int? level = colonist.skills?.GetSkill(SkillDefOf.Construction)?.Level;
            if (colonist.Dead || level == null || level.Value < highestLevel)
                continue;

            if (level.Value > highestLevel)
            {
                highestLevel = level.Value;
                bestBuilders.Clear();
            }
            bestBuilders.Add(colonist);
        }

        return bestBuilders.Count > 0 ? bestBuilders.RandomElement() : null;
    }

    [DebugAction("The Last Autumn", "Play Chapter 2 intro cutscene", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static DebugActionNode DebugPlayChapter2Intro()
    {
        return new DebugActionNode
        {
            action = () => Play(Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower),
            labelGetter = () => "LastAutumn_DevPlayChapter2Intro".Translate()
        };
    }
}
