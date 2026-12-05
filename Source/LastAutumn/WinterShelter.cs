using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool winterShelterIssued;

    internal WhiteoutFinaleStage WinterShelterStormStage => finaleStage;

    private void TryIssueWinterShelterQuest()
    {
        if (winterShelterIssued || finaleStage is not (WhiteoutFinaleStage.Preparing or WhiteoutFinaleStage.Active) ||
            currentChapter != LastAutumnDefs.LastAutumn_Chapter5 || Find.TickManager.TicksGame % GenDate.TicksPerHour != 0 ||
            tower?.Spawned != true || !tower.Map.IsPlayerHome)
            return;

        QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_WinterShelter");
        var slate = new Slate();
        slate.Set("map", tower.Map);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(tower.Map));
        if (def == null || !def.CanRun(slate, tower.Map))
            return;
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
        if (quest?.GetFirstPartOfType<QuestPart_WinterShelter>() == null)
            return;
        winterShelterIssued = true;
        QuestUtility.SendLetterQuestAvailable(quest);
    }
}

public sealed class QuestNode_WinterShelter : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<Map>("map") is { IsPlayerHome: true };

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_WinterShelterName".Translate().RawText);
        slate.Set("resolvedQuestDescription", "LastAutumn_WinterShelterDescription".Translate(
            QuestPart_WinterShelter.RequiredBeds, QuestPart_WinterShelter.MinimumTemperature,
            QuestPart_WinterShelter.RequiredHours).RawText);
        var part = QuestGen.quest.AddPart<QuestPart_WinterShelter>();
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
        part.home = slate.Get<Map>("map").Parent;
    }
}

public sealed class QuestPart_WinterShelter : QuestPartActivable
{
    internal const int RequiredBeds = 6;
    internal const int MinimumTemperature = 12;
    internal const int RequiredHours = 24;

    internal MapParent home;
    private int beds;
    private int hours;
    private bool lastSampleQualified;
    private bool sawStorm;

    public override string DescriptionPart =>
        quest.State != QuestState.Ongoing ? null :
        !sawStorm ? "LastAutumn_WinterShelterWaiting".Translate().RawText :
        "LastAutumn_WinterShelterProgress".Translate(beds, RequiredBeds, hours, RequiredHours).RawText;

    public override void QuestPartTick()
    {
        if (quest.State != QuestState.Ongoing || Find.TickManager.TicksGame % GenDate.TicksPerHour != 0)
            return;
        var campaign = Current.Game?.GetComponent<LastAutumnCampaign>();
        if (campaign == null)
            return;
        Map map = home?.Map;
        if (map == null || !map.IsPlayerHome ||
            campaign.WinterShelterStormStage is WhiteoutFinaleStage.SiteLost or WhiteoutFinaleStage.Survived)
        {
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
            return;
        }
        if (campaign.WinterShelterStormStage != WhiteoutFinaleStage.Active)
            return;

        sawStorm = true;
        beds = CountWarmBeds(map);
        if (beds < RequiredBeds)
        {
            lastSampleQualified = false;
            hours = 0;
            return;
        }
        if (lastSampleQualified)
            hours++;
        lastSampleQualified = true;
        if (hours < RequiredHours)
            return;

        // The dispatcher can confirm a shelter even if storms elsewhere still block transit.
        Find.LetterStack.ReceiveLetter("LastAutumn_WinterShelterConfirmed".Translate(),
            "LastAutumn_WinterShelterConfirmedText".Translate(), LetterDefOf.PositiveEvent,
            new LookTargets(campaign.Tower));
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    internal static int CountWarmBeds(Map map)
    {
        int count = 0;
        foreach (Building building in map.listerBuildings.allBuildingsColonist)
        {
            if (building is not Building_Bed bed || !bed.def.building.bed_humanlike || bed.ForPrisoners)
                continue;
            Room room = bed.Position.GetRoom(map);
            if (room == null || room.UsesOutdoorTemperature || room.Temperature < MinimumTemperature)
                continue;
            count += bed.SleepingSlotsCount;
        }
        return count;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref beds, "beds");
        Scribe_Values.Look(ref hours, "hours");
        Scribe_Values.Look(ref lastSampleQualified, "lastSampleQualified");
        Scribe_Values.Look(ref sawStorm, "sawStorm");
    }
}
