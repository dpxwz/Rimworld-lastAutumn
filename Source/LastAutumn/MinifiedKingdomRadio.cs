using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class MinifiedKingdomRadio : MinifiedThing
{
    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        // The install blueprint takes out the radio before destroying the empty crate.
        if (InnerThing == null)
            base.Destroy(mode);
    }
}
