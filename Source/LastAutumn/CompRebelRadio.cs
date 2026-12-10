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

        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_RebelRadioOpen".Translate(),
            defaultDesc = "LastAutumn_RebelRadioOpenDesc".Translate(),
            icon = parent.def.uiIcon,
            alsoClickIfOtherInGroupClicked = false,
            action = OpenComms
        };
        if (KingdomCommissarUtility.AreCommissarsPresent(parent.Map))
            command.Disable("LastAutumn_RebelRadioBlockedByCommissars".Translate());
        yield return command;
    }

    internal void OpenComms()
    {
        if (!parent.Spawned)
            return;

        if (KingdomCommissarUtility.AreCommissarsPresent(parent.Map))
        {
            Messages.Message("LastAutumn_RebelRadioBlockedByCommissars".Translate(),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Find.WindowStack.Add(new Dialog_RebelRadio(this));
    }
}
