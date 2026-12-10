using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed class WorkGiver_MaintainEnergyTower : WorkGiver_Scanner
{
    internal const int MaxShutdownMaintainers = 4;
    internal const int NormalMaxMaintainers = 1;
    private const int AutoJobExpiryTicks = 1500;

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        Map map = pawn?.Map;
        if (map == null)
            return true;

        List<Building> buildings = map.listerBuildings.allBuildingsColonist;
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] is Building_EnergyTower tower && tower.IsOperationalForMaintenance &&
                (forced ? tower.CanForceMaintain : tower.NeedsAutomaticMaintenance))
            {
                return false;
            }
        }

        return true;
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        List<Building> buildings = pawn.Map.listerBuildings.allBuildingsColonist;
        for (int i = 0; i < buildings.Count; i++)
        {
            if (buildings[i] is Building_EnergyTower tower && tower.IsOperationalForMaintenance)
                yield return tower;
        }
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_EnergyTower tower || !tower.Spawned || !tower.IsOperationalForMaintenance)
            return false;

        if (tower.Faction != pawn.Faction || tower.IsForbidden(pawn) || tower.IsBurning())
            return false;

        if (forced)
        {
            if (!tower.CanForceMaintain)
            {
                JobFailReason.Is("LastAutumn_TowerMaintenanceAlreadyFull".Translate());
                return false;
            }
        }
        else if (!tower.NeedsAutomaticMaintenance)
        {
            return false;
        }

        int maxWorkers = forced || tower.IsMaintenanceShutdown ? MaxShutdownMaintainers : NormalMaxMaintainers;
        if (CountOtherMaintainers(tower, pawn) >= maxWorkers)
            return false;

        IntVec3 cell = FindWorkCell(pawn, tower, forced);
        return cell.IsValid;
    }

    public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        if (t is not Building_EnergyTower tower)
            return null;

        IntVec3 cell = FindWorkCell(pawn, tower, forced);
        if (!cell.IsValid)
            return null;

        Job job = JobMaker.MakeJob(LastAutumnDefs.LastAutumn_MaintainEnergyTower, tower, cell);
        if (!forced)
        {
            job.expiryInterval = AutoJobExpiryTicks;
            job.checkOverrideOnExpire = true;
        }

        return job;
    }

    internal static int CountOtherMaintainers(Building_EnergyTower tower, Pawn excluding)
    {
        if (tower?.Map == null || tower.Faction == null)
            return 0;

        int count = 0;
        List<Pawn> pawns = tower.Map.mapPawns.SpawnedPawnsInFaction(tower.Faction);
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn other = pawns[i];
            if (other == null || other == excluding || other.Dead || other.Downed)
                continue;

            if (IsMaintainingTower(other, tower))
                count++;
        }

        return count;
    }

    private static bool IsMaintainingTower(Pawn pawn, Building_EnergyTower tower)
    {
        Job curJob = pawn.CurJob;
        if (curJob != null && curJob.def == LastAutumnDefs.LastAutumn_MaintainEnergyTower &&
            curJob.targetA.Thing == tower)
        {
            return true;
        }

        JobQueue queue = pawn.jobs?.jobQueue;
        if (queue != null)
        {
            for (int i = 0; i < queue.Count; i++)
            {
                Job queued = queue[i].job;
                if (queued != null && queued.def == LastAutumnDefs.LastAutumn_MaintainEnergyTower &&
                    queued.targetA.Thing == tower)
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal static IntVec3 FindWorkCell(Pawn pawn, Building_EnergyTower tower, bool forced)
    {
        IntVec3 closest = IntVec3.Invalid;
        int bestDistance = int.MaxValue;
        Map map = tower.Map;
        Danger danger = forced ? Danger.Deadly : pawn.NormalMaxDanger();
        foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(tower))
        {
            int distance = pawn.Position.DistanceToSquared(cell);
            if (distance >= bestDistance || !cell.InBounds(map) || !cell.Standable(map) ||
                cell.IsForbidden(pawn) || cell.GetDangerFor(pawn, map) > danger ||
                PawnUtility.KnownDangerAt(cell, map, pawn) || cell.VacuumConcernTo(pawn) ||
                (cell.GetFirstPawn(map) is Pawn occupant && occupant != pawn) ||
                !ReachabilityImmediate.CanReachImmediate(cell, tower, map, PathEndMode.Touch, pawn) ||
                !pawn.CanReserveAndReach(cell, PathEndMode.OnCell, danger))
            {
                continue;
            }

            closest = cell;
            bestDistance = distance;
            if (distance == 0)
                break;
        }

        return closest;
    }
}

public sealed class JobDriver_MaintainEnergyTower : JobDriver
{
    // At 100% ConstructionSpeed, a colonist restores 15 maintenance per in-game hour (outpaces max 1.67/hour decay even at low skill).
    private const float BaseMaintenancePerHour = 15f;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (job.targetA.Thing is not Building_EnergyTower { Spawned: true } tower ||
            tower.Map != pawn.Map || !tower.IsOperationalForMaintenance)
        {
            return false;
        }

        if (job.playerForced ? !tower.CanForceMaintain : !tower.NeedsAutomaticMaintenance)
            return false;

        if (pawn.Map.reservationManager.ReservedBy(job.targetB, pawn, job))
            return true;

        IntVec3 cell = WorkGiver_MaintainEnergyTower.FindWorkCell(pawn, tower, job.playerForced);
        if (!cell.IsValid || !pawn.Reserve(cell, job, errorOnFailed: errorOnFailed))
            return false;

        job.targetB = cell;
        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        if (job.targetA.Thing is not Building_EnergyTower tower)
            yield break;

        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOnBurningImmobile(TargetIndex.A);
        yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);

        Toil maintain = ToilMaker.MakeToil("MaintainEnergyTower");
        maintain.defaultCompleteMode = ToilCompleteMode.Never;
        maintain.activeSkill = () => SkillDefOf.Construction;
        maintain.handlingFacing = true;
        maintain.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
        maintain.WithProgressBar(TargetIndex.A, () => tower.Maintenance < 0f
            ? Mathf.Clamp01((tower.Maintenance - Building_EnergyTower.MinMaintenance) /
                (Building_EnergyTower.MaxMaintenance - Building_EnergyTower.MinMaintenance))
            : Mathf.Clamp01(tower.Maintenance / Building_EnergyTower.MaxMaintenance),
            interpolateBetweenActorAndTarget: true);
        maintain.FailOn(() => pawn.Position != job.targetB.Cell || !tower.IsOperationalForMaintenance);
        maintain.initAction = () => GenClamor.DoClamor(pawn, 12f, ClamorDefOf.Construction);
        maintain.tickIntervalAction = delta =>
        {
            if (!tower.Spawned || !tower.IsOperationalForMaintenance)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            if (!job.playerForced && !tower.NeedsAutomaticMaintenance)
            {
                ReadyForNextToil();
                return;
            }

            if (job.playerForced && !tower.CanForceMaintain)
            {
                ReadyForNextToil();
                return;
            }

            pawn.rotationTracker.FaceTarget(tower);
            float constructionSpeed = Mathf.Max(0.1f, pawn.GetStatValue(StatDefOf.ConstructionSpeed));
            float restored = delta * (BaseMaintenancePerHour / GenDate.TicksPerHour) * constructionSpeed;
            float stopGoal = job.playerForced || tower.IsMaintenanceShutdown
                ? Building_EnergyTower.MaxMaintenance
                : tower.AutoMaintenanceStopTarget;

            bool completed = tower.AddMaintenance(restored, stopGoal);
            pawn.skills?.Learn(SkillDefOf.Construction, 0.12f * delta);

            if (completed)
                ReadyForNextToil();
        };

        yield return maintain;
    }
}

