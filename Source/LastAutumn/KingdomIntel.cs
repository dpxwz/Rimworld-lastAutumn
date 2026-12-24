using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompProperties_UseEffectReadKingdomIntel : CompProperties_UseEffect
{
    public int intelPoints = 10;

    public CompProperties_UseEffectReadKingdomIntel()
    {
        compClass = typeof(CompUseEffect_ReadKingdomIntel);
    }

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (string error in base.ConfigErrors(parentDef))
            yield return error;

        if (intelPoints <= 0)
            yield return "CompProperties_UseEffectReadKingdomIntel requires intelPoints > 0.";
    }
}

public sealed class CompUseEffect_ReadKingdomIntel : CompUseEffect
{
    private CompProperties_UseEffectReadKingdomIntel Props =>
        (CompProperties_UseEffectReadKingdomIntel)props;

    public override AcceptanceReport CanBeUsedBy(Pawn p)
    {
        if (Current.Game?.GetComponent<LastAutumnRebelIntel>() == null)
            return false;

        return base.CanBeUsedBy(p);
    }

    public override void DoEffect(Pawn usedBy)
    {
        base.DoEffect(usedBy);

        LastAutumnRebelIntel intel = Current.Game?.GetComponent<LastAutumnRebelIntel>();
        if (intel == null)
            return;

        intel.AddRebelIntel(Props.intelPoints);
        bool secret = parent.def == LastAutumnDefs.LastAutumn_KingdomIntelTopSecret;
        bool military = parent.def == LastAutumnDefs.LastAutumn_KingdomIntelEncrypted;
        intel.ReadDocument(secret ? "Secret" : military ? "Military" : "Common", secret ? 4 : military ? 2 : 1);

        Messages.Message(
            "LastAutumn_KingdomIntelReadMessage".Translate(
                usedBy.LabelShortCap,
                parent.LabelNoCount,
                Props.intelPoints,
                intel.RebelIntel),
            usedBy,
            MessageTypeDefOf.PositiveEvent);
    }
}
