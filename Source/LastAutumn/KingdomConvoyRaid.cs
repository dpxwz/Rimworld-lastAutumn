using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

internal enum ConvoyReport { Bearing, Fix, Corridor, Itinerary }

public sealed partial class LastAutumnRebelIntel
{
    internal const int ConvoyCost = 15;

    internal bool TryLocateConvoy(Map home)
    {
        if (rebelIntel < ConvoyCost || LastAutumnCampaign.RebelsAreHostile)
            return false;
        Quest quest = CreateKingdomConvoyRaid(home);
        if (quest == null)
            return false;
        TrySpend(ConvoyCost);
        QuestUtility.SendLetterQuestAvailable(quest);
        return true;
    }

    internal static Quest CreateKingdomConvoyRaid(Map home, KingdomRaidCategoryDef debugCategory = null)
    {
        if (home == null ||
            LastAutumnDefs.Rakinia == null || QuestPart_KingdomConvoy.Active != null ||
            !KingdomConvoyRoute.TryPlan(home.Tile, out var route, out var arrivals))
            return null;

        var slate = new Slate();
        slate.Set("map", home);
        if (debugCategory != null) slate.Set("debugRaidCategory", debugCategory);
        slate.Set("route", route);
        slate.Set("arrivals", arrivals);
        Quest quest = QuestGen.Generate(LastAutumnDefs.LastAutumn_KingdomConvoyRaid, slate);
        var convoy = quest?.GetFirstPartOfType<QuestPart_KingdomConvoy>();
        if (convoy == null)
            return null;
        if (!quest.initiallyAccepted)
            quest.SetInitiallyAccepted();
        Find.QuestManager.Add(quest);
        if (convoy.State != QuestPartState.Enabled)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            return null;
        }
        return quest;
    }

    internal bool BuyConvoyReport(QuestPart_KingdomConvoy convoy, ConvoyReport report)
    {
        if (convoy == null || convoy != QuestPart_KingdomConvoy.Active || LastAutumnCampaign.RebelsAreHostile ||
            !convoy.Available(report) || !TrySpend(convoy.Cost(report)))
            return false;
        convoy.Reveal(report);
        return true;
    }
}

public sealed class QuestNode_KingdomConvoyRaid : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.TryGet<List<PlanetTile>>("route", out var path) && path.Count > 1 &&
        slate.TryGet<List<int>>("arrivals", out var times) && times.Count == path.Count;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Quest quest = QuestGen.quest;
        var convoy = quest.AddPart<QuestPart_KingdomConvoy>();
        convoy.inSignalEnable = quest.InitiateSignal;
        convoy.siteTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("site");
        convoy.route = slate.Get<List<PlanetTile>>("route");
        convoy.arrivals = slate.Get<List<int>>("arrivals");
        convoy.category = slate.Get<KingdomRaidCategoryDef>("debugRaidCategory")
            ?? KingdomRaidLoot.RollCategory(isConvoy: true);
        slate.Set("resolvedQuestName", "LastAutumn_ConvoyName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_ConvoyDescription".Translate(
            KingdomConvoyRoute.PassRadius, KingdomConvoyRoute.OuterRadius).RawText);
        quest.End(QuestEndOutcome.Fail, inSignal: "site.Destroyed", sendStandardLetter: true);
        quest.Notify_PlayerRaidedSomeone(inSignal: "site.AllEnemiesDefeated");
        quest.End(QuestEndOutcome.Success, inSignal: "site.AllEnemiesDefeated", sendStandardLetter: true);
    }
}

public sealed class QuestPart_KingdomConvoy : QuestPartActivable
{
    internal List<PlanetTile> route;
    internal List<int> arrivals;
    internal KingdomRaidCategoryDef category;
    internal string siteTag;
    internal int index;
    internal bool corridor, itinerary;
    internal PlanetTile fix = PlanetTile.Invalid;
    internal int fixTick = -1;
    private bool bearing;
    private Site site;
    private int proximity = int.MaxValue;
    private int cachedIndex = -1, cachedRadius;
    private PlanetTile center;

    internal static QuestPart_KingdomConvoy Active
    {
        get
        {
            if (Find.QuestManager == null)
                return null;
            foreach (Quest q in Find.QuestManager.ActiveQuestsListForReading)
                if (q.root == LastAutumnDefs.LastAutumn_KingdomConvoyRaid &&
                    q.GetFirstPartOfType<QuestPart_KingdomConvoy>() is { State: QuestPartState.Enabled } part)
                    return part;
            return null;
        }
    }

