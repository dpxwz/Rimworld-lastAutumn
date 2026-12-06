using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

[StaticConstructorOnStartup]
[HarmonyPatch(typeof(PlaySettings), nameof(PlaySettings.DoPlaySettingsGlobalControls))]
internal static class HeatingNetworkPlaySettingsPatch
{
    private static readonly Texture2D HeatingOverlayIcon =
        ContentFinder<Texture2D>.Get("Things/Building/LastAutumn/Pipes/HeatingPipe_Horizontal");

    static HeatingNetworkPlaySettingsPatch()
    {
        new Harmony("alan.lastautumn").CreateClassProcessor(typeof(HeatingNetworkPlaySettingsPatch)).Patch();
    }

    [HarmonyPostfix]
    private static void AddHeatingOverlayToggle(WidgetRow row, bool worldView)
    {
        if (worldView || row == null)
            return;

        Map map = Find.CurrentMap;
        HeatingNetwork network = map?.GetComponent<HeatingNetwork>();
        if (network == null || !network.HasAnyHeatingNode)
            return;

        bool show = network.ShowOverlay;
        row.ToggleableIcon(
            ref show,
            HeatingOverlayIcon,
            "LastAutumn_HeatingOverlayToggleTooltip".Translate(),
            SoundDefOf.Mouseover_ButtonToggle);

        if (show != network.ShowOverlay)
            network.ToggleOverlay();
    }
}

[StaticConstructorOnStartup]
internal static class HeatingNetworkOverlayHUD
{
    private static readonly Color BadgeBgDark = new Color(0.06f, 0.08f, 0.10f, 0.86f);
    private static readonly Color SurplusColor = new Color(0.32f, 0.90f, 0.48f);
    private static readonly Color PipeSurplusColor = new Color(0.22f, 0.85f, 1f);
    private static readonly Color DeficitColor = new Color(1f, 0.66f, 0.18f);
    private static readonly Color CutOffColor = new Color(0.98f, 0.28f, 0.26f);
    private static readonly Color SourceGoldColor = new Color(1f, 0.82f, 0.26f);
    private static readonly Color MutedColor = new Color(0.68f, 0.71f, 0.76f);
    private static readonly Color LegendBgColor = new Color(0.07f, 0.09f, 0.11f, 0.90f);
    private static readonly Color LegendBorderColor = new Color(0.36f, 0.44f, 0.50f, 0.85f);

    internal static void DrawOnGUI(Map map, HeatingNetwork network)
    {
        if (Current.ProgramState != ProgramState.Playing || Find.CurrentMap != map || !network.HasAnyHeatingNode)
            return;
        if (WorldRendererUtility.WorldRendered)
            return;

        bool overlayVisible = SectionLayer_HeatingOverlay.ShouldShowOverlay(map);
        CameraZoomRange zoom = Find.CameraDriver.CurrentZoom;
        CellRect viewRect = Find.CameraDriver.CurrentViewRect.ExpandedBy(2);

        // Always highlight starved/under-supplied consumers on screen; show full supply tags when overlay is active.
        if (zoom <= CameraZoomRange.Far)
        {
            DrawConsumerMapBadges(map, network, viewRect, overlayVisible, zoom);
            if (overlayVisible)
            {
                DrawSourceMapBadges(map, network, viewRect);
                DrawStorageMapBadges(map, network, viewRect);
            }
        }

        if (overlayVisible)
            DrawOverlayLegendBar(map, network);
    }

    private static void DrawConsumerMapBadges(
        Map map,
        HeatingNetwork network,
        CellRect viewRect,
        bool overlayVisible,
        CameraZoomRange zoom)
    {
        IReadOnlyList<Building_HeatConsumer> consumers = network.AllConsumers;
        if (consumers.Count == 0)
            return;

        float pulse = 0.72f + 0.28f * Mathf.Sin(Time.realtimeSinceStartup * 5f);
        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;

        for (int i = 0; i < consumers.Count; i++)
        {
            Building_HeatConsumer consumer = consumers[i];
            if (consumer == null || !consumer.Spawned || !viewRect.Contains(consumer.Position) || consumer.Position.Fogged(map))
                continue;

            ConsumerSupplyInfo info = network.GetConsumerSupplyInfo(consumer);
            string label = null;
            Color accent = MutedColor;
            float alpha = 1f;

            switch (info.State)
            {
                case ConsumerSupplyState.CutOff:
                case ConsumerSupplyState.NoHeatSource:
                case ConsumerSupplyState.NoPipe:
                    label = "LastAutumn_MapBadgeCutOff".Translate();
                    accent = CutOffColor;
                    alpha = overlayVisible ? 1f : pulse;
                    break;

                case ConsumerSupplyState.Insufficient:
                    label = "LastAutumn_MapBadgeInsufficient".Translate(HeatingNetwork.FormatPercent(info.SupplyFraction));
                    accent = DeficitColor;
                    alpha = overlayVisible ? 1f : pulse;
                    break;

                case ConsumerSupplyState.Supplied:
                    if (!overlayVisible)
                        continue;
                    label = info.IsStandby
                        ? "LastAutumn_MapBadgeStandby".Translate()
                        : "LastAutumn_MapBadgeSupplied".Translate();
                    accent = SurplusColor;
                    break;

                case ConsumerSupplyState.SwitchedOff:
                case ConsumerSupplyState.BrokenDown:
                case ConsumerSupplyState.Idle:
                case ConsumerSupplyState.MissingWall:
                    if (!overlayVisible || zoom > CameraZoomRange.Middle)
                        continue;
                    label = info.State == ConsumerSupplyState.SwitchedOff
                        ? "LastAutumn_MapBadgeOff".Translate()
                        : "LastAutumn_MapBadgeIdle".Translate();
                    accent = MutedColor;
                    alpha = 0.85f;
                    break;

                default:
                    continue;
            }

            Vector2 screenPos = GenMapUI.LabelDrawPosFor(consumer, -0.42f);
            DrawMapPill(screenPos, label, accent, alpha);
        }

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;
    }

