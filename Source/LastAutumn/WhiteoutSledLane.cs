using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool whiteoutSledLaneIssued;

    private void ExposeWhiteoutSledLane() =>
        Scribe_Values.Look(ref whiteoutSledLaneIssued, "whiteoutSledLaneIssued");

    private void TryIssueWhiteoutSledLane()
    {
        int now = Find.TickManager.TicksGame;
        if (whiteoutSledLaneIssued || finaleStage != WhiteoutFinaleStage.Active ||
            currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            now % GenDate.TicksPerHour != 0 || tower?.Spawned != true ||
            !tower.Map.IsPlayerHome)
            return;
        int left = finaleDeadline - now;
        if (left > FinaleStormDays * GenDate.TicksPerDay - 52 * GenDate.TicksPerHour ||
            left < QuestPart_WhiteoutSledLane.WindowHours * GenDate.TicksPerHour)
            return;

        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WhiteoutSledLane");
        if (def == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            whiteoutSledLaneIssued = true;
            return;
        }
        Map map = tower.Map;
        if (!QuestPart_WhiteoutSledLane.TryFindLane(map, tower, out IntVec3 start, out IntVec3 end))
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("start", start);
        slate.Set("end", end);
        if (def.CanRun(slate, map) &&
            QuestUtility.GenerateQuestAndMakeAvailable(def, slate)?.GetFirstPartOfType<QuestPart_WhiteoutSledLane>() != null)
            whiteoutSledLaneIssued = true;
    }

    internal bool SledLaneDeliveryOpen(Map map) => finaleStage == WhiteoutFinaleStage.Active &&
        map is { IsPlayerHome: true } && tower?.Spawned == true && tower.Map == map &&
        currentChapter == LastAutumnDefs.LastAutumn_Chapter5;
}

public sealed class QuestNode_WhiteoutSledLane : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } &&
        QuestPart_WhiteoutSledLane.TryStep(slate.Get("start", IntVec3.Invalid),
            slate.Get("end", IntVec3.Invalid), out _) &&
        ThingDefOf.Steel != null && ThingDefOf.ComponentIndustrial != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_WhiteoutSledLane>();
        part.home = slate.Get<Map>("map").Parent;
        part.first = slate.Get("start", IntVec3.Invalid);
        part.last = slate.Get("end", IntVec3.Invalid);
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        slate.Set("resolvedQuestName", "LastAutumn_WhiteoutSledLaneName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WhiteoutSledLaneDescription".Translate(
            QuestPart_WhiteoutSledLane.LaneLength, QuestPart_WhiteoutSledLane.WindowHours,
            QuestPart_WhiteoutSledLane.SteelReward, QuestPart_WhiteoutSledLane.ComponentReward).RawText);
    }
}

public sealed class QuestPart_WhiteoutSledLane : QuestPartActivable, IOrbitalQuestDelivery
{
    internal const int LaneLength = 12;
    internal const int WindowHours = 28;
    internal const int SteelReward = 48;
    internal const int ComponentReward = 3;
    private const float MaximumSnow = 0.23f;
    private const int MinimumSnowyCells = 5;

    internal MapParent home;
    internal IntVec3 first = IntVec3.Invalid;
    internal IntVec3 last = IntVec3.Invalid;
    private int deadline = -1;

    private Map Home => home?.Map;
    private bool Active => quest.State == QuestState.Ongoing && deadline >= 0 &&
        Find.TickManager.TicksGame < deadline &&
        Current.Game.GetComponent<LastAutumnCampaign>()?.SledLaneDeliveryOpen(Home) == true;