    internal PlanetTile Position => route[index];
    internal int Radius => proximity switch
    {
        <= 2 => 0,
        <= 4 => 1,
        _ when bearing => 2,
        <= 7 => 3,
        _ => 6
    };

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        UpdateProximity();
    }

    internal PlanetTile SearchCenter
    {
        get
        {
            int radius = Radius;
            if (radius == 0)
                return Position;
            // Hold a bearing for several steps. A fixed seed prevents rerolling the error by reloading.
            int anchor = index - index % Math.Max(1, radius / 2);
            if (cachedIndex == anchor && cachedRadius == radius)
                return center;
            cachedIndex = anchor;
            cachedRadius = radius;
            var offsets = new List<PlanetTile>();
            int maxOffset = (radius + 1) / 2;
            Position.Layer.Filler.FloodFill(route[anchor], _ => true, (tile, depth) =>
            {
                if (depth > maxOffset)
                    return true;
                if (depth > 0)
                    offsets.Add(tile);
                return false;
            });
            center = offsets[Rand.RangeSeeded(0, offsets.Count, Gen.HashCombineInt(quest.id, anchor))];
            return center;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (site?.Spawned == true)
                yield return site;
            else if (State == QuestPartState.Enabled)
                yield return new GlobalTargetInfo(SearchCenter);
        }
    }

    internal int Cost(ConvoyReport report) => report switch
    {
        ConvoyReport.Bearing => 5,
        ConvoyReport.Fix => 10,
        ConvoyReport.Corridor => 10,
        ConvoyReport.Itinerary => corridor ? 10 : 20,
        _ => throw new ArgumentOutOfRangeException(nameof(report))
    };

    internal bool Available(ConvoyReport report) => report switch
    {
        ConvoyReport.Bearing => !bearing,
        ConvoyReport.Fix => Radius > 0 && fixTick != Find.TickManager.TicksGame,
        ConvoyReport.Corridor => !corridor && !itinerary,
        ConvoyReport.Itinerary => !itinerary,
        _ => false
    };

    internal void Reveal(ConvoyReport report)
    {
        switch (report)
        {
            case ConvoyReport.Bearing: bearing = true; break;
            case ConvoyReport.Fix:
                fix = Position;
                fixTick = Find.TickManager.TicksGame;
                break;
            case ConvoyReport.Corridor: corridor = true; break;
            case ConvoyReport.Itinerary: itinerary = true; break;
        }
    }

    internal void UpdateProximity()
    {
        proximity = int.MaxValue;
        foreach (Caravan c in Find.WorldObjects.Caravans)
        {
            if (!c.IsPlayerControlled || c.Tile.Layer != Position.Layer)
                continue;
            if (Position.Layer.ApproxDistanceInTiles(Position, c.Tile) > 12f)
                continue;
            int distance = Find.WorldGrid.TraversalDistanceBetween(Position, c.Tile, maxDist: 9);
            if (distance <= 8)
                proximity = Math.Min(proximity, distance);
        }
        if (site?.Spawned == true && (Radius != 0 || site.Tile != Position))
            RemoveMovingSite();
        if (Radius != 0 || site?.Spawned == true || Find.WorldObjects.AnyMapParentAt(Position))
            return;

        category ??= KingdomRaidLoot.RollCategory(isConvoy: true);
        float threatPoints = StorytellerUtility.DefaultSiteThreatPointsNow() * (category?.threatPointsFactor ?? 1f);
        site = SiteMaker.MakeSite(LastAutumnDefs.LastAutumn_KingdomConvoy, Position,
            LastAutumnCampaign.GetOrCreateKingdom(), threatPoints: threatPoints);
        KingdomRaidCategoryRegistry.Register(site, category);
        QuestUtility.AddQuestTag(ref site.questTags, siteTag);
        Find.WorldObjects.Add(site);
    }

    private void RemoveMovingSite()
    {
        if (site is not { Spawned: true, HasMap: false }) return;
        // Relocation must not send the quest's site.Destroyed failure signal.
        site.questTags.Remove(siteTag);
        site.Destroy();
        site = null;
    }

    protected override void ProcessQuestSignal(Signal signal)
    {
        if (signal.tag != siteTag + ".MapGenerated") return;
        quest.GetFirstPartOfType<QuestPart_Notify_PlayerRaidedSomeone>().getRaidersFromMapParent = site;
        Disable();
    }

    public override void QuestPartTick()
    {
        int now = Find.TickManager.TicksGame;
        if (now - EnableTick >= arrivals[index + 1])
        {
            if (++index == route.Count - 1)
            {
                RemoveMovingSite();
                Disable();
                quest.End(QuestEndOutcome.Fail, sendLetter: true);
                return;
            }
            UpdateProximity();
        }
        else if (now % 30 == 0)
            UpdateProximity();
    }

    public override void Cleanup()
    {
        if (State == QuestPartState.Enabled)
            RemoveMovingSite();
        base.Cleanup();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref route, "route", LookMode.Value);
        Scribe_Collections.Look(ref arrivals, "arrivals", LookMode.Value);
        Scribe_Values.Look(ref index, "index");
        Scribe_Values.Look(ref siteTag, "siteTag");
        Scribe_Values.Look(ref bearing, "bearing");
        Scribe_Values.Look(ref proximity, "proximity", int.MaxValue);
        Scribe_Values.Look(ref corridor, "corridor");
        Scribe_Values.Look(ref itinerary, "itinerary");
        Scribe_Values.Look(ref fix, "fix", PlanetTile.Invalid);
        Scribe_Values.Look(ref fixTick, "fixTick", -1);
        Scribe_Defs.Look(ref category, "category");
        Scribe_References.Look(ref site, "site");
    }
}
