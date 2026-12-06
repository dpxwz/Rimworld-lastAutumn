using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool whiteoutRationsIssued;
    internal bool IsWhiteoutRationWindow => finaleStage == WhiteoutFinaleStage.Active &&
        CurrentChapter == LastAutumnDefs.LastAutumn_Chapter5;

    private void ExposeWhiteoutRations() =>
        Scribe_Values.Look(ref whiteoutRationsIssued, "whiteoutRationsIssued");

    private void TryIssueWhiteoutRations()
    {
        int now = Find.TickManager.TicksGame;
        if (whiteoutRationsIssued || !IsWhiteoutRationWindow || now % GenDate.TicksPerHour != 0 ||
            tower?.Spawned != true || !tower.Map.IsPlayerHome)
            return;
        int left = finaleDeadline - now;
        if (left > FinaleStormDays * GenDate.TicksPerDay - 32 * GenDate.TicksPerHour ||
            left < QuestPart_WhiteoutRations.OfferHours * GenDate.TicksPerHour)
            return;

        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WhiteoutRations");
        if (def == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            whiteoutRationsIssued = true;
            return;
        }

        Map map = tower.Map;
        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (!def.CanRun(slate, map))
            return;
        if (QuestUtility.GenerateQuestAndMakeAvailable(def, slate)?.GetFirstPartOfType<QuestPart_WhiteoutRations>() != null)
            whiteoutRationsIssued = true;
    }
}

public sealed class QuestNode_WhiteoutRations : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } &&
        QuestPart_WhiteoutRations.CabinetDef != null && LastAutumnDefs.LastAutumn_Coal != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_WhiteoutRationsName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WhiteoutRationsDescription".Translate(
            QuestPart_WhiteoutRations.MealCount, QuestPart_WhiteoutRations.OfferHours,
            QuestPart_WhiteoutRations.MinimumWarmth).RawText);
        var part = QuestGen.quest.AddPart<QuestPart_WhiteoutRations>();
        part.home = slate.Get<Map>("map").Parent;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
    }
}

public sealed class QuestPart_WhiteoutRations : QuestPartActivable
{
    internal const int MealCount = 24;
    internal const int OfferHours = 36;
    internal const int MinimumWarmth = 4;
    internal const int CoalReward = 100;
    internal const int MedicineReward = 12;

    internal static ThingDef CabinetDef => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_RationCabinet");
    internal MapParent home;
    private int deadline = -1;

    internal bool IsOpen(Map map) => map != null && home?.Map == map && map.IsPlayerHome &&
        quest.State == QuestState.Ongoing && deadline >= Find.TickManager.TicksGame &&
        Current.Game.GetComponent<LastAutumnCampaign>()?.IsWhiteoutRationWindow == true;

    public override string DescriptionPart
    {
        get
        {
            if (quest.State != QuestState.Ongoing || deadline < 0 || home?.Map is not { } map)
                return null;
            int available = 0;
            foreach (Thing thing in map.listerThings.ThingsOfDef(CabinetDef))
                if (thing is Building_RationCabinet cabinet && cabinet.IsSheltered)
                    available = Math.Max(available, cabinet.PackedMeals());
            return "LastAutumn_WhiteoutRationsProgress".Translate(available, MealCount,
                Math.Max(0, deadline - Find.TickManager.TicksGame).ToStringTicksToPeriod()).RawText;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (home?.Map is not { } map)
                yield break;
            bool haveCabinet = false;
            foreach (Thing thing in map.listerThings.ThingsOfDef(CabinetDef))
            {
                if (thing is not Building_RationCabinet cabinet || cabinet.Faction != Faction.OfPlayer)
                    continue;
                haveCabinet = true;
                yield return cabinet;
            }
            if (!haveCabinet && Current.Game.GetComponent<LastAutumnCampaign>()?.Tower is { Spawned: true } tower)
                yield return tower;
        }
    }

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignalEnable || deadline >= 0 || quest.State != QuestState.Ongoing)
            return;
        deadline = Find.TickManager.TicksGame + OfferHours * GenDate.TicksPerHour;
        var tower = Current.Game.GetComponent<LastAutumnCampaign>()?.Tower;
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRationsName".Translate(), quest.description,
            LetterDefOf.NeutralEvent, tower != null ? new LookTargets(tower) : LookTargets.Invalid, quest: quest);
    }

    public override void QuestPartTick()
    {
        if (quest.State != QuestState.Ongoing || Find.TickManager.TicksGame % 250 != 0 ||
            (deadline < 0 || IsOpen(home?.Map)))
            return;
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRationsName".Translate(),
            "LastAutumn_WhiteoutRationsClosed".Translate(), LetterDefOf.NeutralEvent, LookTargets.Invalid);
        quest.End(QuestEndOutcome.Fail, sendLetter: false);
    }

    internal bool TryDispatch(Building_RationCabinet cabinet, bool medicine)
    {
        if (cabinet?.Spawned != true || !IsOpen(cabinet.Map) || !cabinet.IsSheltered)
            return false;
        var cargo = new List<Thing>();
        if (cabinet.PackedMeals(cargo) < MealCount)
            return false;

        Map map = cabinet.Map;
        IntVec3 landing = cabinet.InteractionCell;
        if (!landing.InBounds(map) || !landing.Standable(map))
            return false;
        ThingDef reward = medicine ? ThingDefOf.MedicineIndustrial : LastAutumnDefs.LastAutumn_Coal;
        int remaining = medicine ? MedicineReward : CoalReward;
        OrbitalQuestDelivery.TransferCargo(cargo, MealCount);
        while (remaining > 0)
        {
            Thing stack = ThingMaker.MakeThing(reward);
            stack.stackCount = Math.Min(reward.stackLimit, remaining);
            remaining -= stack.stackCount;
            if (!GenPlace.TryPlaceThing(stack, landing, map, ThingPlaceMode.Near))
                GenSpawn.Spawn(stack, landing, map);
        }

        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_WhiteoutRationsName".Translate(),
            medicine ? "LastAutumn_WhiteoutRationsMedicineResult".Translate(MedicineReward) :
                "LastAutumn_WhiteoutRationsCoalResult".Translate(CoalReward),
            LetterDefOf.PositiveEvent, new LookTargets(cabinet), quest: quest);
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref deadline, "deadline", -1);
    }
}

