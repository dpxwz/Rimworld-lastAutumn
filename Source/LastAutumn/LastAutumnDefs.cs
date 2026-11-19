using RimWorld;
using Verse;

namespace LastAutumn;

[DefOf]
public static class LastAutumnDefs
{
    public static ThingDef LastAutumn_EnergyTower;
    public static ThingDef LastAutumn_Coal;
    public static ThingDef LastAutumn_ManualCoalDrill;
    public static ThingDef LastAutumn_GearedCoalDrill;
    public static JobDef LastAutumn_OperateCoalDrill;
    public static ChapterDef LastAutumn_Chapter1;

    static LastAutumnDefs()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(LastAutumnDefs));
    }
}
