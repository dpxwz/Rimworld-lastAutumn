using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(MapTemperature), nameof(MapTemperature.OutdoorTemp), MethodType.Getter)]
internal static class MapTemperatureDebugActions
{
    private const string Category = "The Last Autumn";
    private const float Step = 10f;

    static MapTemperatureDebugActions()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(MapTemperatureDebugActions)).Patch();
    }

    [DebugAction(Category, "Raise map temperature by 10 °C", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static DebugActionNode RaiseMapTemperature()
    {
        return new DebugActionNode
        {
            action = () => AdjustCurrentMap(Step),
            labelGetter = () => "LastAutumn_DevRaiseMapTemperature".Translate()
        };
    }

    [DebugAction(Category, "Lower map temperature by 10 °C", allowedGameStates = AllowedGameStates.PlayingOnMap)]
    private static DebugActionNode LowerMapTemperature()
    {
        return new DebugActionNode
        {
            action = () => AdjustCurrentMap(-Step),
            labelGetter = () => "LastAutumn_DevLowerMapTemperature".Translate()
        };
    }

    private static void AdjustCurrentMap(float change)
    {
        MapTemperatureOffset temperature = Find.CurrentMap?.GetComponent<MapTemperatureOffset>();
        if (temperature == null)
            return;

        temperature.Adjust(change);
        Messages.Message("LastAutumn_DevMapTemperatureOffset".Translate(temperature.Offset.ToString("+0;-0;0")),
            MessageTypeDefOf.TaskCompletion, historical: false);
    }

    private static void Postfix(Map ___map, ref float __result)
    {
        __result += ___map.GetComponent<MapTemperatureOffset>()?.Offset ?? 0f;
    }
}
