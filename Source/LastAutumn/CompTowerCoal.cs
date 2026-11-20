using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public interface IEnergyTowerEfficiencyModifier
{
    float EfficiencyMultiplier { get; }
}

public class CompProperties_CoalRefuelable : CompProperties_Refuelable
{
    public CompProperties_CoalRefuelable()
    {
        compClass = typeof(CompCoalRefuelable);
    }

    internal CompProperties_CoalRefuelable Clone() => (CompProperties_CoalRefuelable)MemberwiseClone();
}

public class CompCoalRefuelable : CompRefuelable
{
    private CompProperties_CoalRefuelable instanceProps;

    protected CompProperties_CoalRefuelable EnsureInstanceProps()
    {
        if (instanceProps == null)
        {
            instanceProps = ((CompProperties_CoalRefuelable)props).Clone();
            ApplyLocalizedLabels(instanceProps);
            props = instanceProps;
        }
        return instanceProps;
    }

    private static void ApplyLocalizedLabels(CompProperties_CoalRefuelable target)
    {
        if (LanguageDatabase.activeLanguage == null)
            return;

        if (Translator.CanTranslate("LastAutumn_CoalLabel"))
            target.fuelLabel = "LastAutumn_CoalLabel".Translate();
        if (Translator.CanTranslate("LastAutumn_CoalGizmoLabel"))
            target.fuelGizmoLabel = "LastAutumn_CoalGizmoLabel".Translate();
        if (Translator.CanTranslate("LastAutumn_OutOfCoal"))
            target.outOfFuelMessage = "LastAutumn_OutOfCoal".Translate();
    }

    public override void Initialize(CompProperties props)
    {
        this.props = props;
        EnsureInstanceProps();
        base.Initialize(this.props);
    }

    public override void PostExposeData()
    {
        EnsureInstanceProps();
        base.PostExposeData();
    }

    public override void PostSpawnSetup(bool respawningAfterLoad)
    {
        EnsureInstanceProps();
        ApplyLocalizedLabels(instanceProps);
        base.PostSpawnSetup(respawningAfterLoad);
    }
}

public sealed class CompProperties_TowerCoal : CompProperties_CoalRefuelable
{
    public float coalPerHeatSecond = 0.001f;
    public float baseEfficiency = 1f;

    public CompProperties_TowerCoal()
    {
        compClass = typeof(CompTowerCoal);
    }
}

public sealed class CompTowerCoal : CompCoalRefuelable
{
    public new CompProperties_TowerCoal Props => (CompProperties_TowerCoal)EnsureInstanceProps();

    public float BaseCoalPerHeatSecond => Props.coalPerHeatSecond;
    public float BaseEfficiency => Props.baseEfficiency;

    internal void SetFuelCapacity(float capacity)
    {
        CompProperties_TowerCoal instance = Props;
        bool enabling = instance.fuelCapacity == 0f && capacity > 0f;
        instance.fuelCapacity = capacity;
        if (enabling)
            TargetFuelLevel = instance.initialConfigurableTargetFuelLevel;
        else if (TargetFuelLevel > capacity)
            TargetFuelLevel = capacity;
    }

    public override string CompInspectStringExtra() => Props.fuelCapacity > 0f ? base.CompInspectStringExtra() : null;

    public override void PostDraw()
    {
        if (Props.fuelCapacity <= 0f)
            return;

        base.PostDraw();
        if (parent is Building_EnergyTower tower && !HasFuel && tower.HasUnmetHeatDemand && parent.Spawned)
            parent.Map.overlayDrawer.DrawOverlay(parent, OverlayTypes.OutOfFuel);
    }

    public override IEnumerable<Gizmo> CompGetGizmosExtra()
    {
        if (Props.fuelCapacity <= 0f)
            yield break;

        foreach (Gizmo gizmo in base.CompGetGizmosExtra())
        {
            if (gizmo is Command_SetTargetFuelLevel existing)
            {
                yield return new Command_Action
                {
                    defaultLabel = existing.defaultLabel,
                    defaultDesc = existing.defaultDesc,
                    icon = existing.icon,
                    action = () => Find.WindowStack.Add(new Dialog_SetTargetCoalLevel(this))
                };
                continue;
            }
            yield return gizmo;
        }
    }
}

public sealed class Dialog_SetTargetCoalLevel : Window
{
    private readonly CompTowerCoal comp;
    private int targetValue;
    private string inputBuffer;

    public Dialog_SetTargetCoalLevel(CompTowerCoal comp)
    {
        this.comp = comp;
        targetValue = Mathf.RoundToInt(comp.TargetFuelLevel);
        inputBuffer = targetValue.ToString();
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new Vector2(360f, 195f);

    public override void DoWindowContents(Rect inRect)
    {
        int maxCapacity = Mathf.Max(1, Mathf.RoundToInt(comp.Props.fuelCapacity));
        targetValue = Mathf.Clamp(targetValue, 0, maxCapacity);

        if (Event.current.type == EventType.KeyDown &&
            (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter))
        {
            ApplyAndClose();
            Event.current.Use();
            return;
        }

        float curY = inRect.y;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        Rect titleRect = new Rect(inRect.x, curY, inRect.width, 26f);
        Widgets.Label(titleRect, "LastAutumn_SetTargetCoalLevel".Translate(targetValue));
        curY += 26f;

        GUI.color = ColoredText.SubtleGrayColor;
        Rect infoRect = new Rect(inRect.x, curY, inRect.width, 22f);
        Widgets.Label(infoRect, "LastAutumn_TowerCoalStorageStatus".Translate(Mathf.FloorToInt(comp.Fuel), maxCapacity));
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        curY += 28f;

        Rect sliderRect = new Rect(inRect.x, curY, inRect.width, 28f);
        int slid = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, targetValue, 0f, maxCapacity,
            middleAlignment: true, leftAlignedLabel: "0", rightAlignedLabel: maxCapacity.ToString(), roundTo: 1f));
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
        Widgets.Label(labelRect, "LastAutumn_TargetCoalInputLabel".Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.TextFieldNumeric(fieldRect, ref targetValue, ref inputBuffer, 0f, maxCapacity);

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
        comp.TargetFuelLevel = Mathf.Clamp(targetValue, 0f, comp.Props.fuelCapacity);
        Close();
    }
}
