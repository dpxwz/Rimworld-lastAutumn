using LudeonTK;
using RimWorld;
using Verse;

namespace LastAutumn;

internal static class IceAgeDebugActions
{
    private const string Category = "The Last Autumn";
    private const int Step = 10;

    [DebugAction(Category, "Advance Ice Age by 10%", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode AdvanceIceAge()
    {
        return new DebugActionNode
        {
            action = () => AdjustIceAge(Step),
            labelGetter = () => "LastAutumn_DevAdvanceIceAge".Translate()
        };
    }

    [DebugAction(Category, "Rewind Ice Age by 10%", allowedGameStates = AllowedGameStates.Playing)]
    private static DebugActionNode RewindIceAge()
    {
        return new DebugActionNode
        {
            action = () => AdjustIceAge(-Step),
            labelGetter = () => "LastAutumn_DevRewindIceAge".Translate()
        };
    }

    private static void AdjustIceAge(int change)
    {
        IceAgeClimate climate = Current.Game?.GetComponent<IceAgeClimate>();
        if (climate == null || !GameCondition_IceAge.IsActiveOn(Find.CurrentMap))
            return;

        climate.AdjustProgressForDebug(change);
        Messages.Message("LastAutumn_DevIceAgeProgress".Translate(climate.ProgressPercent),
            MessageTypeDefOf.TaskCompletion, historical: false);
    }
}
