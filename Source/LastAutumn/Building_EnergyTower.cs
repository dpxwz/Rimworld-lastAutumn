using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public enum EnergyTowerHeatOutputMode
{
    Auto = 0,
    Manual = 1
}

public sealed partial class Building_EnergyTower : Building_HeatSource
{
    public const float MaxMaintenance = 100f;
    public const float MinMaintenance = EnergyTowerRemoteLockoutUtility.SelfDestructMaintenanceValue;
    public const float MaintenanceDegradeThreshold = 75f;
    public const float MaintenanceShutdownThreshold = 25f;
    public const float DefaultTargetMaintenance = 80f;
    public const float MaxDailyMaintenanceDecay = 40f;
    public const float MinDailyMaintenanceDecay = 4f;
    public const float WhiteoutMaintenanceDecayMultiplier = 3f;
    public const float MinDegradedOutputMultiplier = 0.5f;
    internal const float MaintenanceOvershoot = 5f;
    private const float HighTargetTriggerBuffer = 3f;
    private const int MaintenanceTickInterval = 60;
    private const int RoofCheckInterval = 30;

    private CompTowerCoal coalComp;
    internal readonly string[] BlueprintPlan = new string[TowerBlueprint.Slots.Length];
    private float efficiencyUpgradeMultiplier = 1f;
    private float currentHeatOutputPerSecond;
    private bool hasUnmetDemand;
    private EnergyTowerHeatOutputMode heatOutputMode = EnergyTowerHeatOutputMode.Auto;
    private float manualHeatOutputPerSecond;
    private bool manualHeatOutputInitialized;
    private float maintenance = MaxMaintenance;
    private float targetMaintenance = DefaultTargetMaintenance;
    private bool maintenanceShutdown;
    private bool maintenanceJobActive;
    private bool lastBlockedByRoof;
    private OverlayHandle? maintenanceShutdownOverlay;
    private bool remoteControlDisabled;
    private bool selfDestructActive;
    private int selfDestructEndTick = -1;
    private bool selfDestructDetonated;
    private float lastRemoteLockoutMultiplier = 1f;

    public CompTowerCoal CoalComp => coalComp ??= GetComp<CompTowerCoal>();

    public ChapterDef Chapter => def.GetModExtension<EnergyTowerStage>()?.chapter ?? CampaignChapter;

    private ChapterDef CampaignChapter
    {
        get
        {
            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            return campaign?.Tower == this ? campaign.CurrentChapter : null;
        }
    }

    public IReadOnlyList<EnergyTowerOutputDef> Outputs => Chapter?.outputs ?? (IReadOnlyList<EnergyTowerOutputDef>)Array.Empty<EnergyTowerOutputDef>();

    public override float MaxHeatOutputPerSecond => (Chapter?.heatOutputPerSecond ?? 0f) * OutputFactor;
    public float Maintenance => ConnectsToHeatingNetwork ? Mathf.Clamp(maintenance, MinMaintenance, MaxMaintenance) : MaxMaintenance;
    public float TargetMaintenance => Mathf.Clamp(targetMaintenance, 0f, MaxMaintenance);
    public bool IsMaintenanceShutdown => ConnectsToHeatingNetwork && maintenanceShutdown;
    public bool IsMaintenanceDegraded => ConnectsToHeatingNetwork && !maintenanceShutdown && maintenance < MaintenanceDegradeThreshold;
    public bool IsRemoteControlDisabled => remoteControlDisabled;
    public bool IsSelfDestructDetonated => selfDestructDetonated;
    public bool IsRemoteLockoutDisabled => remoteControlDisabled || selfDestructDetonated;
    public bool IsSelfDestructActive => selfDestructActive && !IsRemoteLockoutDisabled;
    public int SelfDestructTicksRemaining => IsSelfDestructActive && selfDestructEndTick >= 0
        ? Mathf.Max(0, selfDestructEndTick - Find.TickManager.TicksGame)
        : 0;
    public float RemoteLockoutOutputMultiplier => ConnectsToHeatingNetwork
        ? KingdomGoodwillPenalties.GetTowerHeatOutputMultiplier(this)
        : 1f;
    public float MaintenanceOutputMultiplier => ConnectsToHeatingNetwork
        ? EstimateMaintenanceOutputMultiplier(maintenance, maintenanceShutdown)
        : 0f;
    public float EffectiveMaxHeatOutputPerSecond => ConnectsToHeatingNetwork
        ? MaxHeatOutputPerSecond * MaintenanceOutputMultiplier * RemoteLockoutOutputMultiplier
        : 0f;
    public int RoofedCellCount
    {
        get
        {
            if (!Spawned || Map == null)
                return 0;

            int count = 0;
            RoofGrid roofGrid = Map.roofGrid;
            foreach (IntVec3 cell in this.OccupiedRect())
            {
                if (cell.InBounds(Map) && roofGrid.Roofed(cell))
                    count++;
            }
            return count;
        }
    }

    public bool IsRoofed => RoofedCellCount > 0;
    public bool IsBlockedByRoof => ConnectsToHeatingNetwork && IsRoofed;

    public bool IsWhiteoutActive
    {
        get
        {
            if (!Spawned || Map == null)
                return false;

            if (Map.weatherManager?.curWeather == LastAutumnDefs.LastAutumn_Whiteout)
                return true;

            GameCondition_Whiteout condition = Map.gameConditionManager?.GetActiveCondition<GameCondition_Whiteout>();
            return condition != null && condition.CanApplyOnMap(Map);
        }
    }

