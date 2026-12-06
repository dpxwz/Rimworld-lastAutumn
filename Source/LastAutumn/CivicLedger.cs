using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private const string CivicLedgerDefName = "LastAutumn_CivicLedger";
    private int civicMandate;

    internal const float EngineCrewFactor = 1.06f;
    internal const float WardCrewFactor = 1.15f;
    internal const int EngineCrew = 1, WardCrew = 2;
    internal float CivicEngineEfficiency => civicMandate == EngineCrew ? EngineCrewFactor : 1f;
    internal float CivicWardSpeed(Map map) =>
        civicMandate == WardCrew && map is { IsPlayerHome: true } && tower?.Spawned == true && tower.Map == map
            ? WardCrewFactor : 1f;
    internal string CivicMandateStatus => civicMandate switch
    {
        EngineCrew => "LastAutumn_CivicEngineStatus".Translate((EngineCrewFactor - 1f).ToStringPercent()).RawText,
        WardCrew => "LastAutumn_CivicWardStatus".Translate((WardCrewFactor - 1f).ToStringPercent()).RawText,
        _ => null
    };

    private void ExposeCivicLedger() => Scribe_Values.Look(ref civicMandate, "civicMandate");

    internal bool CanKeepCivicLedger(Map map) =>
        independentCompactSigned && civicMandate == 0 && finaleStage == WhiteoutFinaleStage.Survived &&
        currentChapter == LastAutumnDefs.LastAutumn_Chapter5 && ScenPart_LastAutumn.IsEnabled &&
        map is { IsPlayerHome: true } && tower?.Spawned == true && tower.Map == map && tower.Faction == Faction.OfPlayer;

    private void TryIssueCivicLedger()
    {
        if (Find.TickManager.TicksGame % (6 * GenDate.TicksPerHour) != 0 || !CanKeepCivicLedger(tower?.Map))
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(CivicLedgerDefName);
        if (def == null || Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
            return;
        var slate = new Slate();
        slate.Set("map", tower.Map);
        if (!def.CanRun(slate, tower.Map))
            return;
        var q = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (q?.GetFirstPartOfType<QuestPart_CivicLedger>() != null)
            QuestUtility.SendLetterQuestAvailable(q);
    }

    internal bool TryEnactCivicMandate(Map map, int mandate)
    {
        if (!CanKeepCivicLedger(map) || mandate is not (EngineCrew or WardCrew))
            return false;
        civicMandate = mandate;
        return true;
    }
}

public sealed class StatPart_CivicWard : StatPart
{
    private static float Factor(StatRequest req) =>
        req.HasThing && req.Thing is Pawn { IsColonist: true, Spawned: true } pawn &&
        pawn.Faction == Faction.OfPlayer
            ? Current.Game?.GetComponent<LastAutumnCampaign>()?.CivicWardSpeed(pawn.Map) ?? 1f : 1f;

    public override void TransformValue(StatRequest req, ref float val) => val *= Factor(req);

    public override string ExplanationPart(StatRequest req)
    {
        float factor = Factor(req);
        return factor > 1f ? "LastAutumn_CivicWardStatus".Translate((factor - 1f).ToStringPercent()).RawText : null;
    }
}

public sealed class QuestNode_CivicLedger : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<Map>("map") is { IsPlayerHome: true } &&
        Building_CivicNoticeboard.Def != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_CivicLedger>();
        part.home = slate.Get<Map>("map").Parent;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        slate.Set("resolvedQuestName", "LastAutumn_CivicLedgerName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CivicLedgerDescription".Translate(
            QuestPart_CivicLedger.BallotTarget, (LastAutumnCampaign.EngineCrewFactor - 1f).ToStringPercent(),
            (LastAutumnCampaign.WardCrewFactor - 1f).ToStringPercent()).RawText);
    }
}

public sealed class QuestPart_CivicLedger : QuestPartActivable
{
    internal const int BallotTarget = 3;
    internal MapParent home;
    private List<int> engineVotes = new();
    private List<int> wardVotes = new();
    private LastAutumnCampaign Campaign => Current.Game?.GetComponent<LastAutumnCampaign>();
    internal int Ballots => engineVotes.Count + wardVotes.Count;
    internal bool Open => quest?.State == QuestState.Ongoing && Campaign?.CanKeepCivicLedger(home?.Map) == true;

    internal static QuestPart_CivicLedger ActiveOn(Map map)
    {
        if (map == null || Find.QuestManager == null) return null;
        foreach (var q in Find.QuestManager.QuestsListForReading)
            if (q.State == QuestState.Ongoing && q.GetFirstPartOfType<QuestPart_CivicLedger>() is { } part &&
                part.home?.Map == map)
                return part;
        return null;
    }

    internal bool Voted(Pawn pawn) => pawn != null && (engineVotes.Contains(pawn.thingIDNumber) || wardVotes.Contains(pawn.thingIDNumber));

    internal bool CanVote(Building_CivicNoticeboard board, Pawn pawn) =>
        Open && Ballots < BallotTarget && board is { Spawned: true } && board.Map == home.Map &&
        board.Faction == Faction.OfPlayer && pawn is { IsColonistPlayerControlled: true, Spawned: true, Downed: false } &&
        pawn.DevelopmentalStage.Adult() && pawn.Map == home.Map && !Voted(pawn);

