using System;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch]
internal static class GlobalHeatOutput
{
    internal const float HeatOutputMultiplier = 0.25f;

    private static Game cachedGame;
    private static Scenario cachedScenario;
    private static bool cachedScenarioEnabled;

    private static Func<CompProperties, bool> hasFixedProxyHeatOutcome;
    private static bool proxyHeatDynamicPatched;

    static GlobalHeatOutput()
    {
        var harmony = new Harmony("alan.lastautumn");
        harmony.CreateClassProcessor(typeof(GlobalHeatOutput)).Patch();
        PatchProxyHeat(harmony);
    }

    internal static bool IsActive
    {
        get
        {
            Game game = Current.Game;
            Scenario scenario = game?.Scenario;
            if (scenario == null)
                return false;

            if (Current.ProgramState != ProgramState.Playing)
                return ScenPart_LastAutumn.IsEnabled;

            if (!ReferenceEquals(game, cachedGame) || !ReferenceEquals(scenario, cachedScenario))
            {
                cachedGame = game;
                cachedScenario = scenario;
                cachedScenarioEnabled = ScenPart_LastAutumn.IsEnabled;
            }

            return cachedScenarioEnabled;
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GenTemperature), nameof(GenTemperature.ControlTemperatureTempChange))]
    private static void ControlTemperatureTempChangePrefix(ref float energyLimit)
    {
        if (energyLimit > 0f && IsActive)
            energyLimit *= HeatOutputMultiplier;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(Room), nameof(Room.PushHeat))]
    private static void RoomPushHeatPrefix(ref float energy)
    {
        if (energy > 0f && IsActive)
            energy *= HeatOutputMultiplier;
    }

    private static void PatchProxyHeat(Harmony harmony)
    {
        Type compType = AccessTools.TypeByName("ProxyHeat.CompTemperatureSource");
        if (compType == null)
            return;

        MethodInfo outcomeGetter = AccessTools.PropertyGetter(compType, "TemperatureOutcome");
        if (outcomeGetter == null)
            return;

        Type propsType = AccessTools.TypeByName("ProxyHeat.CompProperties_TemperatureSource");
        if (propsType != null)
            hasFixedProxyHeatOutcome = CreateHasFixedTempOutcomeAccessor(propsType);

        Type patchesType = AccessTools.TypeByName("ProxyHeat.HarmonyPatches");
        MethodInfo registerMethod = patchesType == null
            ? null
            : AccessTools.Method(patchesType, "RegisterRoomTemperatureChange");
        if (registerMethod != null && hasFixedProxyHeatOutcome != null)
        {
            ParameterInfo[] parameters = registerMethod.GetParameters();
            if (parameters.Length == 4 && parameters[3].ParameterType == typeof(float))
            {
                harmony.Patch(
                    registerMethod,
                    prefix: new HarmonyMethod(typeof(GlobalHeatOutput), nameof(ProxyHeatRegisterRoomTempChangePrefix)));
                proxyHeatDynamicPatched = true;
            }
        }

        harmony.Patch(
            outcomeGetter,
            postfix: new HarmonyMethod(typeof(GlobalHeatOutput), nameof(ProxyHeatTemperatureOutcomePostfix)));
    }

    private static Func<CompProperties, bool> CreateHasFixedTempOutcomeAccessor(Type propsType)
    {
        FieldInfo tempOutcomeField = AccessTools.Field(propsType, "tempOutcome");
        if (tempOutcomeField == null || tempOutcomeField.FieldType != typeof(float?))
            return null;

        ParameterExpression param = Expression.Parameter(typeof(CompProperties), "props");
        UnaryExpression cast = Expression.TypeAs(param, propsType);
        BinaryExpression notNull = Expression.NotEqual(cast, Expression.Constant(null, propsType));
        MemberExpression field = Expression.Field(cast, tempOutcomeField);
        MemberExpression hasValue = Expression.Property(field, nameof(Nullable<float>.HasValue));
        BinaryExpression body = Expression.AndAlso(notNull, hasValue);
        return Expression.Lambda<Func<CompProperties, bool>>(body, param).Compile();
    }

    private static void ProxyHeatRegisterRoomTempChangePrefix(ref float __3)
    {
        if (__3 > 0f && IsActive)
            __3 *= HeatOutputMultiplier;
    }

    private static void ProxyHeatTemperatureOutcomePostfix(ThingComp __instance, ref float __result)
    {
        if (__result <= 0f || !IsActive)
            return;

        if (!proxyHeatDynamicPatched || hasFixedProxyHeatOutcome(__instance.props))
            __result *= HeatOutputMultiplier;
    }
}
