using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class WaterTankProperties : DefModExtension
{
    public float maxStoredHeat = 150000f;
    public float maxChargePerSecond = 200f;
    public float maxDischargePerSecond = 250f;
    public float minHeatLossPerSecond = 2f;
    public float heatLossPerDegreeBelowOptimal = 0.15f;
    public float optimalAmbientTemperature = 100f;
}

public sealed class Building_WaterTank : Building_HeatStorage
{
    private const float StoredHeatEpsilon = 0.001f;
    private const float FlowEpsilon = 0.05f;

    private float storedHeat;
    private bool allowCharging = true;
    private float lastNetworkHeatFlowPerSecond;
    private float lastNaturalHeatLossPerSecond;
    private OverlayHandle? switchedOffOverlay;

    private WaterTankProperties Properties => def.GetModExtension<WaterTankProperties>();
    private CompFlickable Flickable => GetComp<CompFlickable>();
    private CompBreakdownable Breakdownable => GetComp<CompBreakdownable>();

    public bool IsSwitchedOn => Flickable == null || Flickable.SwitchIsOn;
    public bool IsBrokenDown => Breakdownable != null && Breakdownable.BrokenDown;
    public bool CanTransferHeat => Spawned && IsSwitchedOn && !IsBrokenDown;
    public float AmbientRoomTemperature => Spawned ? AmbientTemperature : 21f;

    public override float StoredHeat => Mathf.Clamp(storedHeat, 0f, MaxStoredHeat);
    public override float MaxStoredHeat => Mathf.Max(0f, Properties?.maxStoredHeat ?? 0f);
    public override float MaxChargePerSecond => Mathf.Max(0f, Properties?.maxChargePerSecond ?? 0f);
    public override float MaxDischargePerSecond => Mathf.Max(0f, Properties?.maxDischargePerSecond ?? 0f);
    public override float OptimalAmbientTemperature => Properties?.optimalAmbientTemperature ?? 100f;
    public override float MinHeatLossPerSecond => Mathf.Max(0f, Properties?.minHeatLossPerSecond ?? 0f);
    public override float LastNetworkHeatFlowPerSecond => lastNetworkHeatFlowPerSecond;
    public override float LastNaturalHeatLossPerSecond => lastNaturalHeatLossPerSecond;
    public override bool IsStorageSwitchedOffForUI => !IsSwitchedOn;
    public override bool AllowChargingForUI => allowCharging;

    public override float PotentialNaturalHeatLossPerSecond
    {
        get
        {
            float slope = Mathf.Max(0f, Properties?.heatLossPerDegreeBelowOptimal ?? 0f);
            float deltaBelowOptimal = Mathf.Max(0f, OptimalAmbientTemperature - AmbientRoomTemperature);
            return MinHeatLossPerSecond + deltaBelowOptimal * slope;
        }
    }

    public override float CurrentNaturalHeatLossPerSecond =>
        storedHeat > StoredHeatEpsilon ? PotentialNaturalHeatLossPerSecond : 0f;

    public override float MaxChargeIntakeThisSecond
    {
        get
        {
            if (!CanTransferHeat || !allowCharging || MaxStoredHeat <= 0f)
                return 0f;
            float roomLeft = Mathf.Max(0f, MaxStoredHeat - storedHeat);
            return Mathf.Min(MaxChargePerSecond, roomLeft);
        }
    }

    public override float MaxDischargeOutputThisSecond
    {
        get
        {
            if (!CanTransferHeat || storedHeat <= StoredHeatEpsilon)
                return 0f;
            return Mathf.Min(MaxDischargePerSecond, storedHeat);
        }
    }

    public override float EstimatedChargeDemandForSnapshot
    {
        get
        {
            if (!CanTransferHeat || !allowCharging || MaxStoredHeat <= 0f)
                return 0f;
            float expectedAfterLoss = Mathf.Max(0f, storedHeat - CurrentNaturalHeatLossPerSecond);
            float roomLeft = Mathf.Max(0f, MaxStoredHeat - expectedAfterLoss);
            return Mathf.Min(MaxChargePerSecond, roomLeft);
        }
    }

