using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class CompProperties_HandWarmerBelt : CompProperties_ApparelReloadable
{
    public bool startEmpty = true;
    public HediffDef hediffDef;

    public CompProperties_HandWarmerBelt()
    {
        compClass = typeof(CompHandWarmerBelt);
    }

    public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
    {
        foreach (string error in base.ConfigErrors(parentDef))
            yield return error;

        if (hediffDef == null)
            yield return "CompProperties_HandWarmerBelt requires hediffDef to be set.";
    }
}

public sealed class CompHandWarmerBelt : CompApparelReloadable
{
    public new CompProperties_HandWarmerBelt Props => (CompProperties_HandWarmerBelt)props;

    public override void PostPostMake()
    {
        base.PostPostMake();
        if (Props.startEmpty)
            remainingCharges = 0;
    }

    public override bool CanBeUsed(out string reason)
    {
        if (!base.CanBeUsed(out reason))
            return false;

        Pawn wearer = Wearer;
        if (wearer == null || wearer.Dead || wearer.health == null)
        {
            reason = "";
            return false;
        }

        return true;
    }
}

public sealed class Verb_UseHandWarmerBelt : Verb
{
    protected override bool TryCastShot()
    {
        Pawn wearer = CasterPawn;
        CompHandWarmerBelt beltComp = ReloadableCompSource as CompHandWarmerBelt;
        if (wearer == null || wearer.Dead || wearer.health == null || beltComp == null)
            return false;

        if (!beltComp.CanBeUsed(out _))
            return false;

        HediffDef warmthDef = beltComp.Props.hediffDef
            ?? LastAutumnDefs.LastAutumn_HandWarmerWarmth
            ?? DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_HandWarmerWarmth");
        if (warmthDef == null)
            return false;

        // Matches CompUseEffect_AddHediff on LastAutumn_HandWarmer:
        // applies LastAutumn_HandWarmerWarmth or merges to refresh its 12-hour duration.
        wearer.health.AddHediff(warmthDef);
        beltComp.UsedOnce();
        return true;
    }

    public override void DrawHighlight(LocalTargetInfo target)
    {
        // Self-cast utility verb has no target radius ring.
    }
}
