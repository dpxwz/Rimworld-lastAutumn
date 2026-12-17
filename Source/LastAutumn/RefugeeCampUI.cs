using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Dialog_RefugeeCamp : Window
{
    private readonly WorldObject_RefugeeCamp camp;
    private string editingName;
    private bool renaming;
    private bool showWarehouseTab;
    private Vector2 listScrollPos;

    public Dialog_RefugeeCamp(WorldObject_RefugeeCamp camp)
    {
        this.camp = camp;
        editingName = camp?.CampName ?? "";
        forcePause = true;
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new(840f, 680f);

    public override void DoWindowContents(Rect inRect)
    {
        if (camp == null || camp.Destroyed || !camp.Spawned)
        {
            Close();
            return;
        }

        // Header bar
        Rect headerRect = new(inRect.x, inRect.y, inRect.width, 40f);
        DrawHeader(headerRect);

        float contentTop = headerRect.yMax + 8f;
        float contentHeight = inRect.yMax - contentTop;
        float colGap = 14f;
        float leftWidth = (inRect.width - colGap) * 0.49f;
        float rightWidth = inRect.width - leftWidth - colGap;

        Rect leftCol = new(inRect.x, contentTop, leftWidth, contentHeight);
        Rect rightCol = new(leftCol.xMax + colGap, contentTop, rightWidth, contentHeight);

        DrawLeftColumn(leftCol);
        DrawRightColumn(rightCol);
    }

    private void DrawHeader(Rect rect)
    {
        Text.Font = GameFont.Medium;
        if (renaming)
        {
            Rect fieldRect = new(rect.x, rect.y + 4f, 280f, 30f);
            editingName = Widgets.TextField(fieldRect, editingName);
            if (editingName != null && editingName.Length > 32)
                editingName = editingName.Substring(0, 32);
            Text.Font = GameFont.Small;
            if (Widgets.ButtonText(new Rect(fieldRect.xMax + 8f, rect.y + 4f, 70f, 30f), "OK".Translate()))
            {
                if (!editingName.NullOrEmpty())
                    camp.SetCampName(editingName);
                renaming = false;
            }
            if (Widgets.ButtonText(new Rect(fieldRect.xMax + 84f, rect.y + 4f, 70f, 30f), "Cancel".Translate()))
            {
                editingName = camp.CampName;
                renaming = false;
            }
        }
        else
        {
            string title = $"{camp.Label}  (Lv.{camp.Level} · {camp.CurrentTier.NameKey.Translate()})";
            Rect titleRect = new(rect.x, rect.y + 2f, rect.width - 336f, 34f);
            Widgets.Label(titleRect, title);

            Text.Font = GameFont.Small;
            if (Widgets.ButtonText(new Rect(rect.xMax - 328f, rect.y + 4f, 82f, 30f), "LastAutumn_RefugeeMonitorShortBtn".Translate()))
            {
                Close();
                Find.WindowStack.Add(new Dialog_RefugeeMonitor());
                return;
            }
            if (Widgets.ButtonText(new Rect(rect.xMax - 240f, rect.y + 4f, 80f, 30f), "LastAutumn_RefugeeCampRenameBtn".Translate()))
            {
                editingName = camp.CampName;
                renaming = true;
            }

            Caravan localCaravan = camp.FindPlayerCaravanAtSameTile();
            if (localCaravan != null)
            {
                if (Widgets.ButtonText(new Rect(rect.xMax - 152f, rect.y + 4f, 152f, 30f), "LastAutumn_RefugeeCampTransferGizmo".Translate()))
                {
                    Close();
                    Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(camp, localCaravan));
                }
            }
            else if (camp.RefugeeCount > 0)
            {
                if (Widgets.ButtonText(new Rect(rect.xMax - 152f, rect.y + 4f, 152f, 30f), "LastAutumn_RefugeeCampExtractGizmo".Translate()))
                {
                    Close();
                    Find.WindowStack.Add(new Dialog_RefugeeCampTransfer(camp, caravan: null));
                }
            }
        }
        Text.Font = GameFont.Small;
    }

    private void DrawLeftColumn(Rect rect)
    {
        float y = rect.y;

        // 1. Overview & Supplies panel
        Rect statusBox = new(rect.x, y, rect.width, 198f);
        Widgets.DrawMenuSection(statusBox);
        Rect inner = statusBox.ContractedBy(10f);
        float iy = inner.y;

        Widgets.Label(new Rect(inner.x, iy, inner.width, 22f),
            "LastAutumn_RefugeeCampPopLine".Translate(camp.RefugeeCount, camp.MaxCapacity, camp.CivilianCount, camp.NobleCount));
        iy += 24f;

        Color prevColor = GUI.color;
        if (camp.IsBelowMinAcceptableTemp)
            GUI.color = new Color(1f, 0.45f, 0.45f);
        string tempText = camp.IsWhiteoutActive
            ? "LastAutumn_RefugeeCampTempLineWhiteout".Translate(
                camp.EffectiveTemperature.ToStringTemperature("F0"),
                camp.BaseTileTemperature.ToStringTemperature("F0"),
                camp.MinAcceptableTemp.ToStringTemperature("F0"))
            : "LastAutumn_RefugeeCampTempLine".Translate(
                camp.EffectiveTemperature.ToStringTemperature("F0"),
                camp.MinAcceptableTemp.ToStringTemperature("F0"));
        Widgets.Label(new Rect(inner.x, iy, inner.width, 22f), tempText);
        GUI.color = prevColor;
        iy += 24f;

        if (camp.IsBelowMinAcceptableTemp)
        {
            GUI.color = new Color(1f, 0.42f, 0.42f);
            Widgets.Label(new Rect(inner.x, iy, inner.width, 22f), "LastAutumn_RefugeeCampBelowTempBanner".Translate());
            GUI.color = prevColor;
            iy += 22f;
        }

        string foodDays = float.IsPositiveInfinity(camp.FoodDaysRemaining)
            ? "-"
            : camp.FoodDaysRemaining.ToString("0.0");
        Widgets.Label(new Rect(inner.x, iy, inner.width, 22f),
            "LastAutumn_RefugeeCampFoodLine".Translate(
                camp.StoredNutrition.ToString("0.0"),
                camp.DailyNutritionConsumption.ToString("0.0"),
                foodDays));
        iy += 24f;

        string coalDays = float.IsPositiveInfinity(camp.CoalDaysRemaining)
            ? "-"
            : camp.CoalDaysRemaining.ToString("0.0");
        Widgets.Label(new Rect(inner.x, iy, inner.width, 22f),
            "LastAutumn_RefugeeCampCoalLine".Translate(
                camp.StoredCoal.ToString("0.0"),
                camp.DailyCoalConsumption.ToString("0.0"),
                coalDays));
        iy += 24f;

        GUI.color = new Color(0.75f, 0.82f, 0.9f);
        Widgets.Label(new Rect(inner.x, iy, inner.width, 40f),
            "LastAutumn_RefugeeCampSupplyHint".Translate());
        GUI.color = prevColor;

        y = statusBox.yMax + 10f;

        // 2. Stress bars panel
        Rect stressBox = new(rect.x, y, rect.width, 148f);
        Widgets.DrawMenuSection(stressBox);
        Rect sInner = stressBox.ContractedBy(10f);
        float sy = sInner.y;

        Text.Font = GameFont.Small;
        Widgets.Label(new Rect(sInner.x, sy, sInner.width, 22f),
            "LastAutumn_RefugeeCampStressTitle".Translate(camp.WorkEfficiency.ToStringPercent("F0")));
        sy += 26f;

        DrawLabeledBar(
            new Rect(sInner.x, sy, sInner.width, 24f),
            "LastAutumn_RefugeeCampStarvationBar".Translate(camp.StarvationStress.ToStringPercent("F0")),
            camp.StarvationStress,
            StressColor(camp.StarvationStress, isCold: false));
        sy += 30f;

        DrawLabeledBar(
            new Rect(sInner.x, sy, sInner.width, 24f),
            "LastAutumn_RefugeeCampFreezingBar".Translate(camp.FreezingStress.ToStringPercent("F0")),
            camp.FreezingStress,
            StressColor(camp.FreezingStress, isCold: true));
        sy += 30f;

        GUI.color = new Color(0.8f, 0.8f, 0.8f);
        Widgets.Label(new Rect(sInner.x, sy, sInner.width, 36f), "LastAutumn_RefugeeCampStressDesc".Translate());
        GUI.color = prevColor;

        y = stressBox.yMax + 10f;

        // 3. Upgrade panel
        Rect upgradeBox = new(rect.x, y, rect.width, rect.yMax - y);
        Widgets.DrawMenuSection(upgradeBox);
        DrawUpgradePanel(upgradeBox.ContractedBy(10f));
    }

    private void DrawUpgradePanel(Rect rect)
    {
        float y = rect.y;
        RefugeeCampTierSpec next = camp.NextTier;
        if (next == null)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, 24f), "LastAutumn_RefugeeCampMaxLevelTitle".Translate());
            y += 28f;
            Widgets.Label(new Rect(rect.x, y, rect.width, 60f),
                "LastAutumn_RefugeeCampTierStatsLine".Translate(
                    camp.MaxCapacity,
                    camp.MinAcceptableTemp.ToStringTemperature("F0"),
                    camp.OutputMultiplier.ToStringPercent("F0")));
            return;
        }

        Widgets.Label(new Rect(rect.x, y, rect.width, 24f),
            "LastAutumn_RefugeeCampUpgradeTitle".Translate(next.Level, next.NameKey.Translate()));
        y += 26f;

        Widgets.Label(new Rect(rect.x, y, rect.width, 22f),
            "LastAutumn_RefugeeCampUpgradeDiffCap".Translate(camp.MaxCapacity, next.MaxCapacity));
        y += 20f;
        Widgets.Label(new Rect(rect.x, y, rect.width, 22f),
            "LastAutumn_RefugeeCampUpgradeDiffTemp".Translate(
                camp.MinAcceptableTemp.ToStringTemperature("F0"),
                next.MinAcceptableTemp.ToStringTemperature("F0")));
        y += 20f;
        Widgets.Label(new Rect(rect.x, y, rect.width, 22f),
            "LastAutumn_RefugeeCampUpgradeDiffEff".Translate(
                camp.OutputMultiplier.ToStringPercent("F0"),
                next.OutputMultiplier.ToStringPercent("F0")));
        y += 26f;

        RefugeeCampUpgradeCost[] costs = camp.CurrentTier.UpgradeToNextCosts;
        Color prevColor = GUI.color;
        for (int i = 0; i < costs.Length; i++)
        {
            ThingDef def = costs[i].ResolveDef();
            int have = camp.CountStoredDef(def);
            bool ok = have >= costs[i].Count;
            GUI.color = ok ? new Color(0.55f, 0.92f, 0.55f) : new Color(1f, 0.48f, 0.48f);
            string defLabel = def != null ? def.LabelCap.ToString() : costs[i].DefName;
            Widgets.Label(new Rect(rect.x, y, rect.width, 20f), $"· {defLabel}: {have} / {costs[i].Count}");
            y += 20f;
        }
        GUI.color = prevColor;

        Rect btnRect = new(rect.x, rect.yMax - 34f, rect.width, 32f);
        bool canUpgrade = camp.HasResourcesForUpgrade();
        if (Widgets.ButtonText(btnRect,
                canUpgrade
                    ? "LastAutumn_RefugeeCampUpgradeBtn".Translate(next.Level)
                    : "LastAutumn_RefugeeCampUpgradeNeedMaterials".Translate(),
                active: canUpgrade))
        {
            camp.TryUpgrade();
        }
    }

    private void DrawRightColumn(Rect rect)
    {
        float y = rect.y;

        // 1. Civilian production box
        Rect civBox = new(rect.x, y, rect.width, 122f);
        Widgets.DrawMenuSection(civBox);
        DrawCivilianProductionBox(civBox.ContractedBy(10f));
        y = civBox.yMax + 10f;

        // 2. Noble production box
        Rect nobleBox = new(rect.x, y, rect.width, 122f);
        Widgets.DrawMenuSection(nobleBox);
        DrawNobleProductionBox(nobleBox.ContractedBy(10f));
        y = nobleBox.yMax + 10f;

        // 3. Residents / Warehouse tabbed list
        Rect listBox = new(rect.x, y, rect.width, rect.yMax - y);
        Widgets.DrawMenuSection(listBox);
        DrawResidentsOrWarehouse(listBox.ContractedBy(10f));
    }

    private void DrawCivilianProductionBox(Rect rect)
    {
        float y = rect.y;
        Widgets.Label(new Rect(rect.x, y, rect.width - 150f, 24f),
            "LastAutumn_RefugeeCampCivOutputTitle".Translate(camp.CivilianCount));

        Rect dropRect = new(rect.xMax - 146f, y, 146f, 26f);
        if (Widgets.ButtonText(dropRect, RefugeeCampUtility.GetCivilianProductLabel(camp.CivilianProduct)))
        {
            var options = new List<FloatMenuOption>();
            foreach (RefugeeCampCivilianProduct prod in Enum.GetValues(typeof(RefugeeCampCivilianProduct)))
            {
                RefugeeCampCivilianProduct localProd = prod;
                options.Add(new FloatMenuOption(
                    RefugeeCampUtility.GetCivilianProductLabel(localProd),
                    () => camp.CivilianProduct = localProd));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
        y += 32f;

        DrawLabeledBar(
            new Rect(rect.x, y, rect.width, 24f),
            camp.CivilianCount > 0
                ? "LastAutumn_RefugeeCampProgressBar".Translate(camp.CivilianProgress.ToStringPercent("F0"), RefugeeCampUtility.ProductionCycleDays)
                : "LastAutumn_RefugeeCampPausedNoCivilians".Translate(),
            camp.CivilianProgress,
            new Color(0.26f, 0.56f, 0.78f));
        y += 30f;

        string estText = camp.CivilianCount > 0
            ? "LastAutumn_RefugeeCampCivOutputEst".Translate(
                camp.EstimatedCivilianDelivery,
                RefugeeCampUtility.GetCivilianProductLabel(camp.CivilianProduct))
            : "LastAutumn_RefugeeCampOutputPausedHint".Translate();
        Widgets.Label(new Rect(rect.x, y, rect.width, 36f), estText);
    }

    private void DrawNobleProductionBox(Rect rect)
    {
        float y = rect.y;
        Widgets.Label(new Rect(rect.x, y, rect.width - 150f, 24f),
            "LastAutumn_RefugeeCampNobleOutputTitle".Translate(camp.NobleCount));

        Rect dropRect = new(rect.xMax - 146f, y, 146f, 26f);
        if (Widgets.ButtonText(dropRect, RefugeeCampUtility.GetNobleProductLabel(camp.NobleProduct)))
        {
            var options = new List<FloatMenuOption>();
            foreach (RefugeeCampNobleProduct prod in Enum.GetValues(typeof(RefugeeCampNobleProduct)))
            {
                RefugeeCampNobleProduct localProd = prod;
                options.Add(new FloatMenuOption(
                    RefugeeCampUtility.GetNobleProductLabel(localProd),
                    () => camp.NobleProduct = localProd));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
        y += 32f;

        DrawLabeledBar(
            new Rect(rect.x, y, rect.width, 24f),
            camp.NobleCount > 0
                ? "LastAutumn_RefugeeCampProgressBar".Translate(camp.NobleProgress.ToStringPercent("F0"), RefugeeCampUtility.ProductionCycleDays)
                : "LastAutumn_RefugeeCampPausedNoNobles".Translate(),
            camp.NobleProgress,
            new Color(0.68f, 0.48f, 0.80f));
        y += 30f;

        string estText;
        if (camp.NobleCount <= 0)
        {
            estText = "LastAutumn_RefugeeCampOutputPausedHint".Translate();
        }
        else if (camp.NobleProduct == RefugeeCampNobleProduct.Sculpture)
        {
            estText = "LastAutumn_RefugeeCampNobleSculptureEst".Translate(
                Mathf.RoundToInt(camp.EstimatedSculptureValue));
        }
        else
        {
            estText = "LastAutumn_RefugeeCampNobleManualEst".Translate(
                camp.EstimatedManualDelivery,
                camp.NobleManualRemainder.ToStringPercent("F0"));
        }
        Widgets.Label(new Rect(rect.x, y, rect.width, 36f), estText);
    }

    private void DrawResidentsOrWarehouse(Rect rect)
    {
        float tabW = (rect.width - 8f) * 0.5f;
        List<Pawn> residents = camp.GetResidentRefugees();
        List<Thing> warehouse = camp.GetStoredItems();

        if (Widgets.ButtonText(new Rect(rect.x, rect.y, tabW, 28f),
                "LastAutumn_RefugeeCampTabResidents".Translate(residents.Count),
                active: showWarehouseTab))
        {
            showWarehouseTab = false;
            listScrollPos = Vector2.zero;
        }
        if (Widgets.ButtonText(new Rect(rect.x + tabW + 8f, rect.y, tabW, 28f),
                "LastAutumn_RefugeeCampTabWarehouse".Translate(warehouse.Count),
                active: !showWarehouseTab))
        {
            showWarehouseTab = true;
            listScrollPos = Vector2.zero;
        }

        Rect scrollOuter = new(rect.x, rect.y + 34f, rect.width, rect.height - 34f);
        float rowHeight = 26f;
        int itemCount = showWarehouseTab ? warehouse.Count : residents.Count;

        if (itemCount == 0)
        {
            GUI.color = Color.gray;
            Widgets.Label(scrollOuter,
                showWarehouseTab
                    ? "LastAutumn_RefugeeCampWarehouseEmpty".Translate()
                    : "LastAutumn_RefugeeCampResidentsEmpty".Translate());
            GUI.color = Color.white;
            return;
        }

        Rect viewRect = new(0f, 0f, scrollOuter.width - 18f, itemCount * rowHeight);
        Widgets.BeginScrollView(scrollOuter, ref listScrollPos, viewRect);
        for (int i = 0; i < itemCount; i++)
        {
            Rect row = new(0f, i * rowHeight, viewRect.width, rowHeight);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            if (!showWarehouseTab)
            {
                Pawn pawn = residents[i];
                string role = RefugeeCampUtility.IsNobleRefugee(pawn)
                    ? "LastAutumn_RefugeeCampRoleNoble".Translate().RawText
                    : "LastAutumn_RefugeeCampRoleCivilian".Translate().RawText;
                Widgets.InfoCardButton(row.xMax - 28f, row.center.y - 12f, pawn);
                Widgets.Label(new Rect(row.x + 6f, row.y + 3f, row.width - 38f, 22f),
                    $"{pawn.Name?.ToStringFull ?? pawn.LabelCap.ToString()}  [{role}]");
            }
            else
            {
                Thing item = warehouse[i];
                Widgets.Label(new Rect(row.x + 6f, row.y + 3f, row.width - 12f, 22f), item.LabelCap);
            }
        }
        Widgets.EndScrollView();
    }

    private static void DrawLabeledBar(Rect rect, string label, float fillPercent, Color fillColor)
    {
        Widgets.DrawBoxSolid(rect, new Color(0.14f, 0.16f, 0.19f));
        float clamped = Mathf.Clamp01(fillPercent);
        if (clamped > 0f)
            Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, (rect.width - 2f) * clamped, rect.height - 2f), fillColor);
        Widgets.DrawBox(rect);

        TextAnchor prev = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, label);
        Text.Anchor = prev;
    }

    private static Color StressColor(float value, bool isCold)
    {
        if (value >= RefugeeCampUtility.LethalStressThreshold)
            return new Color(0.82f, 0.18f, 0.18f);
        if (value >= RefugeeCampUtility.WarningStressThreshold)
            return new Color(0.82f, 0.52f, 0.16f);
        return isCold ? new Color(0.24f, 0.56f, 0.78f) : new Color(0.32f, 0.64f, 0.34f);
    }
}