[StaticConstructorOnStartup]
public sealed class Gizmo_TowerMaintenanceStatus : Gizmo
{
    private static readonly Color BarBgColor = new Color(0.08f, 0.09f, 0.11f, 0.95f);
    private static readonly Color HealthyColor = new Color(0.28f, 0.72f, 0.45f);
    private static readonly Color DegradedColor = new Color(0.95f, 0.62f, 0.16f);
    private static readonly Color ShutdownColor = new Color(0.90f, 0.24f, 0.22f);
    private static readonly Color ThresholdLowColor = new Color(1f, 0.32f, 0.28f, 0.9f);
    private static readonly Color ThresholdHighColor = new Color(1f, 0.78f, 0.22f, 0.9f);
    private static readonly Color TargetMarkerColor = new Color(0.95f, 0.98f, 1f, 0.95f);

    private readonly Building_EnergyTower tower;

    public Gizmo_TowerMaintenanceStatus(Building_EnergyTower tower)
    {
        this.tower = tower;
        Order = -99f;
    }

    public override float GetWidth(float maxWidth) => 140f;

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
        GUI.color = tower.IsMaintenanceShutdown ? ShutdownColor : Color.white;
        string header = tower.IsMaintenanceShutdown
            ? "LastAutumn_TowerMaintenanceGizmoShutdown".Translate()
            : "LastAutumn_TowerMaintenanceGizmoLabel".Translate();
        Widgets.Label(labelRect, header);

