using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private const string ArchiveQuestName = "LastAutumn_HazelnutArchive";
    private int hazelnutResolution;

    private void ExposeHazelnutArchive() => Scribe_Values.Look(ref hazelnutResolution, "hazelnutResolution");

    internal QuestPart_HazelnutArchive ActiveHazelnutArchive =>
        Find.QuestManager?.QuestsListForReading.Find(q =>
            q.root?.defName == ArchiveQuestName && q.State == QuestState.Ongoing)
            ?.GetFirstPartOfType<QuestPart_HazelnutArchive>();

    private bool AnyHazelnutArchive => Find.QuestManager?.QuestsListForReading.Exists(
        q => q.root?.defName == ArchiveQuestName) == true;

    internal bool CanOpenHazelnutChannel(Map map) =>
        hazelnutResolution == 0 && ScenPart_LastAutumn.IsEnabled &&
        CurrentChapter?.number >= 3 && Tower?.Spawned == true && Tower.Map == map &&
        (ActiveHazelnutArchive != null || (!AnyHazelnutArchive && introMetaHintsCommsScheduled));

    internal bool CanResolveHazelnutArchive(Map map) =>
        hazelnutResolution == 0 && CurrentChapter == LastAutumnDefs.LastAutumn_Chapter5 &&
        finaleStage == WhiteoutFinaleStage.Survived && Tower?.Spawned == true && Tower.Map == map && map.IsPlayerHome;

    internal bool TryStartHazelnutArchive(Map map)
    {
        if (!CanOpenHazelnutChannel(map) || AnyHazelnutArchive)
            return false;
        var script = DefDatabase<QuestScriptDef>.GetNamedSilentFail(ArchiveQuestName);
        var slate = new Slate();
        slate.Set("map", map);
        if (script == null || !script.CanRun(slate, map))
        {
            Messages.Message("LastAutumn_HazelnutNoCache".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
        if (quest?.GetFirstPartOfType<QuestPart_HazelnutArchive>()?.Cache == null)
            return false;
        QuestUtility.SendLetterQuestAvailable(quest);
        return true;
    }

    internal void OpenHazelnutChannel(Map map)
    {
        if (!CanOpenHazelnutChannel(map))
            return;

        var archive = ActiveHazelnutArchive;
        var text = archive == null ? "LastAutumn_HazelnutChallenge".Translate() :
            !archive.Recovered ? "LastAutumn_HazelnutStillWaiting".Translate() :
            !CanResolveHazelnutArchive(map) ? "LastAutumn_HazelnutHold".Translate() :
            "LastAutumn_HazelnutFinalCall".Translate();
        var node = new DiaNode(text);
        if (archive == null)
        {
            node.options.Add(new DiaOption("LastAutumn_HazelnutStationReply".Translate())
            {
                resolveTree = true,
                action = () => Messages.Message("LastAutumn_HazelnutWrongReply".Translate(), MessageTypeDefOf.NeutralEvent)
            });
            node.options.Add(new DiaOption("LastAutumn_HazelnutWindowReply".Translate())
            {
                resolveTree = true,
                action = () => TryStartHazelnutArchive(map)
            });
        }
        else if (archive.Recovered && CanResolveHazelnutArchive(map))
        {
            node.options.Add(new DiaOption("LastAutumn_HazelnutPublish".Translate())
            {
                resolveTree = true, action = () => TryResolveHazelnutArchive(archive, map, true)
            });
            var protect = new DiaOption("LastAutumn_HazelnutProtect".Translate())
            {
                resolveTree = true, action = () => TryResolveHazelnutArchive(archive, map, false)
            };
            if (LastAutumnDefs.RatkinColonist == null)
                protect.Disable("LastAutumn_HazelnutNoOperator".Translate());
            node.options.Add(protect);
        }
        node.options.Add(new DiaOption("LastAutumn_HazelnutHangUp".Translate()) { resolveTree = true });
        Find.WindowStack.Add(new Dialog_NodeTree(node,
            title: "LastAutumn_HazelnutTitle".Translate()) { closeOnCancel = true });
    }

    internal bool TryResolveHazelnutArchive(QuestPart_HazelnutArchive part, Map map, bool publish)
    {
        if (!CanResolveHazelnutArchive(map) || part?.quest?.State != QuestState.Ongoing ||
            part != ActiveHazelnutArchive || !part.Recovered)
            return false;

        IntVec3 landing = DropCellFinder.TradeDropSpot(map);
        if (!landing.IsValid)
            return false;

        if (publish)
        {
            var coal = LastAutumnDefs.LastAutumn_Coal;
            if (coal == null)
                return false;
            var relief = new List<Thing>();
            AddArchiveSupplies(relief, coal, 180);
            AddArchiveSupplies(relief, ThingDefOf.MealSurvivalPack, 30);
            DropPodUtility.DropThingsNear(landing, map, relief, canRoofPunch: false);
            hazelnutResolution = 1;
        }
        else
        {
            var kind = LastAutumnDefs.RatkinColonist;
            if (kind == null)
                return false;
            var pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(
                kind, Faction.OfPlayer, fixedGender: Gender.Female, allowPregnant: false));
            pawn.Name = new NameSingle("LastAutumn_HazelnutPawnName".Translate().RawText);
            DropPodUtility.DropThingsNear(landing, map, new List<Thing> { pawn }, canRoofPunch: false);
            hazelnutResolution = 2;
        }

        part.quest.End(QuestEndOutcome.Success, sendLetter: false);
        TaggedString narrative = (publish ? "LastAutumn_HazelnutPublishedText" : "LastAutumn_HazelnutProtectedText").Translate();
        Find.LetterStack.ReceiveLetter("LastAutumn_HazelnutEpilogue".Translate(), narrative,
            LetterDefOf.PositiveEvent, new LookTargets(Tower));
        return true;
    }

    private static void AddArchiveSupplies(List<Thing> cargo, ThingDef def, int count)
    {
        while (count > 0)
        {
            var stack = ThingMaker.MakeThing(def);
            stack.stackCount = System.Math.Min(count, def.stackLimit);
            count -= stack.stackCount;
            cargo.Add(stack);
        }
    }
}

