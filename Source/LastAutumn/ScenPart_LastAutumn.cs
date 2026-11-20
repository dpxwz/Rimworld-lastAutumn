using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class ScenPart_LastAutumn : ScenPart
{
    internal static bool IsEnabled
    {
        get
        {
            foreach (ScenPart part in Find.Scenario.AllParts)
            {
                if (part is ScenPart_LastAutumn)
                    return true;
            }
            return false;
        }
    }

    public override void PostGameStart()
    {
        Current.Game.GetComponent<LastAutumnCampaign>().StartCampaign(Find.CurrentMap);
    }
}
