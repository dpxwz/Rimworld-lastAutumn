using System.Collections.Generic;
using CutsceneFramework;
using RimWorld;
using Verse;

namespace LastAutumn;

public sealed class ChapterDef : Def
{
    public int number;
    public GraphicData towerGraphic;
    public ChapterDef nextChapter;
    public float heatOutputPerSecond;
    public float coalCapacity;
    public float fuelEfficiencyMultiplier = 1f;
    public float minConcealment = 0f;
    public float maxConcealment = 1f;
    public ThingDef upgradeProject;
    public CutsceneDef entryCutscene;
    public ChapterIncidentChanges fixedIncidents;
    public ChapterIncidentChanges randomIncidents;
    public ChapterIncidentChanges timedIncidents;
    public List<ChapterEffect> onEnter;
    public List<ChapterEffect> onExit;
    public List<EnergyTowerOutputDef> outputs = new List<EnergyTowerOutputDef>();

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors())
            yield return error;

        if (number < 1 || towerGraphic == null)
            yield return "needs a positive chapter number and a tower graphic.";

        if (heatOutputPerSecond < 0f)
            yield return "cannot have negative heat output.";

        if (heatOutputPerSecond > 0f && coalCapacity <= 0f)
            yield return "needs a positive coal capacity when producing heat.";

        if (heatOutputPerSecond == 0f && coalCapacity != 0f)
            yield return "needs zero coal capacity when heat output is zero.";

        if (fuelEfficiencyMultiplier <= 0f)
            yield return "needs a positive fuel efficiency multiplier.";

        if (minConcealment < 0f || maxConcealment > 1f || minConcealment > maxConcealment)
            yield return "needs concealment bounds within [0, 1] with minConcealment <= maxConcealment.";

        if (nextChapter != null && (nextChapter.number != number + 1 || nextChapter.upgradeProject == null))
            yield return "the next chapter must have the following chapter number and an upgrade project.";

        if (upgradeProject != null &&
            (upgradeProject.thingClass != typeof(Building_EnergyTowerUpgrade) ||
             upgradeProject.size != LastAutumnDefs.LastAutumn_EnergyTower.size ||
             upgradeProject.building.isEdifice || !upgradeProject.BuildableByPlayer ||
             !upgradeProject.canGenerateDefaultDesignator ||
             upgradeProject.placeWorkers?.Contains(typeof(PlaceWorker_EnergyTowerUpgrade)) != true))
        {
            yield return "needs a hidden, non-edifice energy tower upgrade project with the tower's footprint.";
        }
    }
}

public sealed class ChapterIncidentChanges
{
    public List<IncidentDef> add = new List<IncidentDef>();
    public List<IncidentDef> remove = new List<IncidentDef>();

    internal void ApplyTo(List<IncidentDef> pool)
    {
        foreach (IncidentDef incident in remove)
            pool.Remove(incident);

        foreach (IncidentDef incident in add)
        {
            if (!pool.Contains(incident))
                pool.Add(incident);
        }
    }
}

public abstract class ChapterEffect
{
    public abstract void Apply(LastAutumnCampaign campaign, ChapterDef previous, ChapterDef next);
}

public class EnergyTowerOutputDef : Def
{
}