    public float MaintenanceDecayMultiplier => WearFactor * (IsWhiteoutActive ? WhiteoutMaintenanceDecayMultiplier : 1f);
    public float CurrentDailyMaintenanceDecay => ConnectsToHeatingNetwork
        ? DailyWearAt(maintenance)
        : 0f;
    public float AutoMaintenanceTriggerThreshold => targetMaintenance >= MaxMaintenance - 1f
        ? MaxMaintenance - HighTargetTriggerBuffer
        : targetMaintenance;
    public float AutoMaintenanceStopTarget => maintenanceShutdown
        ? MaxMaintenance
        : Mathf.Min(MaxMaintenance, targetMaintenance + MaintenanceOvershoot);
    public bool NeedsAutomaticMaintenance => ConnectsToHeatingNetwork && targetMaintenance > 0f &&
        (maintenanceShutdown
            ? maintenance < MaxMaintenance - 0.0001f
            : Control != "AutoRepair" && (maintenanceJobActive || maintenance < AutoMaintenanceTriggerThreshold));
    public bool CanForceMaintain => ConnectsToHeatingNetwork &&
        (maintenanceShutdown || maintenance < MaxMaintenance - 0.01f);
    public EnergyTowerHeatOutputMode HeatOutputMode => ConnectsToHeatingNetwork ? heatOutputMode : EnergyTowerHeatOutputMode.Auto;
    public bool IsManualHeatOutput => ConnectsToHeatingNetwork && heatOutputMode == EnergyTowerHeatOutputMode.Manual;
    public float ManualHeatOutputPerSecond => ConnectsToHeatingNetwork ? Mathf.Clamp(manualHeatOutputPerSecond, 0f, MaxHeatOutputPerSecond) : 0f;
    public override float AvailableHeatOutputPerSecond => ConnectsToHeatingNetwork && HasCoal && !IsMaintenanceShutdown && !IsBlockedByRoof
        ? Mathf.Max(0f, (IsManualHeatOutput
            ? Mathf.Min(ManualHeatOutputPerSecond, EffectiveMaxHeatOutputPerSecond)
            : EffectiveMaxHeatOutputPerSecond) - RadialHeatRequest - PowerHeatTarget - flushHeat - repairHeat)
        : 0f;
    public override bool IsSourceSwitchedOffForUI => IsManualHeatOutput && ManualHeatOutputPerSecond <= 0.05f;
    public override bool IsSourceOutOfFuelForUI => ConnectsToHeatingNetwork && !HasCoal;
    public override bool IsSourceMaintenanceShutdownForUI => ConnectsToHeatingNetwork && IsMaintenanceShutdown;
    public override bool IsSourceBlockedByRoofForUI => IsBlockedByRoof;
    protected override bool ConnectsToHeatingNetwork => MaxHeatOutputPerSecond > 0f;
    public bool IsOperationalForMaintenance => ConnectsToHeatingNetwork;
    public float CoalCapacity => ConnectsToHeatingNetwork ? Chapter.coalCapacity : 0f;
    public float CoalStored => CoalComp?.Fuel ?? 0f;
    public float TargetCoalLevel => CoalComp?.TargetFuelLevel ?? 0f;
    public bool HasCoal => CoalComp == null || CoalComp.HasFuel;
    public float CurrentHeatOutputPerSecond => currentHeatOutputPerSecond;
    internal bool HasUnmetHeatDemand => hasUnmetDemand;

    public override float HeatOutputPerSecond =>
        Mathf.Max(0f, currentHeatOutputPerSecond - radialHeat - convertedHeat - flushHeat - repairHeat);

    public float EfficiencyUpgradeMultiplier => efficiencyUpgradeMultiplier > 0f ? efficiencyUpgradeMultiplier : 1f;

    public float CoalEfficiency
    {
        get
        {
            ChapterDef chapter = Chapter;
            float chapterMult = chapter != null && chapter.fuelEfficiencyMultiplier > 0f
                ? chapter.fuelEfficiencyMultiplier
                : 1f;
            float efficiency = (CoalComp?.BaseEfficiency ?? 1f) *
                               chapterMult *
                               EfficiencyUpgradeMultiplier;

            if (AllComps != null)
            {
                foreach (ThingComp comp in AllComps)
                {
                    if (comp is IEnergyTowerEfficiencyModifier modifier)
                        efficiency *= modifier.EfficiencyMultiplier;
                }
            }

            List<GameComponent> gameComponents = Current.Game?.components;
            if (gameComponents != null)
            {
                foreach (GameComponent component in gameComponents)
                {
                    if (component is IEnergyTowerEfficiencyModifier modifier)
                        efficiency *= modifier.EfficiencyMultiplier;
                }
            }

            return Mathf.Max(0.01f, efficiency);
        }
    }

    public float CoalPerHeatSecond => CoalRate(currentHeatOutputPerSecond);
    private float CoalRate(float heat) => (CoalComp?.BaseCoalPerHeatSecond ?? 0.001f) * FuelFactor(heat) / CoalEfficiency;
    public float CurrentCoalConsumptionPerSecond => currentHeatOutputPerSecond * CoalPerHeatSecond;
    public float CurrentCoalConsumptionPerDay => EstimateCoalConsumptionPerDay(currentHeatOutputPerSecond);

    public float EstimateCoalConsumptionPerDay(float heatPerSecond) =>
        Mathf.Max(0f, heatPerSecond) * CoalRate(heatPerSecond) * GenDate.TicksPerDay / GenTicks.TicksPerRealSecond;

    public override Graphic Graphic => Chapter?.towerGraphic?.GraphicColoredFor(this) ?? base.Graphic;

    public void SetHeatOutputMode(EnergyTowerHeatOutputMode mode)
    {
        if (!ConnectsToHeatingNetwork)
        {
            heatOutputMode = EnergyTowerHeatOutputMode.Auto;
            return;
        }

        if (heatOutputMode == mode)
            return;

        heatOutputMode = mode;
        if (heatOutputMode == EnergyTowerHeatOutputMode.Manual)
        {
            if (!manualHeatOutputInitialized)
            {
                manualHeatOutputPerSecond = Mathf.Clamp(Mathf.Round(currentHeatOutputPerSecond), 0f, MaxHeatOutputPerSecond);
                manualHeatOutputInitialized = true;
            }
            else
            {
                manualHeatOutputPerSecond = Mathf.Clamp(manualHeatOutputPerSecond, 0f, MaxHeatOutputPerSecond);
            }

            if (manualHeatOutputPerSecond <= 0f)
                ResetCurrentOutput();
        }

        RefreshHeatingNetworkOverlay();
    }

    public void ToggleHeatOutputMode()
    {
        SetHeatOutputMode(IsManualHeatOutput ? EnergyTowerHeatOutputMode.Auto : EnergyTowerHeatOutputMode.Manual);
    }

    public void SetManualHeatOutput(float heatPerSecond)
    {
        if (!ConnectsToHeatingNetwork)
            return;

        manualHeatOutputPerSecond = Mathf.Clamp(heatPerSecond, 0f, MaxHeatOutputPerSecond);
        manualHeatOutputInitialized = true;
        if (IsManualHeatOutput && manualHeatOutputPerSecond <= 0f)
            ResetCurrentOutput();

        RefreshHeatingNetworkOverlay();
    }

