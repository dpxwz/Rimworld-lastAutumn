using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool winterOutfittingOffered;

    private void ExposeWinterOutfitting() =>
        Scribe_Values.Look(ref winterOutfittingOffered, "winterOutfittingOffered");

    private void TryIssueWinterOutfitting()
    {
        if (winterOutfittingOffered || currentChapter != LastAutumnDefs.LastAutumn_Chapter5 ||
            finaleStage != WhiteoutFinaleStage.Survived || tower?.Spawned != true ||
            !tower.Map.IsPlayerHome || Find.TickManager.TicksGame % (6 * GenDate.TicksPerHour) != 0)
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WinterOutfitting");
        if (def == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            winterOutfittingOffered = true;
            return;
        }
        var slate = new Slate();
        slate.Set("map", tower.Map);
        if (!def.CanRun(slate, tower.Map))
            return;
        var quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WinterOutfitting>() == null)
            return;
        winterOutfittingOffered = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }
}

public sealed class QuestNode_WinterOutfitting : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } &&
        QuestPart_WinterOutfitting.Breeches != null && QuestPart_WinterOutfitting.Jacket != null;

    protected override void RunInt()
    {
        var slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_WinterOutfitting>();
        part.home = slate.Get<Map>("map").Parent;
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        slate.Set("resolvedQuestName", "LastAutumn_OutfittingName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_OutfittingDescription".Translate(
            QuestPart_WinterOutfitting.OrderSize, QuestPart_WinterOutfitting.OrderDays).RawText);
    }
}

public sealed class QuestPart_WinterOutfitting : QuestPartActivable, IOrbitalQuestDelivery
{
    internal const int OrderSize = 3, OrderDays = 5;
    internal const int SteelReward = 110, ComponentsReward = 3, MedicineReward = 14, MealsReward = 8;
    private const float MinimumCondition = 0.8f;
    internal MapParent home;
    private int deadline = -1;
    private int outcome;
    internal int Outcome => outcome;
    internal static ThingDef Breeches => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_SurveypathBreeches");
    internal static ThingDef Jacket => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_QuarryShell");
    private Building_EnergyTower Tower => Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower;

    public bool CanSubmit => quest?.State == QuestState.Ongoing && outcome == 0 && deadline >= 0 &&
        Find.TickManager.TicksGame < deadline && home?.Map is { IsPlayerHome: true } map &&
        Tower?.Spawned == true && Tower.Map == map;
    public string SubmitButtonLabel => "LastAutumn_OutfittingDispatch".Translate();

    protected override void Enable(SignalArgs args)
    {
        base.Enable(args);
        if (deadline < 0)
            deadline = Find.TickManager.TicksGame + OrderDays * GenDate.TicksPerDay;
    }

    public override string DescriptionPart => !CanSubmit ? null : "LastAutumn_OutfittingProgress".Translate(
        Gather(home.Map, Breeches).Count, Gather(home.Map, Jacket).Count, OrderSize,
        (deadline - Find.TickManager.TicksGame).ToStringTicksToPeriod()).RawText;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            if (Tower is { Spawned: true } tower && tower.Map == home?.Map)
                yield return tower;
        }
    }

    internal static List<Thing> Gather(Map map, ThingDef def)
    {
        var result = new List<Thing>(OrderSize);
        if (map == null || def == null)
            return result;
        foreach (Thing thing in map.listerThings.ThingsOfDef(def))
        {
            if (thing is not Apparel wear || !wear.Spawned || wear.Map != map ||
                wear.WornByCorpse || wear.IsForbidden(Faction.OfPlayer) || wear.Position.Fogged(map) ||
                !wear.IsInValidStorage() || wear.HitPoints < wear.MaxHitPoints * MinimumCondition ||
                !wear.TryGetQuality(out QualityCategory quality) || quality < QualityCategory.Normal)
                continue;
            result.Add(wear);
            if (result.Count == OrderSize)
                break;
        }
        return result;
    }

    public void Submit(Map map)
    {
        if (!CanSubmit || map != home.Map)
        {
            Messages.Message("LastAutumn_OutfittingHomeOnly".Translate(), MessageTypeDefOf.RejectInput);
            return;
        }
        var options = new List<FloatMenuOption>
        {
            Option(map, survey: true, Breeches, "LastAutumn_OutfittingSurveyReward".Translate(MedicineReward, MealsReward)),
            Option(map, survey: false, Jacket, "LastAutumn_OutfittingQuarryReward".Translate(SteelReward, ComponentsReward))
        };
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private FloatMenuOption Option(Map map, bool survey, ThingDef def, string reward)
    {
        int count = Gather(map, def).Count;
        string label = "LastAutumn_OutfittingOption".Translate(def.LabelCap, count, OrderSize, reward);
        Action action = count < OrderSize ? null : () => Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "LastAutumn_OutfittingConfirm".Translate(OrderSize, def.label, reward), () =>
            {
                if (!TryDispatch(map, survey))
                    Messages.Message("LastAutumn_OutfittingChanged".Translate(), MessageTypeDefOf.RejectInput);
            }));
        return new FloatMenuOption(label, action);
    }

    internal bool TryDispatch(Map map, bool survey)
    {
        if (!CanSubmit || home.Map != map)
            return false;
        var cargo = Gather(map, survey ? Breeches : Jacket);
        if (cargo.Count < OrderSize)
            return false;
        IntVec3 landing = CellFinder.RandomClosewalkCellNear(Tower.Position, map, 6);
        if (!landing.InBounds(map) || !landing.Standable(map))
            return false;

        outcome = survey ? 1 : 2;
        OrbitalQuestDelivery.TransferCargo(cargo, OrderSize);
        PlaceReward(survey ? ThingDefOf.MedicineIndustrial : ThingDefOf.Steel, survey ? MedicineReward : SteelReward, landing, map);
        PlaceReward(survey ? ThingDefOf.MealSurvivalPack : ThingDefOf.ComponentIndustrial,
            survey ? MealsReward : ComponentsReward, landing, map);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_OutfittingName".Translate(),
            survey ? "LastAutumn_OutfittingSurveyEnding".Translate() : "LastAutumn_OutfittingQuarryEnding".Translate(),
            LetterDefOf.PositiveEvent, new LookTargets(landing, map), quest: quest);
        return true;
    }

    private static void PlaceReward(ThingDef def, int remaining, IntVec3 cell, Map map)
    {
        while (remaining > 0)
        {
            Thing item = ThingMaker.MakeThing(def);
            item.stackCount = Math.Min(remaining, def.stackLimit);
            remaining -= item.stackCount;
            if (!GenPlace.TryPlaceThing(item, cell, map, ThingPlaceMode.Near))
                GenSpawn.Spawn(item, cell, map);
        }
    }

    public override void QuestPartTick()
    {
        if (quest.State == QuestState.Ongoing && deadline >= 0 && Find.TickManager.TicksGame >= deadline)
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref deadline, "deadline", -1);
        Scribe_Values.Look(ref outcome, "outcome");
    }
}
