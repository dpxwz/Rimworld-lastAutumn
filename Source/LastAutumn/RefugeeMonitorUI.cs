using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Dialog_RefugeeMonitor : Window
{
    private enum MonitorTab
    {
        Camps = 0,
        Refugees = 1,
        WaveLog = 2
    }

    private enum RosterFilter
    {
        All = 0,
        Civilians = 1,
        Nobles = 2
    }

    private sealed class RosterEntry
    {
        public Pawn Pawn;
        public bool IsNoble;
        public string LocationLabel;
        public WorldObject_RefugeeCamp Camp;
        public GlobalTargetInfo JumpTarget;
    }

    private MonitorTab activeTab = MonitorTab.Camps;
    private RosterFilter rosterFilter = RosterFilter.All;
    private Vector2 scrollPos;

    public Dialog_RefugeeMonitor()
    {
        forcePause = true;
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new(920f, 680f);

    public override void DoWindowContents(Rect inRect)
    {
        LastAutumnRefugeeSystem sys = Current.Game?.GetComponent<LastAutumnRefugeeSystem>();
        LastAutumnRefugeeSystem.CollectGlobalRefugeeStats(
            out int totalRefugees,
            out int totalCivilians,
            out int totalNobles,
            out int inCamps,
            out int outsideCamps,
            out int campCount,
            out int totalCampCapacity,
            out float totalDailyFood,
            out float totalDailyCoal,
            out int alertCamps);

        float y = inRect.y;

        // 1. Header & Status Banner
        Rect headerRect = new(inRect.x, y, inRect.width, 36f);
        DrawHeader(headerRect, sys, alertCamps);
        y = headerRect.yMax + 6f;

        // 2. Summary cards (4 columns)
        Rect cardsRect = new(inRect.x, y, inRect.width, 90f);
        DrawSummaryCards(
            cardsRect,
            sys,
            totalRefugees,
            totalCivilians,
            totalNobles,
            inCamps,
            outsideCamps,
            campCount,
            totalCampCapacity,
            totalDailyFood,
            totalDailyCoal);
        y = cardsRect.yMax + 10f;

        // 3. Tab strip
        Rect tabsRect = new(inRect.x, y, inRect.width, 30f);
        DrawTabButtons(tabsRect, campCount, totalRefugees, sys?.WaveHistory.Count ?? 0);
        y = tabsRect.yMax + 8f;

        // 4. Main content panel
        float footerHeight = Prefs.DevMode ? 36f : 0f;
        Rect bodyRect = new(inRect.x, y, inRect.width, inRect.yMax - y - footerHeight);
        Widgets.DrawMenuSection(bodyRect);
        Rect inner = bodyRect.ContractedBy(10f);

        switch (activeTab)
        {
            case MonitorTab.Camps:
                DrawCampsTab(inner);
                break;
            case MonitorTab.Refugees:
                DrawRefugeesTab(inner);
                break;
            case MonitorTab.WaveLog:
                DrawWaveLogTab(inner, sys);
                break;
        }

        // 5. Dev footer
        if (Prefs.DevMode)
        {
            Rect devRect = new(inRect.x, inRect.yMax - 30f, inRect.width, 28f);
            if (Widgets.ButtonText(new Rect(devRect.x, devRect.y, 210f, 28f), "LastAutumn_DevTriggerRefugeeWave".Translate()))
            {
                if (sys != null && sys.TriggerRefugeeWave(bypassActiveCheck: true))
                    Close();
            }
        }
    }

    private static void DrawHeader(Rect rect, LastAutumnRefugeeSystem sys, int alertCamps)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(rect.x, rect.y + 2f, 340f, 32f), "LastAutumn_RefugeeMonitorTitle".Translate());
        Text.Font = GameFont.Small;

        string statusText;
        Color statusColor;
        if (sys == null)
        {
            statusText = "-";
            statusColor = Color.gray;
        }
        else if (sys.IsInfluxActive)
        {
            statusText = "LastAutumn_RefugeeMonitorStatusActive".Translate(sys.CurrentChapterNumber);
            statusColor = new Color(0.55f, 0.88f, 1.0f);
        }
        else if (sys.InfluxEnded)
        {
            statusText = "LastAutumn_RefugeeMonitorStatusEnded".Translate();
            statusColor = new Color(0.85f, 0.72f, 0.45f);
        }
        else
        {
            statusText = "LastAutumn_RefugeeMonitorStatusPending".Translate();
            statusColor = Color.gray;
        }

        bool whiteout = RefugeeCampUtility.IsWhiteoutActive();
        if (whiteout)
            statusText += "  |  " + "LastAutumn_RefugeeMonitorWhiteoutBadge".Translate();
        else if (alertCamps > 0)
            statusText += "  |  " + "LastAutumn_RefugeeMonitorAlertBadge".Translate(alertCamps);

        Color prev = GUI.color;
        GUI.color = whiteout || alertCamps > 0 ? new Color(1f, 0.46f, 0.44f) : statusColor;
        TextAnchor prevAnchor = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleRight;
        Widgets.Label(new Rect(rect.x + 340f, rect.y, rect.width - 340f, rect.height), statusText);
        Text.Anchor = prevAnchor;
        GUI.color = prev;
    }

    private static void DrawSummaryCards(
        Rect rect,
        LastAutumnRefugeeSystem sys,
        int totalRefugees,
        int totalCivilians,
        int totalNobles,
        int inCamps,
        int outsideCamps,
        int campCount,
        int totalCampCapacity,
        float totalDailyFood,
        float totalDailyCoal)
    {
        const float gap = 8f;
        float cardW = (rect.width - gap * 3f) / 4f;

        // Card 1: Active refugees
        Rect c1 = new(rect.x, rect.y, cardW, rect.height);
        DrawCard(
            c1,
            "LastAutumn_RefugeeMonitorCardPopTitle".Translate(),
            "LastAutumn_RefugeeMonitorCardPopBody".Translate(
                totalRefugees, totalCivilians, totalNobles, inCamps, outsideCamps));

        // Card 2: Camps & Capacity
        Rect c2 = new(c1.xMax + gap, rect.y, cardW, rect.height);
        DrawCard(
            c2,
            "LastAutumn_RefugeeMonitorCardCampsTitle".Translate(),
            "LastAutumn_RefugeeMonitorCardCampsBody".Translate(
                campCount, inCamps, totalCampCapacity,
                totalDailyFood.ToString("0.0"), totalDailyCoal.ToString("0.0")));

        // Card 3: Influx frequency & Next wave
        Rect c3 = new(c2.xMax + gap, rect.y, cardW, rect.height);
        string nextWaveLine = sys != null && sys.IsInfluxActive && sys.NextWaveTick > 0
            ? "LastAutumn_RefugeeMonitorNextWaveEta".Translate(
                Mathf.Max(0, sys.NextWaveTick - Find.TickManager.TicksGame).ToStringTicksToPeriod())
            : "LastAutumn_RefugeeMonitorNextWaveNone".Translate();
        DrawCard(
            c3,
            "LastAutumn_RefugeeMonitorCardInfluxTitle".Translate(),
            "LastAutumn_RefugeeMonitorCardInfluxBody".Translate(
                sys?.GetCurrentIntensitySummary() ?? "-", nextWaveLine));

        // Card 4: Historical totals
        Rect c4 = new(c3.xMax + gap, rect.y, cardW, rect.height);
        int arrivedTotal = (sys?.TotalCiviliansArrived ?? 0) + (sys?.TotalNoblesArrived ?? 0);
        string civShare = arrivedTotal > 0
            ? ((float)(sys?.TotalCiviliansArrived ?? 0) / arrivedTotal).ToStringPercent("F0")
            : "75%";
        DrawCard(
            c4,
            "LastAutumn_RefugeeMonitorCardHistoryTitle".Translate(),
            "LastAutumn_RefugeeMonitorCardHistoryBody".Translate(
                sys?.TotalWavesTriggered ?? 0,
                sys?.TotalAccepted ?? 0,
                sys?.TotalTurnedAway ?? 0,
                civShare));
    }

    private static void DrawCard(Rect rect, string title, string body)
    {
        Widgets.DrawMenuSection(rect);
        Rect inner = rect.ContractedBy(8f);
        Color prev = GUI.color;
        GUI.color = new Color(0.75f, 0.86f, 0.96f);
        Widgets.Label(new Rect(inner.x, inner.y, inner.width, 20f), title);
        GUI.color = prev;
        Widgets.Label(new Rect(inner.x, inner.y + 22f, inner.width, inner.height - 22f), body);
    }

    private void DrawTabButtons(Rect rect, int campCount, int refugeeCount, int logCount)
    {
        const float gap = 8f;
        float tabW = (rect.width - gap * 2f) / 3f;

        if (Widgets.ButtonText(
                new Rect(rect.x, rect.y, tabW, rect.height),
                "LastAutumn_RefugeeMonitorTabCamps".Translate(campCount),
                active: activeTab != MonitorTab.Camps))
        {
            activeTab = MonitorTab.Camps;
            scrollPos = Vector2.zero;
        }

        if (Widgets.ButtonText(
                new Rect(rect.x + tabW + gap, rect.y, tabW, rect.height),
                "LastAutumn_RefugeeMonitorTabRoster".Translate(refugeeCount),
                active: activeTab != MonitorTab.Refugees))
        {
            activeTab = MonitorTab.Refugees;
            scrollPos = Vector2.zero;
        }

        if (Widgets.ButtonText(
                new Rect(rect.x + (tabW + gap) * 2f, rect.y, tabW, rect.height),
                "LastAutumn_RefugeeMonitorTabLog".Translate(logCount),
                active: activeTab != MonitorTab.WaveLog))
        {
            activeTab = MonitorTab.WaveLog;
            scrollPos = Vector2.zero;
        }
    }

    private void DrawCampsTab(Rect rect)
    {
        List<WorldObject_RefugeeCamp> camps = LastAutumnRefugeeSystem.GetAllPlayerCamps();
        if (camps.Count == 0)
        {
            GUI.color = Color.gray;
            Widgets.Label(rect, "LastAutumn_RefugeeMonitorNoCampsHint".Translate());
            GUI.color = Color.white;
            return;
        }

        const float cardH = 122f;
        const float gap = 8f;
        float totalH = camps.Count * (cardH + gap);
        Rect view = new(0f, 0f, rect.width - 18f, Mathf.Max(rect.height, totalH));

        Widgets.BeginScrollView(rect, ref scrollPos, view);
        for (int i = 0; i < camps.Count; i++)
        {
            WorldObject_RefugeeCamp camp = camps[i];
            Rect card = new(0f, i * (cardH + gap), view.width, cardH);
            DrawCampOverviewCard(card, camp);
        }
        Widgets.EndScrollView();
    }

    private void DrawCampOverviewCard(Rect card, WorldObject_RefugeeCamp camp)
    {
        bool hasAlert = camp.RefugeeCount > 0 &&
                        (camp.IsBelowMinAcceptableTemp ||
                         camp.StarvationStress >= RefugeeCampUtility.WarningStressThreshold ||
                         camp.FreezingStress >= RefugeeCampUtility.WarningStressThreshold ||
                         camp.FoodDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays ||
                         camp.CoalDaysRemaining < RefugeeCampUtility.LowSupplyWarningDays);

        Widgets.DrawBoxSolid(card, hasAlert ? new Color(0.22f, 0.13f, 0.13f, 0.85f) : new Color(0.14f, 0.16f, 0.19f, 0.85f));
        Widgets.DrawBox(card);

        Rect inner = card.ContractedBy(10f);
        float buttonsW = 196f;
        float infoW = inner.width - buttonsW - 10f;

        // Line 1: Name, Tier, Population
        Widgets.Label(new Rect(inner.x, inner.y, infoW, 22f),
            $"{camp.Label}  (Lv.{camp.Level} · {camp.CurrentTier.NameKey.Translate()})  |  " +
            "LastAutumn_RefugeeCampPopLine".Translate(camp.RefugeeCount, camp.MaxCapacity, camp.CivilianCount, camp.NobleCount));

        // Line 2: Temperature & Supplies
        Color prev = GUI.color;
        if (camp.IsBelowMinAcceptableTemp)
            GUI.color = new Color(1f, 0.48f, 0.48f);

        string foodDays = float.IsPositiveInfinity(camp.FoodDaysRemaining) ? "-" : camp.FoodDaysRemaining.ToString("0.0");
        string coalDays = float.IsPositiveInfinity(camp.CoalDaysRemaining) ? "-" : camp.CoalDaysRemaining.ToString("0.0");
        string tempText = camp.IsWhiteoutActive
            ? $"{camp.EffectiveTemperature.ToStringTemperature("F0")} (Whiteout -50°C / min {camp.MinAcceptableTemp.ToStringTemperature("F0")})"
            : $"{camp.EffectiveTemperature.ToStringTemperature("F0")} (min {camp.MinAcceptableTemp.ToStringTemperature("F0")})";
        Widgets.Label(new Rect(inner.x, inner.y + 24f, infoW, 22f),
            "LastAutumn_RefugeeMonitorCampTempSupplyLine".Translate(
                tempText,
                camp.StoredNutrition.ToString("0.0"), foodDays,
                camp.StoredCoal.ToString("0"), coalDays));
        GUI.color = prev;

        // Line 3: Mini Stress Bars
        float barW = (infoW - 10f) * 0.5f;
        DrawMiniBar(
            new Rect(inner.x, inner.y + 50f, barW, 20f),
            "LastAutumn_RefugeeCampStarvationBar".Translate(camp.StarvationStress.ToStringPercent("F0")),
            camp.StarvationStress,
            camp.StarvationStress >= RefugeeCampUtility.LethalStressThreshold
                ? new Color(0.82f, 0.18f, 0.18f)
                : camp.StarvationStress >= RefugeeCampUtility.WarningStressThreshold
                    ? new Color(0.82f, 0.52f, 0.16f)
                    : new Color(0.32f, 0.64f, 0.34f));

        DrawMiniBar(
            new Rect(inner.x + barW + 10f, inner.y + 50f, barW, 20f),
            "LastAutumn_RefugeeCampFreezingBar".Translate(camp.FreezingStress.ToStringPercent("F0")),
            camp.FreezingStress,
            camp.FreezingStress >= RefugeeCampUtility.LethalStressThreshold
                ? new Color(0.82f, 0.18f, 0.18f)
                : camp.FreezingStress >= RefugeeCampUtility.WarningStressThreshold
                    ? new Color(0.82f, 0.52f, 0.16f)
                    : new Color(0.24f, 0.56f, 0.78f));

        // Line 4: Output progress
        Widgets.Label(new Rect(inner.x, inner.y + 76f, infoW, 22f),
            "LastAutumn_RefugeeCampInspectOutput".Translate(
                RefugeeCampUtility.GetCivilianProductLabel(camp.CivilianProduct),
                camp.CivilianProgress.ToStringPercent("F0"),
                RefugeeCampUtility.GetNobleProductLabel(camp.NobleProduct),
                camp.NobleProgress.ToStringPercent("F0")) +
            $"  |  {camp.WorkEfficiency.ToStringPercent("F0")}");

        // Right-side action buttons
        float bx = inner.xMax - buttonsW;
        if (Widgets.ButtonText(new Rect(bx, inner.y, 94f, 30f), "LastAutumn_RefugeeMonitorJumpBtn".Translate()))
        {
            Close();
            CameraJumper.TryJumpAndSelect(camp);
        }
        if (Widgets.ButtonText(new Rect(bx + 100f, inner.y, 96f, 30f), "LastAutumn_RefugeeCampManageGizmo".Translate()))
        {
            Close();
            Find.WindowStack.Add(new Dialog_RefugeeCamp(camp));
        }

        if (camp.CanUpgradeLevel)
        {
            bool canUp = camp.HasResourcesForUpgrade();
            if (Widgets.ButtonText(
                    new Rect(bx, inner.y + 38f, buttonsW, 28f),
                    canUp
                        ? "LastAutumn_RefugeeCampUpgradeBtn".Translate(camp.Level + 1)
                        : "LastAutumn_RefugeeCampUpgradeNeedMaterials".Translate(),
                    active: canUp))
            {
                camp.TryUpgrade();
            }
        }
        else
        {
            GUI.color = new Color(0.65f, 0.85f, 0.65f);
            Widgets.Label(new Rect(bx, inner.y + 42f, buttonsW, 22f), "LastAutumn_RefugeeCampMaxLevelTitle".Translate());
            GUI.color = Color.white;
        }
    }

    private void DrawRefugeesTab(Rect rect)
    {
        // Filter strip
        float fy = rect.y;
        float fw = 110f;
        if (Widgets.ButtonText(new Rect(rect.x, fy, fw, 26f), "LastAutumn_RefugeeMonitorFilterAll".Translate(), active: rosterFilter != RosterFilter.All))
            rosterFilter = RosterFilter.All;
        if (Widgets.ButtonText(new Rect(rect.x + fw + 6f, fy, fw, 26f), "LastAutumn_RefugeeCampRoleCivilian".Translate(), active: rosterFilter != RosterFilter.Civilians))
            rosterFilter = RosterFilter.Civilians;
        if (Widgets.ButtonText(new Rect(rect.x + (fw + 6f) * 2f, fy, fw, 26f), "LastAutumn_RefugeeCampRoleNoble".Translate(), active: rosterFilter != RosterFilter.Nobles))
            rosterFilter = RosterFilter.Nobles;

        List<RosterEntry> entries = CollectRosterEntries(rosterFilter);
        Rect listRect = new(rect.x, fy + 34f, rect.width, rect.height - 34f);

        if (entries.Count == 0)
        {
            GUI.color = Color.gray;
            Widgets.Label(listRect, "LastAutumn_RefugeeMonitorNoRefugees".Translate());
            GUI.color = Color.white;
            return;
        }

        const float rowH = 28f;
        Rect view = new(0f, 0f, listRect.width - 18f, Mathf.Max(listRect.height, entries.Count * rowH));
        Widgets.BeginScrollView(listRect, ref scrollPos, view);
        for (int i = 0; i < entries.Count; i++)
        {
            RosterEntry e = entries[i];
            Rect row = new(0f, i * rowH, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            string role = e.IsNoble
                ? "LastAutumn_RefugeeCampRoleNoble".Translate().RawText
                : "LastAutumn_RefugeeCampRoleCivilian".Translate().RawText;
            Widgets.Label(new Rect(row.x + 6f, row.y + 4f, 260f, 22f), e.Pawn.Name?.ToStringFull ?? e.Pawn.LabelCap.ToString());
            Widgets.Label(new Rect(row.x + 272f, row.y + 4f, 130f, 22f), role);
            Widgets.Label(new Rect(row.x + 408f, row.y + 4f, row.width - 530f, 22f), e.LocationLabel);

            Rect btn = new(row.xMax - 114f, row.y + 2f, 110f, 24f);
            if (e.Camp != null)
            {
                if (Widgets.ButtonText(btn, "LastAutumn_RefugeeCampManageGizmo".Translate()))
                {
                    Close();
                    Find.WindowStack.Add(new Dialog_RefugeeCamp(e.Camp));
                    Widgets.EndScrollView();
                    return;
                }
            }
            else if (e.JumpTarget.IsValid && CameraJumper.CanJump(e.JumpTarget))
            {
                if (Widgets.ButtonText(btn, "LastAutumn_RefugeeMonitorJumpBtn".Translate()))
                {
                    Close();
                    CameraJumper.TryJumpAndSelect(e.JumpTarget);
                    Widgets.EndScrollView();
                    return;
                }
            }
        }
        Widgets.EndScrollView();
    }

    private void DrawWaveLogTab(Rect rect, LastAutumnRefugeeSystem sys)
    {
        IReadOnlyList<RefugeeWaveRecord> history = sys?.WaveHistory;
        if (history == null || history.Count == 0)
        {
            GUI.color = Color.gray;
            Widgets.Label(rect, "LastAutumn_RefugeeMonitorNoWavesYet".Translate());
            GUI.color = Color.white;
            return;
        }

        const float rowH = 28f;
        Rect view = new(0f, 0f, rect.width - 18f, Mathf.Max(rect.height, history.Count * rowH));
        Widgets.BeginScrollView(rect, ref scrollPos, view);
        for (int i = 0; i < history.Count; i++)
        {
            RefugeeWaveRecord rec = history[i];
            Rect row = new(0f, i * rowH, view.width, rowH);
            if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);

            int day = rec.tick / GenDate.TicksPerDay + 1;
            string outcomeText = rec.outcome switch
            {
                RefugeeWaveOutcome.AcceptedToColony => "LastAutumn_RefugeeMonitorOutcomeColony".Translate(rec.destinationLabel ?? "").RawText,
                RefugeeWaveOutcome.RoutedToCamp => "LastAutumn_RefugeeMonitorOutcomeCamp".Translate(rec.destinationLabel ?? "").RawText,
                RefugeeWaveOutcome.TurnedAway => "LastAutumn_RefugeeMonitorOutcomeTurnedAway".Translate().RawText,
                _ => "-"
            };

            string line = "LastAutumn_RefugeeMonitorLogRow".Translate(
                day, rec.chapterNumber, rec.civilianCount + rec.nobleCount, rec.civilianCount, rec.nobleCount, outcomeText);
            Widgets.Label(new Rect(row.x + 6f, row.y + 4f, row.width - 12f, 22f), line);
        }
        Widgets.EndScrollView();
    }

    private static List<RosterEntry> CollectRosterEntries(RosterFilter filter)
    {
        var list = new List<RosterEntry>();
        var seen = new HashSet<Pawn>();

        List<WorldObject_RefugeeCamp> camps = LastAutumnRefugeeSystem.GetAllPlayerCamps();
        for (int i = 0; i < camps.Count; i++)
        {
            WorldObject_RefugeeCamp camp = camps[i];
            List<Pawn> residents = camp.GetResidentRefugees();
            for (int j = 0; j < residents.Count; j++)
            {
                Pawn pawn = residents[j];
                if (!seen.Add(pawn))
                    continue;

                bool isNoble = RefugeeCampUtility.IsNobleRefugee(pawn);
                if (!MatchesFilter(isNoble, filter))
                    continue;

                list.Add(new RosterEntry
                {
                    Pawn = pawn,
                    IsNoble = isNoble,
                    LocationLabel = camp.Label,
                    Camp = camp,
                    JumpTarget = new GlobalTargetInfo(camp)
                });
            }
        }

        foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_Colonists)
        {
            if (!RefugeeCampUtility.IsAllowedRefugee(pawn) || !seen.Add(pawn))
                continue;

            bool isNoble = RefugeeCampUtility.IsNobleRefugee(pawn);
            if (!MatchesFilter(isNoble, filter))
                continue;

            string loc;
            if (pawn.Spawned && pawn.Map != null)
                loc = pawn.Map.Parent?.LabelCap.ToString() ?? "LastAutumn_RefugeeMonitorLocColony".Translate().RawText;
            else if (pawn.GetCaravan() is Caravan caravan)
                loc = caravan.LabelCap;
            else
                loc = "LastAutumn_RefugeeMonitorLocTransit".Translate().RawText;

            list.Add(new RosterEntry
            {
                Pawn = pawn,
                IsNoble = isNoble,
                LocationLabel = loc,
                Camp = null,
                JumpTarget = new GlobalTargetInfo(pawn)
            });
        }

        return list;
    }

    private static bool MatchesFilter(bool isNoble, RosterFilter filter) => filter switch
    {
        RosterFilter.Civilians => !isNoble,
        RosterFilter.Nobles => isNoble,
        _ => true
    };

    private static void DrawMiniBar(Rect rect, string label, float fill, Color color)
    {
        Widgets.DrawBoxSolid(rect, new Color(0.10f, 0.12f, 0.15f));
        float clamped = Mathf.Clamp01(fill);
        if (clamped > 0f)
            Widgets.DrawBoxSolid(new Rect(rect.x + 1f, rect.y + 1f, (rect.width - 2f) * clamped, rect.height - 2f), color);
        Widgets.DrawBox(rect);

        TextAnchor prev = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleCenter;
        Widgets.Label(rect, label);
        Text.Anchor = prev;
    }
}
