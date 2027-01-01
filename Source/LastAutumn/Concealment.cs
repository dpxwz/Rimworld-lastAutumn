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
    public const float ScenarioThreatPointsCap = 20000f;
    public const float MaxNaturalRecoveryPerDay = 0.12f;
    public const float ReferenceHeatPerSecond = 1000f;
    public const float ReferenceHeatLossPerDay = 0.12f;
    public const float HeatOutputExponent = 1.5f;
    public const float ConcealmentLossExponent = 2f;
    public const float SteamHubHeatConcealmentMultiplier = 1.6f;
    private const int UpdateIntervalTicks = GenTicks.TicksPerRealSecond;

    private bool enabled;
    private bool initialized;
    private float concealment = 1f;

    public LastAutumnConcealment(Game game)
    {
    }

    public bool Enabled => enabled;
    public float Concealment => concealment;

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

    public float CurrentSteamHubHeatOutput
    {
        get
        {
            if (Find.Maps == null)
                return 0f;

            float heat = 0f;
            foreach (Map map in Find.Maps)
            {
                if (map == null || !map.IsPlayerHome)
                    continue;

                foreach (Building building in map.listerBuildings.allBuildingsColonist)
                {
                    if (building is Building_SteamHub hub)
                        heat += Mathf.Max(0f, hub.HeatOutputPerSecond);
                }
            }

            return heat;
        }
    }

    internal bool Suppressing => Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower?.Suppressing == true;
    public float EffectiveHeatSignature =>
        CurrentTowerHeatOutput * (Suppressing ? .5f : 1f) + CurrentSteamHubHeatOutput * SteamHubHeatConcealmentMultiplier;

    public float NaturalRecoveryMultiplier => KingdomGoodwillPenalties.ConcealmentNaturalRecoveryMultiplier;
    public float EffectiveMaxNaturalRecoveryPerDay => MaxNaturalRecoveryPerDay * NaturalRecoveryMultiplier;

    public float DailyNaturalGain => ComputeDailyNaturalGain(concealment, NaturalRecoveryMultiplier);
    public float DailyHeatLoss => ComputeDailyHeatLoss(concealment, EffectiveHeatSignature);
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
    public float HeatEquilibriumConcealment => ComputeEquilibriumConcealment(EffectiveHeatSignature, 0f, NaturalRecoveryMultiplier);
    public float EquilibriumConcealment => ComputeEquilibriumConcealment(EffectiveHeatSignature, DailyWeatherProbeLoss, NaturalRecoveryMultiplier);

    public static float ComputeDailyNaturalGain(float concealmentValue, float recoveryMultiplier = 1f) =>
        MaxNaturalRecoveryPerDay * Mathf.Max(0f, recoveryMultiplier) * (1f - Mathf.Clamp01(concealmentValue));

    public static float ComputeDailyHeatLoss(float concealmentValue, float effectiveHeatSignature)
    {
        if (effectiveHeatSignature <= 0f)
            return 0f;

        float c = Mathf.Clamp01(concealmentValue);
        if (c <= 0f)
            return 0f;

        float heatFactor = Mathf.Pow(effectiveHeatSignature / ReferenceHeatPerSecond, HeatOutputExponent);
        return ReferenceHeatLossPerDay * heatFactor * Mathf.Pow(c, ConcealmentLossExponent);
    }

    public static float ComputeEquilibriumConcealment(float effectiveHeatSignature, float extraDailyLoss = 0f,
        float recoveryMultiplier = 1f)
    {
        float maxRecovery = MaxNaturalRecoveryPerDay * Mathf.Max(0f, recoveryMultiplier);
        if (maxRecovery <= 0f)
            return 0f;

        float remainingRecovery = maxRecovery - Mathf.Max(0f, extraDailyLoss);
        if (remainingRecovery <= 0f)
            return 0f;

        if (effectiveHeatSignature <= 0f)
            return Mathf.Clamp01(remainingRecovery / maxRecovery);

        float a = ReferenceHeatLossPerDay * Mathf.Pow(effectiveHeatSignature / ReferenceHeatPerSecond, HeatOutputExponent);
        float b = maxRecovery;
        float discriminant = b * b + 4f * a * remainingRecovery;
        return Mathf.Clamp01(2f * remainingRecovery / (b + Mathf.Sqrt(discriminant)));
    }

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

        if (!initialized)
        {
            concealment = 1f;
            initialized = true;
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
        concealment = Mathf.Clamp01(concealment + delta);
        CheckConcealmentMilestones();
    }

    public float ChangeConcealment(float delta)
    {
        float before = concealment;
        concealment = Mathf.Clamp01(concealment + delta);
        initialized = true;
        CheckConcealmentMilestones();
        return concealment - before;
    }

    public float SetConcealment(float value)
    {
        concealment = Mathf.Clamp01(value);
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
            concealment = 1f;
            initialized = true;
        }
        else
        {
            concealment = Mathf.Clamp01(concealment);
        }

        CheckConcealmentMilestones();
    }

    private void CheckConcealmentMilestones()
    {
        if (!enabled || !initialized || concealment >= 0.4999f)
            return;

        Current.Game?.GetComponent<LastAutumnCampaign>()?.NotifyConcealmentDroppedBelowHalf();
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

            string text = base.Description.Formatted(
                tracker.Concealment.ToStringPercent("F1"),
                tracker.EquilibriumConcealment.ToStringPercent("F1"),
                tracker.ThreatPointsMultiplier.ToStringPercent("F0"),
                LastAutumnConcealment.ScenarioThreatPointsCap.ToString("F0"),
                LastAutumnConcealment.FormatSignedPercent(tracker.DailyNaturalGain),
                LastAutumnConcealment.FormatSignedPercent(-tracker.DailyHeatLoss),
                tracker.CurrentTowerHeatOutput.ToString("0.#") + (tracker.Suppressing ? " × 50%" : ""),
                tracker.CurrentSteamHubHeatOutput.ToString("0.#"),
                LastAutumnConcealment.SteamHubHeatConcealmentMultiplier.ToString("0.#"),
                tracker.EffectiveHeatSignature.ToString("0.#"),
                LastAutumnConcealment.FormatSignedPercent(-tracker.DailyWeatherProbeLoss),
                LastAutumnConcealment.FormatSignedPercent(tracker.DailyNetChange));

            float recoveryMult = tracker.NaturalRecoveryMultiplier;
            if (recoveryMult < 0.999f)
            {
                KingdomGoodwillPenaltyTier tier = KingdomGoodwillPenalties.GetCurrentTier();
                string penaltyKey = tier == KingdomGoodwillPenaltyTier.Hostile
                    ? "LastAutumn_ConcealmentKingdomLeakHostileLine"
                    : "LastAutumn_ConcealmentKingdomLeakLine";
                text += "\n" + penaltyKey.Translate(recoveryMult.ToStringPercent("F1"));
            }

            return text;
        }
    }
}

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(StorytellerUtility), nameof(StorytellerUtility.DefaultThreatPointsNow))]
internal static class LastAutumnThreatPoints
{
    internal const float Chapter5WhiteoutConcealmentMult = 2.0f;
    internal const float Chapter5PowerShiftWeakenedMult = 0.85f;
    internal const float Chapter5PowerShiftNormalMult = 1.00f;
    internal const float Chapter5PowerShiftEmpoweredMult = 1.15f;

