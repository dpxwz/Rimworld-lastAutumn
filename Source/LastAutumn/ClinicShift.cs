using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool clinicShiftIssued;
    internal bool CanOpenClinicShift => assemblyRatified && !crownCharterSigned;
    private void ExposeClinicShift() => Scribe_Values.Look(ref clinicShiftIssued, "clinicShiftIssued");

    private void TryIssueClinicShift()
    {
        if (clinicShiftIssued || !CanOpenClinicShift || !ScenPart_LastAutumn.IsEnabled ||
            finaleStage != WhiteoutFinaleStage.Survived || Tower?.Spawned != true || !Tower.Map.IsPlayerHome ||
            Find.TickManager.TicksGame % (6 * GenDate.TicksPerHour) != 0)
            return;
        var rebels = FindRebelFaction();
        if (rebels == null || rebels.HostileTo(Faction.OfPlayer))
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_ClinicShift");
        if (def == null) return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            clinicShiftIssued = true;
            return;
        }
        var slate = new Slate();
        slate.Set("home", Tower.Map.Parent);
        var quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_ClinicShift>() == null) return;
        clinicShiftIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }
}

public sealed class QuestNode_ClinicShift : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<MapParent>("home")?.Map?.IsPlayerHome == true;
    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_ClinicShift>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<MapParent>("home");
        slate.Set("resolvedQuestName", "LastAutumn_ClinicShiftName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_ClinicShiftDescription".Translate(
            QuestPart_ClinicShift.BedSlots, QuestPart_ClinicShift.Temperature,
            QuestPart_ClinicShift.MedicineNeeded, QuestPart_ClinicShift.SocialNeeded).RawText);
    }
}

public sealed class QuestPart_ClinicShift : QuestPartActivable
{
    internal const int BedSlots = 3, Temperature = 16, MedicineNeeded = 5, SocialNeeded = 5;
    internal MapParent home;
    private Building_ClinicRosteringDesk verifiedDesk;
    private Pawn reviewer;
    private bool signed;
    internal bool Signed => signed;
    internal Pawn Reviewer => reviewer;
    internal Building_ClinicRosteringDesk VerifiedDesk => verifiedDesk;
    internal bool Active => quest?.State == QuestState.Ongoing && !signed;
    internal bool DispatchOpen => LastAutumnCampaign.FindRebelFaction() is { } f && !f.HostileTo(Faction.OfPlayer);

    internal static QuestPart_ClinicShift ActiveOn(Map map)
    {
        if (map == null || Find.QuestManager == null) return null;
        foreach (Quest q in Find.QuestManager.QuestsListForReading)
            if (q.State == QuestState.Ongoing && q.GetFirstPartOfType<QuestPart_ClinicShift>() is { } part &&
                part.home?.Map == map && part.Active)
                return part;
        return null;
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (verifiedDesk?.Spawned == true) yield return verifiedDesk;
            else if (home != null) yield return home;
        }
    }

    public override string DescriptionPart => !Active ? null :
        !DispatchOpen ? "LastAutumn_ClinicShiftHostile".Translate().RawText :
        verifiedDesk?.Spawned != true || reviewer == null ? "LastAutumn_ClinicShiftNeedsSurvey".Translate().RawText :
        "LastAutumn_ClinicShiftReviewed".Translate(reviewer.LabelShort).RawText;

    public override void QuestPartTick()
    {
        if (Active && Find.TickManager.TicksGame % GenDate.TicksPerHour == 0 &&
            home?.Map?.IsPlayerHome != true)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    internal bool Accepts(Building_ClinicRosteringDesk desk) =>
        Active && desk?.Spawned == true && desk.Map == home?.Map && desk.Faction == Faction.OfPlayer;

    internal bool StageAllowed(Building_ClinicRosteringDesk desk, Pawn worker, bool transmit)
    {
        if (!Accepts(desk) || worker?.IsColonistPlayerControlled != true ||
            worker.Downed || worker.Map != desk.Map || !desk.ReadyWard(out _)) return false;
        if (!transmit)
            return (verifiedDesk != desk || reviewer == null) && !worker.WorkTagIsDisabled(WorkTags.Caring) &&
                worker.skills?.GetSkill(SkillDefOf.Medicine)?.Level >= MedicineNeeded;
        return DispatchOpen && verifiedDesk == desk && reviewer != null && reviewer != worker &&
            worker.health.capacities.CapableOf(PawnCapacityDefOf.Talking) &&
            worker.skills?.GetSkill(SkillDefOf.Social)?.Level >= SocialNeeded;
    }

    internal bool FinishStage(Building_ClinicRosteringDesk desk, Pawn worker, bool transmit)
    {
        if (!StageAllowed(desk, worker, transmit)) return false;
        if (!transmit)
        {
            verifiedDesk = desk;
            reviewer = worker;
            worker.skills.Learn(SkillDefOf.Medicine, 90f);
            Messages.Message("LastAutumn_ClinicShiftSurveyPosted".Translate(worker.LabelShort),
                desk, MessageTypeDefOf.PositiveEvent);
            return true;
        }
        signed = true;
        worker.skills.Learn(SkillDefOf.Social, 120f);
        var memory = DefDatabase<ThoughtDef>.GetNamed("LastAutumn_ClinicShiftNews");
        foreach (Pawn settler in desk.Map.mapPawns.FreeColonistsSpawned)
            settler.needs?.mood?.thoughts.memories.TryGainMemory(memory);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_ClinicShiftName".Translate(),
            "LastAutumn_ClinicShiftEnding".Translate(reviewer.LabelShort, worker.LabelShort),
            LetterDefOf.PositiveEvent, new LookTargets(desk), quest: quest);
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_References.Look(ref verifiedDesk, "verifiedDesk");
        Scribe_References.Look(ref reviewer, "reviewer");
        Scribe_Values.Look(ref signed, "signed");
    }
}

