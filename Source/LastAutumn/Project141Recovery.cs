using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_Project141Recovery : QuestNode
{
    protected override bool TestRunInt(Slate slate) => ScenPart_LastAutumn.IsEnabled;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_Project141RecoveryName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_Project141RecoveryDescription".Translate(Faction.OfPlayer.Name).RawText);
        QuestPart_Project141Recovery objective = QuestGen.quest.AddPart<QuestPart_Project141Recovery>();
        objective.inSignalEnable = QuestGen.quest.InitiateSignal;
        objective.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        QuestGen.quest.End(QuestEndOutcome.Success, inSignal: "site.BlueprintExtracted", sendStandardLetter: true);
    }
}

public sealed class QuestPart_Project141Recovery : QuestPartActivable
{
    internal string siteTag;
    private Site site;

    public override bool PreventsAutoAccept => true;
    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get { if (site?.Spawned == true) yield return site; }
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        TrySpawnSite();
    }

    public override void QuestPartTick()
    {
        if ((Find.TickManager.TicksGame - EnableTick) % GenDate.TicksPerHour == 0)
            TrySpawnSite();
    }

    private void TrySpawnSite()
    {
        // Choose a free tile on acceptance: an offer may have sat in the quest log for years.
        Map home = Current.Game.GetComponent<LastAutumnCampaign>().Tower?.Map ?? Find.AnyPlayerHomeMap;
        if (home == null || !TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 1, 12,
            selectLandmarkChance: 0f, validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) &&
                Find.WorldReachability.CanReach(home.Tile, t)))
            return;

        site = SiteMaker.MakeSite(LastAutumnDefs.LastAutumn_Project141Ruins, tile, null, threatPoints: 0f,
            worldObjectDef: LastAutumnDefs.LastAutumn_Project141Site);
        site.doorsAlwaysOpenForPlayerPawns = true;
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
        Disable();
    }

    public override void Cleanup() => QuestPart_DestroyWorldObject.TryRemove(site);

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref siteTag, "siteTag");
        Scribe_References.Look(ref site, "site");
    }
}

public sealed class Site_Project141 : Site
{
    public override AcceptanceReport CanBeSettled => forceRemoveWorldObjectWhenMapRemoved && base.CanBeSettled;

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        if (!forceRemoveWorldObjectWhenMapRemoved)
            return false;

        // Keep the original map for return trips until the loose salvage and blueprint have been collected.
        var things = Map.listerThings;
        if (things.ThingsOfDef(ThingDefOf.Steel).Count != 0 ||
            things.ThingsOfDef(ThingDefOf.MealSurvivalPack).Count != 0 ||
            things.ThingsOfDef(LastAutumnDefs.LastAutumn_PrefabricatedMaterial).Count != 0 ||
            things.ThingsOfDef(LastAutumnDefs.LastAutumn_EnergyTowerBlueprintBoiler).Count != 0)
            return false;
        return base.ShouldRemoveMapNow(out alsoRemoveWorldObject);
    }
}
