using LudeonTK;
using RimWorld;
using Verse;

namespace LastAutumn;

internal static class WorldTemperatureDebugActions
{
    private const string Category = "The Last Autumn";
    private const int Step = 10;

    [DebugAction(Category, "Raise global temperature by 10 °C", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode RaiseGlobalTemperature()
    {
        return new DebugActionNode
        {
            action = () => AdjustGlobalTemperature(Step),
            labelGetter = () => "LastAutumn_DevRaiseGlobalTemperature".Translate()
        };
    }

    [DebugAction(Category, "Lower global temperature by 10 °C", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode LowerGlobalTemperature()
    {
        return new DebugActionNode
        {
            action = () => AdjustGlobalTemperature(-Step),
            labelGetter = () => "LastAutumn_DevLowerGlobalTemperature".Translate()
        };
    }

    private static void AdjustGlobalTemperature(int change)
    {
        IceAgeClimate climate = Current.Game?.GetComponent<IceAgeClimate>();
        if (climate == null)
            return;

        climate.AdjustTemperatureForDebug(change);
        Messages.Message("LastAutumn_DevGlobalTemperatureOffset".Translate(climate.TemperatureOffset.ToString("+0;-0;0")),
            MessageTypeDefOf.TaskCompletion, historical: false);
    }
}