        if (!tower.IsMaintenanceShutdown && tower.IsMaintenanceDegraded)
        {
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = DegradedColor;
            Widgets.Label(labelRect, tower.MaintenanceOutputMultiplier.ToStringPercent("F0"));
        }
        else if (!tower.IsMaintenanceShutdown && tower.TargetMaintenance > 0f)
        {
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = ColoredText.SubtleGrayColor;
            Widgets.Label(labelRect, "LastAutumn_TowerMaintenanceGizmoTargetShort".Translate(Mathf.RoundToInt(tower.TargetMaintenance)));
        }

        Rect barRect = new Rect(inner.x, inner.y + inner.height * 0.46f, inner.width, inner.height * 0.54f);
        float fillPercent = Mathf.Clamp01(tower.Maintenance / Building_EnergyTower.MaxMaintenance);
        Color fillColor = tower.IsMaintenanceShutdown || tower.Maintenance < Building_EnergyTower.MaintenanceShutdownThreshold
            ? ShutdownColor
            : tower.Maintenance < Building_EnergyTower.MaintenanceDegradeThreshold
                ? DegradedColor
                : HealthyColor;

        Widgets.DrawBoxSolid(barRect, BarBgColor);
        if (fillPercent > 0.001f)
            Widgets.DrawBoxSolid(new Rect(barRect.x, barRect.y, barRect.width * fillPercent, barRect.height), fillColor);

        // Threshold markers at 25 and 75
        float shutdownX = barRect.x + barRect.width * (Building_EnergyTower.MaintenanceShutdownThreshold / Building_EnergyTower.MaxMaintenance);
        float degradeX = barRect.x + barRect.width * (Building_EnergyTower.MaintenanceDegradeThreshold / Building_EnergyTower.MaxMaintenance);
        Widgets.DrawBoxSolid(new Rect(shutdownX - 0.5f, barRect.y, 1.5f, barRect.height), ThresholdLowColor);
        Widgets.DrawBoxSolid(new Rect(degradeX - 0.5f, barRect.y, 1.5f, barRect.height), ThresholdHighColor);

        // Target maintenance marker
        if (tower.TargetMaintenance > 0f)
        {
            float targetX = barRect.x + barRect.width * (tower.TargetMaintenance / Building_EnergyTower.MaxMaintenance);
            Widgets.DrawBoxSolid(new Rect(Mathf.Clamp(targetX - 1f, barRect.x, barRect.xMax - 2f), barRect.y, 2f, barRect.height), TargetMarkerColor);
        }

        GUI.color = new Color(0.55f, 0.58f, 0.62f, 0.85f);
        Widgets.DrawBox(barRect, 1);

        Text.Font = GameFont.Small;
        Text.Anchor = TextAnchor.MiddleCenter;
        GUI.color = Color.white;
        Widgets.Label(barRect, $"{tower.Maintenance:0.#} / {Building_EnergyTower.MaxMaintenance:0}");

        Text.Font = prevFont;
        Text.Anchor = prevAnchor;
        GUI.color = prevColor;