    private void RefreshHeatingNetworkOverlay()
    {
        if (!Spawned || Map == null)
            return;

        Map.GetComponent<HeatingNetwork>()?.RefreshOverlayMeshes(SectionLayer_HeatingOverlay.ShouldShowOverlay(Map));
    }

    public void SetEfficiencyUpgradeMultiplier(float multiplier)
    {
        efficiencyUpgradeMultiplier = Mathf.Max(0.01f, multiplier);
    }

    public void MultiplyEfficiencyUpgrade(float factor)
    {
        if (factor > 0f)
            efficiencyUpgradeMultiplier = Mathf.Max(0.01f, efficiencyUpgradeMultiplier * factor);
    }

    public static float GetDailyMaintenanceDecayRate(float maintenanceValue) =>
        GetDailyMaintenanceDecayRate(maintenanceValue, 1f);

    public static float GetDailyMaintenanceDecayRate(float maintenanceValue, float multiplier)
    {
        float clamped = Mathf.Clamp(maintenanceValue, 0f, MaxMaintenance);
        if (clamped <= 0f || multiplier <= 0f)
            return 0f;

        float ratio = clamped / MaxMaintenance;
        float baseDecay = MinDailyMaintenanceDecay + (MaxDailyMaintenanceDecay - MinDailyMaintenanceDecay) * ratio * ratio;
        return baseDecay * multiplier;
    }

    public static float EstimateMaintenanceOutputMultiplier(float maintenanceValue, bool shutdown = false)
    {
        if (shutdown || maintenanceValue < MaintenanceShutdownThreshold)
            return 0f;
        if (maintenanceValue >= MaintenanceDegradeThreshold)
            return 1f;

        float t = Mathf.InverseLerp(MaintenanceShutdownThreshold, MaintenanceDegradeThreshold, maintenanceValue);
        return Mathf.Lerp(MinDegradedOutputMultiplier, 1f, t);
    }

    public void SetTargetMaintenance(float target)
    {
        targetMaintenance = Mathf.Clamp(Mathf.Round(target), 0f, MaxMaintenance);
        if (!ConnectsToHeatingNetwork)
            return;

        if (targetMaintenance <= 0f)
            maintenanceJobActive = false;
        else if (maintenanceShutdown)
            maintenanceJobActive = true;
        else if (maintenance < targetMaintenance)
            maintenanceJobActive = true;
        else
            maintenanceJobActive = false;
    }

    internal bool AddMaintenance(float amount, float stopTarget)
    {
        if (!ConnectsToHeatingNetwork || amount <= 0f)
            return false;

        float goal = Mathf.Clamp(stopTarget, 0f, MaxMaintenance);
        float prevMultiplier = MaintenanceOutputMultiplier;
        bool wasShutdown = maintenanceShutdown;

        maintenance = Mathf.Min(MaxMaintenance, maintenance + amount);

        bool restarted = false;
        if (maintenanceShutdown && maintenance >= MaxMaintenance - 0.0001f)
        {
            maintenance = MaxMaintenance;
            maintenanceShutdown = false;
            maintenanceJobActive = false;
            restarted = true;
            UpdateMaintenanceShutdownOverlay();
            RefreshHeatingNetworkOverlay();
            if (Faction == Faction.OfPlayer)
            {
                Messages.Message("LastAutumn_TowerMaintenanceRestartedMessage".Translate(),
                    this, MessageTypeDefOf.PositiveEvent);
            }
        }
        else if (!maintenanceShutdown && maintenance >= AutoMaintenanceStopTarget - 0.0001f)
        {
            maintenanceJobActive = false;
        }

        if (!restarted && !wasShutdown && Mathf.Abs(MaintenanceOutputMultiplier - prevMultiplier) > 0.001f)
            RefreshHeatingNetworkOverlay();

        return !maintenanceShutdown && maintenance >= goal - 0.0001f;
    }

    internal void SetMaintenanceForDev(float value)
    {
        if (!ConnectsToHeatingNetwork)
            return;

        float prevMultiplier = MaintenanceOutputMultiplier;
        bool wasShutdown = maintenanceShutdown;
        maintenance = Mathf.Clamp(value, MinMaintenance, MaxMaintenance);

        if (maintenance < MaintenanceShutdownThreshold)
        {
            maintenanceShutdown = true;
            ResetCurrentOutput();
        }
        else if (maintenance >= MaxMaintenance - 0.0001f)
        {
            maintenance = MaxMaintenance;
            maintenanceShutdown = false;
        }

        if (targetMaintenance <= 0f)
            maintenanceJobActive = false;
        else if (maintenanceShutdown)
            maintenanceJobActive = true;
        else
            maintenanceJobActive = maintenance < AutoMaintenanceTriggerThreshold;

        UpdateMaintenanceShutdownOverlay();
        if (wasShutdown != maintenanceShutdown || Mathf.Abs(MaintenanceOutputMultiplier - prevMultiplier) > 0.001f)
            RefreshHeatingNetworkOverlay();
    }

    protected override void Tick()
    {
        base.Tick();
        if (!Spawned)
            return;

        if (legacyResearch != null)
            MigrateResearch();
        if (this.IsHashIntervalTick(MaintenanceTickInterval))
            TickRemoteLockout();

        if (!ConnectsToHeatingNetwork)
            return;

        if (this.IsHashIntervalTick(RoofCheckInterval))
        {
            bool blockedByRoof = IsBlockedByRoof;
            if (blockedByRoof != lastBlockedByRoof)
            {
                lastBlockedByRoof = blockedByRoof;
                if (blockedByRoof)
                    ResetCurrentOutput();
                RefreshHeatingNetworkOverlay();
            }
        }

        if (this.IsHashIntervalTick(MaintenanceTickInterval))
            TickMaintenanceDecay(MaintenanceTickInterval);
        if (steamReleaseTick >= 0)
            TickSteamRelease();
    }

    private void TickRemoteLockout()
    {
        if (Faction != Faction.OfPlayer)
            return;

        float currentLockoutMult = RemoteLockoutOutputMultiplier;
        if (Mathf.Abs(currentLockoutMult - lastRemoteLockoutMultiplier) > 0.001f)
        {
            lastRemoteLockoutMultiplier = currentLockoutMult;
            RefreshHeatingNetworkOverlay();
        }

        if (IsRemoteLockoutDisabled)
            return;

        if (!selfDestructActive && KingdomGoodwillPenalties.IsTowerSelfDestructTriggered)
        {
            StartSelfDestruct();
            return;
        }

        if (selfDestructActive && selfDestructEndTick >= 0 && Find.TickManager.TicksGame >= selfDestructEndTick)
            DetonateSelfDestruct();
    }

