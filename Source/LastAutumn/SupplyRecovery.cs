using System;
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

public sealed class QuestPart_SupplyRecovery : QuestPartActivable, IOrbitalQuestDelivery, IOrbitalCountDonationQuest
{
    internal const int DeliveryDays = 14;
    internal const int DeadlineTicks = DeliveryDays * GenDate.TicksPerDay;
    internal static TaggedString TaskDescription => "LastAutumn_SupplyRecoveryDescription".Translate(DeliveryDays);

    internal Site site;
    internal Faction kingdom;
    internal string completedSignal;
    private List<ThingDefCount> manifest;
    private Dictionary<ThingDef, int> deliveredByDef = new Dictionary<ThingDef, int>();

    public Quest Quest => quest;
    public override bool PreventsAutoAccept => true;
    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }
    internal bool HasManifest => !manifest.NullOrEmpty();

    public bool CanSubmit => HasManifest && quest != null && quest.State == QuestState.Ongoing;

    public bool IsSubmissionOpen =>
        HasManifest && quest != null && quest.State == QuestState.Ongoing &&
        quest.TicksSinceAccepted < DeadlineTicks;

    public string SubmitButtonLabel => "LastAutumn_SupplyRecoverySubmit".Translate();
    public string DialogTitle => "LastAutumn_SupplyRecoveryName".Translate();
    public string RequirementHint => "LastAutumn_SupplyRecoveryDialogHint".Translate();
    public string NoMatchingItemsHint => "LastAutumn_SupplyRecoveryNoMatchingItems".Translate();
    public string DestinationLabel => OrbitalCountDonationUtility.DefaultDestinationLabel(kingdom);

    public override string DescriptionPart => HasManifest ? ManifestText : null;

    internal string ManifestText
    {
        get
        {
            if (!HasManifest)
                return string.Empty;

            var lines = new List<string>(manifest.Count);
            for (int i = 0; i < manifest.Count; i++)
            {
                ThingDefCount line = manifest[i];
                int delivered = GetDeliveredCount(line.ThingDef);
                int remaining = Math.Max(0, line.Count - delivered);
                lines.Add("LastAutumn_SupplyRecoveryManifestLine".Translate(
                    line.ThingDef.LabelCap, delivered, line.Count, remaining));
            }
            return "LastAutumn_SupplyRecoveryManifest".Translate(string.Join("\n", lines)).Resolve();
        }
    }

    private int GetDeliveredCount(ThingDef def) =>
        def != null && deliveredByDef != null && deliveredByDef.TryGetValue(def, out int count) ? count : 0;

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

    public void Submit(Map map) => OrbitalCountDonationUtility.OpenDialog(map, this);

    public List<OrbitalDeliveryRequirement> BuildRequirements()
    {
        var reqs = new List<OrbitalDeliveryRequirement>(manifest?.Count ?? 0);
        if (manifest == null)
            return reqs;

        for (int i = 0; i < manifest.Count; i++)
        {
            ThingDefCount line = manifest[i];
            ThingDef targetDef = line.ThingDef;
            if (targetDef == null)
                continue;

            int delivered = GetDeliveredCount(targetDef);
            reqs.Add(new OrbitalDeliveryRequirement(
                targetDef.LabelCap, line.Count, delivered, item => item.def == targetDef));
        }
        return reqs;
    }

    public void RecordBatchDonation(IReadOnlyList<int> donatedPerRequirement, int totalDonatedCount, IntVec3 lastDonatedCell, Map map)
    {
        if (totalDonatedCount <= 0 || !IsSubmissionOpen || manifest == null)
            return;

        deliveredByDef ??= new Dictionary<ThingDef, int>();
        int reqIndex = 0;
        for (int i = 0; i < manifest.Count; i++)
        {
            ThingDef def = manifest[i].ThingDef;
            if (def == null)
                continue;

            if (reqIndex < donatedPerRequirement.Count && donatedPerRequirement[reqIndex] > 0)
                deliveredByDef[def] = GetDeliveredCount(def) + donatedPerRequirement[reqIndex];
            reqIndex++;
        }

        bool allComplete = true;
        var summaryParts = new List<string>(manifest.Count);
        for (int i = 0; i < manifest.Count; i++)
        {
            ThingDefCount line = manifest[i];
            int delivered = GetDeliveredCount(line.ThingDef);
            if (delivered < line.Count)
                allComplete = false;
            summaryParts.Add($"{line.ThingDef.LabelCap} {delivered}/{line.Count}");
        }

        if (allComplete)
        {
            Find.SignalManager.SendSignal(new Signal(completedSignal));
            OrbitalCountDonationUtility.NotifyCompleted(DestinationLabel, totalDonatedCount);
            quest.End(QuestEndOutcome.Success);
            return;
        }

        OrbitalCountDonationUtility.NotifyPartial(DestinationLabel, totalDonatedCount, string.Join(" · ", summaryParts));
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
        Scribe_Collections.Look(ref deliveredByDef, "deliveredByDef", LookMode.Def, LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            deliveredByDef ??= new Dictionary<ThingDef, int>();
            if (quest.State is QuestState.NotYetAccepted or QuestState.Ongoing)
            {
                manifest?.RemoveAll(line => line.ThingDef == ThingDefOf.MealSurvivalPack);
                quest.description = TaskDescription;
            }
        }
    }
}
