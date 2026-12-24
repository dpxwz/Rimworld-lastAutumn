using RimWorld;
using Verse;
using Verse.AI;

namespace LastAutumn;

[DefOf]
public static class LastAutumnDefs
{
    public static ThingDef LastAutumn_IlluminationFlare;
    public static FleckDef LastAutumn_FlareSmoke;
    public static ThingDef LastAutumn_EnergyTower;
    public static ThingDef LastAutumn_EnergyTowerUpgradeRig;
    public static ThingDef LastAutumn_EnergyTowerUpgradeBoiler;
    public static ThingDef LastAutumn_EnergyTowerUpgradeCore;
    public static JobDef LastAutumn_UpgradeEnergyTower;
    public static JobDef LastAutumn_MaintainEnergyTower;
    public static JobDef LastAutumn_DisableTowerRemoteControl;
    public static QuestScriptDef LastAutumn_Project141Recovery;
    public static QuestScriptDef LastAutumn_Project141RecoveryA2;
    public static QuestScriptDef LastAutumn_Project141RecoveryB;
    public static QuestScriptDef LastAutumn_Project141RecoveryC;
    public static PawnKindDef LastAutumn_DefectingEngineer;
    public static WorldObjectDef LastAutumn_Project141Site;
    public static SitePartDef LastAutumn_Project141Ruins;
    public static PrefabDef LastAutumn_Project141RuinsPrefab;
    public static PrefabDef LastAutumn_SnowpiercerPrefab;
    public static PrefabDef LastAutumn_SnowpiercerDecoyPrefab;
    public static PrefabDef LastAutumn_BorderWeatherStationPrefab;
    public static PrefabDef LastAutumn_TransferStationPrefab;
    public static PrefabDef LastAutumn_Project144Prefab;
    public static PrefabDef LastAutumn_LostConvoyPrefab;
    public static ThingDef LastAutumn_DamagedEnergyTower;
    public static JobDef LastAutumn_ExtractBoilerBlueprint;
    public static JobDef LastAutumn_TalkToProject141Negotiator;
    public static JobDef LastAutumn_ExtractDefectingEngineer;
    public static JobDef LastAutumn_Project141CarryEngineerOut;
    public static DutyDef LastAutumn_Project141Guard;
    public static DutyDef LastAutumn_Project141WaitForExtraction;
    public static DutyDef LastAutumn_Project141Negotiate;
    public static DutyDef LastAutumn_Project141EscortExit;
    public static DutyDef LastAutumn_Project141ThreeWayFight;
    public static HistoryEventDef LastAutumn_Project141RefusedRebels;
    public static HistoryEventDef LastAutumn_Project141HandedToRebels;
    public static ThingDef LastAutumn_InsulatedWall;
    public static ThingDef LastAutumn_Coal;
    public static ThingDef LastAutumn_PrefabricatedMaterial;
    [MayRequireRoyalty]
    public static ResearchProjectDef LastAutumn_PrefabricatedMaterialResearch;
    [MayRequireRoyalty]
    public static ResearchProjectDef LastAutumn_GuerrillaExperimentalUniforms;
    [MayRequireRoyalty]
    public static ResearchProjectDef LastAutumn_EnergyTowerDecoderResearch;
    public static ThingDef LastAutumn_EnergyTowerDecoder;
    public static ThingDef LastAutumn_RatkinGuerrillaStealthCoat;
    public static AbilityDef LastAutumn_CicadaShell;
    public static HediffDef LastAutumn_CicadaShellCloak;
    public static ThingDef LastAutumn_StealthDecoy;
    public static ThingDef LastAutumn_EnergyTowerBlueprintFrame;
    public static ThingDef LastAutumn_EnergyTowerBlueprintBoiler;
    public static ThingDef LastAutumn_EnergyTowerBlueprintCore;
    public static ThingDef LastAutumn_EnergyTowerBlueprintComplete;
    public static ThingDef LastAutumn_EnergyTowerCore;
    public static ThingDef LastAutumn_PersonnelRoster;
    public static ThingDef LastAutumn_ForgedReroutingOrder;
    public static ThingDef LastAutumn_SteamHub;
    public static ThingDef LastAutumn_OverloadedSteamHub;
    public static QuestScriptDef LastAutumn_RoyalHearingThreeSeals;
    public static QuestScriptDef LastAutumn_RoyalHearingInterior;
    public static QuestScriptDef LastAutumn_RoyalHearingInspectorate;
    public static QuestScriptDef LastAutumn_RoyalHearingEngineering;
    public static ThingDef LastAutumn_CastRadiatorSmall;
    public static ThingDef LastAutumn_HeatingPipe;
    public static FleckDef LastAutumn_Fleck_PipeRuptureSteam;
    public static ThingDef LastAutumn_OutpostKingdomRadio;
    public static JobDef LastAutumn_TalkToStationOfficer;
    public static QuestScriptDef LastAutumn_SwitchThePrince;
    public static QuestScriptDef LastAutumn_GhostParcel;
    public static QuestScriptDef LastAutumn_GrayAccomplice;
    public static QuestScriptDef LastAutumn_BlindSpotRelay;
    public static QuestScriptDef LastAutumn_KingdomOutpostRaid;
    public static SitePartDef LastAutumn_KingdomOutpost;
    public static QuestScriptDef LastAutumn_KingdomConvoyRaid;
    public static SitePartDef LastAutumn_KingdomConvoy;
    public static QuestScriptDef LastAutumn_WhoIsTheMole;
    public static QuestScriptDef LastAutumn_AcademyInterns;
    public static JobDef LastAutumn_MoleRecordChannel;
    public static JobDef LastAutumn_MoleMapPipes;
    public static JobDef LastAutumn_MoleInspectResearch;
    public static JobDef LastAutumn_MoleSabotageWeapon;
    public static HistoryEventDef LastAutumn_MoleEscapedWithIntel;
    public static WorldObjectDef LastAutumn_TransferStationSite;
    public static SitePartDef LastAutumn_TransferStation;
    public static WorldObjectDef LastAutumn_BorderWeatherStationSite;
    public static SitePartDef LastAutumn_BorderWeatherStation;
    public static ThingDef LastAutumn_WeatherMonitoringDevice;
    public static JobDef LastAutumn_InstallSignalRelay;
    public static DutyDef LastAutumn_StationPatrol;
    public static DutyDef LastAutumn_StationKidnap;
    public static DutyDef LastAutumn_StationCallSupport;
    public static DutyDef LastAutumn_StationCombat;
    public static DutyDef LastAutumn_WeatherStationPatrol;
    public static DutyDef LastAutumn_WeatherStationCombat;
    public static DutyDef LastAutumn_WeatherStationFlee;
    public static HistoryEventDef LastAutumn_TransferStationTrespass;
    public static HistoryEventDef LastAutumn_TransferStationCaughtTampering;
    public static HistoryEventDef LastAutumn_TransferStationOpenCrateSpotted;
    public static HistoryEventDef LastAutumn_TransferStationForgedOrderRejected;
    public static HistoryEventDef LastAutumn_TransferStationCalledSupport;
    public static HistoryEventDef LastAutumn_TransferStationGuardEscaped;
    public static HistoryEventDef LastAutumn_SwitchThePrinceRosterDelivered;
    public static HistoryEventDef LastAutumn_SwitchThePrinceRosterMissing;
    public static HistoryEventDef LastAutumn_WeatherStationTrespassWarning;
    public static HistoryEventDef LastAutumn_WeatherStationCaughtTampering;
    public static HistoryEventDef LastAutumn_WeatherStationCommissariatEscaped;
    public static HistoryEventDef LastAutumn_GhostParcelFailed;
    public static HistoryEventDef LastAutumn_GrayAccompliceFailed;
    public static HistoryEventDef LastAutumn_GrayAccompliceExpired;
    public static HistoryEventDef LastAutumn_BlindSpotRelayFailed;
    public static ThingDef LastAutumn_ManualCoalDrill;
    public static ThingDef LastAutumn_GearedCoalDrill;
    public static JobDef LastAutumn_OperateCoalDrill;
    public static ThingDef LastAutumn_ReportFile;
    public static ThingDef LastAutumn_WeatherProbe;
    public static ThingDef LastAutumn_HighPowerCommsTower;
    public static ThingDef LastAutumn_RebelRadio;
    public static JobDef LastAutumn_ProcessReport;
    public static JobDef LastAutumn_TalkToSurveyor;
    public static JobDef LastAutumn_TalkToDeserterSearcher;
    public static JobDef LastAutumn_TalkToGrayAccompliceSearcher;
    public static JobDef LastAutumn_TalkToGhostParcelSearcher;
    public static JobDef LastAutumn_TalkToGhostParcelCourier;
    public static JobDef LastAutumn_ConfiscateContrabandCrate;
    public static JobDef LastAutumn_TalkToWinterTaxAuditor;
    public static DutyDef LastAutumn_SearchForDeserter;
    public static DutyDef LastAutumn_SearchForContraband;
    public static DutyDef LastAutumn_CaptureDeserter;
    public static DutyDef LastAutumn_CaptureGrayAccomplice;
    public static DutyDef LastAutumn_AuditWinterTax;
    public static HistoryEventDef LastAutumn_OverduePaperwork;
    public static HistoryEventDef LastAutumn_OverdueCoverProject;
    public static HistoryEventDef LastAutumn_OverdueSupplyRecovery;
    public static HistoryEventDef LastAutumn_WinterTaxLowball;
    public static HistoryEventDef LastAutumn_WinterTaxUnderreportExposed;
    public static HistoryEventDef LastAutumn_WinterTaxThreatenedAuditorEscaped;
    public static HistoryEventDef LastAutumn_WinterTaxDeclarationOverdue;
    public static HistoryEventDef LastAutumn_OverdueWinterTaxCoal;
    public static HistoryEventDef LastAutumn_WinterTaxRefusedExplanation;
    public static HistoryEventDef LastAutumn_WinterTaxCorpseOverdue;
    public static HistoryEventDef LastAutumn_WinterTaxCorpseOrganMissing;
    public static HistoryEventDef LastAutumn_WinterTaxCorpseSuspicious;
    public static HistoryEventDef LastAutumn_WinterTaxCorpseAccepted;
    public static ChapterDef LastAutumn_Chapter1;
    public static ChapterDef LastAutumn_Chapter5;
    public static HediffDef LastAutumn_HowlingWind;
    public static WeatherDef LastAutumn_Whiteout;
    public static SoundDef LastAutumn_WhiteoutAirRaidSiren;
    public static FleckDef LastAutumn_Fleck_DoorSnow;
    public static FleckDef LastAutumn_Fleck_Snowdrift;
    public static FleckDef LastAutumn_Fleck_FrostBreath;
    public static FleckDef LastAutumn_Fleck_IndoorSteam;
    public static FleckDef LastAutumn_Fleck_IndoorSteamLarge;
    public static FleckDef LastAutumn_Fleck_RadiatorSteam;
    public static GameConditionDef LastAutumn_IceAge;
    public static GameConditionDef LastAutumn_Concealment;
    public static GameConditionDef LastAutumn_CommsTowerCollapse;
    public static GameConditionDef LastAutumn_RefugeeInflux;
    public static QuestScriptDef LastAutumn_RefugeeInfluxQuest =>
        DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_RefugeeInflux");
    public static LetterDef LastAutumn_RefugeeWaveLetter;
    public static QuestScriptDef LastAutumn_MineralProspecting;
    public static QuestScriptDef LastAutumn_WeatherDetection;
    public static QuestScriptDef LastAutumn_Deserter;
    public static QuestScriptDef LastAutumn_WinterTax;
    public static QuestScriptDef LastAutumn_WinterTaxCoalDelivery;
    public static QuestScriptDef LastAutumn_WinterTaxCorpseDelivery;
    public static WorldObjectDef LastAutumn_KingdomRendezvous;
    public static WorldObjectDef LastAutumn_WinterClothingStation;
    public static WorldObjectDef LastAutumn_RefugeeCamp;
    public static SitePartDef LastAutumn_LostConvoy;
    public static IncidentDef LastAutumn_LostSurveyors;
    public static IncidentDef LastAutumn_RebelDelivery;
    public static FactionDef Rakinia;
    public static FactionDef LastAutumn_RatkinRebelArmy;
    public static PawnKindDef RatkinColonist;
    public static PawnKindDef RatkinRebel;
    public static PawnKindDef RatkinRebelElite;
    public static PawnKindDef LastAutumn_RebelXue;
    public static AbilityDef LastAutumn_XueKnockback;
    public static AbilityDef LastAutumn_XueThrow;
    public static AbilityDef LastAutumn_XueHumanShield;
    public static AbilityDef LastAutumn_XueWallJump;
    public static AbilityDef LastAutumn_XueEMPGrenade;
    public static AbilityDef LastAutumn_XueFragGrenade;
    public static AbilityDef LastAutumn_XueFlashbang;
    public static HediffDef LastAutumn_EnhancedPhysique;
    public static HediffDef LastAutumn_XueSnowVeil;
    public static HediffDef LastAutumn_XueSnowVeilPlayer;
    public static ThingDef LastAutumn_XueJumpFlyer;
    public static ThingDef LastAutumn_XueKnockbackFlyer;
    public static ThingDef RK_Dagger;
    public static PawnKindDef LastAutumn_BlizzardSniper;
    public static DutyDef LastAutumn_BlizzardSniperHarass;
    public static HediffDef LastAutumn_SniperSupplies;
    public static ThingDef LastAutumn_BlizzardSniperHood;
    public static ThingDef LastAutumn_RebelEliteSniperRifle;
    public static PawnKindDef LastAutumn_RebelSuicideBomber;
    public static ThingDef Apparel_RebelSuicideVest;
    public static HediffDef LastAutumn_RebelSuicideCharge;
    public static DamageDef LastAutumn_RebelSuicideBomb;
    public static DutyDef LastAutumn_RebelSuicideBreach;
    public static PawnKindDef RatkinRefugeeNoble;
    public static PawnKindDef RatkinRefugeeCivilian;
    public static PawnKindDef LastAutumn_RatkinAuditor;
    public static PawnKindDef LastAutumn_SafetyInspector;
    public static PawnKindDef LastAutumn_AcademyIntern;
    public static PawnKindDef LastAutumn_RatkinAgitator;
    public static PawnKindDef LastAutumn_KingdomCommissar;
    public static PawnKindDef LastAutumn_KingdomEliteCommissar;
    public static HediffDef LastAutumn_KingdomCommissarStatus;
    public static InteractionDef LastAutumn_CommissarInterrogation;
    public static HistoryEventDef LastAutumn_CommissarDied;
    public static HistoryEventDef LastAutumn_CommissarArrested;
    public static HistoryEventDef LastAutumn_KingdomRadioExchangedGoodwill;
    public static QuestScriptDef LastAutumn_KingdomCommissars;
    public static PawnKindDef Ratkin_KingHamster;
    public static QuestScriptDef LastAutumn_Refugees;
    public static ThoughtDef LastAutumn_RefusedRefugees;
    public static ThoughtDef LastAutumn_OnlyShelteredChildren;
    public static PawnKindDef RatkinMerchant;
    public static PawnKindDef RatkinSoldier;
    public static ThingDef RK_Food_Hardtack;
    public static ThingDef RK_Muffler;
    public static ThingDef RK_WoolenHat;
    public static ThingDef MealSimple;
    public static ThingDef RawRice;
    public static ThingDef LastAutumn_HandWarmer;
    public static ThingDef LastAutumn_HandWarmerBelt;
    public static HediffDef LastAutumn_HandWarmerWarmth;
    public static HediffDef LastAutumn_TravelWarmth;
    public static HediffDef LastAutumn_ColdStress;
    public static QuestScriptDef LastAutumn_Snowpiercer;
    public static QuestScriptDef LastAutumn_SnowpiercerRebel;
    public static QuestScriptDef LastAutumn_SnowpiercerIntercept;
    public static PawnKindDef LastAutumn_SnowpiercerEngineer;
    public static PawnKindDef LastAutumn_SnowpiercerWorker;
    public static WorldObjectDef LastAutumn_SnowpiercerSite;
    public static SitePartDef LastAutumn_SnowpiercerPart;
    public static WorldObjectDef LastAutumn_SnowpiercerDecoySite;
    public static SitePartDef LastAutumn_SnowpiercerDecoyPart;
    public static JobDef LastAutumn_RescueTrainPassenger;
    public static DutyDef LastAutumn_SnowpiercerShelter;
    public static DutyDef LastAutumn_SnowpiercerDefendTrain;
    public static ThingDef LastAutumn_RatkinVodka;
    public static ThingDef LastAutumn_RatkinVodkaWort;
    public static HediffDef LastAutumn_RatkinVodkaWarmth;
    public static ThingDef LastAutumn_Pervitin;
    public static HediffDef LastAutumn_PervitinHigh;
    public static QuestScriptDef LastAutumn_Project144Raid;
    public static QuestScriptDef LastAutumn_Project144Kingdom;
    public static WorldObjectDef LastAutumn_Project144Site;
    public static SitePartDef LastAutumn_Project144Part;
    public static ThingDef LastAutumn_Project144EnergyTower;
    public static ThingDef LastAutumn_DeadMansSwitch;
    public static ThingDef LastAutumn_Project144TunnelSpawner;
    public static DutyDef LastAutumn_Project144DefenderPatrol;
    public static DutyDef LastAutumn_Project144DefenderCombat;
    public static DutyDef LastAutumn_Project144RebelAssault;
    public static DutyDef LastAutumn_Project144RebelHold;
    public static DutyDef LastAutumn_Project144KingdomReinforcement;
    public static HistoryEventDef LastAutumn_Project144CaughtTampering;
    public static HistoryEventDef LastAutumn_Project144ReinforcementsTriggered;
    public static HistoryEventDef LastAutumn_Project144BetrayedRebels;
    public static HistoryEventDef LastAutumn_Project144BetrayedRebelsHostile;
    public static HistoryEventDef LastAutumn_Project144RaidSuccess;
    public static HistoryEventDef LastAutumn_Project144RaidFailed;
    public static HistoryEventDef LastAutumn_Project144KingdomSuccess;
    public static HistoryEventDef LastAutumn_Project144KingdomFailed;
    public static HistoryEventDef LastAutumn_Project144HoldFireViolated;
    public static HistoryEventDef LastAutumn_Project144FacilitySabotage;
    public static HistoryEventDef LastAutumn_Project144ExpiredPenalty;
    public static HistoryEventDef LastAutumn_RebelQuestKingdomSuspicion;
    public static HistoryEventDef LastAutumn_RebelContactCutOffHostile;
    public static ThingDef LastAutumn_Lockpick;
    public static ThingDef LastAutumn_ResearchManual;
    public static ThingDef LastAutumn_KingdomIntelCommon;
    public static ThingDef LastAutumn_KingdomIntelEncrypted;
    public static ThingDef LastAutumn_KingdomIntelTopSecret;
    public static JobDef LastAutumn_ReadKingdomIntel;
    public static ThingDef LastAutumn_SupplyCrate;
    public static JobDef LastAutumn_PickSupplyCrateLock;
    public static JobDef LastAutumn_OpenSupplyCrate;
    public static JobDef LastAutumn_CloseSupplyCrate;
    public static ThingDef LastAutumn_RatkinArmsCrate;
    public static ThingDef LastAutumn_MinifiedRatkinArmsCrate;
    public static JobDef LastAutumn_OpenRatkinArmsCrate;
    public static ThingDef LastAutumn_KingdomHeavyMortar;
    public static ThingDef LastAutumn_ArtilleryAmmoCrate;
    public static ThingDef LastAutumn_IncomingArtilleryShell;
    public static FleckDef LastAutumn_ArtilleryShellSmoke;
    public static WorldObjectDef LastAutumn_KingdomArtillerySite;
    public static SitePartDef LastAutumn_KingdomArtilleryPart;
    public static PrefabDef LastAutumn_KingdomArtilleryBatteryPrefab;
    public static DutyDef LastAutumn_ArtilleryGunnerDefend;
    public static DutyDef LastAutumn_ArtilleryGuardDefend;
    public static ThingDef LastAutumn_SubterraneanTunnelSpawner;
    public static WorldObjectDef LastAutumn_DecoderBlueprintVaultSite;
    public static SitePartDef LastAutumn_DecoderBlueprintVault;
    public static PrefabDef LastAutumn_DecoderVaultPrefab;
    public static ThingDef LastAutumn_VaultWall;
    public static ThingDef LastAutumn_VaultDoor;
    public static ThingDef LastAutumn_VaultAuthTerminal;
    public static JobDef LastAutumn_OperateVaultTerminal;
    public static JobDef LastAutumn_ForceBreachVaultDoor;

