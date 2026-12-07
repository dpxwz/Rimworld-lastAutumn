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
    private const string WindSurveyDefName = "LastAutumn_PlateauWindSurvey";
    private bool windSurveyIssued;

    private void ExposeWindSurvey() => Scribe_Values.Look(ref windSurveyIssued, "windSurveyIssued");

    internal bool WindSurveyOpen(Map map) =>
        ScenPart_LastAutumn.IsEnabled && currentChapter == LastAutumnDefs.LastAutumn_Chapter5 &&
        finaleStage == WhiteoutFinaleStage.Preparing && map is { IsPlayerHome: true } &&
        tower?.Spawned == true && tower.Map == map && tower.Faction == Faction.OfPlayer;

    private void TryIssueWindSurvey()
    {
        int now = Find.TickManager.TicksGame;
        if (windSurveyIssued || now % GenDate.TicksPerHour != 0 || !WindSurveyOpen(tower?.Map) ||
            finaleDeadline - now < 2 * GenDate.TicksPerHour)
            return;

        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(WindSurveyDefName);
        if (def == null)
            return;

        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            windSurveyIssued = true;
            return;
        }

        var slate = new Slate();
        slate.Set("map", tower.Map);
        if (!def.CanRun(slate, tower.Map))
            return;

        var q = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (q?.GetFirstPartOfType<QuestPart_PlateauWindSurvey>() == null)
            return;

        windSurveyIssued = true;
        QuestUtility.SendLetterQuestAvailable(q);
    }
}

public sealed class QuestNode_PlateauWindSurvey : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<Map>("map") is { IsPlayerHome: true } &&
        Building_WindSurveyPost.Def != null && LastAutumnDefs.LastAutumn_Coal != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_PlateauWindSurvey>();
        part.home = slate.Get<Map>("map").Parent;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        slate.Set("resolvedQuestName", "LastAutumn_WindSurveyName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WindSurveyDescription".Translate(
            QuestPart_PlateauWindSurvey.MinimumSeparation, QuestPart_PlateauWindSurvey.GapHours).RawText);
    }
}

public sealed class QuestPart_PlateauWindSurvey : QuestPartActivable
{
    internal const int MinimumSeparation = 18;
    internal const int GapHours = 1;
    internal const int Coal = 75, Components = 2, Meals = 20, Medicine = 10;
    internal MapParent home;

    private IntVec3 first = IntVec3.Invalid;
    private IntVec3 second = IntVec3.Invalid;
    private int firstAt = -1;
    private const int GapTicks = GapHours * GenDate.TicksPerHour;
    private static int Now => Find.TickManager.TicksGame;

    private bool Open => quest.State == QuestState.Ongoing &&
        Current.Game?.GetComponent<LastAutumnCampaign>()?.WindSurveyOpen(home?.Map) == true;
    private bool OnMap(Building_WindSurveyPost stand) =>
        stand is { Spawned: true } && stand.Faction == Faction.OfPlayer && stand.Map == home?.Map;
    internal bool Ready => Open && second.IsValid;
    internal int Samples => second.IsValid ? 2 : first.IsValid ? 1 : 0;

    internal static QuestPart_PlateauWindSurvey ActiveOn(Map map)
    {
        if (map == null || Find.QuestManager == null)
            return null;

        foreach (Quest q in Find.QuestManager.QuestsListForReading)
            if (q.State == QuestState.Ongoing && q.GetFirstPartOfType<QuestPart_PlateauWindSurvey>() is { } part &&
                part.home?.Map == map && part.Open)
                return part;
        return null;
    }

    internal string Blocker(Building_WindSurveyPost stand)
    {
        if (!Open || !OnMap(stand) || second.IsValid)
            return "LastAutumn_WindSurveyNotTaking".Translate().RawText;
        if (!stand.Exposed)
            return "LastAutumn_WindSurveyCovered".Translate().RawText;
        if (!first.IsValid)
            return null;
        if (first.DistanceToSquared(stand.Position) < MinimumSeparation * MinimumSeparation)
            return "LastAutumn_WindSurveyTooNear".Translate(MinimumSeparation).RawText;
        if (Now - firstAt < GapTicks)
            return "LastAutumn_WindSurveyWait".Translate((firstAt + GapTicks - Now).ToStringTicksToPeriod()).RawText;
        return null;
    }

