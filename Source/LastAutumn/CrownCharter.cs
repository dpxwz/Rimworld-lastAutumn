using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign : IEnergyTowerEfficiencyModifier
{
    private const string CrownCharterDefName = "LastAutumn_CrownCharter";
    private bool crownCharterIssued;
    private bool crownCharterSigned;
    internal const float CrownEngineerEfficiency = 1.12f;

    float IEnergyTowerEfficiencyModifier.EfficiencyMultiplier =>
        (crownCharterSigned ? CrownEngineerEfficiency : 1f) * CivicEngineEfficiency;

    internal string CrownCharterInspectStatus =>
        crownCharterSigned ? "LastAutumn_CrownCharterTower".Translate().RawText : null;

    private void ExposeCrownCharter()
    {
        Scribe_Values.Look(ref crownCharterIssued, "crownCharterIssued");
        Scribe_Values.Look(ref crownCharterSigned, "crownCharterSigned");
    }

    private void TryIssueCrownCharter()
    {
        if (crownCharterIssued || crownCharterSigned || assemblyRatified || independentCompactSigned || !ScenPart_LastAutumn.IsEnabled ||
            currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            finaleStage != WhiteoutFinaleStage.Survived || tower?.Spawned != true ||
            !tower.Map.IsPlayerHome || Find.TickManager.TicksGame % GenDate.TicksPerHour != 0)
            return;
        Faction kingdom = FindKingdom();
        if (kingdom == null || kingdom.HostileTo(Faction.OfPlayer))
            return;

        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(CrownCharterDefName);
        if (def == null)
            return;
        // Reconcile a save with a previously issued charter before scheduling a second.
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            crownCharterIssued = true;
            return;
        }
        var slate = new Slate();
        slate.Set("map", tower.Map);
        slate.Set("kingdom", kingdom);
        var shelter = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WinterShelter");
        slate.Set("registeredShelter", shelter != null && Find.QuestManager.QuestsListForReading.Exists(
            q => q.root == shelter && q.State == QuestState.EndedSuccess));
        if (!def.CanRun(slate, tower.Map))
            return;
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_CrownCharter>() == null)
            return;
        crownCharterIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    internal bool CanKeepCrownCharter(Map map, Faction kingdom) =>
        !crownCharterSigned && !assemblyRatified && !independentCompactSigned && currentChapter == LastAutumnDefs.LastAutumn_Chapter5 &&
        finaleStage == WhiteoutFinaleStage.Survived && map is { IsPlayerHome: true } &&
        tower?.Spawned == true && tower.Map == map && kingdom != null;

    internal void MarkCrownCharterSigned()
    {
        crownCharterSigned = true;
    }
}

public sealed class QuestNode_CrownCharter : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } && slate.Get<Faction>("kingdom") != null &&
        LastAutumnDefs.LastAutumn_Coal != null && ThingDefOf.MedicineIndustrial != null &&
        ThingDefOf.MealSurvivalPack != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_CrownCharter>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.colony = slate.Get<Map>("map").Parent;
        part.kingdom = slate.Get<Faction>("kingdom");
        part.mealCount = slate.Get<bool>("registeredShelter") ? 24 : 40;
        slate.Set("resolvedQuestName", "LastAutumn_CrownCharterName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_CrownCharterDescription".Translate(
            QuestPart_CrownCharter.CoalCount, QuestPart_CrownCharter.MedicineCount, part.mealCount).RawText);
    }
}

public sealed class QuestPart_CrownCharter : QuestPartActivable, IOrbitalQuestDelivery
{
    internal const int CoalCount = 120;
    internal const int MedicineCount = 16;
    internal int mealCount = 40;
    internal MapParent colony;
    internal Faction kingdom;

    private LastAutumnCampaign Campaign => Current.Game?.GetComponent<LastAutumnCampaign>();

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (kingdom != null) yield return kingdom; }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get { if (Campaign?.Tower is { Spawned: true } tower) yield return tower; }
    }

    private bool Active => quest?.State == QuestState.Ongoing;
    private bool Open => Active && Campaign?.CanKeepCrownCharter(colony?.Map, kingdom) == true;
    private bool Hostile => kingdom?.HostileTo(Faction.OfPlayer) == true;

    public override string DescriptionPart => Open && Hostile
        ? "LastAutumn_CrownCharterSuspended".Translate().RawText : null;

    public bool CanSubmit => Open && !Hostile;

    public string SubmitButtonLabel => "LastAutumn_CrownCharterSign".Translate();

    public void Submit(Map map)
    {
        if (!CanSubmit || map != colony?.Map)
        {
            Messages.Message("LastAutumn_CrownCharterWrongMap".Translate(), MessageTypeDefOf.RejectInput);
            return;
        }
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "LastAutumn_CrownCharterConfirm".Translate(CoalCount, MedicineCount, mealCount),
            () => TrySign(map)));
    }

    internal bool TrySign(Map map)
    {
        if (!CanSubmit || map != colony?.Map)
            return false;
        var coal = OrbitalQuestDelivery.FindCargo(map, LastAutumnDefs.LastAutumn_Coal, CoalCount, out int countedCoal, null);
        var meds = OrbitalQuestDelivery.FindCargo(map, ThingDefOf.MedicineIndustrial, MedicineCount, out int countedMeds, null);
        var meals = OrbitalQuestDelivery.FindCargo(map, ThingDefOf.MealSurvivalPack, mealCount, out int countedMeals, null);
        if (countedCoal < CoalCount || countedMeds < MedicineCount || countedMeals < mealCount)
        {
            Messages.Message("LastAutumn_CrownCharterInsufficient".Translate(
                countedCoal, CoalCount, countedMeds, MedicineCount, countedMeals, mealCount),
                MessageTypeDefOf.RejectInput);
            return false;
        }

        IntVec3 dispatchSite = coal.Count > 0 ? coal[0].PositionHeld : Campaign.Tower.Position;
        OrbitalQuestDelivery.TransferCargo(coal, CoalCount);
        OrbitalQuestDelivery.TransferCargo(meds, MedicineCount);
        OrbitalQuestDelivery.TransferCargo(meals, mealCount);
        Campaign.MarkCrownCharterSigned();
        Campaign.QueueEndingFilm(dispatchSite);
        Faction.OfPlayer.TryAffectGoodwillWith(kingdom, 20, reason: HistoryEventDefOf.QuestGoodwillReward);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_CrownCharterEnding".Translate(),
            "LastAutumn_CrownCharterEndingText".Translate(), LetterDefOf.PositiveEvent,
            new LookTargets(Campaign.Tower));
        return true;
    }

    public override void QuestPartTick()
    {
        // Losing goodwill suspends dispatch, not the charter. The other ending still closes it.
        if (Active && Find.TickManager.TicksGame % GenDate.TicksPerHour == 0 && !Open)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref colony, "colony");
        Scribe_References.Look(ref kingdom, "kingdom");
        Scribe_Values.Look(ref mealCount, "mealCount", 40);
    }
}