public sealed class QuestNode_HazelnutArchive : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        QuestPart_HazelnutArchive.TryFindCache(slate.Get<Map>("map"), out _);

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_HazelnutQuest".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_HazelnutQuestText".Translate(
            QuestPart_HazelnutArchive.MinIntellectual).RawText);
        var part = QuestGen.quest.AddPart<QuestPart_HazelnutArchive>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<Map>("map").Parent;
    }
}

public sealed class QuestPart_HazelnutArchive : QuestPartActivable
{
    internal const int MinIntellectual = 6;
    internal MapParent home;
    private WorldObject_HazelnutCache cache;
    private bool recovered;
    internal WorldObject_HazelnutCache Cache => cache;
    internal bool Recovered => recovered;

    internal static bool TryFindCache(Map map, out PlanetTile tile)
    {
        tile = PlanetTile.Invalid;
        return map is { IsPlayerHome: true } && !map.Tile.LayerDef.isSpace &&
            TileFinder.TryFindNewSiteTile(out tile, map.Tile, 2, 9, selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldReachability.CanReach(map.Tile, t));
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        var def = DefDatabase<WorldObjectDef>.GetNamedSilentFail("LastAutumn_HazelnutCache");
        if (def == null || !TryFindCache(home?.Map, out PlanetTile tile))
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
            return;
        }
        cache = (WorldObject_HazelnutCache)WorldObjectMaker.MakeWorldObject(def);
        Cache.Tile = tile;
        Find.WorldObjects.Add(Cache);
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Cache?.Spawned == true) yield return Cache;
            else if (home != null) yield return home;
        }
    }

    public override string DescriptionPart => Recovered ? "LastAutumn_HazelnutArchiveRecovered".Translate().RawText : null;

    internal bool TryRecover(WorldObject_HazelnutCache cache)
    {
        if (quest.State != QuestState.Ongoing || Recovered || Cache != cache)
            return false;
        recovered = true;
        cache.Destroy();
        this.cache = null;
        Find.LetterStack.ReceiveLetter("LastAutumn_HazelnutArchiveLabel".Translate(),
            "LastAutumn_HazelnutArchiveText".Translate(), LetterDefOf.PositiveEvent, new LookTargets(home));
        return true;
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (Cache?.Spawned == true)
            Cache.Destroy();
        cache = null;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_References.Look(ref cache, "cache");
        Scribe_Values.Look(ref recovered, "recovered");
    }
}

public sealed class WorldObject_HazelnutCache : WorldObject
{
    internal FloatMenuAcceptanceReport CanRead(Caravan caravan)
    {
        var part = Current.Game?.GetComponent<LastAutumnCampaign>()?.ActiveHazelnutArchive;
        if (!Spawned || part?.Cache != this || caravan == null || caravan.Faction != Faction.OfPlayer)
            return false;
        foreach (var p in caravan.PawnsListForReading)
            if (!p.Dead && !p.Downed && p.IsColonist && p.skills?.GetSkill(SkillDefOf.Intellectual)?.Level >= QuestPart_HazelnutArchive.MinIntellectual)
                return true;
        return FloatMenuAcceptanceReport.WithFailMessage(
            "LastAutumn_HazelnutNoReader".Translate(QuestPart_HazelnutArchive.MinIntellectual));
    }

    public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan) =>
        CaravanArrivalActionUtility.GetFloatMenuOptions(() => CanRead(caravan),
            () => new CaravanArrivalAction_HazelnutArchive(this),
            "LastAutumn_HazelnutRead".Translate(), caravan, Tile, this);
}

public sealed class CaravanArrivalAction_HazelnutArchive : CaravanArrivalAction
{
    private WorldObject_HazelnutCache cache;
    public CaravanArrivalAction_HazelnutArchive() { }
    internal CaravanArrivalAction_HazelnutArchive(WorldObject_HazelnutCache cache) => this.cache = cache;

    public override string Label => "LastAutumn_HazelnutRead".Translate();
    public override string ReportString => "LastAutumn_HazelnutTravel".Translate();

    public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
    {
        FloatMenuAcceptanceReport report = base.StillValid(caravan, destinationTile);
        if (!report) return report;
        return cache != null && cache.Tile == destinationTile ? cache.CanRead(caravan) : false;
    }

    public override void Arrived(Caravan caravan)
    {
        if (cache != null && caravan.Tile == cache.Tile && cache.CanRead(caravan))
            Current.Game?.GetComponent<LastAutumnCampaign>()?.ActiveHazelnutArchive?.TryRecover(cache);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref cache, "cache");
    }
}