    private void StartSelfDestruct()
    {
        if (IsRemoteLockoutDisabled || selfDestructActive)
            return;

        selfDestructActive = true;
        selfDestructEndTick = Find.TickManager.TicksGame + EnergyTowerRemoteLockoutUtility.SelfDestructDurationTicks;
        RefreshHeatingNetworkOverlay();

        Find.LetterStack.ReceiveLetter(
            "LastAutumn_TowerSelfDestructStartedLabel".Translate(),
            "LastAutumn_TowerSelfDestructStartedText".Translate(EnergyTowerRemoteLockoutUtility.SelfDestructDurationHours),
            LetterDefOf.ThreatBig,
            this);
    }

    private void DetonateSelfDestruct()
    {
        if (IsRemoteLockoutDisabled)
            return;

        selfDestructActive = false;
        selfDestructEndTick = -1;
        selfDestructDetonated = true;
        lastRemoteLockoutMultiplier = 1f;

        if (Spawned && Map != null)
        {
            var ignored = new List<Thing> { this };
            GenExplosion.DoExplosion(
                center: Position,
                map: Map,
                radius: 11.9f,
                damType: DamageDefOf.Bomb,
                instigator: null,
                damAmount: 180,
                armorPenetration: 1f,
                applyDamageToExplosionCellsNeighbors: true,
                chanceToStartFire: 0.45f,
                damageFalloff: true,
                ignoredThings: ignored);

            IntVec3[] perimeterOffsets =
            {
                new IntVec3(4, 0, 4),
                new IntVec3(-4, 0, 4),
                new IntVec3(4, 0, -4),
                new IntVec3(-4, 0, -4)
            };
            for (int i = 0; i < perimeterOffsets.Length; i++)
            {
                IntVec3 cell = Position + perimeterOffsets[i];
                if (!cell.InBounds(Map))
                    continue;

                GenExplosion.DoExplosion(
                    center: cell,
                    map: Map,
                    radius: 5.5f,
                    damType: DamageDefOf.Flame,
                    instigator: null,
                    damAmount: 50,
                    chanceToStartFire: 0.65f,
                    ignoredThings: ignored);
            }
        }

        maintenance = MinMaintenance;
        maintenanceShutdown = true;
        maintenanceJobActive = targetMaintenance > 0f;
        ResetCurrentOutput();
        UpdateMaintenanceShutdownOverlay();
        RefreshHeatingNetworkOverlay();

        Find.LetterStack.ReceiveLetter(
            "LastAutumn_TowerSelfDestructDetonatedLabel".Translate(),
            "LastAutumn_TowerSelfDestructDetonatedText".Translate(Mathf.RoundToInt(MinMaintenance)),
            LetterDefOf.ThreatBig,
            this);
    }

    internal bool DisableRemoteControl(Pawn actor)
    {
        if (IsRemoteLockoutDisabled)
            return false;

        bool abortedSelfDestruct = selfDestructActive;
        remoteControlDisabled = true;
        selfDestructActive = false;
        selfDestructEndTick = -1;
        lastRemoteLockoutMultiplier = 1f;
        RefreshHeatingNetworkOverlay();

        string actorName = actor?.Name?.ToStringShort ?? actor?.LabelShort ?? string.Empty;
        string msg = abortedSelfDestruct
            ? "LastAutumn_TowerRemoteControlDisabledAborted".Translate(actorName)
            : "LastAutumn_TowerRemoteControlDisabled".Translate(actorName);
        Messages.Message(msg, this, MessageTypeDefOf.PositiveEvent);
        return true;
    }

    private void TickMaintenanceDecay(int ticks)
    {
        float prevMultiplier = MaintenanceOutputMultiplier;
        float dailyDecay = CurrentDailyMaintenanceDecay;
        if (dailyDecay < 0f)
        {
            AddMaintenance(-dailyDecay * ticks / GenDate.TicksPerDay, MaxMaintenance);
            return;
        }
        if (dailyDecay > 0f && maintenance > 0f)
        {
            float delta = dailyDecay * ticks / GenDate.TicksPerDay;
            maintenance = Mathf.Max(0f, maintenance - delta);
        }

        if (!maintenanceShutdown && maintenance <= MaintenanceShutdownThreshold && Control == "Emergency")
            TriggerFuse();

        if (!maintenanceShutdown && maintenance < MaintenanceShutdownThreshold)
        {
            maintenanceShutdown = true;
            ResetCurrentOutput();
            UpdateMaintenanceShutdownOverlay();
            RefreshHeatingNetworkOverlay();
            if (Faction == Faction.OfPlayer)
            {
                Find.LetterStack.ReceiveLetter(
                    "LastAutumn_TowerMaintenanceShutdownLetterLabel".Translate(),
                    "LastAutumn_TowerMaintenanceShutdownLetterText".Translate(),
                    LetterDefOf.NegativeEvent,
                    this);
            }
        }
        else if (Mathf.Abs(MaintenanceOutputMultiplier - prevMultiplier) > 0.001f)
        {
            RefreshHeatingNetworkOverlay();
        }

        if (targetMaintenance <= 0f)
        {
            maintenanceJobActive = false;
        }
        else if (maintenanceShutdown)
        {
            maintenanceJobActive = true;
        }
        else if (!maintenanceJobActive && maintenance < AutoMaintenanceTriggerThreshold)
        {
            maintenanceJobActive = true;
        }
    }