public sealed class Building_RationCabinet : Building_Storage
{
    internal bool IsSheltered
    {
        get
        {
            if (!Spawned || Faction != Faction.OfPlayer ||
                !InteractionCell.InBounds(Map) || !InteractionCell.Standable(Map))
                return false;
            Room room = Position.GetRoom(Map);
            if (room == null || room.UsesOutdoorTemperature || room.Temperature < QuestPart_WhiteoutRations.MinimumWarmth)
                return false;
            foreach (IntVec3 cell in this.OccupiedRect())
                if (!cell.Roofed(Map) || cell.GetRoom(Map) != room)
                    return false;
            return InteractionCell.Roofed(Map) && InteractionCell.GetRoom(Map) == room;
        }
    }

    internal int PackedMeals(List<Thing> cargo = null)
    {
        int count = 0;
        foreach (Thing thing in GetSlotGroup().HeldThings)
        {
            if (thing.def != ThingDefOf.MealSurvivalPack || thing.IsForbidden(Faction.OfPlayer))
                continue;
            cargo?.Add(thing);
            count += thing.stackCount;
        }
        return count;
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
            yield return gizmo;
        if (!Spawned || Faction != Faction.OfPlayer)
            yield break;
        QuestPart_WhiteoutRations contract = null;
        foreach (Quest quest in Find.QuestManager.QuestsListForReading)
        {
            if (quest.State == QuestState.Ongoing && quest.GetFirstPartOfType<QuestPart_WhiteoutRations>() is { } part &&
                part.IsOpen(Map))
            {
                contract = part;
                break;
            }
        }
        if (contract == null)
            yield break;

        var command = new Command_Action
        {
            defaultLabel = "LastAutumn_WhiteoutRationsDispatch".Translate(),
            defaultDesc = "LastAutumn_WhiteoutRationsDispatchDesc".Translate(QuestPart_WhiteoutRations.MealCount),
            icon = ContentFinder<Texture2D>.Get("Things/Building/LastAutumn/RationCabinet/RationCabinet"),
            action = () => Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
            {
                new("LastAutumn_WhiteoutRationsChooseCoal".Translate(QuestPart_WhiteoutRations.CoalReward),
                    () => Dispatch(contract, false)),
                new("LastAutumn_WhiteoutRationsChooseMedicine".Translate(QuestPart_WhiteoutRations.MedicineReward),
                    () => Dispatch(contract, true))
            }))
        };
        if (!IsSheltered)
            command.Disable("LastAutumn_WhiteoutRationsCabinetCold".Translate(QuestPart_WhiteoutRations.MinimumWarmth));
        else if (PackedMeals() < QuestPart_WhiteoutRations.MealCount)
            command.Disable("LastAutumn_WhiteoutRationsCabinetShort".Translate(QuestPart_WhiteoutRations.MealCount));
        yield return command;
    }

    private void Dispatch(QuestPart_WhiteoutRations quest, bool medicine)
    {
        if (!quest.TryDispatch(this, medicine))
            Messages.Message("LastAutumn_WhiteoutRationsDispatchRejected".Translate(), this, MessageTypeDefOf.RejectInput);
    }
}