public sealed class Dialog_RefugeeCampTransfer : Window
{
    private readonly WorldObject_RefugeeCamp camp;
    private Caravan caravan;
    private readonly HashSet<Pawn> selectedExtractPawns = new();
    private readonly Dictionary<Thing, int> selectedExtractItems = new();
    private Vector2 leftScroll;
    private Vector2 rightScroll;

    public Dialog_RefugeeCampTransfer(WorldObject_RefugeeCamp camp, Caravan caravan)
    {
        this.camp = camp;
        this.caravan = caravan;
        forcePause = true;
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = false;
    }

    public override Vector2 InitialSize => new(860f, 640f);

    public override void DoWindowContents(Rect inRect)
    {
        if (camp == null || camp.Destroyed || !camp.Spawned)
        {
            Close();
            return;
        }

        if (caravan != null && (!caravan.Spawned || caravan.Destroyed || caravan.Tile != camp.Tile))
            caravan = null;

        if (caravan == null)
            DrawExtractOnlyMode(inRect);
        else
            DrawBidirectionalCaravanMode(inRect);
    }

    private void DrawBidirectionalCaravanMode(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width - 150f, 34f),
            "LastAutumn_RefugeeCampTransferTitle".Translate(camp.Label, caravan.LabelCap));
        Text.Font = GameFont.Small;

        if (Widgets.ButtonText(new Rect(inRect.xMax - 140f, inRect.y + 2f, 140f, 30f),
                "LastAutumn_RefugeeCampManageGizmo".Translate()))
        {
            Close();
            Find.WindowStack.Add(new Dialog_RefugeeCamp(camp));
            return;
        }

        float top = inRect.y + 42f;
        float bottomBarH = 38f;
        float colH = inRect.yMax - top - bottomBarH - 8f;
        float gap = 12f;
        float colW = (inRect.width - gap) * 0.5f;

        Rect leftBox = new(inRect.x, top, colW, colH);
        Rect rightBox = new(leftBox.xMax + gap, top, colW, colH);

        Widgets.DrawMenuSection(leftBox);
        Widgets.DrawMenuSection(rightBox);

        DrawCaravanSide(leftBox.ContractedBy(10f));
        if (caravan == null || caravan.Destroyed || !caravan.Spawned)
            return;

        DrawCampSide(rightBox.ContractedBy(10f));

        // Bottom summary bar
        Rect bottomRect = new(inRect.x, inRect.yMax - bottomBarH, inRect.width, bottomBarH);
        Widgets.Label(new Rect(bottomRect.x, bottomRect.y + 8f, bottomRect.width - 130f, 24f),
            "LastAutumn_RefugeeCampTransferStatusBar".Translate(
                camp.RefugeeCount, camp.MaxCapacity,
                camp.StoredNutrition.ToString("0.0"),
                camp.StoredCoal.ToString("0")));

        if (Widgets.ButtonText(new Rect(bottomRect.xMax - 120f, bottomRect.y + 4f, 120f, 30f), "Close".Translate()))
            Close();
    }

    private void DrawCaravanSide(Rect rect)
    {
        float y = rect.y;
        Widgets.Label(new Rect(rect.x, y, rect.width, 24f),
            "LastAutumn_RefugeeCampCaravanSideTitle".Translate(caravan.LabelCap));
        y += 28f;

        float btnW = (rect.width - 8f) * 0.5f;
        if (Widgets.ButtonText(new Rect(rect.x, y, btnW, 26f), "LastAutumn_RefugeeCampDepositAllRefugees".Translate()))
        {
            DepositAllEligibleRefugeesFromCaravan();
            if (caravan == null || caravan.Destroyed)
                return;
        }
        if (Widgets.ButtonText(new Rect(rect.x + btnW + 8f, y, btnW, 26f), "LastAutumn_RefugeeCampDepositAllSupplies".Translate()))
        {
            DepositAllFoodAndCoalFromCaravan();
        }
        y += 34f;

        List<Pawn> pawns = new(caravan.PawnsListForReading);
        List<Thing> items = TransferableItems();

        float rowH = 28f;
        float totalH = (pawns.Count + items.Count + 2) * rowH + 16f;
        Rect scrollOuter = new(rect.x, y, rect.width, rect.yMax - y);
        Rect view = new(0f, 0f, scrollOuter.width - 18f, Mathf.Max(scrollOuter.height, totalH));

        Widgets.BeginScrollView(scrollOuter, ref leftScroll, view);
        float cy = 0f;

        GUI.color = new Color(0.8f, 0.88f, 0.96f);
        Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampSectionPawns".Translate(pawns.Count));
        GUI.color = Color.white;
        cy += rowH;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null)
                continue;

            Rect row = new(0f, cy, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            bool allowed = RefugeeCampUtility.IsAllowedRefugee(pawn);
            if (!allowed)
                GUI.color = Color.gray;

            string label = pawn.Name?.ToStringShort ?? pawn.LabelCap.ToString();
            if (allowed)
            {
                string role = RefugeeCampUtility.IsNobleRefugee(pawn)
                    ? "LastAutumn_RefugeeCampRoleNoble".Translate().RawText
                    : "LastAutumn_RefugeeCampRoleCivilian".Translate().RawText;
                label += $" [{role}]";
            }
            Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 138f, 22f), label);
            GUI.color = Color.white;
            Widgets.InfoCardButton(row.xMax - 130f, row.center.y - 12f, pawn);

            Rect actionRect = new(row.xMax - 102f, row.y + 2f, 98f, 24f);
            if (allowed)
            {
                if (IsLastBalloonCrew(pawn))
                {
                    TooltipHandler.TipRegion(actionRect, "LastAutumn_BalloonNeedsCrew".Translate());
                    Widgets.ButtonText(actionRect, "LastAutumn_RefugeeCampBtnEnterCamp".Translate(), active: false);
                    cy += rowH;
                    continue;
                }
                bool hasSpace = camp.RemainingCapacity > 0;
                if (Widgets.ButtonText(actionRect,
                        hasSpace
                            ? "LastAutumn_RefugeeCampBtnEnterCamp".Translate()
                            : "LastAutumn_RefugeeCampBtnFull".Translate(),
                        active: hasSpace))
                {
                    TransferPawnToCamp(pawn);
                    Widgets.EndScrollView();
                    return;
                }
            }
            else
            {
                GUI.color = Color.gray;
                Widgets.Label(actionRect, "LastAutumn_RefugeeCampOnlyRefugeesHint".Translate());
                GUI.color = Color.white;
            }
            cy += rowH;
        }

        cy += 6f;
        GUI.color = new Color(0.8f, 0.88f, 0.96f);
        Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampSectionItems".Translate(items.Count));
        GUI.color = Color.white;
        cy += rowH;

        for (int i = 0; i < items.Count; i++)
        {
            Thing item = items[i];
            if (item == null || item.Destroyed)
                continue;

            Rect row = new(0f, cy, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            string tag = "";
            if (RefugeeCampUtility.IsCoal(item))
                tag = "LastAutumn_RefugeeCampTagCoal".Translate();
            else if (RefugeeCampUtility.IsEdibleFoodForCamp(item))
                tag = "LastAutumn_RefugeeCampTagFood".Translate((RefugeeCampUtility.GetThingUnitNutrition(item) * item.stackCount).ToString("0.0"));

            Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 154f, 22f), $"{item.LabelCap}{tag}");

            if (item.stackCount > 1)
            {
                if (Widgets.ButtonText(new Rect(row.xMax - 148f, row.y + 2f, 44f, 24f), "+1"))
                {
                    camp.DepositThingCount(item, 1, out _, out _, out _);
                    Widgets.EndScrollView();
                    return;
                }
                if (Widgets.ButtonText(new Rect(row.xMax - 100f, row.y + 2f, 46f, 24f), "+25"))
                {
                    camp.DepositThingCount(item, 25, out _, out _, out _);
                    Widgets.EndScrollView();
                    return;
                }
            }

            if (Widgets.ButtonText(new Rect(row.xMax - 50f, row.y + 2f, 48f, 24f), "LastAutumn_RefugeeCampBtnAll".Translate()))
            {
                camp.DepositThing(item, out _, out _, out _);
                Widgets.EndScrollView();
                return;
            }
            cy += rowH;
        }

        Widgets.EndScrollView();
    }

    private void DrawCampSide(Rect rect)
    {
        float y = rect.y;
        Widgets.Label(new Rect(rect.x, y, rect.width, 24f),
            "LastAutumn_RefugeeCampCampSideTitle".Translate(camp.Label, camp.RefugeeCount, camp.MaxCapacity));
        y += 28f;

        if (Widgets.ButtonText(new Rect(rect.x, y, rect.width, 26f),
                "LastAutumn_RefugeeCampWithdrawAllRefugees".Translate(),
                active: camp.RefugeeCount > 0))
        {
            List<Pawn> all = camp.GetResidentRefugees();
            for (int i = 0; i < all.Count; i++)
                TransferPawnToCaravan(all[i]);
        }
        y += 34f;

        List<Pawn> residents = camp.GetResidentRefugees();
        List<Thing> warehouse = camp.GetStoredItems();

        float rowH = 28f;
        float totalH = (residents.Count + warehouse.Count + 2) * rowH + 16f;
        Rect scrollOuter = new(rect.x, y, rect.width, rect.yMax - y);
        Rect view = new(0f, 0f, scrollOuter.width - 18f, Mathf.Max(scrollOuter.height, totalH));

        Widgets.BeginScrollView(scrollOuter, ref rightScroll, view);
        float cy = 0f;

        GUI.color = new Color(0.8f, 0.88f, 0.96f);
        Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampTabResidents".Translate(residents.Count));
        GUI.color = Color.white;
        cy += rowH;

        for (int i = 0; i < residents.Count; i++)
        {
            Pawn pawn = residents[i];
            Rect row = new(0f, cy, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            string role = RefugeeCampUtility.IsNobleRefugee(pawn)
                ? "LastAutumn_RefugeeCampRoleNoble".Translate().RawText
                : "LastAutumn_RefugeeCampRoleCivilian".Translate().RawText;
            Widgets.InfoCardButton(row.xMax - 126f, row.center.y - 12f, pawn);
            Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 134f, 22f),
                $"{pawn.Name?.ToStringShort ?? pawn.LabelCap.ToString()} [{role}]");

            if (Widgets.ButtonText(new Rect(row.xMax - 98f, row.y + 2f, 94f, 24f),
                    "LastAutumn_RefugeeCampBtnLeaveCamp".Translate()))
            {
                TransferPawnToCaravan(pawn);
                Widgets.EndScrollView();
                return;
            }
            cy += rowH;
        }

        cy += 6f;
        GUI.color = new Color(0.8f, 0.88f, 0.96f);
        Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampTabWarehouse".Translate(warehouse.Count));
        GUI.color = Color.white;
        cy += rowH;

        for (int i = 0; i < warehouse.Count; i++)
        {
            Thing item = warehouse[i];
            Rect row = new(0f, cy, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            Widgets.Label(new Rect(row.x + 4f, row.y + 4f, row.width - 96f, 22f), item.LabelCap);
            if (Widgets.ButtonText(new Rect(row.xMax - 90f, row.y + 2f, 86f, 24f),
                    "LastAutumn_RefugeeCampBtnTakeItem".Translate()))
            {
                TransferWarehouseItemToCaravan(item);
                Widgets.EndScrollView();
                return;
            }
            cy += rowH;
        }

        Widgets.EndScrollView();
    }

    private void DrawExtractOnlyMode(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 34f),
            "LastAutumn_RefugeeCampExtractTitle".Translate(camp.Label));
        Text.Font = GameFont.Small;

        float y = inRect.y + 40f;
        List<Pawn> residents = camp.GetResidentRefugees();
        List<Thing> warehouse = camp.GetStoredItems();

        if (Widgets.ButtonText(new Rect(inRect.x, y, 130f, 26f), "LastAutumn_RefugeeCampSelectAll".Translate()))
        {
            for (int i = 0; i < residents.Count; i++)
                selectedExtractPawns.Add(residents[i]);
        }
        if (Widgets.ButtonText(new Rect(inRect.x + 138f, y, 130f, 26f), "LastAutumn_RefugeeCampSelectNone".Translate()))
        {
            selectedExtractPawns.Clear();
            selectedExtractItems.Clear();
        }
        y += 34f;

        Rect box = new(inRect.x, y, inRect.width, inRect.yMax - y - 46f);
        Widgets.DrawMenuSection(box);
        Rect inner = box.ContractedBy(10f);

        float rowH = 28f;
        float totalH = (residents.Count + warehouse.Count + 2) * rowH + 16f;
        Rect view = new(0f, 0f, inner.width - 18f, Mathf.Max(inner.height, totalH));

        Widgets.BeginScrollView(inner, ref rightScroll, view);
        float cy = 0f;

        GUI.color = new Color(0.8f, 0.88f, 0.96f);
        Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampTabResidents".Translate(residents.Count));
        GUI.color = Color.white;
        cy += rowH;

        for (int i = 0; i < residents.Count; i++)
        {
            Pawn pawn = residents[i];
            Rect row = new(0f, cy, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            bool selected = selectedExtractPawns.Contains(pawn);
            bool next = selected;
            string role = RefugeeCampUtility.IsNobleRefugee(pawn)
                ? "LastAutumn_RefugeeCampRoleNoble".Translate().RawText
                : "LastAutumn_RefugeeCampRoleCivilian".Translate().RawText;
            Widgets.InfoCardButton(row.x, row.center.y - 12f, pawn);
            row.xMin += 28f;
            Widgets.CheckboxLabeled(row, $"{pawn.Name?.ToStringFull ?? pawn.LabelCap.ToString()}  [{role}]", ref next);
            if (next && !selected)
                selectedExtractPawns.Add(pawn);
            else if (!next && selected)
                selectedExtractPawns.Remove(pawn);
            cy += rowH;
        }

        if (warehouse.Count > 0)
        {
            cy += 6f;
            GUI.color = new Color(0.8f, 0.88f, 0.96f);
            Widgets.Label(new Rect(0f, cy, view.width, 22f), "LastAutumn_RefugeeCampTabWarehouse".Translate(warehouse.Count));
            GUI.color = Color.white;
            cy += rowH;

            for (int i = 0; i < warehouse.Count; i++)
            {
                Thing item = warehouse[i];
                Rect row = new(0f, cy, view.width, rowH);
                if (i % 2 == 1)
                    Widgets.DrawLightHighlight(row);

                bool selected = selectedExtractItems.ContainsKey(item);
                bool next = selected;
                Widgets.CheckboxLabeled(row, item.LabelCap, ref next);
                if (next && !selected)
                    selectedExtractItems[item] = item.stackCount;
                else if (!next && selected)
                    selectedExtractItems.Remove(item);
                cy += rowH;
            }
        }
        Widgets.EndScrollView();

        Rect confirmBtn = new(inRect.xMax - 220f, inRect.yMax - 36f, 220f, 34f);
        if (Widgets.ButtonText(confirmBtn,
                "LastAutumn_RefugeeCampConfirmExtract".Translate(selectedExtractPawns.Count),
                active: selectedExtractPawns.Count > 0))
        {
            var pawnList = new List<Pawn>(selectedExtractPawns);
            Caravan formed = camp.ExtractToNewCaravan(pawnList, selectedExtractItems);
            if (formed != null)
            {
                Messages.Message(
                    "LastAutumn_RefugeeCampExtractedMsg".Translate(pawnList.Count, camp.Label),
                    formed,
                    MessageTypeDefOf.PositiveEvent);
                Close();
            }
        }
    }

    private List<Thing> TransferableItems()
    {
        var items = new List<Thing>(CaravanInventoryUtility.AllInventoryItems(caravan));
        if (caravan.Shuttle is Building_HotAirBalloon balloon)
            items.Remove(balloon);
        return items;
    }

    private void DepositAllEligibleRefugeesFromCaravan()
    {
        if (caravan == null || caravan.Destroyed)
            return;

        List<Pawn> snapshot = new(caravan.PawnsListForReading);
        for (int i = 0; i < snapshot.Count; i++)
        {
            if (camp.RemainingCapacity <= 0)
                break;

            Pawn pawn = snapshot[i];
            if (RefugeeCampUtility.IsAllowedRefugee(pawn))
                TransferPawnToCamp(pawn);
            if (caravan == null || caravan.Destroyed)
                return;
        }
    }

    private void DepositAllFoodAndCoalFromCaravan()
    {
        if (caravan == null || caravan.Destroyed)
            return;

        List<Thing> items = TransferableItems();
        for (int i = items.Count - 1; i >= 0; i--)
        {
            Thing item = items[i];
            if (item == null || item.Destroyed)
                continue;
            if (RefugeeCampUtility.IsCoal(item) || RefugeeCampUtility.IsEdibleFoodForCamp(item))
                camp.DepositThing(item, out _, out _, out _);
        }
    }

    private bool IsLastBalloonCrew(Pawn pawn) =>
        caravan.Shuttle is Building_HotAirBalloon && pawn.IsFreeColonist &&
        !caravan.PawnsListForReading.Exists(other => other != pawn && other.IsFreeColonist && !other.Dead);

    private void TransferPawnToCamp(Pawn pawn)
    {
        if (caravan == null || pawn == null || IsLastBalloonCrew(pawn) || camp.RemainingCapacity <= 0 || !RefugeeCampUtility.IsAllowedRefugee(pawn))
            return;

        bool isLastPawn = caravan.PawnsListForReading.Count <= 1;
        // Keep the balloon with the remaining crew when its carrier enters camp.
        if (caravan.Shuttle is Building_HotAirBalloon balloon && pawn.inventory.innerContainer.Contains(balloon))
        {
            Pawn pilot = caravan.PawnsListForReading.Find(other => other != pawn && other.IsFreeColonist && !other.Dead);
            if (pilot == null || !pawn.inventory.innerContainer.TryTransferToContainer(balloon, pilot.inventory.innerContainer))
                return;
        }
        if (pawn.inventory?.innerContainer != null)
        {
            ThingOwner<Thing> inv = pawn.inventory.innerContainer;
            for (int i = inv.Count - 1; i >= 0; i--)
                camp.DepositThing(inv[i], out _, out _, out _);
        }

        if (isLastPawn)
        {
            List<Thing> leftover = CaravanInventoryUtility.AllInventoryItems(caravan);
            for (int i = leftover.Count - 1; i >= 0; i--)
                camp.DepositThing(leftover[i], out _, out _, out _);
        }

        caravan.RemovePawn(pawn);
        if (!camp.TryAddRefugee(pawn))
        {
            caravan.AddPawn(pawn, addCarriedPawnToWorldPawnsIfAny: true);
            return;
        }

        if (caravan.PawnsListForReading.Count == 0 && !caravan.Destroyed)
        {
            caravan.Destroy();
            caravan = null;
        }
    }

    private void TransferPawnToCaravan(Pawn pawn)
    {
        if (caravan == null || pawn == null || !camp.RemoveRefugeeForTransfer(pawn))
            return;

        caravan.AddPawn(pawn, addCarriedPawnToWorldPawnsIfAny: true);
    }

    private void TransferWarehouseItemToCaravan(Thing item)
    {
        if (caravan == null || item == null || item.Destroyed)
            return;

        Pawn carrier = CaravanInventoryUtility.FindPawnToMoveInventoryTo(
            item, caravan.PawnsListForReading, null);
        if (carrier == null)
            return;

        ThingOwner campOwner = camp.GetDirectlyHeldThings();
        campOwner.Remove(item);
        if (!carrier.inventory.innerContainer.TryAdd(item, canMergeWithExistingStacks: true))
            campOwner.TryAdd(item, canMergeWithExistingStacks: true);
    }
}