    private static bool chapter5OverrideActive;
    private static float chapter5WaveMultiplier = 1f;
    private static float chapter5PowerShiftMultiplier = 1f;
    private static float lastCapturedRawPoints;

    static LastAutumnThreatPoints()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(LastAutumnThreatPoints)).Patch();
    }

    internal static float GetPowerShiftMultiplier(FactionPowerShift shift) => shift switch
    {
        FactionPowerShift.Weakened => Chapter5PowerShiftWeakenedMult,
        FactionPowerShift.Empowered => Chapter5PowerShiftEmpoweredMult,
        _ => Chapter5PowerShiftNormalMult
    };

    /// <summary>
    /// Evaluates Chapter 5 scripted wave threat points on the home map per §2.2:
    /// detaches from concealment (fixed 2.0x), applies wave &amp; power-shift multipliers
    /// before a single clamp to [minPoints, 20000]. Returns 0 when threatScale &lt;= 0.
    /// </summary>
    internal static float EvaluateChapter5WavePoints(
        Map homeMap,
        float waveMultiplier,
        float powerShiftMultiplier,
        out float rawPoints)
    {
        rawPoints = 0f;
        if (homeMap == null)
            return 0f;

        if ((Find.Storyteller?.difficulty?.threatScale ?? 1f) <= 0f)
            return 0f;

        bool prevActive = chapter5OverrideActive;
        float prevWave = chapter5WaveMultiplier;
        float prevShift = chapter5PowerShiftMultiplier;
        float prevRaw = lastCapturedRawPoints;

        try
        {
            chapter5OverrideActive = true;
            chapter5WaveMultiplier = Mathf.Max(0f, waveMultiplier);
            chapter5PowerShiftMultiplier = Mathf.Max(0f, powerShiftMultiplier);
            lastCapturedRawPoints = 0f;

            float finalPoints = StorytellerUtility.DefaultThreatPointsNow(homeMap);
            rawPoints = lastCapturedRawPoints;
            return finalPoints;
        }
        finally
        {
            chapter5OverrideActive = prevActive;
            chapter5WaveMultiplier = prevWave;
            chapter5PowerShiftMultiplier = prevShift;
            lastCapturedRawPoints = prevRaw;
        }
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
        if (chapter5OverrideActive)
        {
            lastCapturedRawPoints = rawPoints;
            float effectiveMax = Mathf.Max(maxPoints, LastAutumnConcealment.ScenarioThreatPointsCap);
            float scaled = rawPoints * Chapter5WhiteoutConcealmentMult * chapter5WaveMultiplier * chapter5PowerShiftMultiplier;
            return Mathf.Clamp(scaled, minPoints, effectiveMax);
        }

        if (!ScenPart_LastAutumn.IsEnabled)
            return Mathf.Clamp(rawPoints, minPoints, maxPoints);

        float scenarioMax = Mathf.Max(maxPoints, LastAutumnConcealment.ScenarioThreatPointsCap);
        float scaledPoints = rawPoints;
        if (target is Map { IsPlayerHome: true })
        {
            LastAutumnConcealment tracker = Current.Game?.GetComponent<LastAutumnConcealment>();
            if (tracker != null)
                scaledPoints *= tracker.ThreatPointsMultiplier;
        }

        return Mathf.Clamp(scaledPoints, minPoints, scenarioMax);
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

    [DebugAction(Category, "Set concealment to 100%", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode SetConcealmentMax()
    {
        return new DebugActionNode
        {
            action = () => SetToBound(max: true),
            labelGetter = () => "LastAutumn_DevSetConcealmentMax".Translate()
        };
    }

    [DebugAction(Category, "Set concealment to 0%", allowedGameStates = AllowedGameStates.Playing)]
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

        tracker.SetConcealment(max ? 1f : 0f);
        NotifyStatus(tracker);
    }

    private static void NotifyStatus(LastAutumnConcealment tracker)
    {
        Messages.Message("LastAutumn_DevConcealmentStatus".Translate(
                tracker.Concealment.ToStringPercent("F1"),
                tracker.EquilibriumConcealment.ToStringPercent("F1"),
                tracker.ThreatPointsMultiplier.ToStringPercent("F0")),
            MessageTypeDefOf.TaskCompletion, historical: false);
    }
}
