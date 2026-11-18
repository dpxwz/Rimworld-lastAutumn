using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class ScenPart_LastAutumn : ScenPart
{
    public override void PostGameStart()
    {
        Current.Game.GetComponent<LastAutumnCampaign>().StartCampaign(Find.CurrentMap);
    }
}
