using RimWorld;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private const string FinaleConditionName = "LastAutumn_FinalWhiteout";

    internal string GetWhiteoutInspectStatus(Building_EnergyTower building)
    {
        if (building != tower || currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            finaleStage == WhiteoutFinaleStage.NotScheduled)
            return null;

        int now = Find.TickManager.TicksGame;
        return finaleStage switch
        {
            WhiteoutFinaleStage.Preparing when now < finaleDeadline =>
                "LastAutumn_FinaleInspectPreparing".Translate((finaleDeadline - now).ToStringTicksToPeriod()).RawText,
            WhiteoutFinaleStage.Preparing => "LastAutumn_FinaleInspectImminent".Translate().RawText,
            WhiteoutFinaleStage.Active when now < finaleDeadline =>
                "LastAutumn_FinaleInspectActive".Translate((finaleDeadline - now).ToStringTicksToPeriod()).RawText,
            WhiteoutFinaleStage.Active => "LastAutumn_FinaleInspectEasing".Translate().RawText,
            WhiteoutFinaleStage.Survived => "LastAutumn_FinaleInspectSurvived".Translate().RawText,
            WhiteoutFinaleStage.SiteLost => "LastAutumn_FinaleInspectSiteLost".Translate().RawText,
            _ => null
        };
    }

    private void TickWhiteoutFinale()
    {
        if (!ScenPart_LastAutumn.IsEnabled || currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            finaleStage is WhiteoutFinaleStage.Survived or WhiteoutFinaleStage.SiteLost)
            return;

        int now = Find.TickManager.TicksGame;
        if (now % FinaleCheckInterval != 0)
            return;

        GameConditionDef finaleDef = DefDatabase<GameConditionDef>.GetNamedSilentFail(FinaleConditionName);
        if (finaleDef == null)
            return;

        Map map = tower?.Spawned == true ? tower.Map : null;
        bool siteAvailable = map != null && map.IsPlayerHome &&
            !GameCondition.MapExcludedByFilter(finaleDef, map);
        bool colonistsPresent = siteAvailable && map.mapPawns.FreeColonistsSpawnedCount > 0;
        bool finaleActive = siteAvailable && map.gameConditionManager.ConditionIsActive(finaleDef);
        bool otherWhiteout = siteAvailable && !finaleActive &&
            map.gameConditionManager.GetActiveCondition<GameCondition_Whiteout>() != null;
        WhiteoutFinaleStage next = WhiteoutFinaleTimeline.Next(
            finaleStage, now, finaleDeadline, siteAvailable, colonistsPresent,
            otherWhiteout || finaleActive, finaleActive);

        if (next == finaleStage)
            return;

        LookTargets target = siteAvailable ? new LookTargets(tower) : LookTargets.Invalid;
        switch (next)
        {
            case WhiteoutFinaleStage.Preparing:
                finaleDeadline = now + FinalePreparationDays * GenDate.TicksPerDay;
                Find.LetterStack.ReceiveLetter(
                    "LastAutumn_FinaleWatchLabel".Translate(),
                    "LastAutumn_FinaleWatchText".Translate(FinalePreparationDays, FinaleStormDays),
                    LetterDefOf.ThreatBig, target);
                break;
            case WhiteoutFinaleStage.Active:
                int duration = FinaleStormDays * GenDate.TicksPerDay;
                GameCondition condition = GameConditionMaker.MakeCondition(finaleDef, duration);
                map.gameConditionManager.RegisterCondition(condition);
                finaleDeadline = now + duration;
                Find.LetterStack.ReceiveLetter(
                    "LastAutumn_FinaleArrivalLabel".Translate(),
                    "LastAutumn_FinaleArrivalText".Translate(FinaleStormDays),
                    LetterDefOf.ThreatBig, target);
                break;
            case WhiteoutFinaleStage.Survived:
                Find.LetterStack.ReceiveLetter(
                    "LastAutumn_FinaleSurvivedLabel".Translate(),
                    "LastAutumn_FinaleSurvivedText".Translate(),
                    LetterDefOf.PositiveEvent, target);
                break;
            case WhiteoutFinaleStage.SiteLost:
                Find.LetterStack.ReceiveLetter(
                    "LastAutumn_FinaleSiteLostLabel".Translate(),
                    "LastAutumn_FinaleSiteLostText".Translate(),
                    LetterDefOf.NegativeEvent, target);
                break;
        }

        finaleStage = next;
    }
}
