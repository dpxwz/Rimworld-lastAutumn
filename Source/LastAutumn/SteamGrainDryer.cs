using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed class Building_SteamGrainDryer : Building_HeatConsumer
{
    internal const int CornPerBatch = 16, DriedPerBatch = 12;
    internal const int BatchHours = 2, HeatPerBatch = 110;
    private const float MinimumSupply = 0.85f;
    private int heatedTicks;

    internal static ThingDef Dryer => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_SteamGrainDryer");
    internal static ThingDef DriedCorn => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_DriedCorn");
    private CompRefuelable Hopper => GetComp<CompRefuelable>();
    private bool On => GetComp<CompFlickable>()?.SwitchIsOn != false;
    private bool Roofed
    {
        get
        {
            if (!Spawned)
                return false;
            foreach (IntVec3 cell in this.OccupiedRect())
                if (!cell.Roofed(Map))
                    return false;
            return true;
        }
    }
    private bool Loaded => Hopper?.Fuel >= CornPerBatch;
    internal int HeatedTicks => heatedTicks;
    internal override float CurrentHeatDemand => Roofed && On && Loaded && Faction == Faction.OfPlayer ? HeatPerBatch : 0;
    internal override float RatedHeatDemand => HeatPerBatch;
    internal override bool IsSwitchedOffForUI => !On;
    internal override bool IsMissingSupportForUI => !Roofed;
    internal override bool IsStandbyForUI => !Loaded;

    internal override void ReceiveHeat(float supplyFraction)
    {
        if (!Roofed || !On || !Loaded || Faction != Faction.OfPlayer || supplyFraction < MinimumSupply)
            return;

        int target = BatchHours * GenDate.TicksPerHour;
        heatedTicks = Math.Min(heatedTicks + GenTicks.TicksPerRealSecond, target);
        if (heatedTicks < target || DriedCorn == null)
            return;

        Thing dried = ThingMaker.MakeThing(DriedCorn);
        dried.stackCount = DriedPerBatch;
        if (!GenPlace.TryPlaceThing(dried, InteractionCell, Map, ThingPlaceMode.Near))
        {
            dried.Destroy();
            return;
        }
        Hopper.ConsumeFuel(CornPerBatch);
        heatedTicks = 0;
    }

    public override string GetInspectString()
    {
        string before = base.GetInspectString();
        if (!Spawned)
            return before;
        var network = Map.GetComponent<HeatingNetwork>();
        string progress = (heatedTicks / (float)(BatchHours * GenDate.TicksPerHour)).ToStringPercent();
        string status = !Roofed ? "LastAutumn_GrainDryerNeedsRoof".Translate().RawText :
            !On ? "LastAutumn_SwitchedOff".Translate().RawText :
            !Loaded ? "LastAutumn_GrainDryerWaiting".Translate(CornPerBatch).RawText :
            !network.IsConnected(this) ? "LastAutumn_HeatNoPipe".Translate().RawText :
            network.TryGetNetworkSnapshot(this, out var steam) && steam.SupplyFraction < MinimumSupply ?
                "LastAutumn_GrainDryerBelowPressure".Translate(steam.SupplyFraction.ToStringPercent(), progress).RawText :
            "LastAutumn_GrainDryerProgress".Translate(
                progress, HeatPerBatch,
                MinimumSupply.ToStringPercent()).RawText;
        return string.IsNullOrEmpty(before) ? status : before + "\n" + status;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref heatedTicks, "grainDryerHeatedTicks");
    }
}

public sealed partial class LastAutumnCampaign
{
    private bool grainLedgerOffered;

    private void ExposeGrainLedger() => Scribe_Values.Look(ref grainLedgerOffered, "grainLedgerOffered");

    private void TryIssueGrainLedger()
    {
        if (grainLedgerOffered || currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            finaleStage != WhiteoutFinaleStage.Survived || tower?.Spawned != true ||
            !tower.Map.IsPlayerHome || Find.TickManager.TicksGame % (6 * GenDate.TicksPerHour) != 0 ||
            Building_SteamGrainDryer.Dryer == null)
            return;
        Map map = tower.Map;
        if (!map.listerBuildings.ColonistsHaveBuilding(Building_SteamGrainDryer.Dryer))
            return;

        var script = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_GrainLedger");
        if (script == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == script))
        {
            grainLedgerOffered = true;
            return;
        }
        var slate = new Slate();
        slate.Set("map", map);
        if (!script.CanRun(slate, map))
            return;
        var quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
        if (quest?.GetFirstPartOfType<QuestPart_GrainLedger>() == null)
            return;
        grainLedgerOffered = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }
}

