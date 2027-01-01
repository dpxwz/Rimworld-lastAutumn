using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using static LastAutumn.TowerBlueprint;

namespace LastAutumn;

public sealed partial class Building_EnergyTower
{
    internal const int WattsPerHeat = 6;
    private double modulePoints;
    private HashSet<string> legacyResearch;
    private bool boosted;
    private int powerHeatTarget;
    private float convertedHeat;
    private int fuelOrder;
    private CompTowerGenerator generator;

    internal string Boiler => BlueprintPlan[0];
    internal string Core => BlueprintPlan[1];
    // Keep fractional earnings, but don't leave a whole point locked behind
    // floating point noise after e.g. 1,000 consecutive 0.1-point payments.
    internal double ModulePoints => Math.Round(modulePoints, 8);
    internal double PointsPerHeat => (Core == "Diagnostics" ? 1.25 : 1.0) / 10000;
    internal double PointsPerDay => currentHeatOutputPerSecond * PointsPerHeat *
        GenDate.TicksPerDay / GenTicks.TicksPerRealSecond;
    internal int PowerHeatTarget => Core == "Thermoelectric" ? powerHeatTarget : 0;
    internal float ConvertedWatts => convertedHeat * WattsPerHeat;
    internal int FuelOrder => fuelOrder;

    internal bool TierAvailable(Slot slot)
    {
        if ((Chapter?.number ?? 0) < slot.Chapter || slot.Tier == 0)
            return false;
        if (slot.Tier == 1)
            return true;
        foreach (var previous in Slots)
            if (previous.Tier == slot.Tier - 1)
                foreach (var option in previous.Options)
                    if (TowerModuleResearch.Project(option.Key).IsFinished)
                        return true;
        return false;
    }

    internal bool Research(ResearchProjectDef project)
    {
        Slot slot = TowerModuleResearch.SlotFor(project);
        if (slot == null || !Spawned || Faction != Faction.OfPlayer || !TierAvailable(slot) ||
            ModulePoints < project.baseCost || project.IsFinished)
            return false;
        TowerModuleResearch.Complete(project);
        modulePoints = ModulePoints - project.baseCost;
        return true;
    }

