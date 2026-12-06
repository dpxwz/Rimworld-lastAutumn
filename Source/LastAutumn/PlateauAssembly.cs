using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool assemblyIssued;
    private bool assemblyRatified;
    internal const float AssemblyHeatMultiplier = 1.15f;
    internal float AssemblyCapacityFactor => assemblyRatified ? AssemblyHeatMultiplier : 1f;
    internal string AssemblyInspectStatus =>
        assemblyRatified ? "LastAutumn_AssemblyTower".Translate().RawText : null;

    private void ExposeAssembly()
    {
        Scribe_Values.Look(ref assemblyIssued, "assemblyIssued");
        Scribe_Values.Look(ref assemblyRatified, "assemblyRatified");
    }

    private bool CanOfferAssembly(Faction rebels) =>
        !assemblyRatified && !crownCharterSigned && !independentCompactSigned && ScenPart_LastAutumn.IsEnabled &&
        CurrentChapter == LastAutumnDefs.LastAutumn_Chapter5 && finaleStage == WhiteoutFinaleStage.Survived &&
        Tower?.Spawned == true && Tower.Map.IsPlayerHome && rebels != null && !rebels.HostileTo(Faction.OfPlayer) &&
        KingdomIsHostile && IsBlindSpotRelaySucceeded();

    private void TryIssueAssembly()
    {
        if (assemblyIssued || Find.TickManager.TicksGame % GenDate.TicksPerHour != 0)
            return;
        Faction rebels = FindRebelFaction();
        if (!CanOfferAssembly(rebels))
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_PlateauAssembly");
        if (def == null)
            return;
        if (Find.QuestManager.QuestsListForReading.Exists(q => q.root == def))
        {
            assemblyIssued = true;
            return;
        }
        var slate = new Slate();
        slate.Set("map", Tower.Map);
        slate.Set("rebels", rebels);
        if (!def.CanRun(slate, Tower.Map))
            return;
        var quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_PlateauAssembly>() == null)
            return;
        assemblyIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }

    internal bool CanKeepAssembly(Map home, Faction rebels) =>
        !assemblyRatified && !crownCharterSigned && !independentCompactSigned &&
        CurrentChapter == LastAutumnDefs.LastAutumn_Chapter5 && finaleStage == WhiteoutFinaleStage.Survived &&
        home is { IsPlayerHome: true } && Tower?.Spawned == true && Tower.Map == home &&
        rebels != null;

    internal void RatifyAssembly() => assemblyRatified = true;
}

public sealed class QuestNode_PlateauAssembly : QuestNode
{
    protected override bool TestRunInt(Slate slate) =>
        slate.Get<Map>("map") is { IsPlayerHome: true } && slate.Get<Faction>("rebels") != null &&
        DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_AssemblyRelay") != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        var part = QuestGen.quest.AddPart<QuestPart_PlateauAssembly>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<Map>("map").Parent;
        part.rebels = slate.Get<Faction>("rebels");
        slate.Set("resolvedQuestName", "LastAutumn_AssemblyName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_AssemblyDescription".Translate(
            QuestPart_PlateauAssembly.MinimumSpacing, QuestPart_PlateauAssembly.RequiredHours).RawText);
    }
}

public sealed class QuestPart_PlateauAssembly : QuestPartActivable, IOrbitalQuestDelivery
{
    internal const int MinimumSpacing = 24;
    internal const int RequiredHours = 12;
    internal MapParent home;
    internal Faction rebels;
    private int firstLiveTick = -1;
    private int verifiedHours;
    private bool completedTrial;

    private LastAutumnCampaign Campaign => Current.Game?.GetComponent<LastAutumnCampaign>();
    private bool Open => quest?.State == QuestState.Ongoing && Campaign?.CanKeepAssembly(home?.Map, rebels) == true;
    private bool Hostile => rebels?.HostileTo(Faction.OfPlayer) == true;