    internal bool Record(Building_CivicNoticeboard board, Pawn pawn, int route)
    {
        if (route is not (LastAutumnCampaign.EngineCrew or LastAutumnCampaign.WardCrew) || !CanVote(board, pawn))
            return false;
        var votes = route == LastAutumnCampaign.EngineCrew ? engineVotes : wardVotes;
        votes.Add(pawn.thingIDNumber);
        if (Ballots < BallotTarget)
        {
            Messages.Message("LastAutumn_CivicVoteLogged".Translate(pawn.LabelShortCap, Ballots, BallotTarget),
                board, MessageTypeDefOf.TaskCompletion);
            return true;
        }

        bool engine = engineVotes.Count > wardVotes.Count;
        if (!Campaign.TryEnactCivicMandate(home.Map, engine ? LastAutumnCampaign.EngineCrew : LastAutumnCampaign.WardCrew))
        {
            votes.Remove(pawn.thingIDNumber);
            return false;
        }
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_CivicLedgerName".Translate(), (engine ?
            "LastAutumn_CivicEngineEnding".Translate() : "LastAutumn_CivicWardEnding".Translate()),
            LetterDefOf.PositiveEvent, new LookTargets(board), quest: quest);
        return true;
    }

    public override string DescriptionPart => Open ? "LastAutumn_CivicProgress".Translate(
        engineVotes.Count, wardVotes.Count, Ballots, BallotTarget).RawText : null;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (home?.Map is Map map)
                foreach (Thing t in map.listerThings.ThingsOfDef(Building_CivicNoticeboard.Def))
                    if (t.Spawned && t.Faction == Faction.OfPlayer)
                        yield return t;
        }
    }

    public override void QuestPartTick()
    {
        if (quest?.State == QuestState.Ongoing && Find.TickManager.TicksGame % GenDate.TicksPerHour == 0 && !Open)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Collections.Look(ref engineVotes, "engineVotes", LookMode.Value);
        Scribe_Collections.Look(ref wardVotes, "wardVotes", LookMode.Value);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            engineVotes ??= new();
            wardVotes ??= new();
        }
    }
}

public sealed class Building_CivicNoticeboard : Building
{
    internal static ThingDef Def => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_CivicNoticeboard");
    internal static JobDef VoteJob => DefDatabase<JobDef>.GetNamed("LastAutumn_CivicSign");
    public override string GetInspectString()
    {
        string original = base.GetInspectString();
        if (!Spawned || Faction != Faction.OfPlayer) return original;
        var active = QuestPart_CivicLedger.ActiveOn(Map);
        var campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        string note = active?.DescriptionPart ?? (campaign?.Tower?.Map == Map ? campaign.CivicMandateStatus : null)
            ?? "LastAutumn_CivicBoardIdle".Translate().RawText;
        return string.IsNullOrEmpty(original) ? note : original + "\n" + note;
    }
}

public sealed class FloatMenuOptionProvider_CivicVote : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_CivicNoticeboard board || board.Faction != Faction.OfPlayer ||
            context.FirstSelectedPawn is not { IsColonistPlayerControlled: true } pawn ||
            QuestPart_CivicLedger.ActiveOn(board.Map) is not { Open: true } part)
            yield break;

        if (part.Voted(pawn))
        {
            yield return new FloatMenuOption("LastAutumn_CivicAlreadyVoted".Translate(), null);
            yield break;
        }
        if (!part.CanVote(board, pawn) || !pawn.CanReserve(board) || !pawn.CanReach(board, PathEndMode.Touch, Danger.Deadly))
            yield break;

        yield return VoteOption(board, pawn, LastAutumnCampaign.EngineCrew, "LastAutumn_CivicVoteEngine".Translate());
        yield return VoteOption(board, pawn, LastAutumnCampaign.WardCrew, "LastAutumn_CivicVoteWard".Translate());
    }

    private static FloatMenuOption VoteOption(Building_CivicNoticeboard board, Pawn pawn, int route, string label) =>
        FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
        {
            var job = JobMaker.MakeJob(Building_CivicNoticeboard.VoteJob, board);
            job.count = route;
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }), pawn, board);
}

public sealed class JobDriver_CivicVote : JobDriver
{
    internal const int WriteTicks = 420;
    private Building_CivicNoticeboard Board => job.targetA.Thing as Building_CivicNoticeboard;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        Board is { Spawned: true } board && QuestPart_CivicLedger.ActiveOn(board.Map)?.CanVote(board, pawn) == true &&
        pawn.Reserve(board, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        var vote = Toils_General.Wait(WriteTicks, TargetIndex.A);
        vote.WithProgressBarToilDelay(TargetIndex.A);
        vote.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        vote.FailOn(() => Board is not { Spawned: true } board ||
            QuestPart_CivicLedger.ActiveOn(board.Map)?.CanVote(board, pawn) != true);
        yield return vote;
        yield return Toils_General.Do(() =>
        {
            if (Board is not { Spawned: true } board ||
                QuestPart_CivicLedger.ActiveOn(board.Map)?.Record(board, pawn, job.count) != true)
                EndJobWith(JobCondition.Incompletable);
        });
    }
}