    private static void DrawSourceMapBadges(Map map, HeatingNetwork network, CellRect viewRect)
    {
        IReadOnlyList<Building_HeatSource> sources = network.AllSources;
        if (sources.Count == 0)
            return;

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;

        for (int i = 0; i < sources.Count; i++)
        {
            Building_HeatSource source = sources[i];
            if (source == null || !source.Spawned || !viewRect.Contains(source.Position) || source.Position.Fogged(map))
                continue;

            bool online = source.AvailableHeatOutputPerSecond > 0.05f;
            string label;
            Color accent;
            if (!online)
            {
                if (source.IsSourceBlockedByRoofForUI)
                {
                    label = "LastAutumn_MapBadgeSourceRoofed".Translate();
                    accent = CutOffColor;
                }
                else if (source.IsSourceMaintenanceShutdownForUI)
                {
                    label = "LastAutumn_MapBadgeSourceMaintenanceShutdown".Translate();
                    accent = CutOffColor;
                }
                else if (source.IsSourceSwitchedOffForUI)
                {
                    label = "LastAutumn_MapBadgeSourceOffline".Translate();
                    accent = MutedColor;
                }
                else if (source.IsSourceOutOfFuelForUI)
                {
                    label = "LastAutumn_MapBadgeSourceNoCoal".Translate();
                    accent = CutOffColor;
                }
                else
                {
                    label = "LastAutumn_MapBadgeSourceOffline".Translate();
                    accent = CutOffColor;
                }
            }
            else if (source is Building_EnergyTower tower)
            {
                label = tower.IsManualHeatOutput
                    ? "LastAutumn_MapBadgeTowerManual".Translate(
                        HeatingNetwork.FormatHeat(tower.CurrentHeatOutputPerSecond),
                        HeatingNetwork.FormatHeat(tower.MaxHeatOutputPerSecond))
                    : $"{HeatingNetwork.FormatHeat(tower.CurrentHeatOutputPerSecond)}/{HeatingNetwork.FormatHeat(tower.MaxHeatOutputPerSecond)}";
                accent = SourceGoldColor;
            }
            else
            {
                label = "+" + HeatingNetwork.FormatHeat(source.AvailableHeatOutputPerSecond);
                accent = SourceGoldColor;
            }

            Vector2 screenPos = GenMapUI.LabelDrawPosFor(source, -0.5f);
            DrawMapPill(screenPos, label, accent, 1f);
        }

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;
    }

    private static void DrawStorageMapBadges(Map map, HeatingNetwork network, CellRect viewRect)
    {
        IReadOnlyList<Building_HeatStorage> storages = network.AllStorages;
        if (storages.Count == 0)
            return;

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;

        for (int i = 0; i < storages.Count; i++)
        {
            Building_HeatStorage storage = storages[i];
            if (storage == null || !storage.Spawned || !viewRect.Contains(storage.Position) || storage.Position.Fogged(map))
                continue;

            string pct = HeatingNetwork.FormatPercent(storage.StoredHeatPercent);
            float flow = storage.LastNetworkHeatFlowPerSecond;
            string label;
            Color accent;
            if (storage.IsStorageSwitchedOffForUI)
            {
                label = $"{pct} " + "LastAutumn_MapBadgeOff".Translate();
                accent = MutedColor;
            }
            else if (flow < -0.05f)
            {
                label = $"{pct} {HeatingNetwork.FormatSignedHeat(flow)}";
                accent = DeficitColor;
            }
            else if (flow > 0.05f)
            {
                label = $"{pct} {HeatingNetwork.FormatSignedHeat(flow)}";
                accent = PipeSurplusColor;
            }
            else if (storage.StoredHeat <= 0.05f)
            {
                label = "LastAutumn_MapBadgeStorageEmpty".Translate();
                accent = MutedColor;
            }
            else
            {
                label = pct;
                accent = PipeSurplusColor;
            }

            Vector2 screenPos = GenMapUI.LabelDrawPosFor(storage, -0.5f);
            DrawMapPill(screenPos, label, accent, 1f);
        }

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;
    }

    private static void DrawMapPill(Vector2 centerPos, string text, Color accent, float alpha)
    {
        float textW = Text.CalcSize(text).x;
        float width = Mathf.Max(34f, textW + 10f);
        float height = 18f;
        Rect rect = new Rect(centerPos.x - width * 0.5f, centerPos.y - height * 0.5f, width, height);

        Color bg = BadgeBgDark;
        bg.a *= alpha;
        Widgets.DrawBoxSolid(rect, bg);

        Color border = accent;
        border.a = 0.9f * alpha;
        GUI.color = border;
        Widgets.DrawBox(rect, 1);

        Color textColor = accent;
        textColor.a = alpha;
        GUI.color = textColor;
        Widgets.Label(rect, text);
    }

    private static void DrawOverlayLegendBar(Map map, HeatingNetwork network)
    {
        List<NetworkOverviewEntry> entries = network.BuildOverviewEntries();
        float totalAvailable = 0f;
        float totalDemand = 0f;
        int totalCutOff = 0;
        int totalInsufficient = 0;
        int totalSupplied = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            NetworkSnapshot s = entries[i].Snapshot;
            totalAvailable += s.AvailableSupply;
            totalDemand += s.CurrentDemand;
            totalCutOff += s.CutOffConsumerCount;
            totalInsufficient += s.InsufficientConsumerCount;
            totalSupplied += s.SuppliedConsumerCount;
        }

        float panelW = 430f;
        float panelH = 62f;
        float x = Mathf.Clamp(UI.screenWidth * 0.5f - panelW * 0.5f, 12f, UI.screenWidth - panelW - 12f);
        float y = 12f;

        // Place neatly below all rows of the colonist bar if colonists are shown.
        if (Find.ColonistBar != null && Find.ColonistBar.DrawLocs.Count > 0)
        {
            float maxColonistY = 0f;
            List<Vector2> locs = Find.ColonistBar.DrawLocs;
            for (int i = 0; i < locs.Count; i++)
            {
                if (locs[i].y > maxColonistY)
                    maxColonistY = locs[i].y;
            }
            y = Mathf.Max(y, maxColonistY + Find.ColonistBar.Size.y + 26f);
        }

        Rect panelRect = new Rect(x, y, panelW, panelH);

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        Widgets.DrawBoxSolid(panelRect, LegendBgColor);
        GUI.color = LegendBorderColor;
        Widgets.DrawBox(panelRect, 1);
        GUI.color = Color.white;

        Rect inner = panelRect.ContractedBy(7f);

        // Top row: aggregate map balance + button to open Overview window.
        float btnW = 76f;
        Rect topRow = new Rect(inner.x, inner.y, inner.width - btnW - 8f, 22f);
        Rect btnRect = new Rect(topRow.xMax + 8f, inner.y, btnW, 22f);

