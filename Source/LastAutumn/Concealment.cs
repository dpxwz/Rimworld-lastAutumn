using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class LastAutumnConcealment : GameComponent
{
    // Placeholder balance constants; adjust freely once gameplay tuning begins.
    public const float ScenarioThreatPointsCap = 20000f;
    public const float DefaultNaturalGainPerDay = 0.04f;
    public const float DefaultHeatLossPerHeatPerDay = 0.001f;
    private const int UpdateIntervalTicks = GenTicks.TicksPerRealSecond;

    private bool enabled;
    private bool initialized;
    private float concealment = 1f;

    public LastAutumnConcealment(Game game)
    {
    }

    public bool Enabled => enabled;
    public float Concealment => concealment;

    private ChapterDef CurrentChapter => Current.Game?.GetComponent<LastAutumnCampaign>()?.CurrentChapter;

    public float MinConcealment => CurrentChapter?.minConcealment ?? 0f;
    public float MaxConcealment => CurrentChapter?.maxConcealment ?? 1f;

    // 100% concealment -> 0% raid strength, 50% -> 100%, 0% -> 200%.
    public float ThreatPointsMultiplier => Mathf.Clamp(2f * (1f - concealment), 0f, 2f);

    public float CurrentTowerHeatOutput
    {
        get
        {
            Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
            return tower?.Spawned == true ? Mathf.Max(0f, tower.CurrentHeatOutputPerSecond) : 0f;
        }
    }

    public float DailyNaturalGain => DefaultNaturalGainPerDay;
    public float DailyHeatLoss => CurrentTowerHeatOutput * DefaultHeatLossPerHeatPerDay;
    public float DailyWeatherProbeLoss
    {
        get
        {
            ThingDef probeDef = LastAutumnDefs.LastAutumn_WeatherProbe;
            if (probeDef == null || Find.Maps == null)
                return 0f;

            float loss = 0f;
            foreach (Map map in Find.Maps)
            {
                foreach (Building building in map.listerBuildings.AllBuildingsColonistOfDef(probeDef))
                {
                    if (building.TryGetComp<CompWeatherProbe>()?.IsDrainingConcealment == true)
                        loss += CompWeatherProbe.HighModeConcealmentLossPerDay;
                }
            }

            return loss;
        }
    }

    public float DailyNetChange => DailyNaturalGain - DailyHeatLoss - DailyWeatherProbeLoss;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref initialized, "concealmentInitialized", false);
        Scribe_Values.Look(ref concealment, "concealment", 1f);
    }

    public override void FinalizeInit()
    {
        enabled = ScenPart_LastAutumn.IsEnabled;
        if (!enabled)
            return;

        GameConditionManager manager = Find.World?.gameConditionManager;
        if (manager != null && LastAutumnDefs.LastAutumn_Concealment != null &&
            !manager.ConditionIsActive(LastAutumnDefs.LastAutumn_Concealment))
        {
            manager.RegisterCondition(GameConditionMaker.MakeConditionPermanent(LastAutumnDefs.LastAutumn_Concealment));
        }

        ChapterDef chapter = CurrentChapter;
        if (chapter != null)
        {
            if (!initialized)
            {
                concealment = Mathf.Clamp(chapter.maxConcealment, chapter.minConcealment, chapter.maxConcealment);
                initialized = true;
            }
            else
            {
                ClampToBounds(chapter.minConcealment, chapter.maxConcealment);
            }
        }
        else
        {
            concealment = Mathf.Clamp01(concealment);
        }

        CheckConcealmentMilestones();
    }

    public override void GameComponentTick()
    {
        if (!enabled || Find.TickManager.TicksGame % UpdateIntervalTicks != 0)
            return;

        float delta = DailyNetChange * ((float)UpdateIntervalTicks / GenDate.TicksPerDay);
        concealment = Mathf.Clamp(concealment + delta, MinConcealment, MaxConcealment);
        CheckConcealmentMilestones();
    }

    public float ChangeConcealment(float delta)
    {
        float before = concealment;
        concealment = Mathf.Clamp(concealment + delta, MinConcealment, MaxConcealment);
        initialized = true;
        CheckConcealmentMilestones();
        return concealment - before;
    }

    public float SetConcealment(float value)
    {
        concealment = Mathf.Clamp(value, MinConcealment, MaxConcealment);
        initialized = true;
        CheckConcealmentMilestones();
        return concealment;
    }

    internal void OnChapterEntered(ChapterDef chapter, bool isInitialChapter)
    {
        if (chapter == null)
            return;

        if (isInitialChapter && !initialized)
        {
            concealment = Mathf.Clamp(chapter.maxConcealment, chapter.minConcealment, chapter.maxConcealment);
            initialized = true;
        }
        else
        {
            ClampToBounds(chapter.minConcealment, chapter.maxConcealment);
        }

        CheckConcealmentMilestones();
    }

    private void CheckConcealmentMilestones()
    {
        if (!enabled || !initialized || concealment >= 0.4999f)
            return;

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyConcealmentDroppedBelowHalf();
    }

    private void ClampToBounds(float min, float max)
    {
        concealment = Mathf.Clamp(concealment, min, max);
    }

    internal static string FormatSignedPercent(float value) =>
        (value * 100f).ToString("+0.0;-0.0;0.0") + "%";
}

public sealed class GameCondition_Concealment : GameCondition
{
    public override string LabelCap
    {
        get
        {
            LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
            return tracker != null
                ? "LastAutumn_ConcealmentHudLabel".Translate(tracker.Concealment.ToStringPercent("F0"))
                : base.LabelCap;
        }
    }

