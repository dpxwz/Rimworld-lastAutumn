using RimWorld;
using Verse;

namespace LastAutumn;

[DefOf]
public static class LastAutumnDefs
{
    public static ThingDef LastAutumn_EnergyTower;
    public static ChapterDef LastAutumn_Chapter1;

    static LastAutumnDefs()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(LastAutumnDefs));
    }
}
