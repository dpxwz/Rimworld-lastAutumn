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
        if (rebelIntel < OutpostIntelCost || LastAutumnCampaign.RebelsAreHostile)
            return false;
        Quest quest = CreateKingdomOutpostRaid(home);
        if (quest == null)
            return false;
        TrySpend(OutpostIntelCost);
        QuestUtility.SendLetterQuestAvailable(quest);
        return true;
    }

    internal static Quest CreateKingdomOutpostRaid(Map home, KingdomRaidCategoryDef debugCategory = null)
    {
        if (home == null ||
            LastAutumnDefs.LastAutumn_KingdomOutpostRaid == null || LastAutumnDefs.LastAutumn_KingdomOutpost == null ||
            LastAutumnDefs.Rakinia == null)
            return null;

        bool Reachable(PlanetTile t) =>
            !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldReachability.CanReach(home.Tile, t);
        int distance = IsWhiteoutActiveOn(home) ? 3 : 9;
        if (!TileFinder.TryFindNewSiteTile(out PlanetTile tile, home.Tile, 1, distance,
                selectLandmarkChance: 0f, validator: Reachable))
            return null;

        var slate = new Slate();
        slate.Set("map", home);
        if (debugCategory != null) slate.Set("debugRaidCategory", debugCategory);
        slate.Set("siteTile", tile);
        slate.Set("points", StorytellerUtility.DefaultSiteThreatPointsNow());
        Quest quest = QuestGen.Generate(LastAutumnDefs.LastAutumn_KingdomOutpostRaid, slate);
        if (quest?.GetFirstPartOfType<QuestPart_SpawnWorldObject>()?.worldObject is not Site site)
            return null;

        if (!quest.initiallyAccepted)
            quest.SetInitiallyAccepted();
        Find.QuestManager.Add(quest);
        if (!site.Spawned)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return null;
        }

        return quest;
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
        KingdomRaidCategoryDef category = slate.Get<KingdomRaidCategoryDef>("debugRaidCategory")
            ?? KingdomRaidLoot.RollCategory(isConvoy: false);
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