    private void UpdateMaintenanceShutdownOverlay()
    {
        if (!Spawned || Map == null)
            return;

        if (IsMaintenanceShutdown)
        {
            if (!maintenanceShutdownOverlay.HasValue)
                maintenanceShutdownOverlay = Map.overlayDrawer.Enable(this, OverlayTypes.BrokenDown);
        }
        else if (maintenanceShutdownOverlay.HasValue)
        {
            Map.overlayDrawer.Disable(this, ref maintenanceShutdownOverlay);
        }
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        SyncChapterValues();
        UpdateTowerPower();
        lastBlockedByRoof = IsBlockedByRoof;
        if (lastBlockedByRoof)
            ResetCurrentOutput();
        UpdateMaintenanceShutdownOverlay();
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        StopSteamSound();
        maintenanceShutdownOverlay = null;
        base.DeSpawn(mode);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        ExposeModules();
        Scribe_Values.Look(ref efficiencyUpgradeMultiplier, "efficiencyUpgradeMultiplier", 1f);
        Scribe_Values.Look(ref currentHeatOutputPerSecond, "currentHeatOutputPerSecond", 0f);
        Scribe_Values.Look(ref hasUnmetDemand, "hasUnmetDemand", false);
        Scribe_Values.Look(ref heatOutputMode, "heatOutputMode", EnergyTowerHeatOutputMode.Auto);
        Scribe_Values.Look(ref manualHeatOutputPerSecond, "manualHeatOutputPerSecond", 0f);
        Scribe_Values.Look(ref manualHeatOutputInitialized, "manualHeatOutputInitialized", false);
        Scribe_Values.Look(ref maintenance, "maintenance", MaxMaintenance);
        Scribe_Values.Look(ref targetMaintenance, "targetMaintenance", DefaultTargetMaintenance);
        Scribe_Values.Look(ref maintenanceShutdown, "maintenanceShutdown", false);
        Scribe_Values.Look(ref maintenanceJobActive, "maintenanceJobActive", false);
        Scribe_Values.Look(ref remoteControlDisabled, "remoteControlDisabled", false);
        Scribe_Values.Look(ref selfDestructActive, "selfDestructActive", false);
        Scribe_Values.Look(ref selfDestructEndTick, "selfDestructEndTick", -1);
        Scribe_Values.Look(ref selfDestructDetonated, "selfDestructDetonated", false);
    }

    internal void SyncChapterValues()
    {
        if (!ConnectsToHeatingNetwork)
        {
            ResetCurrentOutput();
            heatOutputMode = EnergyTowerHeatOutputMode.Auto;
            manualHeatOutputPerSecond = 0f;
            manualHeatOutputInitialized = false;
            if (!selfDestructDetonated)
            {
                maintenance = MaxMaintenance;
                maintenanceShutdown = false;
                maintenanceJobActive = false;
            }
        }
        else
        {
            manualHeatOutputPerSecond = Mathf.Clamp(manualHeatOutputPerSecond, 0f, MaxHeatOutputPerSecond);
            maintenance = Mathf.Clamp(maintenance, MinMaintenance, MaxMaintenance);
            targetMaintenance = Mathf.Clamp(targetMaintenance, 0f, MaxMaintenance);
            if (maintenance < MaintenanceShutdownThreshold)
                maintenanceShutdown = true;
        }

        lastRemoteLockoutMultiplier = RemoteLockoutOutputMultiplier;

        CompTowerCoal coal = CoalComp;
        coal?.SetFuelCapacity(CoalCapacity);

        if (Spawned)
        {
            lastBlockedByRoof = IsBlockedByRoof;
            if (lastBlockedByRoof)
                ResetCurrentOutput();
            UpdateHeatingConnection(Map);
            UpdateMaintenanceShutdownOverlay();
            if (!ConnectsToHeatingNetwork && coal?.Fuel > 0f)
                coal.EjectFuel();
        }
    }

    internal void ResetCurrentOutput()
    {
        currentHeatOutputPerSecond = 0f;
        convertedHeat = 0f;
        repairHeat = 0f;
        flushHeat = 0f;
        radialHeat = 0f;
        UpdateTowerPower();
        hasUnmetDemand = false;
    }

    internal float ConsumeCoalForHeatDemand(float requestedHeatPerSecond)
    {
        // The heating network calls this once per simulated second. Only actual
        // production counts, including the fraction diverted before distribution.
        float target = PowerHeatTarget;
        float flushRequest = PrepareFlush();
        float radialRequest = RadialHeatRequest;
        float repairRequest = RepairHeatRequest;
        float gross = ProduceHeat(requestedHeatPerSecond + (IsManualHeatOutput ? 0f : radialRequest + target + flushRequest + repairRequest));
        radialHeat = Mathf.Min(radialRequest, gross);
        if (RadialHeating)
            RunRadialHeating(radialRequest > 0f ? radialHeat / radialRequest : 0f);
        convertedHeat = Mathf.Min(target, gross - radialHeat);
        RunFlush(flushRequest, gross - radialHeat - convertedHeat);
        repairHeat = Mathf.Clamp(gross - radialHeat - convertedHeat - flushHeat, 0f, repairRequest);
        if (repairHeat > 0f)
            AddMaintenance(repairHeat / HeatPerMaintenance, TargetMaintenance);
        UpdateTowerPower();
        modulePoints += gross * PointsPerHeat;
        return HeatOutputPerSecond;
    }

