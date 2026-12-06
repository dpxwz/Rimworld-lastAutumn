using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private const string IndependentCompactDef = "LastAutumn_IndependentCompact";
    private bool independentCompactSigned;

    internal string IndependentCompactInspectStatus => independentCompactSigned
        ? "LastAutumn_IndependentTower".Translate().RawText : null;

    private void ExposeIndependentCompact() =>
        Scribe_Values.Look(ref independentCompactSigned, "independentCompactSigned");

    internal bool CanKeepIndependentCompact(Map home) =>
        !independentCompactSigned && !crownCharterSigned && !assemblyRatified && ScenPart_LastAutumn.IsEnabled &&
        currentChapter == LastAutumnDefs.LastAutumn_Chapter5 && finaleStage == WhiteoutFinaleStage.Survived &&
        home is { IsPlayerHome: true } && tower?.Spawned == true && tower.Map == home && tower.Faction == Faction.OfPlayer;

    private void TryIssueIndependentCompact()
    {
        if (Find.TickManager.TicksGame % GenDate.TicksPerHour != 0 || !CanKeepIndependentCompact(tower?.Map))
            return;

        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(IndependentCompactDef);
        if (def == null || Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
            return;

        var slate = new Slate();
        slate.Set("map", tower.Map);
        if (!def.CanRun(slate, tower.Map))
            return;
        var quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_IndependentCompact>() != null)
            QuestUtility.SendLetterQuestAvailable(quest);
    }

    internal bool TrySignIndependentCompact(Map home)
    {
        if (!CanKeepIndependentCompact(home))
            return false;
        independentCompactSigned = true;
        return true;
    }

    internal Command_Action IndependentCompactCommand(Building_EnergyTower building)
    {
        if (building != tower || !CanKeepIndependentCompact(building.Map))
            return null;
        var part = QuestPart_IndependentCompact.ActiveOn(building.Map);
        if (part == null)
            return null;
        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_IndependentCommand".Translate(),
            defaultDesc = "LastAutumn_IndependentCommandDesc".Translate(),
            icon = ContentFinder<Texture2D>.Get("Things/Item/LastAutumn/EnergyTowerCore"),
            action = () =>
            {
                if (part.Ready)
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                        "LastAutumn_IndependentConfirm".Translate(), part.Confirm));
            }
        };
        if (!part.Ready)
            command.Disable("LastAutumn_IndependentNotReady".Translate());
        return command;
    }
}

public sealed class QuestNode_IndependentCompact : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_IndependentCompact>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<Map>("map").Parent;
        slate.Set("resolvedQuestName", "LastAutumn_IndependentName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_IndependentDescription".Translate(
            QuestPart_IndependentCompact.Seats, QuestPart_IndependentCompact.Temperature,
            QuestPart_IndependentCompact.Hours).RawText);
    }
}

public sealed class QuestPart_IndependentCompact : QuestPartActivable
{
    internal const int Seats = 4;
    internal const int Temperature = 18;
    internal const int Hours = 12;
    internal const int SampleTicks = 250;
    private const int RequiredTicks = Hours * GenDate.TicksPerHour;

    internal MapParent home;
    private Building table;
    private int elapsed;
    private int lastSample = -1;

    private LastAutumnCampaign Campaign => Current.Game?.GetComponent<LastAutumnCampaign>();
    private bool Open => quest.State == QuestState.Ongoing && Campaign?.CanKeepIndependentCompact(home?.Map) == true;
    internal bool Ready => Open && elapsed >= RequiredTicks && Qualifies(table, home.Map);

    public static QuestPart_IndependentCompact ActiveOn(Map map)
    {
        foreach (var quest in Find.QuestManager.QuestsListForReading)
            if (quest.State == QuestState.Ongoing &&
                quest.GetFirstPartOfType<QuestPart_IndependentCompact>() is { } part && part.home?.Map == map)
                return part;
        return null;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (table?.Spawned == true) yield return table;
            if (Campaign?.Tower is { Spawned: true } tower) yield return tower;
        }
    }

    public override string DescriptionPart => !Open ? null : Ready
        ? "LastAutumn_IndependentReady".Translate().RawText
        : "LastAutumn_IndependentProgress".Translate(elapsed / GenDate.TicksPerHour, Hours).RawText;

    public override void QuestPartTick()
    {
        int now = Find.TickManager.TicksGame;
        if (quest.State != QuestState.Ongoing || now % SampleTicks != 0 || now == lastSample)
            return;
        if (!Open)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
            return;
        }

        Map map = home.Map;
        if (!Qualifies(table, map))
        {
            elapsed = 0;
            table = null;
            foreach (var candidate in map.listerBuildings.allBuildingsColonist)
            {
                if (!Qualifies(candidate, map)) continue;
                table = candidate;
                break;
            }
        }
        else if (lastSample >= 0 && now - lastSample == SampleTicks)
            elapsed = System.Math.Min(RequiredTicks, elapsed + SampleTicks);
        else
            elapsed = 0;

        lastSample = now;
    }

    internal static bool Qualifies(Building table, Map map)
    {
        if (table?.Spawned != true || table.Map != map || table.Faction != Faction.OfPlayer ||
            table.def.surfaceType != SurfaceType.Eat || !table.Position.Roofed(map))
            return false;
        Room room = table.Position.GetRoom(map);
        if (room == null || room.UsesOutdoorTemperature || room.Temperature < Temperature)
            return false;

        var seen = new HashSet<Building>();
        foreach (IntVec3 p in GenAdj.CellsAdjacentCardinal(table))
        {
            if (!p.InBounds(map) || !p.Roofed(map) || p.GetRoom(map) != room) continue;
            foreach (Thing thing in p.GetThingList(map))
            {
                if (thing is Building seat && seat.Faction == Faction.OfPlayer &&
                    seat.def.building?.isSittable == true && seen.Add(seat) && seen.Count >= Seats)
                    return true;
            }
        }
        return false;
    }

    internal void Confirm()
    {
        if (!Ready || !Campaign.TrySignIndependentCompact(home.Map))
        {
            Messages.Message("LastAutumn_IndependentNotReady".Translate(), MessageTypeDefOf.RejectInput);
            return;
        }

        Campaign.QueueEndingFilm(table.Position);
        var memory = DefDatabase<ThoughtDef>.GetNamed("LastAutumn_IndependentPledge");
        foreach (Pawn pawn in home.Map.mapPawns.FreeColonistsSpawned)
            pawn.needs?.mood?.thoughts.memories.TryGainMemory(memory);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_IndependentName".Translate(),
            "LastAutumn_IndependentEnding".Translate(), LetterDefOf.PositiveEvent,
            new LookTargets(table), quest: quest);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_References.Look(ref table, "table");
        Scribe_Values.Look(ref elapsed, "elapsed");
        Scribe_Values.Look(ref lastSample, "lastSample", -1);
    }
}