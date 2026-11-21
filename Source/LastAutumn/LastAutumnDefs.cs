using RimWorld;
using Verse;

namespace LastAutumn;

[DefOf]
public static class LastAutumnDefs
{
    public static ThingDef LastAutumn_EnergyTower;
    public static ThingDef LastAutumn_EnergyTowerUpgradeRig;
    public static ThingDef LastAutumn_EnergyTowerUpgradeBoiler;
    public static JobDef LastAutumn_UpgradeEnergyTower;
    public static ThingDef LastAutumn_InsulatedWall;
    public static ThingDef LastAutumn_Coal;
    public static ThingDef LastAutumn_PrefabricatedMaterial;
    public static ThingDef LastAutumn_EnergyTowerBlueprintFrame;
    public static ThingDef LastAutumn_ManualCoalDrill;
    public static ThingDef LastAutumn_GearedCoalDrill;
    public static JobDef LastAutumn_OperateCoalDrill;
    public static ThingDef LastAutumn_ReportFile;
    public static JobDef LastAutumn_ProcessReport;
    public static JobDef LastAutumn_TalkToSurveyor;
    public static HistoryEventDef LastAutumn_OverduePaperwork;
    public static HistoryEventDef LastAutumn_OverdueCoverProject;
    public static HistoryEventDef LastAutumn_OverdueSupplyRecovery;
    public static ChapterDef LastAutumn_Chapter1;
    public static ChapterDef LastAutumn_Chapter5;
    public static HediffDef LastAutumn_HowlingWind;
    public static GameConditionDef LastAutumn_IceAge;
    public static GameConditionDef LastAutumn_Concealment;
    public static GameConditionDef LastAutumn_CommsTowerCollapse;
    public static QuestScriptDef LastAutumn_MineralProspecting;
    public static SitePartDef LastAutumn_LostConvoy;
    public static IncidentDef LastAutumn_LostSurveyors;
    public static FactionDef Rakinia;
    public static PawnKindDef RatkinRefugeeNoble;
    public static PawnKindDef RatkinMerchant;
    public static ThingDef RawRice;

    static LastAutumnDefs()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(LastAutumnDefs));
    }
}