    private float ProduceHeat(float requestedHeatPerSecond)
    {
        float effectiveMax = EffectiveMaxHeatOutputPerSecond;
        if (IsMaintenanceShutdown || IsBlockedByRoof || effectiveMax <= 0f)
        {
            currentHeatOutputPerSecond = 0f;
            hasUnmetDemand = false;
            return 0f;
        }

        float requested = Mathf.Clamp(requestedHeatPerSecond, 0f, effectiveMax);
        if (requested <= 0f)
        {
            currentHeatOutputPerSecond = 0f;
            hasUnmetDemand = false;
            return 0f;
        }

        CompTowerCoal coal = CoalComp;
        if (coal == null)
        {
            currentHeatOutputPerSecond = requested;
            hasUnmetDemand = false;
            return requested;
        }

        if (!coal.HasFuel)
        {
            currentHeatOutputPerSecond = 0f;
            hasUnmetDemand = true;
            return 0f;
        }

        float coalNeeded = requested * CoalRate(requested);
        if (coalNeeded <= 0f)
        {
            currentHeatOutputPerSecond = requested;
            hasUnmetDemand = false;
            return requested;
        }

        float available = coal.Fuel;
        if (available >= coalNeeded)
        {
            coal.ConsumeFuel(coalNeeded);
            currentHeatOutputPerSecond = requested;
            hasUnmetDemand = false;
            return requested;
        }

        float delivered = requested * (available / coalNeeded);
        coal.ConsumeFuel(available);
        currentHeatOutputPerSecond = delivered;
        hasUnmetDemand = true;
        return delivered;
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        ChapterDef chapter = Chapter;
        if (chapter == null)
            return details;

        string status = "LastAutumn_ChapterStatus".Translate(chapter.number, chapter.LabelCap);
        int roofedCells = RoofedCellCount;
        if (ConnectsToHeatingNetwork)
        {
            if (roofedCells > 0)
            {
                status += "\n" + "LastAutumn_TowerHeatOutputRoofed".Translate(
                    MaxHeatOutputPerSecond.ToString("0.#"));
            }
            else if (IsMaintenanceShutdown)
            {
                status += "\n" + "LastAutumn_TowerHeatOutputMaintenanceShutdown".Translate(
                    MaxHeatOutputPerSecond.ToString("0.#"));
            }
            else if (EffectiveMaxHeatOutputPerSecond < MaxHeatOutputPerSecond - 0.05f)
            {
                bool remoteLimitedOnly = !IsMaintenanceDegraded && RemoteLockoutOutputMultiplier < 0.999f;
                string autoKey = remoteLimitedOnly
                    ? "LastAutumn_TowerHeatOutputAutoRemoteLimited"
                    : "LastAutumn_TowerHeatOutputAutoDegraded";
                string manualKey = remoteLimitedOnly
                    ? "LastAutumn_TowerHeatOutputManualRemoteLimited"
                    : "LastAutumn_TowerHeatOutputManualDegraded";
                status += "\n" + (IsManualHeatOutput
                    ? manualKey.Translate(
                        CurrentHeatOutputPerSecond.ToString("0.#"),
                        EffectiveMaxHeatOutputPerSecond.ToString("0.#"),
                        MaxHeatOutputPerSecond.ToString("0.#"),
                        ManualHeatOutputPerSecond.ToString("0.#"))
                    : autoKey.Translate(
                        CurrentHeatOutputPerSecond.ToString("0.#"),
                        EffectiveMaxHeatOutputPerSecond.ToString("0.#"),
                        MaxHeatOutputPerSecond.ToString("0.#")));
            }
            else
            {
                status += "\n" + (IsManualHeatOutput
                    ? "LastAutumn_TowerHeatOutputManual".Translate(
                        CurrentHeatOutputPerSecond.ToString("0.#"),
                        MaxHeatOutputPerSecond.ToString("0.#"),
                        ManualHeatOutputPerSecond.ToString("0.#"))
                    : "LastAutumn_TowerHeatOutputAuto".Translate(
                        CurrentHeatOutputPerSecond.ToString("0.#"),
                        MaxHeatOutputPerSecond.ToString("0.#")));
            }

            if (roofedCells > 0)
                status += "\n" + "LastAutumn_TowerRoofedNotice".Translate(roofedCells);

            status += "\n" + "LastAutumn_TowerCoalConsumption".Translate(
                CurrentCoalConsumptionPerDay.ToString("0.#"),
                (CoalEfficiency / FuelFactor(currentHeatOutputPerSecond)).ToStringPercent("F0"));
            if (Core == "Thermoelectric")
                status += "\n" + "LA_Plan_Conversion".Translate(convertedHeat.ToString("0.#"),
                    (convertedHeat * WattsPerHeat).ToString("0"), HeatOutputPerSecond.ToString("0.#"));
            if (Flushing)
                status += "\n" + "LA_Plan_FlushStatus".Translate(flushRadius, flushHeat.ToString("0.#"));
            if (Control == "AutoRepair")
                status += "\n" + "LA_Plan_RepairStatus".Translate(repairHeat.ToString("0.#"), TargetMaintenance);
            if (Suppressing)
                status += "\n" + TowerBlueprint.Label("SuppressorRule");
            if (RadialHeating)
                status += "\n" + "LA_Plan_RadialStatus".Translate(radialHeat.ToString("0.#"),
                    RadialHeatRequest.ToString("0.#"), radialRooms, radialEnergy.ToString("0.#"));

            if (IsMaintenanceShutdown)
            {
                status += "\n" + "LastAutumn_TowerMaintenanceShutdownStatus".Translate(
                    Maintenance.ToString("0.#"),
                    CurrentDailyMaintenanceDecay.ToString("0.#"));
            }
            else if (IsMaintenanceDegraded)
            {
                status += "\n" + "LastAutumn_TowerMaintenanceDegradedStatus".Translate(
                    Maintenance.ToString("0.#"),
                    TargetMaintenance.ToString("0"),
                    MaintenanceOutputMultiplier.ToStringPercent("F0"),
                    CurrentDailyMaintenanceDecay.ToString("0.#"));
            }
            else
            {
                status += "\n" + "LastAutumn_TowerMaintenanceStatus".Translate(
                    Maintenance.ToString("0.#"),
                    TargetMaintenance.ToString("0"),
                    CurrentDailyMaintenanceDecay.ToString("0.#"));
            }

            if (IsWhiteoutActive)
                status += "\n" + "LastAutumn_TowerMaintenanceWhiteoutActiveLine".Translate();
        }
        else if (roofedCells > 0)
        {
            status += "\n" + "LastAutumn_TowerRoofedNotice".Translate(roofedCells);
        }

        if (IsRemoteControlDisabled)
        {
            status += "\n" + "LastAutumn_TowerRemoteControlDisabledLine".Translate();
        }
        else if (IsSelfDestructDetonated)
        {
            status += "\n" + "LastAutumn_TowerRemoteControlDestroyedLine".Translate();
        }
        else
        {
            if (IsSelfDestructActive)
            {
                status += "\n" + "LastAutumn_TowerSelfDestructInspectLine".Translate(
                    SelfDestructTicksRemaining.ToStringTicksToPeriod());
            }

            float lockoutMult = KingdomGoodwillPenalties.GetTowerHeatOutputMultiplier(this);
            if (lockoutMult < 0.999f)
            {
                status += "\n" + "LastAutumn_TowerRemoteLockoutInspectLine".Translate(
                    lockoutMult.ToStringPercent("F0"));
            }
        }
        LastAutumnConcealment concealment = Current.Game?.GetComponent<LastAutumnConcealment>();
        if (concealment?.Enabled == true && CampaignChapter != null)
        {
            status += "\n" + "LastAutumn_TowerConcealmentStatus".Translate(
                concealment.Concealment.ToStringPercent("F1"),
                concealment.EquilibriumConcealment.ToStringPercent("F1"),
                concealment.ThreatPointsMultiplier.ToStringPercent("F0"),
                LastAutumnConcealment.FormatSignedPercent(concealment.DailyNetChange));
        }
        return string.IsNullOrEmpty(details) ? status : details + "\n" + status;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;

        if (Spawned && Faction == Faction.OfPlayer && Chapter != null)
            yield return new Command_Action
            {
                defaultLabel = "LA_Plan_Title".Translate(),
                defaultDesc = "LA_Plan_Desc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/TowerBlueprint/Seal"),
                action = () => Find.WindowStack.Add(new Dialog_TowerBlueprint(this))
            };