        if (Mouse.IsOver(rect))
        {
            string tip = tower.IsMaintenanceShutdown
                ? "LastAutumn_TowerMaintenanceGizmoTipShutdown".Translate(
                    tower.Maintenance.ToString("0.#"),
                    tower.CurrentDailyMaintenanceDecay.ToString("0.#"))
                : "LastAutumn_TowerMaintenanceGizmoTip".Translate(
                    tower.Maintenance.ToString("0.#"),
                    Mathf.RoundToInt(tower.TargetMaintenance),
                    tower.CurrentDailyMaintenanceDecay.ToString("0.#"),
                    tower.MaintenanceOutputMultiplier.ToStringPercent("F0"),
                    tower.EffectiveMaxHeatOutputPerSecond.ToString("0.#"),
                    tower.MaxHeatOutputPerSecond.ToString("0.#"));
            if (tower.IsWhiteoutActive)
                tip += "\n\n" + "LastAutumn_TowerMaintenanceWhiteoutActiveWarning".Translate();
            if (!tower.IsRemoteControlDisabled && tower.RemoteLockoutOutputMultiplier < 0.999f)
            {
                tip += "\n\n" + "LastAutumn_TowerRemoteLockoutInspectLine".Translate(
                    tower.RemoteLockoutOutputMultiplier.ToStringPercent("F0"));
            }
            TooltipHandler.TipRegion(rect, tip);
        }

        if (Widgets.ButtonInvisible(rect))
        {
            Find.WindowStack.Add(new Dialog_SetTowerTargetMaintenance(tower));
            return new GizmoResult(GizmoState.Interacted, Event.current);
        }

        return new GizmoResult(GizmoState.Clear);
    }
}

public sealed class Dialog_SetTowerTargetMaintenance : Window
{
    private readonly Building_EnergyTower tower;
    private int targetValue;
    private string inputBuffer;

    public Dialog_SetTowerTargetMaintenance(Building_EnergyTower tower)
    {
        this.tower = tower;
        targetValue = Mathf.Clamp(Mathf.RoundToInt(tower.TargetMaintenance), 0, Mathf.RoundToInt(Building_EnergyTower.MaxMaintenance));
        inputBuffer = targetValue.ToString();
        doCloseX = true;
        absorbInputAroundWindow = true;
        closeOnClickedOutside = true;
    }

    public override Vector2 InitialSize => new Vector2(400f, 240f);

    public override void DoWindowContents(Rect inRect)
    {
        if (tower == null || tower.Destroyed || !tower.Spawned || !tower.IsOperationalForMaintenance)
        {
            Close();
            return;
        }

        const int maxMaintenance = 100;
        targetValue = Mathf.Clamp(targetValue, 0, maxMaintenance);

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
        Widgets.Label(titleRect, "LastAutumn_SetTargetMaintenanceTitle".Translate(targetValue));
        curY += 26f;

        GUI.color = tower.IsMaintenanceShutdown ? new Color(0.98f, 0.36f, 0.32f) : ColoredText.SubtleGrayColor;
        Rect currentRect = new Rect(inRect.x, curY, inRect.width, 20f);
        string currentText = tower.IsMaintenanceShutdown
            ? "LastAutumn_SetTargetMaintenanceCurrentShutdown".Translate(tower.Maintenance.ToString("0.#"))
            : (tower.IsWhiteoutActive
                ? "LastAutumn_SetTargetMaintenanceCurrentWhiteout".Translate(
                    tower.Maintenance.ToString("0.#"),
                    tower.CurrentDailyMaintenanceDecay.ToString("0.#"))
                : "LastAutumn_SetTargetMaintenanceCurrent".Translate(
                    tower.Maintenance.ToString("0.#"),
                    tower.CurrentDailyMaintenanceDecay.ToString("0.#")));
        Widgets.Label(currentRect, currentText);
        curY += 20f;

        Rect previewRect = new Rect(inRect.x, curY, inRect.width, 22f);
        if (targetValue <= 0)
        {
            GUI.color = new Color(1f, 0.66f, 0.18f);
            Widgets.Label(previewRect, "LastAutumn_SetTargetMaintenanceDisabledHint".Translate());
        }
        else if (targetValue < Building_EnergyTower.MaintenanceShutdownThreshold)
        {
            GUI.color = new Color(0.98f, 0.36f, 0.32f);
            Widgets.Label(previewRect, "LastAutumn_SetTargetMaintenanceShutdownWarning".Translate(
                Building_EnergyTower.GetDailyMaintenanceDecayRate(targetValue, tower.MaintenanceDecayMultiplier).ToString("0.#")));
        }
        else
        {
            float previewDecay = Building_EnergyTower.GetDailyMaintenanceDecayRate(targetValue, tower.MaintenanceDecayMultiplier);
            float previewOutputMult = Building_EnergyTower.EstimateMaintenanceOutputMultiplier(targetValue);
            GUI.color = targetValue < Building_EnergyTower.MaintenanceDegradeThreshold
                ? new Color(1f, 0.66f, 0.18f)
                : ColoredText.SubtleGrayColor;
            Widgets.Label(previewRect, "LastAutumn_SetTargetMaintenancePreview".Translate(
                targetValue,
                previewDecay.ToString("0.#"),
                previewOutputMult.ToStringPercent("F0")));
        }
        GUI.color = Color.white;
        Text.Anchor = TextAnchor.UpperLeft;
        curY += 28f;

        Rect sliderRect = new Rect(inRect.x, curY, inRect.width, 28f);
        int slid = Mathf.RoundToInt(Widgets.HorizontalSlider(sliderRect, targetValue, 0f, maxMaintenance,
            middleAlignment: true, leftAlignedLabel: "0", rightAlignedLabel: maxMaintenance.ToString(), roundTo: 1f));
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
        Widgets.Label(labelRect, "LastAutumn_TargetMaintenanceInputLabel".Translate());
        Text.Anchor = TextAnchor.UpperLeft;
        Widgets.TextFieldNumeric(fieldRect, ref targetValue, ref inputBuffer, 0f, maxMaintenance);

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

        tower.SetTargetMaintenance(Mathf.Clamp(targetValue, 0f, Building_EnergyTower.MaxMaintenance));
        Close();
    }
}