    static LastAutumnDefs()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(LastAutumnDefs));
    }

    internal static ResearchProjectDef ResolvePrefabricatedMaterialResearch() =>
        LastAutumn_PrefabricatedMaterialResearch
        ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("LastAutumn_PrefabricatedMaterialResearch");

    internal static ThingDef ResolvePrefabricatedMaterialTechprintDef() =>
        ResolvePrefabricatedMaterialResearch()?.Techprint
        ?? DefDatabase<ThingDef>.GetNamedSilentFail("Techprint_LastAutumn_PrefabricatedMaterialResearch");

    internal static ResearchProjectDef ResolveGuerrillaExperimentalUniformsResearch() =>
        LastAutumn_GuerrillaExperimentalUniforms
        ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("LastAutumn_GuerrillaExperimentalUniforms");

    internal static ThingDef ResolveGuerrillaExperimentalUniformsTechprintDef() =>
        ResolveGuerrillaExperimentalUniformsResearch()?.Techprint
        ?? DefDatabase<ThingDef>.GetNamedSilentFail("Techprint_LastAutumn_GuerrillaExperimentalUniforms");

    internal static ResearchProjectDef ResolveEnergyTowerDecoderResearch() =>
        LastAutumn_EnergyTowerDecoderResearch
        ?? DefDatabase<ResearchProjectDef>.GetNamedSilentFail("LastAutumn_EnergyTowerDecoderResearch");

    internal static ThingDef ResolveEnergyTowerDecoderTechprintDef() =>
        ResolveEnergyTowerDecoderResearch()?.Techprint
        ?? DefDatabase<ThingDef>.GetNamedSilentFail("Techprint_LastAutumn_EnergyTowerDecoderResearch");

    internal static IncidentDef ResolveWhiteoutIncidentDef() =>
        DefDatabase<IncidentDef>.GetNamedSilentFail("LastAutumn_Whiteout");
}