        float balance = totalAvailable - totalDemand;
        string summaryText;
        Color summaryColor;
        if (totalCutOff > 0)
        {
            summaryText = "LastAutumn_OverlayHudCutOff".Translate(
                HeatingNetwork.FormatSignedHeat(balance),
                totalCutOff,
                totalInsufficient);
            summaryColor = CutOffColor;
        }
        else if (totalInsufficient > 0 || balance < -0.05f)
        {
            summaryText = "LastAutumn_OverlayHudDeficit".Translate(
                HeatingNetwork.FormatHeat(-balance),
                totalInsufficient);
            summaryColor = DeficitColor;
        }
        else
        {
            summaryText = "LastAutumn_OverlayHudSurplus".Translate(
                HeatingNetwork.FormatSignedHeat(balance),
                HeatingNetwork.FormatHeat(totalDemand),
                HeatingNetwork.FormatHeat(totalAvailable));
            summaryColor = totalAvailable > 0.05f ? SurplusColor : MutedColor;
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = summaryColor;
        Widgets.Label(topRow, summaryText);

        GUI.color = Color.white;
        Text.Font = GameFont.Tiny;
        if (Widgets.ButtonText(btnRect, "LastAutumn_HeatingOverviewShort".Translate()))
            Dialog_HeatingNetworkOverview.OpenOrFocus(map, null);

        // Bottom row: color legend dots.
        Rect legendRow = new Rect(inner.x, inner.y + 26f, inner.width, 20f);
        float cursorX = legendRow.x;
        cursorX = DrawLegendItem(cursorX, legendRow.y, SurplusColor, "LastAutumn_LegendSupplied".Translate());
        cursorX = DrawLegendItem(cursorX, legendRow.y, DeficitColor, "LastAutumn_LegendInsufficient".Translate());
        cursorX = DrawLegendItem(cursorX, legendRow.y, CutOffColor, "LastAutumn_LegendCutOff".Translate());
        cursorX = DrawLegendItem(cursorX, legendRow.y, SourceGoldColor, "LastAutumn_LegendSource".Translate());
        cursorX = DrawLegendItem(cursorX, legendRow.y, PipeSurplusColor, "LastAutumn_LegendPipe".Translate());
        DrawLegendItem(cursorX, legendRow.y, MutedColor, "LastAutumn_LegendInactive".Translate());

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;
    }

    private static float DrawLegendItem(float x, float y, Color color, string label)
    {
        Rect dot = new Rect(x, y + 5f, 9f, 9f);
        Widgets.DrawBoxSolid(dot, color);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        float textW = Text.CalcSize(label).x + 4f;
        GUI.color = new Color(0.86f, 0.89f, 0.92f);
        Widgets.Label(new Rect(dot.xMax + 4f, y, textW, 20f), label);
        GUI.color = Color.white;
        return dot.xMax + 4f + textW + 6f;
    }
}

[StaticConstructorOnStartup]
public sealed class Dialog_HeatingNetworkOverview : Window
{
    private enum ConsumerFilter
    {
        All,
        CutOff,
        Insufficient,
        Supplied,
        Inactive
    }

    private static readonly Color CardBgColor = new Color(0.11f, 0.13f, 0.15f, 0.92f);
    private static readonly Color RowBgColor = new Color(0.14f, 0.16f, 0.19f, 0.72f);
    private static readonly Color RowHoverColor = new Color(0.22f, 0.28f, 0.34f, 0.85f);
    private static readonly Color BorderColor = new Color(0.32f, 0.38f, 0.44f, 0.80f);
    private static readonly Color BarBgColor = new Color(0.08f, 0.09f, 0.11f, 0.95f);

    private static readonly Color SurplusColor = new Color(0.32f, 0.90f, 0.48f);
    private static readonly Color DeficitColor = new Color(1f, 0.66f, 0.18f);
    private static readonly Color CutOffColor = new Color(0.98f, 0.30f, 0.28f);
    private static readonly Color SourceGoldColor = new Color(1f, 0.82f, 0.28f);
    private static readonly Color StorageCyanColor = new Color(0.28f, 0.80f, 0.96f);
    private static readonly Color MutedColor = new Color(0.65f, 0.68f, 0.72f);

    private readonly Map map;
    private Building_HeatingNode focusedNode;
    private int selectedIndex;
    private ConsumerFilter activeFilter = ConsumerFilter.All;
    private Vector2 sourcesScroll;
    private Vector2 storagesScroll;
    private Vector2 consumersScroll;

    public Dialog_HeatingNetworkOverview(Map map, Building_HeatingNode initialNode = null)
    {
        this.map = map;
        focusedNode = initialNode;

        doCloseX = true;
        draggable = true;
        resizeable = false;
        forcePause = false;
        absorbInputAroundWindow = false;
        preventCameraMotion = false;
        closeOnClickedOutside = false;
        focusWhenOpened = false;
    }

    public override Vector2 InitialSize => new Vector2(
        Mathf.Min(880f, UI.screenWidth - 40f),
        Mathf.Min(620f, UI.screenHeight - 60f));

    internal static void OpenOrFocus(Map map, Building_HeatingNode initialNode)
    {
        if (map == null)
            return;

        Dialog_HeatingNetworkOverview existing = Find.WindowStack.WindowOfType<Dialog_HeatingNetworkOverview>();
        if (existing != null)
        {
            if (existing.map == map)
            {
                if (initialNode != null)
                    existing.focusedNode = initialNode;
                return;
            }
            existing.Close(doCloseSound: false);
        }

        Find.WindowStack.Add(new Dialog_HeatingNetworkOverview(map, initialNode));
    }

    public override void DoWindowContents(Rect inRect)
    {
        if (map == null || Find.CurrentMap != map)
        {
            Close();
            return;
        }

        HeatingNetwork network = map.GetComponent<HeatingNetwork>();
        if (network == null)
        {
            Close();
            return;
        }

        List<NetworkOverviewEntry> entries = network.BuildOverviewEntries();

        GameFont prevFont = Text.Font;
        TextAnchor prevAnchor = Text.Anchor;
        Color prevColor = GUI.color;

        // Title bar
        float curY = inRect.y;
        Rect titleRow = new Rect(inRect.x, curY, inRect.width, 30f);
        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(titleRow.x, titleRow.y, titleRow.width - 170f, titleRow.height),
            "LastAutumn_OverviewTitle".Translate());

        Text.Font = GameFont.Small;
        Rect overlayBtn = new Rect(titleRow.xMax - 155f, titleRow.y + 2f, 155f, 26f);
        string overlayLabel = network.ShowOverlay
            ? "LastAutumn_OverviewHideOverlay".Translate()
            : "LastAutumn_OverviewShowOverlay".Translate();
        if (Widgets.ButtonText(overlayBtn, overlayLabel))
            network.ToggleOverlay();

        curY += 36f;