public sealed class Building_ClinicRosteringDesk : Building
{
    internal QuestPart_ClinicShift ActivePart => QuestPart_ClinicShift.ActiveOn(Map);
    internal bool ReadyWard(out int slots)
    {
        slots = 0;
        if (!Spawned || this.GetComp<CompPowerTrader>()?.PowerOn != true ||
            this.GetComp<CompBreakdownable>()?.BrokenDown == true ||
            !Position.Roofed(Map) || Position.GetRoom(Map) is not { } room ||
            room.UsesOutdoorTemperature || room.Temperature < QuestPart_ClinicShift.Temperature)
            return false;
        foreach (Building building in Map.listerBuildings.allBuildingsColonist)
            if (building is Building_Bed { Medical: true, ForPrisoners: false } bed &&
                bed.def.building.bed_humanlike && bed.Position.Roofed(Map) && bed.Position.GetRoom(Map) == room)
                slots += bed.SleepingSlotsCount;
        return slots >= QuestPart_ClinicShift.BedSlots;
    }

    public override string GetInspectString()
    {
        var native = base.GetInspectString();
        var extra = ReadyWard(out int slots) ? "LastAutumn_ClinicShiftWardReady".Translate(slots) :
            "LastAutumn_ClinicShiftWardNotReady".Translate(slots, QuestPart_ClinicShift.BedSlots, QuestPart_ClinicShift.Temperature);
        return native.NullOrEmpty() ? extra.RawText : native + "\n" + extra.RawText;
    }
}

public sealed class FloatMenuOptionProvider_ClinicShift : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;

    public override IEnumerable<FloatMenuOption> GetOptionsFor(Thing clickedThing, FloatMenuContext context)
    {
        if (clickedThing is not Building_ClinicRosteringDesk desk || desk.ActivePart is not { } part || !part.Accepts(desk))
            yield break;
        var worker = context.FirstSelectedPawn;
        if (worker?.IsColonistPlayerControlled != true)
            yield break;
        bool transmit = part.VerifiedDesk == desk && part.Reviewer != null;
        string label = (transmit ? "LastAutumn_ClinicShiftTransmit" : "LastAutumn_ClinicShiftSurvey").Translate();
        if (!desk.ReadyWard(out _))
            yield return new FloatMenuOption(label + ": " + "LastAutumn_ClinicShiftFixWard".Translate(), null);
        else if (transmit && !part.DispatchOpen)
            yield return new FloatMenuOption(label + ": " + "LastAutumn_ClinicShiftHostile".Translate(), null);
        else if (!part.StageAllowed(desk, worker, transmit))
            yield return new FloatMenuOption(label + ": " +
                (transmit ? "LastAutumn_ClinicShiftSecondWorker".Translate(QuestPart_ClinicShift.SocialNeeded) :
                    "LastAutumn_ClinicShiftDoctorNeeded".Translate(QuestPart_ClinicShift.MedicineNeeded)), null);
        else if (!worker.CanReach(desk, PathEndMode.Touch, Danger.Deadly))
            yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
        else if (worker.CanReserve(desk))
            yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                var job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("LastAutumn_ClinicShiftWork"), desk);
                job.count = transmit ? 2 : 1;
                worker.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }), worker, desk);
    }
}

public sealed class JobDriver_ClinicShift : JobDriver
{
    private Building_ClinicRosteringDesk Desk => job.targetA.Thing as Building_ClinicRosteringDesk;
    private bool Transmit => job.count == 2;
    public override bool TryMakePreToilReservations(bool errorOnFailed) =>
        (job.count is 1 or 2) && Desk?.ActivePart?.StageAllowed(Desk, pawn, Transmit) == true &&
        pawn.Reserve(job.targetA, job, errorOnFailed: errorOnFailed);
    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
        var wait = Toils_General.Wait(Transmit ? 660 : 540, TargetIndex.A);
        wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        wait.FailOn(() => Desk?.ActivePart?.StageAllowed(Desk, pawn, Transmit) != true);
        wait.WithProgressBarToilDelay(TargetIndex.A);
        yield return wait;
        yield return Toils_General.Do(() => Desk?.ActivePart?.FinishStage(Desk, pawn, Transmit));
    }
}

[StaticConstructorOnStartup]
[HarmonyLib.HarmonyPatch(typeof(Designator_Build), nameof(Designator_Build.Visible), HarmonyLib.MethodType.Getter)]
internal static class ClinicShiftConstructionGate
{
    static ClinicShiftConstructionGate() => new HarmonyLib.Harmony("alan.lastautumn").CreateClassProcessor(typeof(ClinicShiftConstructionGate)).Patch();
    internal static void Postfix(Designator_Build __instance, ref bool __result)
    {
        if (__result && __instance.PlacingDef?.defName == "LastAutumn_ClinicRosteringDesk")
            __result = Current.Game?.GetComponent<LastAutumnCampaign>()?.CanOpenClinicShift == true;
    }
}
