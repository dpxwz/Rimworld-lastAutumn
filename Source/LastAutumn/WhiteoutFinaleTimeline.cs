namespace LastAutumn;

internal enum WhiteoutFinaleStage
{
    NotScheduled = 0,
    Preparing = 1,
    Active = 2,
    Survived = 3,
    SiteLost = 4
}

// The caller persists the stage and the absolute game-tick deadline. No dependency on
// map ticking or wall-clock time; reopening a save cannot reset the countdown.
internal static class WhiteoutFinaleTimeline
{
    internal static WhiteoutFinaleStage Next(
        WhiteoutFinaleStage stage, int now, int deadline, bool siteAvailable,
        bool colonistsPresent, bool blockingWhiteout, bool finaleConditionActive)
    {
        switch (stage)
        {
            case WhiteoutFinaleStage.NotScheduled:
                return siteAvailable && colonistsPresent ? WhiteoutFinaleStage.Preparing : stage;
            case WhiteoutFinaleStage.Preparing:
                return now >= deadline && siteAvailable && colonistsPresent && !blockingWhiteout
                    ? WhiteoutFinaleStage.Active : stage;
            case WhiteoutFinaleStage.Active:
                if (!siteAvailable)
                    return WhiteoutFinaleStage.SiteLost;
                if (now < deadline || finaleConditionActive)
                    return stage;
                return colonistsPresent ? WhiteoutFinaleStage.Survived : WhiteoutFinaleStage.SiteLost;
            default:
                return stage;
        }
    }
}