    private void ExposeModules()
    {
        Scribe_Values.Look(ref modulePoints, "modulePoints");
        Scribe_Values.Look(ref boosted, "towerBoosted");
        Scribe_Values.Look(ref powerHeatTarget, "powerHeatTarget");
        Scribe_Values.Look(ref convertedHeat, "convertedHeat");
        Scribe_Values.Look(ref fuelOrder, "towerFuelOrder");
        Scribe_Deep.Look(ref installedModules, "installedTowerModules", this);
        ExposeControl();
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            ExposeDistribution();
        if (Scribe.mode == LoadSaveMode.LoadingVars || legacyResearch != null)
            Scribe_Collections.Look(ref legacyResearch, "learnedTowerModules", LookMode.Value);
        if (Scribe.mode != LoadSaveMode.LoadingVars)
            return;

        if (installedModules == null)
        {
            // Only the previous paid system had a learned list. Never convert free previews.
            installedModules = NewModuleHolder();
            for (int i = 0; i < Slots.Length; i++)
            {
                string key = null;
                Scribe_Values.Look(ref key, "blueprint" + Slots[i].Key);
                if (Slots[i].Tier > 0 && Slots[i].Find(key) != null && legacyResearch?.Contains(key) == true)
                    installedModules.TryAdd(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(Thing_TowerModule.Prefix + key)));
            }
        }
        RefreshInstalledModules();
        ExposeDistribution();
        boosted &= Boiler == "Pulverized";
        if (Core != "Thermoelectric")
            convertedHeat = 0f;
        fuelOrder = Mathf.Clamp(fuelOrder, 0, 5);
    }

    private void MigrateResearch()
    {
        foreach (Slot slot in Slots)
            if (slot.Tier > 0)
                foreach (Module module in slot.Options)
                    if (legacyResearch.Contains(module.Key))
                        TowerModuleResearch.Complete(TowerModuleResearch.Project(module.Key));
        legacyResearch = null;
    }

    private void ModulesChanged()
    {
        manualHeatOutputPerSecond = Mathf.Min(manualHeatOutputPerSecond, MaxHeatOutputPerSecond);
        powerHeatTarget = Mathf.Min(powerHeatTarget, Mathf.FloorToInt(MaxHeatOutputPerSecond));
        ResetCurrentOutput();
        RefreshHeatingNetworkOverlay();
    }

    private float OutputFactor => (1f + (Boiler == "Pressure" ? .3f : 0f) + (Core == "Dual" ? .3f : 0f))
        * (boosted ? 1.5f : 1f);

    internal float FuelFactor(float heat) => Boiler switch
    {
        "Efficient" => .8f,
        "Pressure" => 1.15f,
        "Slow" => heat < MaxHeatOutputPerSecond * .6f ? .6f : 1.2f,
        "Pulverized" when boosted => 2f,
        _ => 1f
    };

    private float WearFactor => (Suppressing ? 5f : 1f) * (boosted ? 2f : 1f) * (Core switch
    {
        "Reinforced" => .65f,
        "Dual" => 1.5f,
        "Regulator" when currentHeatOutputPerSecond >= MaxHeatOutputPerSecond * .6f => 1.5f,
        _ => 1f
    });

    internal float DailyWearAt(float value)
    {
        if (!Suppressing && Core == "Regulator" && !IsMaintenanceShutdown && currentHeatOutputPerSecond > 0f &&
            currentHeatOutputPerSecond < MaxHeatOutputPerSecond * .6f)
            return -10f;
        return GetDailyMaintenanceDecayRate(value, MaintenanceDecayMultiplier);
    }

    private void UpdateTowerPower()
    {
        if (Core == "Thermoelectric" || generator != null)
        {
            generator ??= GetComp<CompTowerGenerator>();
            generator?.SetWatts(ConvertedWatts);
        }
    }

    internal void SetPowerHeat(int heat)
    {
        powerHeatTarget = Mathf.Clamp(heat, 0, Mathf.FloorToInt(MaxHeatOutputPerSecond));
        RefreshHeatingNetworkOverlay();
    }

    private IEnumerable<Gizmo> ModuleCommands()
    {
        if (Control == "Suppressor")
            yield return new Command_Toggle
            {
                icon = Installed(3).def.uiIcon,
                defaultLabel = TowerBlueprint.Label("Suppressor"),
                defaultDesc = TowerBlueprint.Label("SuppressorHelp"),
                isActive = () => Suppressing,
                toggleAction = () => suppressorEnabled = !suppressorEnabled
            };
        if (Control == "Defence")
            yield return SteamCommand();
        foreach (Gizmo command in DistributionCommands())
            yield return command;
        if (Boiler == "Pulverized")
            yield return new Command_Toggle
            {
                icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/TowerModuleBoiler"),
                defaultLabel = TowerBlueprint.Label("Boost"),
                defaultDesc = TowerBlueprint.Label("PulverizedRule"),
                isActive = () => boosted,
                toggleAction = ToggleCombustion
            };
        if (Boiler == "Mixed")
            yield return new Command_Action
            {
                icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/TowerModuleBoiler"),
                defaultLabel = TowerBlueprint.Label("Order"),
                defaultDesc = TowerBlueprint.Label("MixedRule") + "\n" + TowerFuel.OrderLabel(fuelOrder),
                action = () =>
                {
                    var options = new List<FloatMenuOption>();
                    for (int i = 0; i < 6; i++)
                    {
                        int order = i;
                        options.Add(new FloatMenuOption(TowerFuel.OrderLabel(i), () => fuelOrder = order));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
            };
        if (Core == "Thermoelectric")
            yield return new Command_Action
            {
                icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/TowerModuleCore"),
                defaultLabel = "LA_Plan_PowerTarget".Translate(PowerHeatTarget),
                defaultDesc = TowerBlueprint.Label("PowerHelp"),
                action = () => Find.WindowStack.Add(new Dialog_TowerConversion(this))
            };
    }

    internal void ToggleCombustion()
    {
        if (Boiler != "Pulverized")
            return;
        boosted = !boosted;
        ModulesChanged();
    }
}

public sealed class CompTowerGenerator : CompPowerTrader
{
    public override void SetUpPowerVars()
    {
        base.SetUpPowerVars();
        PowerOutput = ((Building_EnergyTower)parent).ConvertedWatts;
    }

    internal void SetWatts(float watts)
    {
        if (watts > 0 && !PowerOn)
            PowerOn = true;
        PowerOutput = watts;
    }

    public override string CompInspectStringExtra() => parent is Building_EnergyTower { Core: "Thermoelectric" }
        ? base.CompInspectStringExtra() : null;
}

internal sealed class Dialog_TowerConversion : Window
{
    private readonly Building_EnergyTower tower;
    private int target;
    private string buffer;

    internal Dialog_TowerConversion(Building_EnergyTower tower)
    {
        this.tower = tower;
        target = tower.PowerHeatTarget;
        buffer = target.ToString();
        doCloseX = forcePause = absorbInputAroundWindow = true;
    }

    public override Vector2 InitialSize => new(480, 270);

    public override void DoWindowContents(Rect r)
    {
        int max = Mathf.FloorToInt(tower.MaxHeatOutputPerSecond);
        Widgets.Label(new Rect(0, 0, r.width - 24, 60), "LA_Plan_PowerHelp".Translate());
        int value = Mathf.RoundToInt(Widgets.HorizontalSlider(new Rect(0, 70, r.width, 25), target, 0, max));
        if (value != target)
        {
            target = value;
            buffer = target.ToString();
        }
        Widgets.TextFieldNumeric(new Rect(0, 110, 88, 30), ref target, ref buffer, 0, max);
        float capacity = tower.EffectiveMaxHeatOutputPerSecond;
        if (tower.IsManualHeatOutput)
            capacity = Mathf.Min(capacity, tower.ManualHeatOutputPerSecond);
        capacity = Mathf.Max(0f, capacity - tower.RadialHeatRequest);
        float power = Mathf.Min(target, capacity);
        Widgets.Label(new Rect(98, 112, r.width - 98, 56),
            "LA_Plan_Allocation".Translate((power * Building_EnergyTower.WattsPerHeat).ToString("0"),
                Mathf.Max(0f, capacity - power - tower.FlushHeat).ToString("0.#")));
        if (Widgets.ButtonText(new Rect(r.width / 2 - 80, 184, 160, 36), "Accept".Translate()))
        {
            tower.SetPowerHeat(target);
            Close();
        }
    }
}
