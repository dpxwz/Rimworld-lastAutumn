using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
internal static class RefugeeApparel
{
    private const string KnightsTag = "LastAutumn_RatkinKnights";

    static RefugeeApparel()
    {
        // Knights+ shares RK_Worker with civilian clothing. Keep those tags usable by other pawn kinds.
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
        {
            if (def.IsApparel && IsKnightsApparel(def))
                def.apparel.tags.Add(KnightsTag);
        }

        foreach (var kind in new[] { LastAutumnDefs.RatkinRefugeeCivilian, LastAutumnDefs.RatkinRefugeeNoble })
            (kind.apparelDisallowTags ??= new List<string>()).Add(KnightsTag);
    }

    private static bool IsKnightsApparel(ThingDef def) =>
        string.Equals(def.modContentPack?.PackageIdPlayerFacing, "RKK.RatKnights.Core", StringComparison.OrdinalIgnoreCase);

    internal static Pawn FinishGeneration(Pawn pawn)
    {
        if (pawn?.apparel == null)
            return pawn;

        // Extra gear granted after the random outfit roll can bypass apparelDisallowTags.
        var worn = pawn.apparel.WornApparel;
        for (int i = worn.Count - 1; i >= 0; i--)
        {
            if (IsKnightsApparel(worn[i].def))
                worn[i].Destroy();
        }

        if (pawn.story?.traits?.HasTrait(TraitDefOf.Nudist) == true ||
            (pawn.apparel.BodyPartGroupIsCovered(BodyPartGroupDefOf.Torso) &&
             pawn.apparel.BodyPartGroupIsCovered(BodyPartGroupDefOf.Legs, a => !a.def.apparel.legsNakedUnlessCoveredBySomethingElse)))
            return pawn;

        string outfit = pawn.DevelopmentalStage.Child() ? "RK_ApronSkirtChildren" :
            pawn.kindDef == LastAutumnDefs.RatkinRefugeeNoble ? "RK_FlatColorCoat" : "RK_ApronSkirt";
        var apparel = (Apparel)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(outfit), ThingDefOf.Cloth);
        PawnGenerator.PostProcessGeneratedGear(apparel, pawn);
        pawn.apparel.Wear(apparel, dropReplacedApparel: false);
        PawnApparelGenerator.PostProcessApparel(apparel, pawn);
        return pawn;
    }
}
