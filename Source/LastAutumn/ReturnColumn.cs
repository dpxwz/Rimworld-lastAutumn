using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool returnColumnOffered;
    private void ExposeReturnColumn() => Scribe_Values.Look(ref returnColumnOffered, "returnColumnOffered");

    private void TryIssueReturnColumn()
    {
        if (returnColumnOffered || !crownCharterSigned || !ScenPart_LastAutumn.IsEnabled ||
            finaleStage != WhiteoutFinaleStage.Survived || Tower?.Spawned != true || !Tower.Map.IsPlayerHome ||
            Find.TickManager.TicksGame % (6 * GenDate.TicksPerHour) != 0)
            return;
        Faction office = FindKingdom();
        if (office == null || office.HostileTo(Faction.OfPlayer))
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_ReturnColumn");
        if (def == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            returnColumnOffered = true;
            return;
        }
        if (!QuestPart_ReturnColumn.TryFindSite(Tower.Map, out PlanetTile tile))
            return;
        var slate = new Slate();
        slate.Set("home", Tower.Map.Parent);
        slate.Set("railTile", tile);
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_ReturnColumn>()?.Station?.Spawned != true)
            return;
        returnColumnOffered = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }
}

public sealed class QuestNode_ReturnColumn : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<MapParent>("home") != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_ReturnColumn>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<MapParent>("home");
        part.chosenTile = slate.Get<PlanetTile>("railTile");
        slate.Set("resolvedQuestName", "LastAutumn_ReturnName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_ReturnDescription".Translate(
            Building_ReturnSignalCabinet.ConstructionNeeded, QuestPart_ReturnColumn.CoalReward,
            QuestPart_ReturnColumn.MedicineReward, QuestPart_ReturnColumn.MealReward).RawText);
    }
}

public sealed class QuestPart_ReturnColumn : QuestPartActivable
{
    internal const int CoalReward = 240, MedicineReward = 18, MealReward = 20;
    internal PlanetTile chosenTile;
    internal MapParent home;
    public Site_ReturnColumn Station { get; private set; }
    private int outcome;
    internal int Outcome => outcome;
    internal bool Ongoing => quest?.State == QuestState.Ongoing;
    internal Map Home => home?.Map;
    internal bool OfficeOpen => LastAutumnCampaign.FindKingdom() is { } f && !f.HostileTo(Faction.OfPlayer);

    internal static bool TryFindSite(Map map, out PlanetTile tile)
    {
        tile = PlanetTile.Invalid;
        return map is { IsPlayerHome: true } && !map.Tile.LayerDef.isSpace &&
            TileFinder.TryFindNewSiteTile(out tile, map.Tile, 2, 7, selectLandmarkChance: 0f,
                validator: t => !Find.WorldObjects.AnyWorldObjectAt(t) && Find.WorldReachability.CanReach(map.Tile, t));
    }

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        var world = DefDatabase<WorldObjectDef>.GetNamed("LastAutumn_ReturnColumnSite");
        var sitePart = DefDatabase<SitePartDef>.GetNamed("LastAutumn_ReturnColumnYard");
        Station = (Site_ReturnColumn)SiteMaker.MakeSite(sitePart, chosenTile, faction: LastAutumnCampaign.FindKingdom(), threatPoints: 0f, worldObjectDef: world);
        Station.LinkedQuest = quest;
        Station.doorsAlwaysOpenForPlayerPawns = true;
        Find.WorldObjects.Add(Station);
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Station?.Spawned == true)
                yield return Station;
            if (Station?.HasMap == true)
                foreach (var cabinet in Cabinets(Station.Map))
                    if (!cabinet.Position.Fogged(Station.Map))
                        yield return cabinet;
        }
    }

    public override string DescriptionPart
    {
        get
        {
            if (!Ongoing) return null;
            if (!OfficeOpen) return "LastAutumn_ReturnOfficeClosed".Translate().RawText;
            if (Station?.HasMap != true) return "LastAutumn_ReturnTravel".Translate().RawText;
            return "LastAutumn_ReturnProgress".Translate(RepairedCount(Station.Map)).RawText;
        }
    }

    internal static IEnumerable<Building_ReturnSignalCabinet> Cabinets(Map map)
    {
        var def = DefDatabase<ThingDef>.GetNamed("LastAutumn_ReturnSignalCabinet");
        foreach (var t in map.listerThings.ThingsOfDef(def))
            if (t is Building_ReturnSignalCabinet b) yield return b;
    }

    internal static int RepairedCount(Map map)
    {
        int n = 0;
        foreach (var cabinet in Cabinets(map)) if (cabinet.Repaired) n++;
        return n;
    }

    internal bool CanRecordAt(Building_ReturnSignalCabinet cabinet) =>
        Ongoing && outcome == 0 && OfficeOpen && Home is { IsPlayerHome: true } &&
        cabinet?.Spawned == true && cabinet.IsDispatch && Station?.HasMap == true && cabinet.Map == Station.Map &&
        RepairedCount(cabinet.Map) == 2;

    internal bool Record(Building_ReturnSignalCabinet cabinet, int manifest)
    {
        if (manifest is not (1 or 2) || !CanRecordAt(cabinet)) return false;
        var map = Home;
        var tower = Current.Game.GetComponent<LastAutumnCampaign>()?.Tower;
        IntVec3 delivery = tower?.Map == map && tower.Spawned ? tower.Position : map.Center;
        var cargo = new List<Thing>();
        if (manifest == 1)
            AddStacks(cargo, LastAutumnDefs.LastAutumn_Coal, CoalReward);
        else
        {
            AddStacks(cargo, ThingDefOf.MedicineIndustrial, MedicineReward);
            AddStacks(cargo, ThingDefOf.MealSurvivalPack, MealReward);
        }
        outcome = manifest;
        DropPodUtility.DropThingsNear(delivery, map, cargo, canRoofPunch: false);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter(
            "LastAutumn_ReturnName".Translate(),
            (manifest == 1 ? "LastAutumn_ReturnCoalEnding" : "LastAutumn_ReturnClinicEnding").Translate(),
            LetterDefOf.PositiveEvent, new LookTargets(delivery, map), quest: quest);
        return true;
    }

    private static void AddStacks(List<Thing> cargo, ThingDef def, int count)
    {
        while (count > 0)
        {
            Thing t = ThingMaker.MakeThing(def);
            t.stackCount = System.Math.Min(count, def.stackLimit);
            count -= t.stackCount;
            cargo.Add(t);
        }
    }

    internal void CabinetLost()
    {
        if (Ongoing)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: false);
            Find.LetterStack.ReceiveLetter("LastAutumn_ReturnName".Translate(), "LastAutumn_ReturnFailed".Translate(),
                LetterDefOf.NegativeEvent, LookTargets.Invalid, quest: quest);
        }
    }

    public override void QuestPartTick()
    {
        if (Ongoing && Find.TickManager.TicksGame % GenDate.TicksPerHour == 0 &&
            (Station?.Spawned != true || Home?.IsPlayerHome != true))
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        // Active expedition maps must never vanish below their visitors.
        if (Station is { Spawned: true, HasMap: false })
            Station.Destroy();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        var station = Station;
        Scribe_References.Look(ref station, "station");
        Station = station;
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref outcome, "outcome");
    }
}