public sealed class Alert_EnergyTowerMaintenanceShutdown : Alert_Critical
{
    private readonly List<GlobalTargetInfo> culprits = new();

    public Alert_EnergyTowerMaintenanceShutdown()
    {
        defaultPriority = AlertPriority.Critical;
    }

    public override string GetLabel() => "LastAutumn_AlertTowerMaintenanceShutdownLabel".Translate();

    public override TaggedString GetExplanation() => "LastAutumn_AlertTowerMaintenanceShutdownDesc".Translate();

    public override AlertReport GetReport()
    {
        culprits.Clear();
        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map == null || !map.IsPlayerHome)
                    continue;

                List<Building> buildings = map.listerBuildings.allBuildingsColonist;
                for (int j = 0; j < buildings.Count; j++)
                {
                    if (buildings[j] is Building_EnergyTower tower && tower.IsMaintenanceShutdown)
                        culprits.Add(tower);
                }
            }
        }

        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Inactive;
    }
}

public sealed class Alert_EnergyTowerLowMaintenance : Alert
{
    private readonly List<GlobalTargetInfo> culprits = new();

    public Alert_EnergyTowerLowMaintenance()
    {
        defaultPriority = AlertPriority.Medium;
    }

    public override string GetLabel() => "LastAutumn_AlertTowerLowMaintenanceLabel".Translate();

    public override TaggedString GetExplanation() => "LastAutumn_AlertTowerLowMaintenanceDesc".Translate();

    public override AlertReport GetReport()
    {
        culprits.Clear();
        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map == null || !map.IsPlayerHome)
                    continue;

                List<Building> buildings = map.listerBuildings.allBuildingsColonist;
                for (int j = 0; j < buildings.Count; j++)
                {
                    if (buildings[j] is Building_EnergyTower tower && tower.IsMaintenanceDegraded)
                        culprits.Add(tower);
                }
            }
        }

        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Inactive;
    }
}

public sealed class Alert_EnergyTowerRoofed : Alert_Critical
{
    private readonly List<GlobalTargetInfo> culprits = new();

    public Alert_EnergyTowerRoofed()
    {
        defaultPriority = AlertPriority.Critical;
    }

    public override string GetLabel() => "LastAutumn_AlertTowerRoofedLabel".Translate();

    public override TaggedString GetExplanation() => "LastAutumn_AlertTowerRoofedDesc".Translate();

    public override AlertReport GetReport()
    {
        culprits.Clear();
        List<Map> maps = Find.Maps;
        if (maps != null)
        {
            for (int i = 0; i < maps.Count; i++)
            {
                Map map = maps[i];
                if (map == null || !map.IsPlayerHome)
                    continue;

                List<Building> buildings = map.listerBuildings.allBuildingsColonist;
                for (int j = 0; j < buildings.Count; j++)
                {
                    if (buildings[j] is Building_EnergyTower tower && tower.IsBlockedByRoof)
                        culprits.Add(tower);
                }
            }
        }

        return culprits.Count > 0 ? AlertReport.CulpritsAre(culprits) : AlertReport.Inactive;
    }
}
