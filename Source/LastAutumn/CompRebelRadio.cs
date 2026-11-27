using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompRebelRadio : ThingComp
{
    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (!parent.Spawned)
            yield break;

        yield return new Command_Action
        {
            defaultLabel = "LastAutumn_RebelRadioOpen".Translate(),
            defaultDesc = "LastAutumn_RebelRadioOpenDesc".Translate(),
            icon = parent.def.uiIcon,
            alsoClickIfOtherInGroupClicked = false,
            action = OpenComms
        };
    }

    internal void OpenComms()
    {
        if (!parent.Spawned)
            return;

        Find.WindowStack.Add(new Dialog_RebelRadio(this));
    }
}