    internal bool Record(Building_WindSurveyPost stand, Pawn pawn)
    {
        if (pawn is not { Spawned: true, IsColonistPlayerControlled: true, Downed: false } ||
            pawn.Map != stand?.Map || Blocker(stand) != null)
            return false;

        if (first.IsValid)
        {
            second = stand.Position;
            Messages.Message("LastAutumn_WindSurveyTwoLogged".Translate(), stand, MessageTypeDefOf.TaskCompletion);
        }
        else
        {
            first = stand.Position;
            firstAt = Now;
            Messages.Message("LastAutumn_WindSurveyOneLogged".Translate(pawn.LabelShortCap), stand, MessageTypeDefOf.TaskCompletion);
        }
        return true;
    }

    internal bool Dispatch(Building_WindSurveyPost stand, bool publicBand)
    {
        if (!Ready || !OnMap(stand) ||
            Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower is not { Spawned: true } tower ||
            tower.Map != stand.Map)
            return false;

        Map map = stand.Map;
        Drop(publicBand ? ThingDefOf.MealSurvivalPack : LastAutumnDefs.LastAutumn_Coal,
            publicBand ? Meals : Coal, tower);
        Drop(publicBand ? ThingDefOf.MedicineIndustrial : ThingDefOf.ComponentIndustrial,
            publicBand ? Medicine : Components, tower);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_WindSurveyName".Translate(), publicBand
            ? "LastAutumn_WindSurveyPublicResult".Translate(Meals, Medicine)
            : "LastAutumn_WindSurveyDepotResult".Translate(Coal, Components),
            LetterDefOf.PositiveEvent, new LookTargets(tower), quest: quest);
        return true;
    }

    private static void Drop(ThingDef def, int count, Building_EnergyTower tower)
    {
        while (count > 0)
        {
            Thing item = ThingMaker.MakeThing(def);
            item.stackCount = Math.Min(count, def.stackLimit);
            count -= item.stackCount;
            if (!GenPlace.TryPlaceThing(item, tower.Position, tower.Map, ThingPlaceMode.Near))
                GenSpawn.Spawn(item, tower.Position, tower.Map);
        }
    }

    public override string DescriptionPart => !Open ? null :
        Ready ? "LastAutumn_WindSurveyReady".Translate().RawText :
        "LastAutumn_WindSurveyProgress".Translate(Samples, MinimumSeparation).RawText +
            (!first.IsValid || Now - firstAt >= GapTicks ? "" :
                "\n" + "LastAutumn_WindSurveyWait".Translate((firstAt + GapTicks - Now).ToStringTicksToPeriod()).RawText);

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (home?.Map is not { } map || !Open)
                yield break;
            bool found = false;
            foreach (Thing t in map.listerThings.ThingsOfDef(Building_WindSurveyPost.Def))
            {
                if (t is not Building_WindSurveyPost post || !OnMap(post))
                    continue;
                found = true;
                yield return post;
            }
            if (!found && Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower is { Spawned: true } tower &&
                tower.Map == map)
                yield return tower;
        }
    }

    public override void QuestPartTick()
    {
        if (quest.State != QuestState.Ongoing || Now % 250 != 0 || Open)
            return;

        quest.End(QuestEndOutcome.Fail, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_WindSurveyName".Translate(),
            "LastAutumn_WindSurveyExpired".Translate(), LetterDefOf.NeutralEvent, LookTargets.Invalid);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref first, "windFirst", IntVec3.Invalid);
        Scribe_Values.Look(ref second, "windSecond", IntVec3.Invalid);
        Scribe_Values.Look(ref firstAt, "windFirstAt", -1);
    }
}

