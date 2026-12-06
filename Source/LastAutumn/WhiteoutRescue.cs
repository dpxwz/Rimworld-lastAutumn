using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool whiteoutRescueIssued;

    internal void TryIssueWhiteoutRescue()
    {
        int now = Find.TickManager.TicksGame;
        if (whiteoutRescueIssued || finaleStage != WhiteoutFinaleStage.Active ||
            currentChapter != LastAutumnDefs.LastAutumn_Chapter5 || now % GenDate.TicksPerHour != 0 ||
            tower?.Spawned != true || !tower.Map.IsPlayerHome ||
            finaleDeadline - now < QuestPart_WhiteoutRescue.RescueHours * GenDate.TicksPerHour ||
            finaleDeadline - now > (FinaleStormDays * GenDate.TicksPerDay) - 8 * GenDate.TicksPerHour)
            return;

        Map map = tower.Map;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WhiteoutRescue");
        if (def == null)
            return;

        // A cramped entry point can be roofed or walled in. Retry rather than stacking
        // both casualties or starting the clock with a worker in an inaccessible cell.
        IntVec3 entry = IntVec3.Invalid;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 candidate, map, CellFinder.EdgeRoadChance_Friendly) &&
                QuestPart_WhiteoutRescue.TryFindLandingPair(map, candidate, out _, out _))
            {
                entry = candidate;
                break;
            }
        }
        if (!entry.IsValid)
            return;

        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("entry", entry);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!def.CanRun(slate, map))
            return;

        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WhiteoutRescue>() != null)
            whiteoutRescueIssued = true;
    }
}

public sealed class QuestNode_WhiteoutRescue : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } map &&
        QuestPart_WhiteoutRescue.TryFindLandingPair(map, slate.Get("entry", IntVec3.Invalid), out _, out _) &&
        LastAutumnDefs.RatkinRefugeeCivilian != null &&
        QuestPart_WhiteoutRescue.ShockDef != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        Map map = slate.Get<Map>("map");
        slate.Set("resolvedQuestName", "LastAutumn_WhiteoutRescueName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WhiteoutRescueDescription".Translate(
            QuestPart_WhiteoutRescue.RescueHours, QuestPart_WhiteoutRescue.WarmRoom).RawText);
        var part = QuestGen.quest.AddPart<QuestPart_WhiteoutRescue>();
        part.home = map.Parent;
        part.entry = slate.Get("entry", IntVec3.Invalid);
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        for (int i = 0; i < 2; i++)
        {
            var request = new PawnGenerationRequest(LastAutumnDefs.RatkinRefugeeCivilian, faction: null,
                tile: map.Tile, forceGenerateNewPawn: true, allowPregnant: false, fixedBiologicalAge: 25 + 9 * i,
                developmentalStages: DevelopmentalStage.Adult);
            part.crew.Add(QuestGen.quest.GeneratePawn(request));
        }
    }
}

public sealed class QuestPart_WhiteoutRescue : QuestPartActivable
{
    internal const int RescueHours = 18;
    internal const int WarmRoom = 12;
    internal static HediffDef ShockDef => DefDatabase<HediffDef>.GetNamedSilentFail("LastAutumn_WhiteoutCollapseShock");
    internal MapParent home;
    internal IntVec3 entry;
    internal List<Pawn> crew = new();
    private List<Pawn> settled = new();
    internal int SettledCount => settled.Count;
    internal Pawn LivingWitness => settled.Find(pawn => pawn != null && !pawn.Dead);
    private int deadline = -1;

    public override string DescriptionPart
    {
        get
        {
            if (quest.State != QuestState.Ongoing || deadline < 0)
                return null;
            string progress = "LastAutumn_WhiteoutRescueProgress".Translate(settled.Count, crew.Count,
                System.Math.Max(0, deadline - Find.TickManager.TicksGame).ToStringTicksToPeriod()).RawText;
            foreach (Pawn pawn in crew)
            {
                if (pawn == null)
                    continue;
                string key = GetProgressKey(pawn);
                progress += "\n" + "LastAutumn_WhiteoutRescueWorkerStatus".Translate(
                    pawn.LabelShortCap, key.Translate()).RawText;
            }
            return progress;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (home?.Map is not { } map)
                yield break;
            bool hasWorker = false;
            foreach (Pawn pawn in crew)
            {
                if (pawn == null || pawn.Dead || pawn.MapHeld != map || settled.Contains(pawn))
                    continue;
                hasWorker = true;
                yield return pawn.SpawnedParentOrMe;
            }
            if (!hasWorker && entry.InBounds(map))
                yield return new GlobalTargetInfo(entry, map);
        }
    }

    private string GetProgressKey(Pawn pawn)
    {
        if (pawn.Dead || pawn.Destroyed || pawn.MapHeld != home?.Map)
            return "LastAutumn_WhiteoutRescueWorkerLost";
        if (settled.Contains(pawn))
            return "LastAutumn_WhiteoutRescueWorkerStable";
        if (!pawn.Spawned)
            return "LastAutumn_WhiteoutRescueWorkerCarrying";
        if (MedicalBed(pawn) is not { } bed)
            return "LastAutumn_WhiteoutRescueWorkerHaul";
        if (!IsWarmWard(bed, pawn.Map))
            return "LastAutumn_WhiteoutRescueWorkerCold";
        return pawn.health.hediffSet.GetFirstHediffOfDef(ShockDef)?.IsTended() == true
            ? "LastAutumn_WhiteoutRescueWorkerChecking"
            : "LastAutumn_WhiteoutRescueWorkerTend";
    }