        if (Spawned && Faction == Faction.OfPlayer && ConnectsToHeatingNetwork)
        {
            foreach (var moduleCommand in ModuleCommands())
                yield return moduleCommand;
            yield return new Gizmo_TowerMaintenanceStatus(this);

            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_TowerSetTargetMaintenanceButton".Translate(Mathf.RoundToInt(TargetMaintenance)),
                defaultDesc = "LastAutumn_TowerSetTargetMaintenanceDesc".Translate(
                    Mathf.RoundToInt(TargetMaintenance),
                    Maintenance.ToString("0.#"),
                    CurrentDailyMaintenanceDecay.ToString("0.#")),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/SetTargetFuelLevel"),
                action = () => Find.WindowStack.Add(new Dialog_SetTowerTargetMaintenance(this))
            };

            yield return new Command_Action
            {
                defaultLabel = (IsManualHeatOutput
                    ? "LastAutumn_TowerHeatModeManualButton"
                    : "LastAutumn_TowerHeatModeAutoButton").Translate(),
                defaultDesc = IsManualHeatOutput
                    ? "LastAutumn_TowerHeatModeManualDesc".Translate(ManualHeatOutputPerSecond.ToString("0.#"))
                    : "LastAutumn_TowerHeatModeAutoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Vent"),
                action = ToggleHeatOutputMode
            };

            if (IsManualHeatOutput)
            {
                yield return new Command_Action
                {
                    defaultLabel = "LastAutumn_TowerSetManualHeatButton".Translate(ManualHeatOutputPerSecond.ToString("0.#")),
                    defaultDesc = "LastAutumn_TowerSetManualHeatDesc".Translate(
                        ManualHeatOutputPerSecond.ToString("0.#"),
                        MaxHeatOutputPerSecond.ToString("0.#")),
                    icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/EnergyTowerCore"),
                    action = () => Find.WindowStack.Add(new Dialog_SetTowerManualHeatOutput(this))
                };
            }

            if (Prefs.DevMode)
            {
                yield return new Command_Action
                {
                    defaultLabel = "LastAutumn_DevSetMaintenanceButton".Translate(),
                    defaultDesc = "LastAutumn_DevSetMaintenanceDesc".Translate(),
                    action = () => Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
                    {
                        new("LastAutumn_DevMaintenanceOption".Translate(100), () => SetMaintenanceForDev(100f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(74), () => SetMaintenanceForDev(74f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(50), () => SetMaintenanceForDev(50f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(26), () => SetMaintenanceForDev(26f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(20), () => SetMaintenanceForDev(20f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(0), () => SetMaintenanceForDev(0f)),
                        new("LastAutumn_DevMaintenanceOption".Translate(-300), () => SetMaintenanceForDev(-300f))
                    }))
                };
            }
        }

        if (Spawned && Faction == Faction.OfPlayer &&
            ((CampaignChapter?.number ?? 0) >= 2 || LastAutumnRefugeeSystem.GetAllPlayerCamps().Count > 0))
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_RefugeeMonitorGizmo".Translate(),
                defaultDesc = "LastAutumn_RefugeeMonitorGizmoDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("World/LastAutumn/RefugeeCamp", reportFailure: false) ?? BaseContent.BadTex,
                action = () => Find.WindowStack.Add(new Dialog_RefugeeMonitor())
            };
        }

        ChapterDef next = CampaignChapter?.nextChapter;
        if (next == null || Faction != Faction.OfPlayer || !Spawned)
            yield break;

        Texture2D icon = next.towerGraphic?.Graphic.MatSingle.mainTexture as Texture2D;
        if (Prefs.DevMode)
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_DevAdvanceUpgrade".Translate(next.LabelCap),
                defaultDesc = "LastAutumn_DevAdvanceUpgradeDesc".Translate(),
                icon = icon,
                action = () => Current.Game?.GetComponent<LastAutumnCampaign>()?.AdvanceUpgradeForDevMode(this, next)
            };
        }

        if (next.upgradeProject?.blueprintDef == null)
            yield break;

        if (FindUpgradeProject(next.upgradeProject) != null)
        {
            yield return new Command_Action
            {
                defaultLabel = "LastAutumn_SelectUpgrade".Translate(),
                defaultDesc = "LastAutumn_SelectUpgradeDesc".Translate(),
                icon = icon,
                action = () => SelectUpgradeProject(next.upgradeProject)
            };
            yield break;
        }

        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_Upgrade".Translate(next.LabelCap),
            defaultDesc = "LastAutumn_UpgradeDesc".Translate(),
            icon = icon,
            action = () => PlaceUpgradeProject(next)
        };
        if (next.upgradeProject == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeCore)
            command.defaultDesc += "\n" + "LastAutumn_CoreTowerUpgradeDesc".Translate();
        else if (next.upgradeProject == LastAutumnDefs.LastAutumn_EnergyTowerUpgradeComplete)
            command.defaultDesc += "\n" + "LastAutumn_CompleteTowerUpgradeDesc".Translate();
        else if (EnergyTowerConstruction.UsesPartialDeliveries(next.upgradeProject))
            command.defaultDesc += "\n" + "LastAutumn_PartialTowerUpgradeDesc".Translate();
        AcceptanceReport report = GenConstruct.CanPlaceBlueprintAt(next.upgradeProject, Position, Rotation, Map);
        if (!report.Accepted)
            command.Disable(report.Reason);

        yield return command;
    }

    internal Thing FindUpgradeProject(ThingDef projectDef)
    {
        foreach (Thing thing in Position.GetThingList(Map))
        {
            if (thing.Position == Position && thing.Faction == Faction &&
                (thing.def.entityDefToBuild == projectDef || thing.def == projectDef))
            {
                return thing;
            }
        }

        return null;
    }

    private void PlaceUpgradeProject(ChapterDef next)
    {
        if (!Spawned || Faction != Faction.OfPlayer || Chapter?.nextChapter != next ||
            !GenConstruct.CanPlaceBlueprintAt(next.upgradeProject, Position, Rotation, Map).Accepted)
        {
            return;
        }

        GenConstruct.PlaceBlueprintForBuild(next.upgradeProject, Position, Map, Rotation, Faction, stuff: null);
        SelectUpgradeProject(next.upgradeProject);
    }

    private void SelectUpgradeProject(ThingDef projectDef)
    {
        if (Spawned && FindUpgradeProject(projectDef) is Thing project)
        {
            Find.Selector.ClearSelection();
            Find.Selector.Select(project);
        }
    }
}

