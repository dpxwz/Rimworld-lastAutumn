using CutsceneFramework;
using LudeonTK;
using Verse;

namespace LastAutumn;

internal static class Chapter2IntroCutscene
{
    internal const string DefName = "LastAutumn_Chapter2Intro";

    internal static bool Play(Building_EnergyTower tower)
    {
        int contractDay = ChapterIntroBriefingUtility.GetContractDay();
        string[] radioLines =
        {
            "LastAutumn_Ch2Intro_AC_Line1".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line2".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line3".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line4".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line5".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line6".Translate().ToString(),
            "LastAutumn_Ch2Intro_AC_Line7".Translate().ToString()
        };

        return ChapterIntroBriefingUtility.Play(
            tower,
            DefName,
            "chapter 2 intro",
            "LastAutumn_Ch2Intro_PW_Heading".Translate().ToString(),
            "LastAutumn_Ch1Intro_PW_Project".Translate().ToString(),
            "LastAutumn_Ch2Intro_PW_ContractDay".Translate(contractDay).ToString(),
            "LastAutumn_Ch1Intro_AC_Speaker".Translate().ToString(),
            AceCombatSubtitleColor.Green,
            radioLines);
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