public sealed class Site_ReturnColumn : Site
{
    internal Quest LinkedQuest;
    internal QuestPart_ReturnColumn Dispatch => LinkedQuest?.GetFirstPartOfType<QuestPart_ReturnColumn>();
    public override AcceptanceReport CanBeSettled => false;

    public override bool ShouldRemoveMapNow(out bool alsoRemoveWorldObject)
    {
        alsoRemoveWorldObject = false;
        if (!HasMap || Dispatch?.Ongoing == true || Map.mapPawns.AnyPawnBlockingMapRemoval ||
            Map.AnyBuildingBlockingMapRemoval || TransporterUtility.IncomingTransporterPreventingMapRemoval(Map))
            return false;
        alsoRemoveWorldObject = true;
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref LinkedQuest, "linkedQuest");
    }
}

public sealed class Building_ReturnSignalCabinet : Building
{
    internal const int ConstructionNeeded = 5;
    private bool dispatch, repaired;
    public bool IsDispatch => dispatch;
    public bool Repaired => repaired;
    internal QuestPart_ReturnColumn Part => (Map?.Parent as Site_ReturnColumn)?.Dispatch;
    internal void SetDispatch(bool isDispatch) => dispatch = isDispatch;
    internal bool CanOrder(Pawn pawn, int order)
    {
        if (pawn?.IsColonistPlayerControlled != true || pawn.Downed || pawn.Map != Map || !Spawned)
            return false;
        if (order == 0)
            return !repaired && Part?.Ongoing == true && !pawn.WorkTagIsDisabled(WorkTags.ManualSkilled) &&
                pawn.skills?.GetSkill(SkillDefOf.Construction)?.Level >= ConstructionNeeded;
        return order is 1 or 2 && Part?.CanRecordAt(this) == true;
    }

    internal bool TryPerform(Pawn pawn, int order)
    {
        if (!CanOrder(pawn, order)) return false;
        if (order != 0) return Part.Record(this, order);
        repaired = true;
        pawn.skills.Learn(SkillDefOf.Construction, 65f);
        return true;
    }

    public override string GetInspectString()
    {
        string native = base.GetInspectString();
        return (native.NullOrEmpty() ? "" : native + "\n") +
            (dispatch ? "LastAutumn_ReturnOfficeCabinet".Translate() : "LastAutumn_ReturnWestCabinet".Translate()) +
            "\n" + (repaired ? "LastAutumn_ReturnRepaired".Translate() : "LastAutumn_ReturnJammed".Translate(ConstructionNeeded));
    }

    public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
    {
        var part = Part;
        base.Destroy(mode);
        if (mode != DestroyMode.Vanish) part?.CabinetLost();
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref dispatch, "dispatch");
        Scribe_Values.Look(ref repaired, "repaired");
    }
}