public sealed class Building_WindSurveyPost : Building
{
    internal static ThingDef Def => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_WindSurveyPost");
    internal static JobDef ReadJob => DefDatabase<JobDef>.GetNamed("LastAutumn_ReadWindPost");
    internal bool Exposed => Spawned && !Position.Roofed(Map) &&
        (Position.GetRoom(Map)?.UsesOutdoorTemperature ?? true);

    public override string GetInspectString()
    {
        string original = base.GetInspectString();
        if (!Spawned || Faction != Faction.OfPlayer)
            return original;

        var active = QuestPart_PlateauWindSurvey.ActiveOn(Map);
        string note = active == null ? "LastAutumn_WindSurveyIdle".Translate().RawText :
            active.Ready ? active.DescriptionPart :
            active.Blocker(this) ?? "LastAutumn_WindSurveyOpen".Translate().RawText;
        return string.IsNullOrEmpty(original) ? note : original + "\n" + note;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo g in base.GetGizmos())
            yield return g;
        if (!Spawned || Faction != Faction.OfPlayer ||
            QuestPart_PlateauWindSurvey.ActiveOn(Map) is not { Ready: true } part)
            yield break;

        yield return CreateDispatch(part, true,
            "LastAutumn_WindSurveyPublic".Translate(),
            "LastAutumn_WindSurveyPublicDesc".Translate(QuestPart_PlateauWindSurvey.Meals, QuestPart_PlateauWindSurvey.Medicine));
        yield return CreateDispatch(part, false,
            "LastAutumn_WindSurveyDepot".Translate(),
            "LastAutumn_WindSurveyDepotDesc".Translate(QuestPart_PlateauWindSurvey.Coal, QuestPart_PlateauWindSurvey.Components));
    }

    private Command_Action CreateDispatch(QuestPart_PlateauWindSurvey part, bool publicBand, string label, string details) =>
        new()
        {
            defaultLabel = label,
            defaultDesc = details,
            icon = def.uiIcon,
            action = () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(details, () => part.Dispatch(this, publicBand)))
        };
}

public sealed class FloatMenuOptionProvider_ReadWindPost : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_WindSurveyPost post || post.Faction != Faction.OfPlayer ||
            context.FirstSelectedPawn is not { IsColonistPlayerControlled: true } pawn ||
            QuestPart_PlateauWindSurvey.ActiveOn(post.Map) is not { Ready: false } part)
            yield break;

        string blocker = part.Blocker(post);
        if (blocker != null)
        {
            yield return new FloatMenuOption(blocker, null);
            yield break;
        }
        if (!pawn.CanReserve(post) || !pawn.CanReach(post, PathEndMode.Touch, Danger.Deadly))
            yield break;

        yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption("LastAutumn_WindSurveyRead".Translate(),
            () => pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(Building_WindSurveyPost.ReadJob, post), JobTag.Misc)),
            pawn, post);
    }
}

public sealed class JobDriver_ReadWindPost : JobDriver
{
    internal const int ReadTicks = 480;
    private Building_WindSurveyPost Post => job.targetA.Thing as Building_WindSurveyPost;
    private bool CanRead() => Post is { Spawned: true } post &&
        QuestPart_PlateauWindSurvey.ActiveOn(post.Map) is { } part && part.Blocker(post) == null;

    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        CanRead() && pawn.Reserve(Post, job, errorOnFailed: errorOnFailed);

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        var read = Toils_General.Wait(ReadTicks, TargetIndex.A);
        read.WithProgressBarToilDelay(TargetIndex.A);
        read.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        read.FailOn(() => !CanRead());
        yield return read;
        yield return Toils_General.Do(() =>
        {
            if (Post is not { Spawned: true } post ||
                QuestPart_PlateauWindSurvey.ActiveOn(post.Map)?.Record(post, pawn) != true)
                EndJobWith(JobCondition.Incompletable);
        });
    }
}