    public bool CanSubmit => Active && CountCleared(Home, first, last) == LaneLength;
    public string SubmitButtonLabel => "LastAutumn_WhiteoutSledLaneSignal".Translate();

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Home is not Map map)
                yield break;
            if (first.InBounds(map))
                yield return new GlobalTargetInfo(first, map);
            if (last.InBounds(map))
                yield return new GlobalTargetInfo(last, map);
        }
    }

    public override string DescriptionPart =>
        Active ? "LastAutumn_WhiteoutSledLaneProgress".Translate(
            CountCleared(Home, first, last), LaneLength,
            (deadline - Find.TickManager.TicksGame).ToStringTicksToPeriod()).RawText : null;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignalEnable || deadline >= 0 || quest.State != QuestState.Ongoing ||
            Home is not Map map)
            return;
        deadline = Find.TickManager.TicksGame + WindowHours * GenDate.TicksPerHour;
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutSledLaneName".Translate(), quest.description,
            LetterDefOf.NeutralEvent, new LookTargets(first, map), quest: quest);
    }

    public override void QuestPartTick()
    {
        if (quest.State != QuestState.Ongoing || Find.TickManager.TicksGame % 250 != 0 ||
            deadline < 0 || Active)
            return;
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutSledLaneName".Translate(),
            "LastAutumn_WhiteoutSledLaneExpired".Translate(), LetterDefOf.NeutralEvent, LookTargets.Invalid);
        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    public void Submit(Map map)
    {
        if (map != Home || !TrySignalReady())
            Messages.Message("LastAutumn_WhiteoutSledLaneBlocked".Translate(), MessageTypeDefOf.RejectInput);
    }

    internal bool TrySignalReady()
    {
        // Check again on the exact frame we dispatch: snow can fall between opening the tab and clicking.
        if (!CanSubmit || Home is not Map map)
            return false;

        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Deliver(ThingDefOf.Steel, SteelReward, last, map);
        Deliver(ThingDefOf.ComponentIndustrial, ComponentReward, last, map);
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutSledLaneName".Translate(),
            "LastAutumn_WhiteoutSledLaneResult".Translate(), LetterDefOf.PositiveEvent,
            new LookTargets(last, map), quest: quest);
        return true;
    }

    private static void Deliver(ThingDef def, int count, IntVec3 where, Map map)
    {
        var cargo = ThingMaker.MakeThing(def);
        cargo.stackCount = count;
        if (!GenPlace.TryPlaceThing(cargo, where, map, ThingPlaceMode.Near))
            GenSpawn.Spawn(cargo, where, map);
    }

    internal static bool TryStep(IntVec3 start, IntVec3 end, out IntVec3 step)
    {
        step = IntVec3.Invalid;
        if (!start.IsValid || !end.IsValid || start.y != end.y)
            return false;
        int dx = end.x - start.x;
        int dz = end.z - start.z;
        if (!((dx == 0 && Math.Abs(dz) == LaneLength - 1) ||
              (dz == 0 && Math.Abs(dx) == LaneLength - 1)))
            return false;
        step = new IntVec3(Math.Sign(dx), 0, Math.Sign(dz));
        return true;
    }

    internal static int CountCleared(Map map, IntVec3 start, IntVec3 end)
    {
        if (map == null || !TryStep(start, end, out IntVec3 step))
            return 0;
        int cleared = 0;
        IntVec3 cell = start;
        for (int i = 0; i < LaneLength; i++, cell += step)
            if (SledPassable(cell, map) && map.snowGrid.GetDepth(cell) <= MaximumSnow)
                cleared++;
        return cleared;
    }

    private static bool SledPassable(IntVec3 pos, Map map) =>
        pos.InBounds(map) && pos.Standable(map) && !pos.Fogged(map) && pos.GetEdifice(map) == null;

    internal static bool TryFindLane(Map map, Building_EnergyTower tower, out IntVec3 start, out IntVec3 end)
    {
        start = end = IntVec3.Invalid;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 boundary, map, CellFinder.EdgeRoadChance_Friendly))
                continue;

            // Choose the nearest boundary side; keep the two markers on interior, zoneable tiles.
            int west = boundary.x, east = map.Size.x - 1 - boundary.x;
            int south = boundary.z, north = map.Size.z - 1 - boundary.z;
            int nearest = Math.Min(Math.Min(west, east), Math.Min(south, north));
            IntVec3 step = nearest == west ? new IntVec3(1, 0, 0) :
                nearest == east ? new IntVec3(-1, 0, 0) :
                nearest == south ? new IntVec3(0, 0, 1) : new IntVec3(0, 0, -1);
            IntVec3 a = Offset(boundary, step, 10);
            IntVec3 b = Offset(a, step, LaneLength - 1);
            int snowy = 0;
            bool viable = true;
            IntVec3 cell = a;
            for (int i = 0; i < LaneLength; i++, cell += step)
            {
                if (!SledPassable(cell, map) || cell.Roofed(map))
                {
                    viable = false;
                    break;
                }
                if (map.snowGrid.GetDepth(cell) > MaximumSnow)
                    snowy++;
            }
            var traverse = TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly);
            if (!viable || snowy < MinimumSnowyCells ||
                !map.reachability.CanReach(boundary, a, PathEndMode.OnCell, traverse) ||
                !map.reachability.CanReach(b, tower, PathEndMode.Touch, traverse))
                continue;
            start = a;
            end = b;
            return true;
        }
        return false;
    }

    private static IntVec3 Offset(IntVec3 cell, IntVec3 step, int distance) =>
        new IntVec3(cell.x + step.x * distance, cell.y, cell.z + step.z * distance);

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref first, "first", IntVec3.Invalid);
        Scribe_Values.Look(ref last, "last", IntVec3.Invalid);
        Scribe_Values.Look(ref deadline, "deadline", -1);
    }
}