    public override IEnumerable<Faction> InvolvedFactions
    {
        get { if (rebels != null) yield return rebels; }
    }

    public override string DescriptionPart =>
        !Open ? null :
        Hostile ? "LastAutumn_AssemblySuspended".Translate().RawText :
        completedTrial ? "LastAutumn_AssemblyReady".Translate().RawText :
        "LastAutumn_AssemblyProgress".Translate(verifiedHours, RequiredHours).RawText;

    public bool CanSubmit => Open && !Hostile && completedTrial;
    public string SubmitButtonLabel => "LastAutumn_AssemblyRatify".Translate();

    public override void QuestPartTick()
    {
        if (quest?.State != QuestState.Ongoing || Find.TickManager.TicksGame % 250 != 0)
            return;
        if (!Open)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
            return;
        }
        // The completed roll call is part of the record. Before it is certified,
        // hours under a hostile organizer do not count as public acknowledgment.
        if (completedTrial)
            return;
        if (Hostile || !HasLivePair(home.Map))
        {
            verifiedHours = 0;
            firstLiveTick = -1;
            return;
        }
        int now = Find.TickManager.TicksGame;
        if (firstLiveTick < 0) firstLiveTick = now;
        verifiedHours = (now - firstLiveTick) / GenDate.TicksPerHour;
        if (verifiedHours < RequiredHours)
            return;
        completedTrial = true;
        Find.LetterStack.ReceiveLetter("LastAutumn_AssemblyVoting".Translate(), "LastAutumn_AssemblyVotingText".Translate(),
            LetterDefOf.NeutralEvent, new LookTargets(Campaign.Tower));
    }

    internal static bool HasLivePair(Map map) => FindLiveRelayForPair(map) != null;

    private static Building FindLiveRelayForPair(Map map)
    {
        var def = DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_AssemblyRelay");
        if (map == null || def == null)
            return null;
        List<Building> buildings = map.listerBuildings.AllBuildingsColonistOfDef(def);
        for (int i = 0; i < buildings.Count; i++)
        {
            if (!IsLive(buildings[i])) continue;
            for (int j = i + 1; j < buildings.Count; j++)
                if (IsLive(buildings[j]) &&
                    buildings[i].Position.DistanceToSquared(buildings[j].Position) >= MinimumSpacing * MinimumSpacing)
                    return buildings[j];
        }
        return null;
    }

    private static bool IsLive(Building building) =>
        building.Spawned && building.GetComp<CompPowerTrader>()?.PowerOn == true &&
        building.GetComp<CompBreakdownable>()?.BrokenDown != true &&
        !building.Position.Roofed(building.Map);

    public void Submit(Map map)
    {
        if (!CanSubmit)
            return;
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("LastAutumn_AssemblyConfirm".Translate(), () => TryRatify()));
    }

    internal bool TryRatify()
    {
        if (!CanSubmit)
            return false;
        Building relay = FindLiveRelayForPair(home.Map);
        if (relay == null)
        {
            Messages.Message("LastAutumn_AssemblyOffline".Translate(), MessageTypeDefOf.RejectInput);
            return false;
        }
        Campaign.RatifyAssembly();
        Campaign.QueueEndingFilm(relay.Position);
        Faction.OfPlayer.TryAffectGoodwillWith(rebels, 20, reason: HistoryEventDefOf.QuestGoodwillReward);
        quest.End(QuestEndOutcome.Success, sendLetter: false);
        Find.LetterStack.ReceiveLetter("LastAutumn_AssemblyEnding".Translate(),
            "LastAutumn_AssemblyEndingText".Translate(), LetterDefOf.PositiveEvent, new LookTargets(Campaign.Tower));
        return true;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_References.Look(ref rebels, "rebels");
        Scribe_Values.Look(ref firstLiveTick, "firstLiveTick", -1);
        Scribe_Values.Look(ref verifiedHours, "verifiedHours");
        Scribe_Values.Look(ref completedTrial, "completedTrial");
    }
}