    internal static bool TryFindLandingPair(Map map, IntVec3 entry, out IntVec3 first, out IntVec3 second)
    {
        first = second = IntVec3.Invalid;
        if (!entry.InBounds(map))
            return false;
        var traverse = TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly);
        foreach (IntVec3 cell in GenRadial.RadialCellsAround(entry, 5f, true))
        {
            if (!cell.InBounds(map) || !cell.Standable(map) || cell.Fogged(map) || cell.Roofed(map) ||
                cell.GetFirstPawn(map) != null ||
                !map.reachability.CanReach(entry, cell, Verse.AI.PathEndMode.OnCell, traverse))
                continue;
            if (!first.IsValid)
                first = cell;
            else
            {
                second = cell;
                return true;
            }
        }
        return false;
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignalEnable || deadline >= 0 || quest.State != QuestState.Ongoing)
            return;
        Map map = home?.Map;
        if (map == null || ShockDef == null || crew.Count != 2 ||
            !TryFindLandingPair(map, entry, out IntVec3 first, out IntVec3 second))
        {
            quest.End(QuestEndOutcome.Fail);
            return;
        }
        deadline = Find.TickManager.TicksGame + RescueHours * GenDate.TicksPerHour;
        for (int i = 0; i < crew.Count; i++)
        {
            GenSpawn.Spawn(crew[i], i == 0 ? first : second, map);
            crew[i].health.AddHediff(ShockDef);
        }
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRescueName".Translate(),
            quest.description, LetterDefOf.ThreatSmall, new LookTargets(crew));
    }

    public override void QuestPartTick()
    {
        int now = Find.TickManager.TicksGame;
        if (quest.State != QuestState.Ongoing || deadline < 0 || now % 250 != 0)
            return;
        Map map = home?.Map;
        if (map == null || !map.IsPlayerHome)
        {
            Resolve();
            return;
        }
        // Once the window closes, a last-minute delivery cannot retroactively count.
        if (now > deadline)
        {
            Resolve();
            return;
        }

        bool hasPending = false;
        foreach (Pawn pawn in crew)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || settled.Contains(pawn))
                continue;
            Hediff shock = pawn.health.hediffSet.GetFirstHediffOfDef(ShockDef);
            if (pawn.Map == map && IsTreatedInShelter(pawn, shock))
            {
                settled.Add(pawn);
                pawn.health.RemoveHediff(shock);
                // The crew's distress call states that survivors will volunteer at Project 143.
                if (pawn.Faction != Faction.OfPlayer)
                {
                    pawn.SetFaction(Faction.OfPlayer);
                    pawn.ChangeKind(LastAutumnDefs.RatkinRefugeeCivilian);
                }
                Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRescueTreated".Translate(pawn.LabelShortCap),
                    "LastAutumn_WhiteoutRescueTreatedText".Translate(pawn.LabelShortCap),
                    LetterDefOf.PositiveEvent, new LookTargets(pawn));
            }
            else
                hasPending = true;
        }
        if (!hasPending || now == deadline)
            Resolve();
    }

    internal static bool IsTreatedInShelter(Pawn pawn, Hediff shock)
    {
        if (!pawn.Spawned || pawn.IsPrisoner || shock?.IsTended() != true)
            return false;
        return MedicalBed(pawn) is { } bed && IsWarmWard(bed, pawn.Map);
    }

    private static Building_Bed MedicalBed(Pawn pawn) =>
        !pawn.Spawned || pawn.IsPrisoner ? null :
        pawn.CurrentBed() is { Medical: true, ForPrisoners: false } bed ? bed : null;

    private static bool IsWarmWard(Building_Bed bed, Map map)
    {
        Room room = bed.Position.GetRoom(map);
        return room != null && !room.UsesOutdoorTemperature && room.Temperature >= WarmRoom;
    }

    public override void Cleanup()
    {
        ReleaseUnsettled();
        base.Cleanup();
    }

    private void ReleaseUnsettled()
    {
        // Do not leave an immortal quest-only immobilization behind on a timed-out survivor.
        foreach (Pawn pawn in crew)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || settled.Contains(pawn))
                continue;
            if (pawn.health.hediffSet.GetFirstHediffOfDef(ShockDef) is Hediff shock)
                pawn.health.RemoveHediff(shock);
        }

    }

    private void Resolve()
    {
        ReleaseUnsettled();
        Current.Game.GetComponent<LastAutumnCampaign>()?.RecordCulvertRescue(home, entry, SettledCount, LivingWitness);
        TaggedString result = settled.Count == crew.Count ? "LastAutumn_WhiteoutRescueFull".Translate() :
            settled.Count > 0 ? "LastAutumn_WhiteoutRescuePartial".Translate(settled.Count) :
            "LastAutumn_WhiteoutRescueNone".Translate();
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRescueName".Translate(), result,
            settled.Count > 0 ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent);
        quest.End(settled.Count > 0 ? QuestEndOutcome.Success : QuestEndOutcome.Fail, sendLetter: false);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref entry, "entry");
        Scribe_Values.Look(ref deadline, "deadline", -1);
        Scribe_Collections.Look(ref crew, "crew", LookMode.Reference);
        Scribe_Collections.Look(ref settled, "settled", LookMode.Reference);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            crew ??= new();
            settled ??= new();
        }
    }
}