public sealed class FloatMenuOptionProvider_ReturnColumn : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_ReturnSignalCabinet cabinet || cabinet.Part?.Ongoing != true)
            yield break;
        Pawn p = context.FirstSelectedPawn;
        if (p?.IsColonistPlayerControlled != true) yield break;
        if (!cabinet.Repaired)
            yield return Option("LastAutumn_ReturnRepair".Translate(), 0);
        else if (cabinet.IsDispatch)
        {
            if (!cabinet.Part.OfficeOpen)
                yield return new FloatMenuOption("LastAutumn_ReturnOfficeClosed".Translate(), null);
            else if (!cabinet.Part.CanRecordAt(cabinet))
                yield return new FloatMenuOption("LastAutumn_ReturnBothNeeded".Translate(), null);
            else
            {
                yield return Option("LastAutumn_ReturnCoalChoice".Translate(QuestPart_ReturnColumn.CoalReward), 1);
                yield return Option("LastAutumn_ReturnClinicChoice".Translate(
                    QuestPart_ReturnColumn.MedicineReward, QuestPart_ReturnColumn.MealReward), 2);
            }
        }

        FloatMenuOption Option(string text, int action)
        {
            if (!cabinet.CanOrder(p, action))
                return new FloatMenuOption(text + ": " + "LastAutumn_ReturnJammed".Translate(Building_ReturnSignalCabinet.ConstructionNeeded), null);
            if (!p.CanReach(cabinet, PathEndMode.Touch, Danger.Deadly))
                return new FloatMenuOption(text + ": " + "NoPath".Translate(), null);
            if (!p.CanReserve(cabinet))
                return new FloatMenuOption(text + ": " + "Reserved".Translate(), null);
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(text, () =>
            {
                var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("LastAutumn_ReturnCabinetWork"), cabinet);
                job.count = action + 1;
                p.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }), p, cabinet);
        }
    }
}

public sealed class JobDriver_ReturnCabinetWork : JobDriver
{
    private Building_ReturnSignalCabinet Cabinet => job.targetA.Thing as Building_ReturnSignalCabinet;
    private int Action => job.count - 1;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        Cabinet?.CanOrder(pawn, Action) == true && pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => Cabinet?.CanOrder(pawn, Action) != true);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        var wait = Toils_General.Wait(Action == 0 ? 480 : 240, TargetIndex.A);
        wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        wait.WithProgressBarToilDelay(TargetIndex.A);
        yield return wait;
        yield return Toils_General.Do(() => Cabinet?.TryPerform(pawn, Action));
    }
}

public sealed class GenStep_ReturnColumn : GenStep
{
    public override int SeedPart => 538162;
    public override void Generate(Map map, GenStepParams parms)
    {
        TerrainDef hard = TerrainDef.Named("Concrete");
        TerrainDef road = TerrainDef.Named("PackedDirt");
        TerrainDef gravel = TerrainDef.Named("Gravel");
        IntVec3 center = map.Center;
        foreach (IntVec3 c in map.AllCells)
        {
            int x = c.x - center.x, z = c.z - center.z;
            var terrain = System.Math.Abs(z) <= 2 ? road : gravel;
            if (x >= -17 && x <= 17 && z >= -4 && z <= 8) terrain = hard;
            map.terrainGrid.SetTerrain(c, terrain);
            if (terrain == gravel && System.Math.Abs(z) >= 6 && Rand.Chance(0.24f))
                map.snowGrid.AddDepth(c, Rand.Range(0.15f, 0.45f));
        }

        // Two paired rails and dark sleepers frame the cinder siding. Unlike walls these do not block egress.
        var rail = TerrainDef.Named("LastAutumn_ReturnRail");
        var ties = TerrainDef.Named("LastAutumn_ReturnSleepers");
        for (int x = -22; x <= 22; x++)
        {
            map.terrainGrid.SetTerrain(P(x, -2), rail);
            map.terrainGrid.SetTerrain(P(x, 1), rail);
            if (x % 2 == 0)
                for (int z = -1; z <= 0; z++) map.terrainGrid.SetTerrain(P(x, z), ties);
        }

        // A covered hut with two side doors, well away from the rail bed.
        for (int x = 5; x <= 13; x++)
        for (int z = 4; z <= 10; z++)
        {
            var cell = P(x, z);
            map.terrainGrid.SetTerrain(cell, hard);
            if (x is 5 or 13 || z is 4 or 10)
                Place(z == 7 ? "Door" : "Wall", cell, ThingDefOf.Steel);
            map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
        }
        Place("LastAutumn_FoldingAidCot", P(10, 8));
        Place("LastAutumn_ReturnSignalCabinet", P(-11, 4));
        ((Building_ReturnSignalCabinet)Place("LastAutumn_ReturnSignalCabinet", P(8, 6))).SetDispatch(true);
        Place("Campfire", P(11, 6)).TryGetComp<CompRefuelable>()?.Refuel(12f);

        MapGenerator.PlayerStartSpot = P(0, -10);
        IntVec3 P(int x, int z) => center + new IntVec3(x, 0, z);
        Thing Place(string def, IntVec3 cell, ThingDef stuff = null) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(def), stuff), cell, map, Rot4.North);
    }
}
