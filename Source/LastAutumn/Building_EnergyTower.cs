using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed class Building_EnergyTower : Building_HeatingNode
{
    public ChapterDef Chapter
    {
        get
        {
            LastAutumnCampaign campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
            return campaign?.Tower == this ? campaign.CurrentChapter : null;
        }
    }

    public IReadOnlyList<EnergyTowerOutputDef> Outputs => Chapter?.outputs ?? (IReadOnlyList<EnergyTowerOutputDef>)Array.Empty<EnergyTowerOutputDef>();

    public float HeatOutputPerSecond => Chapter?.heatOutputPerSecond ?? 0f;

    public override Graphic Graphic => Chapter?.towerGraphic?.GraphicColoredFor(this) ?? base.Graphic;

    public override string GetInspectString()
    {
        string details = base.GetInspectString();
        ChapterDef chapter = Chapter;
        if (chapter == null)
            return details;

        string status = "LastAutumn_ChapterStatus".Translate(chapter.number, chapter.LabelCap);
        status += "\n" + "LastAutumn_HeatOutput".Translate(HeatOutputPerSecond.ToString("0.#"));
        return string.IsNullOrEmpty(details) ? status : details + "\n" + status;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;

        ChapterDef next = Chapter?.nextChapter;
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