    public override float EstimatedDischargeAvailableForSnapshot
    {
        get
        {
            if (!CanTransferHeat || storedHeat <= StoredHeatEpsilon)
                return 0f;
            float expectedAfterLoss = Mathf.Max(0f, storedHeat - CurrentNaturalHeatLossPerSecond);
            return Mathf.Min(MaxDischargePerSecond, expectedAfterLoss);
        }
    }

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        storedHeat = Mathf.Clamp(storedHeat, 0f, MaxStoredHeat);
        UpdateSwitchedOffOverlay();
    }

    public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
    {
        base.DeSpawn(mode);
        switchedOffOverlay = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref storedHeat, "storedHeat", 0f);
        Scribe_Values.Look(ref allowCharging, "allowCharging", true);
        Scribe_Values.Look(ref lastNetworkHeatFlowPerSecond, "lastNetworkHeatFlowPerSecond", 0f);
        Scribe_Values.Look(ref lastNaturalHeatLossPerSecond, "lastNaturalHeatLossPerSecond", 0f);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            storedHeat = Mathf.Clamp(storedHeat, 0f, MaxStoredHeat);
    }

    protected override void ReceiveCompSignal(string signal)
    {
        base.ReceiveCompSignal(signal);
        if (signal is CompFlickable.FlickedOnSignal or CompFlickable.FlickedOffSignal)
        {
            UpdateSwitchedOffOverlay();
            if (Spawned && Map != null)
                Map.GetComponent<HeatingNetwork>()?.RefreshOverlayMeshes(SectionLayer_HeatingOverlay.ShouldShowOverlay(Map));
        }
    }

    public override void BeginNetworkTick()
    {
        lastNetworkHeatFlowPerSecond = 0f;
        lastNaturalHeatLossPerSecond = 0f;
    }

    public override float ApplyNaturalHeatLoss()
    {
        if (storedHeat <= StoredHeatEpsilon)
        {
            storedHeat = 0f;
            lastNaturalHeatLossPerSecond = 0f;
            return 0f;
        }

        float loss = Mathf.Min(storedHeat, PotentialNaturalHeatLossPerSecond);
        storedHeat = Mathf.Max(0f, storedHeat - loss);
        if (storedHeat < StoredHeatEpsilon)
            storedHeat = 0f;
        lastNaturalHeatLossPerSecond = loss;
        return loss;
    }

    public override float ReceiveCharge(float amount)
    {
        if (!CanTransferHeat || !allowCharging || amount <= 0f)
            return 0f;

        float accepted = Mathf.Min(amount, MaxChargeIntakeThisSecond);
        if (accepted <= 0f)
            return 0f;

        storedHeat = Mathf.Min(MaxStoredHeat, storedHeat + accepted);
        lastNetworkHeatFlowPerSecond += accepted;
        return accepted;
    }

    public override float DischargeHeat(float amount)
    {
        if (!CanTransferHeat || amount <= 0f)
            return 0f;

        float discharged = Mathf.Min(amount, MaxDischargeOutputThisSecond);
        if (discharged <= 0f)
            return 0f;

        storedHeat = Mathf.Max(0f, storedHeat - discharged);
        if (storedHeat < StoredHeatEpsilon)
            storedHeat = 0f;
        lastNetworkHeatFlowPerSecond -= discharged;
        return discharged;
    }

    public override void SpendStoredFraction(float fraction)
    {
        if (CanTransferHeat)
            storedHeat -= StoredHeat * Mathf.Clamp01(fraction);
    }

    internal void SetStoredHeatForDev(float amount)
    {
        storedHeat = Mathf.Clamp(amount, 0f, MaxStoredHeat);
        lastNetworkHeatFlowPerSecond = 0f;
        if (Spawned && Map != null)
            Map.GetComponent<HeatingNetwork>()?.RefreshOverlayMeshes(SectionLayer_HeatingOverlay.ShouldShowOverlay(Map));
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        if (Spawned && Faction == Faction.OfPlayer)
        {
            yield return new Gizmo_WaterTankHeatStatus(this);
            yield return new Command_Toggle
            {
                defaultLabel = "LastAutumn_WaterTankAllowChargingLabel".Translate(),
                defaultDesc = "LastAutumn_WaterTankAllowChargingDesc".Translate(),
                icon = def.uiIcon,
                isActive = () => allowCharging,
                toggleAction = () =>
                {
                    allowCharging = !allowCharging;
                    Map?.GetComponent<HeatingNetwork>()?.RefreshOverlayMeshes(SectionLayer_HeatingOverlay.ShouldShowOverlay(Map));
                }
            };
        }

        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;

        if (Spawned && Prefs.DevMode)
        {
            yield return new Command_Action
            {
                defaultLabel = "DEV: Fill heat (100%)",
                action = () => SetStoredHeatForDev(MaxStoredHeat)
            };
            yield return new Command_Action
            {
                defaultLabel = "DEV: Empty heat (0%)",
                action = () => SetStoredHeatForDev(0f)
            };
        }
    }

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        if (!Spawned)
            return details;

        string storageLine = "LastAutumn_WaterTankStoredLine".Translate(
            FormatStoredHeat(StoredHeat),
            FormatStoredHeat(MaxStoredHeat),
            HeatingNetwork.FormatPercent(StoredHeatPercent));

        string stateLine = FormatStateLine();

        string lossLine = storedHeat > StoredHeatEpsilon
            ? "LastAutumn_WaterTankLossActiveLine".Translate(
                HeatingNetwork.FormatHeat(PotentialNaturalHeatLossPerSecond),
                AmbientRoomTemperature.ToStringTemperature("F0"),
                HeatingNetwork.FormatHeat(MinHeatLossPerSecond),
                OptimalAmbientTemperature.ToStringTemperature("F0"))
            : "LastAutumn_WaterTankLossEmptyLine".Translate(
                HeatingNetwork.FormatHeat(PotentialNaturalHeatLossPerSecond),
                AmbientRoomTemperature.ToStringTemperature("F0"),
                HeatingNetwork.FormatHeat(MinHeatLossPerSecond),
                OptimalAmbientTemperature.ToStringTemperature("F0"));

        string networkLine = Map.GetComponent<HeatingNetwork>().DescribeNetwork(this, includeComposition: false);
        string combined = storageLine + "\n" + stateLine + "\n" + lossLine + "\n" + networkLine;
        return string.IsNullOrEmpty(details) ? combined : details + "\n" + combined;
    }

    private string FormatStateLine()
    {
        if (!IsSwitchedOn)
            return "LastAutumn_WaterTankStatusSwitchedOff".Translate();
        if (IsBrokenDown)
            return "LastAutumn_WaterTankStatusBrokenDown".Translate();

        if (lastNetworkHeatFlowPerSecond > FlowEpsilon)
        {
            float netRate = lastNetworkHeatFlowPerSecond - lastNaturalHeatLossPerSecond;
            if (StoredHeatPercent >= 0.999f && Mathf.Abs(netRate) <= FlowEpsilon)
            {
                return "LastAutumn_WaterTankStatusMaintaining".Translate(
                    HeatingNetwork.FormatHeat(lastNetworkHeatFlowPerSecond));
            }
            return "LastAutumn_WaterTankStatusCharging".Translate(
                HeatingNetwork.FormatHeat(lastNetworkHeatFlowPerSecond),
                HeatingNetwork.FormatSignedHeat(netRate));
        }

        if (lastNetworkHeatFlowPerSecond < -FlowEpsilon)
        {
            return "LastAutumn_WaterTankStatusDischarging".Translate(
                HeatingNetwork.FormatHeat(-lastNetworkHeatFlowPerSecond));
        }

        if (!allowCharging)
            return "LastAutumn_WaterTankStatusDischargeOnly".Translate();
        if (storedHeat <= StoredHeatEpsilon)
            return "LastAutumn_WaterTankStatusEmpty".Translate();
        return "LastAutumn_WaterTankStatusIdle".Translate();
    }

    internal static string FormatStoredHeat(float value)
    {
        if (value < 0.5f)
            return "0";
        if (value >= 10000f)
            return (value / 1000f).ToString("0.#") + "k";
        return Mathf.RoundToInt(value).ToString();
    }

    private void UpdateSwitchedOffOverlay()
    {
        if (!Spawned)
            return;

        if (IsSwitchedOn)
        {
            if (switchedOffOverlay.HasValue)
                Map.overlayDrawer.Disable(this, ref switchedOffOverlay);
        }
        else if (!switchedOffOverlay.HasValue)
        {
            switchedOffOverlay = Map.overlayDrawer.Enable(this, OverlayTypes.PowerOff);
        }
    }
}