public sealed class Dialog_SetTowerManualHeatOutput : Window
{
    private readonly Building_EnergyTower tower;
    private int targetValue;
    private string inputBuffer;

    public Dialog_SetTowerManualHeatOutput(Building_EnergyTower tower)
    {
        this.tower = tower;
        int maxOutput = Mathf.Max(1, Mathf.RoundToInt(tower.MaxHeatOutputPerSecond));
        targetValue = Mathf.Clamp(Mathf.RoundToInt(tower.ManualHeatOutputPerSecond), 0, maxOutput);
        inputBuffer = targetValue.ToString();
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new Vector2(380f, 224f);

    public override void DoWindowContents(Rect inRect)
    {
        if (tower == null || tower.Destroyed || !tower.Spawned || tower.MaxHeatOutputPerSecond <= 0f)
        {
            Close();
            return;
        }

        int maxOutput = Mathf.Max(1, Mathf.RoundToInt(tower.MaxHeatOutputPerSecond));
        targetValue = Mathf.Clamp(targetValue, 0, maxOutput);

        if (Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
        {
            ApplyAndClose();
            Event.current.Use();
            return;
        }

        float networkDemand = 0f;
        HeatingNetwork network = tower.Map?.GetComponent<HeatingNetwork>();
        if (network != null && network.TryGetNetworkSnapshot(tower, out NetworkSnapshot snapshot))
            networkDemand = snapshot.CurrentDemand;

        float estimatedCoalPerDay = tower.EstimateCoalConsumptionPerDay(targetValue);
        float curY = inRect.y;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        Rect titleRect = new Rect(inRect.x, curY, inRect.width, 26f);
        Widgets.Label(titleRect, "LastAutumn_SetManualHeatTitle".Translate(targetValue));
        curY += 26f;

        GUI.color = ColoredText.SubtleGrayColor;
        Rect demandRect = new Rect(inRect.x, curY, inRect.width, 20f);
        Widgets.Label(demandRect, "LastAutumn_SetManualHeatNetworkInfo".Translate(
            HeatingNetwork.FormatHeat(networkDemand),
            maxOutput));
        curY += 20f;

        Rect coalRect = new Rect(inRect.x, curY, inRect.width, 20f);
        Widgets.Label(coalRect, "LastAutumn_SetManualHeatCoalEstimate".Translate(
            estimatedCoalPerDay.ToString("0.#"),
            (tower.CoalEfficiency / tower.FuelFactor(targetValue)).ToStringPercent("F0")));
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        curY += 26f;

        Rect sliderRect = new Rect(inRect.x, curY, inRect.width, 28f);
        int slid = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, targetValue, 0f, maxOutput,
            middleAlignment: true, leftAlignedLabel: "0", rightAlignedLabel: maxOutput.ToString(), roundTo: 1f));
        if (slid != targetValue)
        {
            targetValue = slid;
            inputBuffer = targetValue.ToString();
        }
        curY += 34f;

        Rect inputRow = new Rect(inRect.x, curY, inRect.width, 26f);
        Rect labelRect = new Rect(inputRow.x, inputRow.y, inputRow.width * 0.55f, inputRow.height);
        Rect fieldRect = new Rect(labelRect.xMax + 8f, inputRow.y, inputRow.width * 0.45f - 8f, inputRow.height);
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(labelRect, "LastAutumn_ManualHeatInputLabel".Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.TextFieldNumeric(fieldRect, ref targetValue, ref inputBuffer, 0f, maxOutput);

        float buttonWidth = (inRect.width - 10f) * 0.5f;
        Rect cancelRect = new Rect(inRect.x, inRect.yMax - 30f, buttonWidth, 30f);
        Rect okRect = new Rect(cancelRect.xMax + 10f, inRect.yMax - 30f, buttonWidth, 30f);
        if (Widgets.ButtonText(cancelRect, "CancelButton".Translate()))
            Close();
        if (Widgets.ButtonText(okRect, "OK".Translate()))
            ApplyAndClose();
    }

    private void ApplyAndClose()
    {
        if (int.TryParse(inputBuffer, out int parsed))
            targetValue = parsed;

        tower.SetManualHeatOutput(Mathf.Clamp(targetValue, 0f, tower.MaxHeatOutputPerSecond));
        Close();
    }
}

public sealed class EnergyTowerStage : DefModExtension
{
    public ChapterDef chapter;
}

public sealed class PlaceWorker_DevEnergyTower : PlaceWorker
{
    // Vanilla shows every build designator in god mode before consulting place workers.
    public override bool IsBuildDesignatorVisible(BuildableDef def) => false;

    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null) =>
        Prefs.DevMode && DebugSettings.godMode;
}

public sealed class Building_EnergyTowerUpgrade : Building
{
    protected override void Tick()
    {
        // The first tick runs after the vanilla frame has completed construction and transferred selection.
        LastAutumnCampaign campaign = Current.Game.GetComponent<LastAutumnCampaign>();
        bool selected = Find.Selector.IsSelected(this);
        bool completed = campaign.TryCompleteUpgrade(this);
        Destroy();

        if (completed && selected && campaign.Tower.Spawned)
            Find.Selector.Select(campaign.Tower, playSound: false);
    }
}

public sealed class PlaceWorker_EnergyTowerUpgrade : PlaceWorker
{
    // Keep normal construction permissions for all ideologies and hide the project from Architect.
    public override bool IsBuildDesignatorVisible(BuildableDef def) => false;

    public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot,
        Map map, Thing thingToIgnore = null, Thing thing = null)
    {
        Building_EnergyTower tower = Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
        if (tower?.Spawned == true && tower.Map == map && tower.Position == loc && tower.Rotation == rot &&
            tower.Chapter?.nextChapter?.upgradeProject == checkingDef)
        {
            return AcceptanceReport.WasAccepted;
        }

        return new AcceptanceReport("LastAutumn_UpgradeRequiresTower".Translate());
    }
}
