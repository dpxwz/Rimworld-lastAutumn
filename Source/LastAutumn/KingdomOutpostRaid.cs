using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnRebelIntel
{
    internal const int OutpostIntelCost = 25;
    internal const int OutpostDays = 7;

    internal bool TryLocateKingdomOutpost(Map home)
    {
        if (home == null || rebelIntel < OutpostIntelCost || LastAutumnCampaign.RebelsAreHostile ||
            LastAutumnDefs.LastAutumn_KingdomOutpostRaid == null || LastAutumnDefs.LastAutumn_KingdomOutpost == null ||
            LastAutumnDefs.Rakinia == null)
            return false;

        bool Reachable(PlanetTile t) =>
            !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldReachability.CanReach(home.Tile, t);
        int distance = IsWhiteoutActiveOn(home) ? 3 : 9;
        if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 1, distance,
                selectLandmarkChance: 0f, validator: Reachable))
            return false;

        var slate = new Slate();
        slate.Set("map", home);
        slate.Set("siteTile", tile);
        slate.Set("points", StorytellerUtility.DefaultSiteThreatPointsNow());
        Quest quest = QuestGen.Generate(LastAutumnDefs.LastAutumn_KingdomOutpostRaid, slate);
        if (quest?.GetFirstPartOfType<QuestPart_SpawnWorldObject>()?.worldObject is not Site site)
            return false;

        if (!quest.initiallyAccepted)
            quest.SetInitiallyAccepted();
        Find.QuestManager.Add(quest);
        if (!site.Spawned)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return false;
        }

        TrySpend(OutpostIntelCost);
        QuestUtility.SendLetterQuestAvailable(quest);
        return true;
    }
}

public sealed class QuestNode_KingdomOutpostRaid : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.TryGet<PlanetTile>("siteTile", out PlanetTile tile) && tile.Valid;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        KingdomRaidCategoryDef category = KingdomRaidLoot.RollCategory(isConvoy: false);
        float threatPoints = slate.Get<float>("points") * (category?.threatPointsFactor ?? 1f);
        Site site = SiteMaker.MakeSite(LastAutumnDefs.LastAutumn_KingdomOutpost,
            slate.Get<PlanetTile>("siteTile"), LastAutumnCampaign.GetOrCreateKingdom(),
            threatPoints: threatPoints);
        KingdomRaidCategoryRegistry.Register(site, category);
        slate.Set("site", site);
        slate.Set("resolvedQuestName", "LastAutumn_OutpostRaidName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_OutpostRaidDescription".Translate(
            LastAutumnRebelIntel.OutpostDays).RawText);
        quest.SpawnWorldObject(site);
        quest.WorldObjectTimeout(site, LastAutumnRebelIntel.OutpostDays * GenDate.TicksPerDay,
            inSignalDisable: "site.MapGenerated");
        // Both timeout and abandoning a live garrison destroy the site.
        quest.End(QuestEndOutcome.Fail, inSignal: "site.Destroyed", sendStandardLetter: true);
        quest.Notify_PlayerRaidedSomeone(getRaidersFromMapParent: site, inSignal: "site.AllEnemiesDefeated");
        quest.End(QuestEndOutcome.Success, inSignal: "site.AllEnemiesDefeated", sendStandardLetter: true);
    }
}