public sealed class Gizmo_WaterTankHeatStatus : Gizmo
{
    private static readonly Color BarBgColor = new Color(0.08f, 0.09f, 0.11f, 0.95f);
    private static readonly Color CoolFillColor = new Color(0.28f, 0.64f, 0.86f);
    private static readonly Color WarmFillColor = new Color(0.95f, 0.58f, 0.18f);
    private static readonly Color HotFillColor = new Color(0.96f, 0.34f, 0.18f);
    private static readonly Color ChargingTextColor = new Color(0.32f, 0.90f, 0.48f);
    private static readonly Color DischargingTextColor = new Color(1f, 0.66f, 0.18f);

    private readonly IHeatStorage tank;

    internal Gizmo_WaterTankHeatStatus(IHeatStorage tank)
    {
        this.tank = tank;
        Order = -99f;
    }

    public override float GetWidth(float maxWidth) => 148f;

    public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
    {
        Rect rect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
        Widgets.DrawWindowBackground(rect);

        Rect inner = rect.ContractedBy(6f);

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        Rect labelRect = new Rect(inner.x, inner.y, inner.width, inner.height * 0.45f);
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.UpperLeft;
        GUI.color = Color.white;
        Widgets.Label(labelRect, "LastAutumn_WaterTankGizmoLabel".Translate());

        float flow = tank.LastNetworkHeatFlowPerSecond;
        if (Mathf.Abs(flow) > 0.05f)
        {
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = flow > 0f ? ChargingTextColor : DischargingTextColor;
            Widgets.Label(labelRect, HeatingNetwork.FormatSignedHeat(flow) + "/s");
        }

        Rect barRect = new Rect(inner.x, inner.y + inner.height * 0.48f, inner.width, inner.height * 0.52f);
        float fillPct = tank.StoredHeatPercent;
        Color fillColor = fillPct < 0.5f
            ? Color.Lerp(CoolFillColor, WarmFillColor, fillPct * 2f)
            : Color.Lerp(WarmFillColor, HotFillColor, (fillPct - 0.5f) * 2f);

        Widgets.DrawBoxSolid(barRect, BarBgColor);
        if (fillPct > 0.001f)
            Widgets.DrawBoxSolid(new Rect(barRect.x, barRect.y, barRect.width * fillPct, barRect.height), fillColor);
        GUI.color = new Color(0.45f, 0.50f, 0.56f, 0.85f);
        Widgets.DrawBox(barRect, 1);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = Color.white;
        string barText = $"{Building_WaterTank.FormatStoredHeat(tank.StoredHeat)} / {Building_WaterTank.FormatStoredHeat(tank.MaxStoredHeat)}";
        Widgets.Label(barRect, barText);

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;

        if (Mouse.IsOver(rect))
        {
            TooltipHandler.TipRegion(rect, () => BuildTooltip(), tank.Node.thingIDNumber ^ 0x51A7E2);
        }

        return new GizmoResult(GizmoState.Clear);
    }

    private string BuildTooltip()
    {
        if (tank is not Building_WaterTank water)
            return TowerBlueprint.Label("RecirculationHelp");
        return "LastAutumn_WaterTankGizmoTip".Translate(
            Building_WaterTank.FormatStoredHeat(tank.StoredHeat),
            Building_WaterTank.FormatStoredHeat(tank.MaxStoredHeat),
            HeatingNetwork.FormatPercent(tank.StoredHeatPercent),
            HeatingNetwork.FormatHeat(water.MaxChargePerSecond),
            HeatingNetwork.FormatHeat(water.MaxDischargePerSecond),
            HeatingNetwork.FormatHeat(tank.CurrentNaturalHeatLossPerSecond),
            HeatingNetwork.FormatHeat(water.PotentialNaturalHeatLossPerSecond),
            water.AmbientRoomTemperature.ToStringTemperature("F0"),
            HeatingNetwork.FormatHeat(water.MinHeatLossPerSecond),
            water.OptimalAmbientTemperature.ToStringTemperature("F0"));
    }
}