        if (entries.Count == 0)
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = MutedColor;
            Widgets.Label(new Rect(inRect.x, curY, inRect.width, inRect.yMax - curY),
                "LastAutumn_OverviewEmpty".Translate());
            RestoreGui(prevFont, prevAnchor, prevColor);
            return;
        }

        // Resolve initial node selection into a tab index.
        if (focusedNode != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].ContainsNode(focusedNode))
                {
                    selectedIndex = i;
                    break;
                }
            }
            focusedNode = null;
        }

        if (selectedIndex < 0 || selectedIndex >= entries.Count)
            selectedIndex = 0;

        // Network selector strip (when multiple networks or unconnected group exist)
        if (entries.Count > 1)
        {
            DrawNetworkTabs(new Rect(inRect.x, curY, inRect.width, 30f), entries);
            curY += 36f;
        }

        NetworkOverviewEntry entry = entries[selectedIndex];

        // Summary card
        float summaryH = 112f;
        DrawSummaryCard(new Rect(inRect.x, curY, inRect.width, summaryH), entry);
        curY += summaryH + 10f;

        // Main two-column body: Left = Sources (36%), Right = Consumers (64%)
        float bodyH = inRect.yMax - curY;
        float gap = 10f;
        float leftW = Mathf.Floor((inRect.width - gap) * 0.36f);
        float rightW = inRect.width - gap - leftW;

        Rect sourcesRect = new Rect(inRect.x, curY, leftW, bodyH);
        Rect consumersRect = new Rect(sourcesRect.xMax + gap, curY, rightW, bodyH);

        DrawSourcesColumn(sourcesRect, entry);
        DrawConsumersColumn(consumersRect, entry, network);

        RestoreGui(prevFont, prevAnchor, prevColor);
    }

    private void DrawNetworkTabs(Rect rect, List<NetworkOverviewEntry> entries)
    {
        float gap = 6f;
        float tabW = Mathf.Min(190f, (rect.width - gap * (entries.Count - 1)) / entries.Count);
        float x = rect.x;
        int networkNumber = 1;

        for (int i = 0; i < entries.Count; i++)
        {
            NetworkOverviewEntry entry = entries[i];
            Rect tabRect = new Rect(x, rect.y, tabW, rect.height);
            bool selected = i == selectedIndex;

            Widgets.DrawBoxSolid(tabRect, selected ? RowHoverColor : CardBgColor);
            Color accent = ColorForNetwork(entry.Snapshot);
            GUI.color = selected ? accent : BorderColor;
            Widgets.DrawBox(tabRect, selected ? 2 : 1);

            // Status dot
            Widgets.DrawBoxSolid(new Rect(tabRect.x + 7f, tabRect.y + 10f, 9f, 9f), accent);

            string tabTitle = entry.IsUnconnectedGroup
                ? "LastAutumn_OverviewUnconnectedTab".Translate(entry.Snapshot.ConsumerCount)
                : "LastAutumn_OverviewNetworkTab".Translate(
                    networkNumber++,
                    FormatShortNetworkTag(entry.Snapshot));

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleLeft;
            GUI.color = selected ? Color.white : new Color(0.84f, 0.87f, 0.90f);
            Widgets.Label(new Rect(tabRect.x + 22f, tabRect.y, tabRect.width - 26f, tabRect.height), tabTitle);

            if (Widgets.ButtonInvisible(tabRect))
                selectedIndex = i;

            x += tabW + gap;
        }

        GUI.color = Color.white;
    }

    private void DrawSummaryCard(Rect rect, NetworkOverviewEntry entry)
    {
        NetworkSnapshot snap = entry.Snapshot;
        Widgets.DrawBoxSolid(rect, CardBgColor);
        GUI.color = BorderColor;
        Widgets.DrawBox(rect, 1);
        GUI.color = Color.white;

        Rect inner = rect.ContractedBy(10f);

        // Top row: Big balance readout (left) + Supply ratio & device breakdown (right)
        Color healthColor = ColorForNetwork(snap);
        string headline = FormatHeadline(entry);

        Text.Font = GameFont.Medium;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = healthColor;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width * 0.56f, 28f), headline);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = Color.white;
        string ratioText = "LastAutumn_OverviewSupplyRatio".Translate(
            HeatingNetwork.FormatPercent(snap.SupplyFraction),
            snap.PipeCount);
        Widgets.Label(new Rect(inner.x + inner.width * 0.56f, inner.y, inner.width * 0.44f, 28f), ratioText);

        // Middle row: Supply vs Demand visual progress bar
        Rect barRect = new Rect(inner.x, inner.y + 34f, inner.width, 16f);
        DrawBalanceBar(barRect, snap, healthColor);

        // Bottom stats row 1: Supply & Demand numbers
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = new Color(0.88f, 0.91f, 0.94f);
        string supplyLine = snap.RatedCapacity > snap.AvailableSupply + 0.05f
            ? "LastAutumn_OverviewSupplyStatsRated".Translate(
                HeatingNetwork.FormatHeat(snap.CurrentSupply),
                HeatingNetwork.FormatHeat(snap.AvailableSupply),
                HeatingNetwork.FormatHeat(snap.RatedCapacity))
            : "LastAutumn_OverviewSupplyStats".Translate(
                HeatingNetwork.FormatHeat(snap.CurrentSupply),
                HeatingNetwork.FormatHeat(snap.AvailableSupply));
        Widgets.Label(new Rect(inner.x, inner.y + 54f, inner.width * 0.52f, 20f), supplyLine);

        Text.Anchor = TextAnchor.MiddleRight;
        string demandLine = snap.PeakDemand > snap.CurrentDemand + 0.05f
            ? "LastAutumn_OverviewDemandStatsPeak".Translate(
                HeatingNetwork.FormatHeat(snap.CurrentDemand),
                HeatingNetwork.FormatHeat(snap.PeakDemand),
                HeatingNetwork.FormatSignedHeat(snap.PeakBalance))
            : "LastAutumn_OverviewDemandStats".Translate(
                HeatingNetwork.FormatHeat(snap.CurrentDemand));
        GUI.color = snap.PeakBalance < -0.05f ? DeficitColor : new Color(0.88f, 0.91f, 0.94f);
        Widgets.Label(new Rect(inner.x + inner.width * 0.50f, inner.y + 54f, inner.width * 0.50f, 20f), demandLine);

        // Bottom stats row 2: Consumer status breakdown counts
        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleLeft;
        float bx = inner.x;
        float by = inner.y + 76f;
        bx = DrawStatusChip(bx, by, SurplusColor, "LastAutumn_OverviewCountSupplied".Translate(snap.SuppliedConsumerCount));
        bx = DrawStatusChip(bx, by, DeficitColor, "LastAutumn_OverviewCountInsufficient".Translate(snap.InsufficientConsumerCount));
        bx = DrawStatusChip(bx, by, CutOffColor, "LastAutumn_OverviewCountCutOff".Translate(snap.CutOffConsumerCount));
        bx = DrawStatusChip(bx, by, MutedColor, "LastAutumn_OverviewCountInactive".Translate(snap.InactiveConsumerCount));
        if (snap.StorageCount > 0 && snap.StoredHeatCapacity > 0f)
        {
            Color storageChipColor = snap.StorageNetFlow < -0.05f ? DeficitColor : StorageCyanColor;
            string storageSummary = Mathf.Abs(snap.StorageNetFlow) > 0.05f
                ? "LastAutumn_OverviewStorageChipFlow".Translate(
                    Building_WaterTank.FormatStoredHeat(snap.StoredHeat),
                    Building_WaterTank.FormatStoredHeat(snap.StoredHeatCapacity),
                    HeatingNetwork.FormatSignedHeat(snap.StorageNetFlow))
                : "LastAutumn_OverviewStorageChip".Translate(
                    Building_WaterTank.FormatStoredHeat(snap.StoredHeat),
                    Building_WaterTank.FormatStoredHeat(snap.StoredHeatCapacity));
            DrawStatusChip(bx, by, storageChipColor, storageSummary);
        }

        GUI.color = Color.white;
    }

    private static void DrawBalanceBar(Rect barRect, NetworkSnapshot snap, Color healthColor)
    {
        Widgets.DrawBoxSolid(barRect, BarBgColor);

        float scaleMax = Mathf.Max(snap.AvailableSupply, snap.CurrentDemand, snap.PeakDemand, snap.RatedCapacity, 1f);

        // Available supply fill
        if (snap.AvailableSupply > 0.05f)
        {
            float availW = Mathf.Clamp01(snap.AvailableSupply / scaleMax) * barRect.width;
            Color availTint = new Color(healthColor.r, healthColor.g, healthColor.b, 0.30f);
            Widgets.DrawBoxSolid(new Rect(barRect.x, barRect.y, availW, barRect.height), availTint);
        }

        // Actual demand fill
        if (snap.CurrentDemand > 0.05f)
        {
            float demandW = Mathf.Clamp01(snap.CurrentDemand / scaleMax) * barRect.width;
            Color demandTint = new Color(healthColor.r, healthColor.g, healthColor.b, 0.85f);
            Widgets.DrawBoxSolid(new Rect(barRect.x, barRect.y + 3f, demandW, barRect.height - 6f), demandTint);
        }

        // Available capacity vertical tick marker
        if (snap.AvailableSupply > 0.05f && snap.AvailableSupply < scaleMax - 0.05f)
        {
            float capX = barRect.x + Mathf.Clamp01(snap.AvailableSupply / scaleMax) * barRect.width;
            Widgets.DrawBoxSolid(new Rect(capX - 1f, barRect.y, 2f, barRect.height), SourceGoldColor);
        }

        // Peak demand vertical tick marker
        if (snap.PeakDemand > snap.CurrentDemand + 0.05f)
        {
            float peakX = barRect.x + Mathf.Clamp01(snap.PeakDemand / scaleMax) * barRect.width;
            Widgets.DrawBoxSolid(new Rect(peakX - 1f, barRect.y, 2f, barRect.height), new Color(1f, 0.45f, 0.45f, 0.9f));
        }

        GUI.color = BorderColor;
        Widgets.DrawBox(barRect, 1);
        GUI.color = Color.white;
    }

    private static float DrawStatusChip(float x, float y, Color color, string text)
    {
        Widgets.DrawBoxSolid(new Rect(x, y + 4f, 8f, 8f), color);
        float w = Text.CalcSize(text).x + 6f;
        GUI.color = new Color(0.84f, 0.87f, 0.90f);
        Widgets.Label(new Rect(x + 12f, y, w, 16f), text);
        GUI.color = Color.white;
        return x + 12f + w + 12f;
    }

    private void DrawSourcesColumn(Rect rect, NetworkOverviewEntry entry)
    {
        if (entry.Storages.Count == 0)
        {
            DrawSourcesPanel(rect, entry);
            return;
        }

        const float gap = 8f;
        float topH = Mathf.Floor((rect.height - gap) * 0.52f);
        float bottomH = rect.height - gap - topH;
        DrawSourcesPanel(new Rect(rect.x, rect.y, rect.width, topH), entry);
        DrawStoragesPanel(new Rect(rect.x, rect.y + topH + gap, rect.width, bottomH), entry);
    }

    private void DrawSourcesPanel(Rect rect, NetworkOverviewEntry entry)
    {
        Widgets.DrawBoxSolid(rect, CardBgColor);
        GUI.color = BorderColor;
        Widgets.DrawBox(rect, 1);
        GUI.color = Color.white;

        Rect inner = rect.ContractedBy(8f);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 24f),
            "LastAutumn_OverviewSourcesHeader".Translate(entry.Sources.Count));

        Rect listRect = new Rect(inner.x, inner.y + 28f, inner.width, inner.height - 28f);
        if (entry.Sources.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = MutedColor;
            Widgets.Label(listRect, "LastAutumn_OverviewNoSources".Translate());
            GUI.color = Color.white;
            return;
        }

        var sortedSources = new List<Building_HeatSource>(entry.Sources);
        sortedSources.Sort((a, b) =>
        {
            bool aTower = a is Building_EnergyTower;
            bool bTower = b is Building_EnergyTower;
            if (aTower != bTower)
                return bTower.CompareTo(aTower);
            return b.MaxHeatOutputPerSecond.CompareTo(a.MaxHeatOutputPerSecond);
        });

        const float rowH = 52f;
        const float rowGap = 5f;
        float viewH = sortedSources.Count * (rowH + rowGap);
        Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, Mathf.Max(listRect.height, viewH));

        Widgets.BeginScrollView(listRect, ref sourcesScroll, viewRect);
        float y = 0f;
        for (int i = 0; i < sortedSources.Count; i++)
        {
            DrawSourceRow(new Rect(0f, y, viewRect.width, rowH), sortedSources[i]);
            y += rowH + rowGap;
        }
        Widgets.EndScrollView();
    }

    private void DrawStoragesPanel(Rect rect, NetworkOverviewEntry entry)
    {
        Widgets.DrawBoxSolid(rect, CardBgColor);
        GUI.color = BorderColor;
        Widgets.DrawBox(rect, 1);
        GUI.color = Color.white;

        Rect inner = rect.ContractedBy(8f);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 24f),
            "LastAutumn_OverviewStoragesHeader".Translate(entry.Storages.Count));

        Rect listRect = new Rect(inner.x, inner.y + 28f, inner.width, inner.height - 28f);
        var sortedStorages = new List<Building_HeatStorage>(entry.Storages);
        sortedStorages.Sort((a, b) =>
        {
            int capCmp = b.MaxStoredHeat.CompareTo(a.MaxStoredHeat);
            if (capCmp != 0)
                return capCmp;
            return b.StoredHeat.CompareTo(a.StoredHeat);
        });

        const float rowH = 52f;
        const float rowGap = 5f;
        float viewH = sortedStorages.Count * (rowH + rowGap);
        Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, Mathf.Max(listRect.height, viewH));

        Widgets.BeginScrollView(listRect, ref storagesScroll, viewRect);
        float y = 0f;
        for (int i = 0; i < sortedStorages.Count; i++)
        {
            DrawStorageRow(new Rect(0f, y, viewRect.width, rowH), sortedStorages[i]);
            y += rowH + rowGap;
        }
        Widgets.EndScrollView();
    }

    private static void DrawStorageRow(Rect row, Building_HeatStorage storage)
    {
        bool hovered = Mouse.IsOver(row);
        Widgets.DrawBoxSolid(row, hovered ? RowHoverColor : RowBgColor);

        float flow = storage.LastNetworkHeatFlowPerSecond;
        Color statusColor;
        string statusText;
        if (storage.IsStorageSwitchedOffForUI)
        {
            statusColor = MutedColor;
            statusText = "LastAutumn_SwitchedOff".Translate();
        }
        else if (flow < -0.05f)
        {
            statusColor = DeficitColor;
            statusText = "LastAutumn_OverviewStorageDischarging".Translate();
        }
        else if (flow > 0.05f)
        {
            statusColor = StorageCyanColor;
            statusText = "LastAutumn_OverviewStorageCharging".Translate();
        }
        else if (storage.StoredHeat <= 0.05f)
        {
            statusColor = MutedColor;
            statusText = "LastAutumn_OverviewStorageEmpty".Translate();
        }
        else
        {
            statusColor = SurplusColor;
            statusText = "LastAutumn_OverviewStorageStandby".Translate();
        }

        Widgets.DrawBoxSolid(new Rect(row.x, row.y, 4f, row.height), statusColor);

        Rect iconRect = new Rect(row.x + 8f, row.y + 10f, 32f, 32f);
        Widgets.ThingIcon(iconRect, storage);

        float textX = iconRect.xMax + 8f;
        float textW = row.xMax - textX - 8f;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(textX, row.y + 4f, textW - 70f, 22f), storage.LabelCap);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = statusColor;
        Widgets.Label(new Rect(row.xMax - 76f, row.y + 5f, 68f, 20f), statusText);

        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = storage.IsStorageSwitchedOffForUI ? MutedColor : new Color(0.84f, 0.88f, 0.92f);
        string detail = "LastAutumn_OverviewStorageDetailLine".Translate(
            Building_WaterTank.FormatStoredHeat(storage.StoredHeat),
            Building_WaterTank.FormatStoredHeat(storage.MaxStoredHeat),
            HeatingNetwork.FormatSignedHeat(flow),
            HeatingNetwork.FormatHeat(storage.CurrentNaturalHeatLossPerSecond));
        Widgets.Label(new Rect(textX, row.y + 27f, textW, 20f), detail);

        GUI.color = Color.white;
        if (Widgets.ButtonInvisible(row))
            CameraJumper.TryJumpAndSelect(storage);
    }

    private static void DrawSourceRow(Rect row, Building_HeatSource source)
    {
        bool hovered = Mouse.IsOver(row);
        Widgets.DrawBoxSolid(row, hovered ? RowHoverColor : RowBgColor);

        bool online = source.AvailableHeatOutputPerSecond > 0.05f;
        Color statusColor;
        string statusText;
        if (source.IsSourceBlockedByRoofForUI)
        {
            statusColor = CutOffColor;
            statusText = "LastAutumn_OverviewSourceRoofed".Translate();
        }
        else if (source.IsSourceMaintenanceShutdownForUI)
        {
            statusColor = CutOffColor;
            statusText = "LastAutumn_OverviewSourceMaintenanceShutdown".Translate();
        }
        else if (source.IsSourceSwitchedOffForUI)
        {
            statusColor = MutedColor;
            statusText = source is Building_EnergyTower { IsManualHeatOutput: true }
                ? "LastAutumn_OverviewSourceManualOff".Translate()
                : "LastAutumn_SwitchedOff".Translate();
        }
        else if (source.IsSourceOutOfFuelForUI)
        {
            statusColor = CutOffColor;
            statusText = "LastAutumn_OutOfCoal".Translate();
        }
        else if (source is Building_EnergyTower { IsManualHeatOutput: true })
        {
            statusColor = SourceGoldColor;
            statusText = "LastAutumn_OverviewSourceManual".Translate();
        }
        else if (source.HeatOutputPerSecond > 0.05f)
        {
            statusColor = SourceGoldColor;
            statusText = "LastAutumn_OverviewSourceActive".Translate();
        }
        else
        {
            statusColor = SurplusColor;
            statusText = "LastAutumn_OverviewSourceStandby".Translate();
        }

        // Left status accent strip
        Widgets.DrawBoxSolid(new Rect(row.x, row.y, 4f, row.height), statusColor);

        Rect iconRect = new Rect(row.x + 8f, row.y + 10f, 32f, 32f);
        Widgets.ThingIcon(iconRect, source);

        float textX = iconRect.xMax + 8f;
        float textW = row.xMax - textX - 8f;

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(textX, row.y + 4f, textW - 70f, 22f), source.LabelCap);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = statusColor;
        Widgets.Label(new Rect(row.xMax - 76f, row.y + 5f, 68f, 20f), statusText);

        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = online ? new Color(0.84f, 0.88f, 0.92f) : MutedColor;
        string outputText = source is Building_EnergyTower tower
            ? "LastAutumn_OverviewTowerOutputLine".Translate(
                HeatingNetwork.FormatHeat(tower.CurrentHeatOutputPerSecond),
                HeatingNetwork.FormatHeat(tower.AvailableHeatOutputPerSecond),
                HeatingNetwork.FormatHeat(tower.MaxHeatOutputPerSecond))
            : "LastAutumn_OverviewHubOutputLine".Translate(
                HeatingNetwork.FormatHeat(source.HeatOutputPerSecond),
                HeatingNetwork.FormatHeat(source.MaxHeatOutputPerSecond));
        CompRefuelable fuel = source.GetComp<CompRefuelable>();
        if (fuel != null && fuel.Props.fuelCapacity > 0f)
            outputText += $" · {Mathf.FloorToInt(fuel.Fuel)}/{Mathf.RoundToInt(fuel.Props.fuelCapacity)}";
        if (source is Building_EnergyTower maintTower && maintTower.IsOperationalForMaintenance)
            outputText += " · " + "LastAutumn_OverviewTowerMaintenanceTag".Translate(Mathf.RoundToInt(maintTower.Maintenance));
        Widgets.Label(new Rect(textX, row.y + 27f, textW, 20f), outputText);

        GUI.color = Color.white;
        if (Widgets.ButtonInvisible(row))
            CameraJumper.TryJumpAndSelect(source);
    }

    private void DrawConsumersColumn(Rect rect, NetworkOverviewEntry entry, HeatingNetwork network)
    {
        Widgets.DrawBoxSolid(rect, CardBgColor);
        GUI.color = BorderColor;
        Widgets.DrawBox(rect, 1);
        GUI.color = Color.white;

        Rect inner = rect.ContractedBy(8f);
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 24f),
            "LastAutumn_OverviewConsumersHeader".Translate(entry.Consumers.Count));

        // Filter pills row
        Rect filterRow = new Rect(inner.x, inner.y + 26f, inner.width, 24f);
        DrawFilterBar(filterRow, entry.Snapshot);

        Rect listRect = new Rect(inner.x, inner.y + 56f, inner.width, inner.height - 56f);

        var filtered = new List<(Building_HeatConsumer Consumer, ConsumerSupplyInfo Info)>(entry.Consumers.Count);
        for (int i = 0; i < entry.Consumers.Count; i++)
        {
            Building_HeatConsumer consumer = entry.Consumers[i];
            ConsumerSupplyInfo info = network.GetConsumerSupplyInfo(consumer);
            if (MatchesFilter(info.State))
                filtered.Add((consumer, info));
        }

        if (filtered.Count == 0)
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = MutedColor;
            Widgets.Label(listRect, "LastAutumn_OverviewNoConsumersMatch".Translate());
            GUI.color = Color.white;
            return;
        }

        // Sort worst supply issues first, then highest demand.
        filtered.Sort((a, b) =>
        {
            int priCmp = ConsumerSortPriority(b.Info.State).CompareTo(ConsumerSortPriority(a.Info.State));
            if (priCmp != 0)
                return priCmp;

            int demCmp = b.Info.Demand.CompareTo(a.Info.Demand);
            if (demCmp != 0)
                return demCmp;

            return string.Compare(a.Consumer.Label, b.Consumer.Label, StringComparison.Ordinal);
        });

        const float rowH = 44f;
        const float rowGap = 4f;
        float viewH = filtered.Count * (rowH + rowGap);
        Rect viewRect = new Rect(0f, 0f, listRect.width - 16f, Mathf.Max(listRect.height, viewH));

        Widgets.BeginScrollView(listRect, ref consumersScroll, viewRect);
        float y = 0f;
        for (int i = 0; i < filtered.Count; i++)
        {
            DrawConsumerRow(new Rect(0f, y, viewRect.width, rowH), filtered[i].Consumer, filtered[i].Info);
            y += rowH + rowGap;
        }
        Widgets.EndScrollView();
    }

    private void DrawFilterBar(Rect rect, NetworkSnapshot snap)
    {
        float gap = 5f;
        float btnW = (rect.width - gap * 4f) / 5f;
        float x = rect.x;

        DrawFilterButton(new Rect(x, rect.y, btnW, rect.height), ConsumerFilter.All,
            "LastAutumn_FilterAll".Translate(snap.ConsumerCount), Color.white);
        x += btnW + gap;
        DrawFilterButton(new Rect(x, rect.y, btnW, rect.height), ConsumerFilter.CutOff,
            "LastAutumn_FilterCutOff".Translate(snap.CutOffConsumerCount), CutOffColor);
        x += btnW + gap;
        DrawFilterButton(new Rect(x, rect.y, btnW, rect.height), ConsumerFilter.Insufficient,
            "LastAutumn_FilterInsufficient".Translate(snap.InsufficientConsumerCount), DeficitColor);
        x += btnW + gap;
        DrawFilterButton(new Rect(x, rect.y, btnW, rect.height), ConsumerFilter.Supplied,
            "LastAutumn_FilterSupplied".Translate(snap.SuppliedConsumerCount), SurplusColor);
        x += btnW + gap;
        DrawFilterButton(new Rect(x, rect.y, btnW, rect.height), ConsumerFilter.Inactive,
            "LastAutumn_FilterInactive".Translate(snap.InactiveConsumerCount), MutedColor);
    }

    private void DrawFilterButton(Rect rect, ConsumerFilter filter, string label, Color accent)
    {
        bool selected = activeFilter == filter;
        Widgets.DrawBoxSolid(rect, selected ? RowHoverColor : RowBgColor);
        GUI.color = selected ? accent : BorderColor;
        Widgets.DrawBox(rect, 1);

        Text.Font = GameFont.Tiny;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = selected ? accent : new Color(0.84f, 0.87f, 0.90f);
        Widgets.Label(rect, label);
        GUI.color = Color.white;

        if (Widgets.ButtonInvisible(rect))
            activeFilter = filter;
    }

    private bool MatchesFilter(ConsumerSupplyState state) => activeFilter switch
    {
        ConsumerFilter.All => true,
        ConsumerFilter.CutOff => state is ConsumerSupplyState.CutOff or ConsumerSupplyState.NoHeatSource or ConsumerSupplyState.NoPipe,
        ConsumerFilter.Insufficient => state == ConsumerSupplyState.Insufficient,
        ConsumerFilter.Supplied => state == ConsumerSupplyState.Supplied,
        ConsumerFilter.Inactive => state is ConsumerSupplyState.SwitchedOff or ConsumerSupplyState.BrokenDown or ConsumerSupplyState.Idle or ConsumerSupplyState.MissingWall,
        _ => true
    };

    private static void DrawConsumerRow(Rect row, Building_HeatConsumer consumer, ConsumerSupplyInfo info)
    {
        bool hovered = Mouse.IsOver(row);
        Widgets.DrawBoxSolid(row, hovered ? RowHoverColor : RowBgColor);

        Color statusColor = ColorForConsumer(info.State);
        Widgets.DrawBoxSolid(new Rect(row.x, row.y, 4f, row.height), statusColor);

        Rect iconRect = new Rect(row.x + 8f, row.y + 6f, 32f, 32f);
        Widgets.ThingIcon(iconRect, consumer);

        float rightW = 148f;
        float textX = iconRect.xMax + 8f;
        float textW = row.xMax - textX - rightW - 8f;

        // Building name + Room role (and room temperature for radiators) if indoors
        string title = consumer.LabelCap;
        Room room = consumer.Spawned ? consumer.Position.GetRoom(consumer.Map) : null;
        if (room != null && !room.UsesOutdoorTemperature && !room.PsychologicallyOutdoors)
        {
            title += " · " + room.GetRoomRoleLabel();
            if (consumer is Building_Radiator)
            {
                CompTempControl tc = consumer.GetComp<CompTempControl>();
                if (tc != null)
                    title += $" ({room.Temperature.ToStringTemperature("F0")}/{tc.TargetTemperature.ToStringTemperature("F0")})";
            }
        }

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleLeft;
        GUI.color = Color.white;
        Widgets.Label(new Rect(textX, row.y + 2f, textW, 21f), title);

        Text.Font = GameFont.Tiny;
        GUI.color = statusColor;
        Widgets.Label(new Rect(textX, row.y + 23f, textW, 18f), FormatConsumerShortStatus(info));

        // Right side: received / demand
        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleRight;
        GUI.color = info.Demand > 0.05f ? statusColor : MutedColor;
        string heatNums = info.Demand > 0.05f
            ? "LastAutumn_OverviewConsumerHeatRatio".Translate(
                HeatingNetwork.FormatHeat(info.Received),
                HeatingNetwork.FormatHeat(info.Demand))
            : "LastAutumn_OverviewConsumerHeatZero".Translate();
        Widgets.Label(new Rect(row.xMax - rightW - 6f, row.y, rightW, row.height), heatNums);

        GUI.color = Color.white;
        if (Widgets.ButtonInvisible(row))
            CameraJumper.TryJumpAndSelect(consumer);
    }

    private static string FormatHeadline(NetworkOverviewEntry entry)
    {
        if (entry.IsUnconnectedGroup)
            return "LastAutumn_OverviewHeadlineUnconnected".Translate(entry.Snapshot.ConsumerCount);

        NetworkSnapshot snap = entry.Snapshot;
        return snap.HealthState switch
        {
            NetworkHealthState.Surplus => "LastAutumn_OverviewHeadlineSurplus".Translate(HeatingNetwork.FormatHeat(snap.Balance)),
            NetworkHealthState.Deficit => "LastAutumn_OverviewHeadlineDeficit".Translate(HeatingNetwork.FormatHeat(-snap.Balance)),
            NetworkHealthState.Offline => snap.CurrentDemand > 0.05f
                ? "LastAutumn_OverviewHeadlineOutage".Translate(HeatingNetwork.FormatHeat(snap.CurrentDemand))
                : "LastAutumn_OverviewHeadlineOffline".Translate(),
            NetworkHealthState.NoSource => "LastAutumn_OverviewHeadlineNoSource".Translate(),
            _ => string.Empty
        };
    }

    private static string FormatShortNetworkTag(NetworkSnapshot snap)
    {
        return snap.HealthState switch
        {
            NetworkHealthState.Surplus => "+" + HeatingNetwork.FormatHeat(snap.Balance),
            NetworkHealthState.Deficit => "-" + HeatingNetwork.FormatHeat(-snap.Balance),
            NetworkHealthState.Offline => "LastAutumn_MapBadgeCutOff".Translate(),
            NetworkHealthState.NoSource => "LastAutumn_OverviewTagNoSource".Translate(),
            _ => string.Empty
        };
    }

    private static string FormatConsumerShortStatus(ConsumerSupplyInfo info)
    {
        return info.State switch
        {
            ConsumerSupplyState.Supplied => info.IsStandby
                ? "LastAutumn_RowStatusSuppliedStandby".Translate()
                : "LastAutumn_RowStatusSupplied".Translate(),
            ConsumerSupplyState.Insufficient => "LastAutumn_RowStatusInsufficient".Translate(HeatingNetwork.FormatPercent(info.SupplyFraction)),
            ConsumerSupplyState.CutOff => "LastAutumn_RowStatusCutOff".Translate(),
            ConsumerSupplyState.NoHeatSource => "LastAutumn_RowStatusNoSource".Translate(),
            ConsumerSupplyState.NoPipe => "LastAutumn_RowStatusNoPipe".Translate(),
            ConsumerSupplyState.SwitchedOff => "LastAutumn_SwitchedOff".Translate(),
            ConsumerSupplyState.BrokenDown => "LastAutumn_RowStatusBroken".Translate(),
            ConsumerSupplyState.MissingWall => "LastAutumn_RowStatusNeedsWall".Translate(),
            ConsumerSupplyState.Idle => "LastAutumn_RowStatusIdle".Translate(),
            _ => string.Empty
        };
    }

    private static Color ColorForNetwork(NetworkSnapshot snap) => snap.HealthState switch
    {
        NetworkHealthState.Surplus => SurplusColor,
        NetworkHealthState.Deficit => DeficitColor,
        NetworkHealthState.Offline => snap.CurrentDemand > 0.05f ? CutOffColor : MutedColor,
        NetworkHealthState.NoSource => snap.CurrentDemand > 0.05f ? CutOffColor : MutedColor,
        _ => MutedColor
    };

    private static Color ColorForConsumer(ConsumerSupplyState state) => state switch
    {
        ConsumerSupplyState.Supplied => SurplusColor,
        ConsumerSupplyState.Insufficient => DeficitColor,
        ConsumerSupplyState.CutOff or ConsumerSupplyState.NoHeatSource or ConsumerSupplyState.NoPipe => CutOffColor,
        _ => MutedColor
    };

    private static int ConsumerSortPriority(ConsumerSupplyState state) => state switch
    {
        ConsumerSupplyState.CutOff => 6,
        ConsumerSupplyState.NoHeatSource => 5,
        ConsumerSupplyState.NoPipe => 4,
        ConsumerSupplyState.Insufficient => 3,
        ConsumerSupplyState.Supplied => 2,
        _ => 1
    };

    private static void RestoreGui(GameFont font, TextAnchor anchor, Color color)
    {
        Text.Font = font;
        Text.Anchor = anchor;
        GUI.color = color;
    }
}