public sealed class QuestNode_GrainLedger : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } && Building_SteamGrainDryer.DriedCorn != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_GrainLedger>();
        part.home = slate.Get<Map>("map").Parent;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        slate.Set("resolvedQuestName", "LastAutumn_GrainLedgerName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_GrainLedgerDescription".Translate(
            QuestPart_GrainLedger.Cargo, QuestPart_GrainLedger.Medicine, QuestPart_GrainLedger.Components).RawText);
    }
}

public sealed class QuestPart_GrainLedger : QuestPartActivable, IOrbitalQuestDelivery
{
    internal const int Cargo = 24, Medicine = 9, Components = 2;
    internal MapParent home;
    private Building_EnergyTower Tower => Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;
    public bool CanSubmit => quest?.State == QuestState.Ongoing && home?.Map is { IsPlayerHome: true } map &&
        Tower?.Spawned == true && Tower.Map == map;
    public string SubmitButtonLabel => "LastAutumn_GrainLedgerSend".Translate();

    private List<Thing> FindCargo(Map map, out int count)
    {
        var stacks = new List<Thing>();
        count = 0;
        foreach (Thing item in map.listerThings.ThingsOfDef(Building_SteamGrainDryer.DriedCorn))
        {
            if (!item.Spawned || item.IsForbidden(Faction.OfPlayer) || item.Position.Fogged(map) || !item.IsInValidStorage())
                continue;
            stacks.Add(item);
            count += item.stackCount;
            if (count >= Cargo)
                break;
        }
        return stacks;
    }

    public override string DescriptionPart
    {
        get
        {
            if (!CanSubmit)
                return null;
            FindCargo(home.Map, out int count);
            return "LastAutumn_GrainLedgerProgress".Translate(Math.Min(count, Cargo), Cargo).RawText;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Tower is { Spawned: true } tower && tower.Map == home?.Map)
                yield return tower;
        }
    }

    public void Submit(Map map)
    {
        if (!CanSubmit || map != home.Map)
            return;
        FindCargo(map, out int count);
        if (count < Cargo)
        {
            Messages.Message("LastAutumn_GrainLedgerProgress".Translate(count, Cargo), MessageTypeDefOf.RejectInput);
            return;
        }
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("LastAutumn_GrainLedgerConfirm".Translate(Cargo), () =>
        {
            if (!TrySend(map))
                Messages.Message("LastAutumn_GrainLedgerChanged".Translate(), MessageTypeDefOf.RejectInput);
        }));
    }

    internal bool TrySend(Map map)
    {
        if (!CanSubmit || map != home.Map)
            return false;
        var stacks = FindCargo(map, out int count);
        if (count < Cargo)
            return false;
        IntVec3 landing = CellFinder.RandomClosewalkCellNear(Tower.Position, map, 6);
        if (!landing.InBounds(map) || !landing.Standable(map))
            return false;

        OrbitalQuestDelivery.TransferCargo(stacks, Cargo);
        PlaceReward(ThingDefOf.MedicineIndustrial, Medicine, landing, map);
        PlaceReward(ThingDefOf.ComponentIndustrial, Components, landing, map);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_GrainLedgerName".Translate(), "LastAutumn_GrainLedgerEnding".Translate(),
            LetterDefOf.PositiveEvent, new LookTargets(landing, map), quest: quest);
        return true;
    }

    private static void PlaceReward(ThingDef def, int count, IntVec3 cell, Map map)
    {
        Thing item = ThingMaker.MakeThing(def);
        item.stackCount = count;
        if (!GenPlace.TryPlaceThing(item, cell, map, ThingPlaceMode.Near))
            GenSpawn.Spawn(item, cell, map);
    }

    public override void QuestPartTick()
    {
        if (quest?.State == QuestState.Ongoing && Find.TickManager.TicksGame % GenDate.TicksPerHour == 0 &&
            !CanSubmit)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
    }
}