    public override string Description
    {
        get
        {
            LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
            if (tracker == null)
                return base.Description;

            return base.Description.Formatted(
                tracker.Concealment.ToStringPercent("F1"),
                tracker.MinConcealment.ToStringPercent("F0"),
                tracker.MaxConcealment.ToStringPercent("F0"),
                tracker.ThreatPointsMultiplier.ToStringPercent("F0"),
                LastAutumnConcealment.ScenarioThreatPointsCap.ToString("F0"),
                LastAutumnConcealment.FormatSignedPercent(tracker.DailyNaturalGain),
                LastAutumnConcealment.FormatSignedPercent(-tracker.DailyHeatLoss),
                tracker.CurrentTowerHeatOutput.ToString("0.#"),
                LastAutumnConcealment.FormatSignedPercent(tracker.DailyNetChange),
                LastAutumnConcealment.FormatSignedPercent(-tracker.DailyWeatherProbeLoss));
        }
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(StorytellerUtility), nameof(StorytellerUtility.DefaultThreatPointsNow))]
internal static class LastAutumnThreatPoints
{
    static LastAutumnThreatPoints()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(LastAutumnThreatPoints)).Patch();
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return new CodeMatcher(instructions)
            .MatchStartForward(
                new CodeMatch(OpCodes.Call, AccessTools.Method(typeof(Mathf), nameof(Mathf.Clamp),
                    new[] { typeof(float), typeof(float), typeof(float) })))
            .ThrowIfInvalid("Could not find threat points clamp in StorytellerUtility.DefaultThreatPointsNow.")
            .Set(OpCodes.Call, AccessTools.Method(typeof(LastAutumnThreatPoints), nameof(ClampThreatPoints)))
            .Insert(new CodeInstruction(OpCodes.Ldarg_0))
            .InstructionEnumeration();
    }

    private static float ClampThreatPoints(float rawPoints, float minPoints, float maxPoints, IIncidentTarget target)
    {
        if (!ScenPart_LastAutumn.IsEnabled)
            return Mathf.Clamp(rawPoints, minPoints, maxPoints);

        float effectiveMax = Mathf.Max(maxPoints, LastAutumnConcealment.ScenarioThreatPointsCap);
        float scaledPoints = rawPoints;
        if (target is Map { IsPlayerHome: true })
        {
            LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
            if (tracker != null)
                scaledPoints *= tracker.ThreatPointsMultiplier;
        }

        return Mathf.Clamp(scaledPoints, minPoints, effectiveMax);
    }
}

public sealed class ChapterEffect_ChangeConcealment : ChapterEffect
{
    public float delta;

    public override void Apply(LastAutumnCampaign campaign, ChapterDef previous, ChapterDef next)
    {
        campaign?.ChangeConcealment(delta);
    }
}

public sealed class QuestPart_ChangeConcealment : QuestPart
{
    public string inSignal;
    public float delta;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag == inSignal)
            Current.Game?.GetComponent<LastAutumnConcealment>()?.ChangeConcealment(delta);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_Values.Look(ref delta, "delta", 0f);
    }
}

public sealed class QuestNode_ChangeConcealment : QuestNode
{
    [NoTranslate]
    public SlateRef<string> inSignal;
    public SlateRef<float> delta;

    protected override bool TestRunInt(Slate slate) => ScenPart_LastAutumn.IsEnabled;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        var part = new QuestPart_ChangeConcealment
        {
            inSignal = QuestGenUtility.HardcodedSignalWithQuestID(inSignal.GetValue(slate)) ?? slate.Get<string>("inSignal"),
            delta = delta.GetValue(slate)
        };
        QuestGen.quest.AddPart(part);
    }
}

internal static class ConcealmentDebugActions
{
    private const string Category = "The Last Autumn";
    private const float Step = 0.1f;

    [DebugAction(Category, "Raise concealment by 10%", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode RaiseConcealment()
    {
        return new DebugActionNode
        {
            action = () => AdjustConcealment(Step),
            labelGetter = () => "LastAutumn_DevRaiseConcealment".Translate()
        };
    }

    [DebugAction(Category, "Lower concealment by 10%", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode LowerConcealment()
    {
        return new DebugActionNode
        {
            action = () => AdjustConcealment(-Step),
            labelGetter = () => "LastAutumn_DevLowerConcealment".Translate()
        };
    }

    [DebugAction(Category, "Set concealment to chapter max", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode SetConcealmentMax()
    {
        return new DebugActionNode
        {
            action = () => SetToBound(max: true),
            labelGetter = () => "LastAutumn_DevSetConcealmentMax".Translate()
        };
    }

    [DebugAction(Category, "Set concealment to chapter min", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode SetConcealmentMin()
    {
        return new DebugActionNode
        {
            action = () => SetToBound(max: false),
            labelGetter = () => "LastAutumn_DevSetConcealmentMin".Translate()
        };
    }

    private static void AdjustConcealment(float delta)
    {
        LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
        if (tracker == null || !tracker.Enabled)
            return;

        tracker.ChangeConcealment(delta);
        NotifyStatus(tracker);
    }

    private static void SetToBound(bool max)
    {
        LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
        if (tracker == null || !tracker.Enabled)
            return;

        tracker.SetConcealment(max ? tracker.MaxConcealment : tracker.MinConcealment);
        NotifyStatus(tracker);
    }

    private static void NotifyStatus(LastAutumnConcealment tracker)
    {
        Messages.Message("LastAutumn_DevConcealmentStatus".Translate(
                tracker.Concealment.ToStringPercent("F0"),
                tracker.MinConcealment.ToStringPercent("F0"),
                tracker.MaxConcealment.ToStringPercent("F0"),
                tracker.ThreatPointsMultiplier.ToStringPercent("F0")),
            MessageTypeDefOf.TaskCompletion, historical: false);
    }
}
