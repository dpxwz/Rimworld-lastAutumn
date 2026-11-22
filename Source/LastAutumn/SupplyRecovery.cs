using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class QuestNode_SupplyRecovery : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        ScenPart_LastAutumn.IsEnabled && LastAutumnDefs.Rakinia != null && LastAutumnDefs.RatkinMerchant != null;

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap ?? Find.CurrentMap;
        Faction kingdom = LastAutumnCampaign.GetOrCreateKingdom();
        if (!slate.TryGet<PlanetTile>("siteTile", out PlanetTile siteTile) || !siteTile.Valid)
        {
            if (!TileFinder.TryFindNewSiteTile(out siteTile, map?.Tile ?? PlanetTile.Invalid, 1, 60, selectLandmarkChance: 0f))
                siteTile = TileFinder.RandomSettlementTileFor(null);
            slate.Set("siteTile", siteTile);
        }
        Site site = SiteMaker.MakeSite(LastAutumnDefs.LastAutumn_LostConvoy, siteTile,
            faction: null, threatPoints: 0f);
        slate.Set("site", site);
        slate.Set("resolvedQuestName", "LastAutumn_SupplyRecoveryName".Translate().RawText);
        slate.Set("resolvedQuestDescription", QuestPart_SupplyRecovery.TaskDescription.RawText);
        quest.SpawnWorldObject(site);

        var objective = quest.AddPart<QuestPart_SupplyRecovery>();
        objective.site = site;
        objective.kingdom = kingdom;
        objective.inSignalEnable = QuestGenUtility.HardcodedSignalWithQuestID("site.MapGenerated");
        var shipment = new List<ThingDefCount>
        {
            new(ThingDefOf.Steel, Rand.RangeInclusive(60, 120)),
            new(ThingDefOf.MealSurvivalPack, Rand.RangeInclusive(10, 20)),
            new(LastAutumnDefs.LastAutumn_PrefabricatedMaterial, Rand.RangeInclusive(30, 60))
        };
        site.parts[0].lootThings = shipment;
        quest.Delay(QuestPart_SupplyRecovery.DeadlineTicks,
            () => quest.End(QuestEndOutcome.Fail, sendStandardLetter: true, playSound: true), isQuestTimeout: true);

        float rewardValue = KingdomQuestRewards.CalculateSupplyRecoveryRewardValue(map, slate, shipment);
        objective.completedSignal = KingdomQuestRewards.AddChoices(quest, slate, map, kingdom, 10,
            rewardValue, useDifficultyFactor: true, requireThreeChoices: true);
    }
}

public sealed class QuestPart_SupplyRecovery : QuestPartActivable
{
    internal const int DeliveryDays = 14;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal static TaggedString TaskDescription => "LastAutumn_SupplyRecoveryDescription".Translate(DeliveryDays);

    internal Site site;
    internal Faction kingdom;
    internal string completedSignal;
    private List<ThingDefCount> manifest;

    public override bool PreventsAutoAccept => true;
    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }
    internal bool HasManifest => !manifest.NullOrEmpty();

    internal string ManifestText => "LastAutumn_SupplyRecoveryManifest".Translate(
        string.Join("\n", manifest.ConvertAll(line => $"{line.ThingDef.LabelCap} ×{line.Count}"))).Resolve();

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        manifest = LostConvoyEncounter.Generate(site.Map, site.parts[0].lootThings);
        if (!HasManifest)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void QuestPartTick()
    {
        // MapGenerated fires before the caravan or transport pods have unloaded.
        Map map = site?.Map;
        if (map == null || map.mapPawns.FreeColonistsSpawnedCount == 0)
            return;

        Disable();
        if (Find.Storyteller.difficulty.allowViolentQuests && Rand.Chance(0.5f))
            LostConvoyEncounter.Ambush(map);
    }

    internal void SubmitCargo(Map map)
    {
        if (!HasManifest || quest.State != QuestState.Ongoing || quest.TicksSinceAccepted >= DeadlineTicks)
            return;
        if (map == null)
        {
            Messages.Message("LastAutumn_SupplyRecoveryMapRequired".Translate(), MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        var stacks = new List<List<Thing>>(manifest.Count);
        var shortages = new List<string>();
        foreach (ThingDefCount line in manifest)
        {
            stacks.Add(OrbitalQuestDelivery.FindCargo(map, line.ThingDef, line.Count, out int available));
            if (available < line.Count)
                shortages.Add($"{line.ThingDef.LabelCap}  {available}/{line.Count}");
        }
        if (shortages.Count > 0)
        {
            Messages.Message("LastAutumn_SupplyRecoveryMissing".Translate(string.Join("\n", shortages)),
                MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        for (int i = 0; i < manifest.Count; i++)
            OrbitalQuestDelivery.TransferCargo(stacks[i], manifest[i].Count);
        Find.SignalManager.SendSignal(new Signal(completedSignal));
        quest.End(QuestEndOutcome.Success);
    }

    public override void Cleanup()
    {
        QuestPart_DestroyWorldObject.TryRemove(site);
        if (quest.State == QuestState.EndedFailed && quest.EverAccepted && quest.TicksSinceAccepted >= DeadlineTicks)
            Faction.OfPlayer.TryAffectGoodwillWith(kingdom, -15, reason: LastAutumnDefs.LastAutumn_OverdueSupplyRecovery);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref site, "site");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref completedSignal, "completedSignal");
        Scribe_Collections.Look(ref manifest, "manifest", LookMode.Deep);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && quest.State is QuestState.NotYetAccepted or QuestState.Ongoing)
        {
            manifest?.RemoveAll(line => line.ThingDef == ThingDefOf.MealSurvivalPack);
            quest.description = TaskDescription;
        }
    }
}
