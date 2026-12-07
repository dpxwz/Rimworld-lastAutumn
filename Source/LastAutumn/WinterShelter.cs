using System.Collections.Generic;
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
    private int roofedBeds;

    public override string DescriptionPart
    {
        get
        {
            if (quest.State != QuestState.Ongoing)
                return null;
            if (!sawStorm)
            {
                (int covered, int warm) = AuditRooms(home?.Map);
                return "LastAutumn_WinterShelterPreparation".Translate(covered, warm, RequiredBeds,
                    MinimumTemperature).RawText;
            }
            return "LastAutumn_WinterShelterProgress".Translate(beds, RequiredBeds, hours, RequiredHours).RawText +
                "\n" + "LastAutumn_WinterShelterSample".Translate(roofedBeds, MinimumTemperature).RawText;
        }
    }

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            Map map = home?.Map;
            if (map == null || quest.State != QuestState.Ongoing)
                yield break;

            // One map marker per room, including cool rooms that still need heat.
            var rooms = new HashSet<Room>();
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building is not Building_Bed bed || ShelteredRoom(bed, map) is not { } room || !rooms.Add(room))
                    continue;
                yield return bed;
                if (rooms.Count == 6)
                    yield break;
            }
            if (rooms.Count == 0 && Current.Game?.GetComponent<LastAutumnCampaign>()?.Tower is { Spawned: true } tower &&
                tower.Map == map)
                yield return tower;
        }
    }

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
        (roofedBeds, beds) = AuditRooms(map);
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

    internal static int CountWarmBeds(Map map) => AuditRooms(map).warm;

    private static (int covered, int warm) AuditRooms(Map map)
    {
        int covered = 0;
        int warm = 0;
        if (map == null)
            return (covered, warm);

        foreach (Building building in map.listerBuildings.allBuildingsColonist)
        {
            if (building is not Building_Bed bed || ShelteredRoom(bed, map) is not { } room)
                continue;
            covered += bed.SleepingSlotsCount;
            if (room.Temperature >= MinimumTemperature)
                warm += bed.SleepingSlotsCount;
        }
        return (covered, warm);
    }

    private static Room ShelteredRoom(Building_Bed bed, Map map)
    {
        if (!bed.def.building.bed_humanlike || bed.ForPrisoners)
            return null;

        Room room = bed.Position.GetRoom(map);
        if (room == null || room.UsesOutdoorTemperature)
            return null;

        // Large rooms may keep an indoor temperature with a few missing roofs.
        // Every tile of the bed itself still has to provide shelter from the storm.
        foreach (IntVec3 cell in bed.OccupiedRect())
            if (!cell.Roofed(map) || cell.GetRoom(map) != room)
                return null;
        return room;
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref beds, "beds");
        Scribe_Values.Look(ref hours, "hours");
        Scribe_Values.Look(ref lastSampleQualified, "lastSampleQualified");
        Scribe_Values.Look(ref sawStorm, "sawStorm");
        Scribe_Values.Look(ref roofedBeds, "roofedBeds", -1);
        if (Scribe.mode == LoadSaveMode.PostLoadInit && roofedBeds < 0)
            roofedBeds = beds;
    }
}
