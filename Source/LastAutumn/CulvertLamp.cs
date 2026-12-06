using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace LastAutumn;

public sealed partial class LastAutumnCampaign
{
    private bool culvertLampIssued;
    private IntVec3 culvertRescueCell = IntVec3.Invalid;
    private MapParent culvertRescueMap;
    private int culvertRescueCount;
    private Pawn culvertWitness;

    internal void RecordCulvertRescue(MapParent map, IntVec3 cell, int saved, Pawn witness)
    {
        if (map == null || !cell.IsValid)
            return;
        culvertRescueMap = map;
        culvertRescueCell = cell;
        culvertRescueCount = saved;
        culvertWitness = witness;
    }

    internal void TryIssueCulvertLamp()
    {
        if (culvertLampIssued || finaleStage != WhiteoutFinaleStage.Survived ||
            currentChapter != LastAutumnDefs.LastAutumn_Chapter5 || tower?.Spawned != true ||
            !tower.Map.IsPlayerHome || Find.TickManager.TicksGame % GenDate.TicksPerHour != 0)
            return;

        Map map = tower.Map;
        foreach (Quest quest in Find.QuestManager.QuestsListForReading)
        {
            var rescue = quest.GetFirstPartOfType<QuestPart_WhiteoutRescue>();
            if (rescue?.home != map.Parent)
                continue;
            if (quest.State == QuestState.Ongoing)
                return;
            if (culvertRescueMap == null)
                RecordCulvertRescue(rescue.home, rescue.entry, rescue.SettledCount, rescue.LivingWitness);
            break;
        }

        bool actualSite = culvertRescueMap == map.Parent && culvertRescueCell.InBounds(map);
        IntVec3 cell = actualSite ? culvertRescueCell : IntVec3.Invalid;
        if (!cell.IsValid && !RCellFinder.TryFindRandomPawnEntryCell(out cell, map, CellFinder.EdgeRoadChance_Friendly))
            return;
        var def = DefDatabase<QuestScriptDef>.GetNamedSilentFail("LastAutumn_CulvertLamp");
        var slate = new Slate();
        slate.Set("map", map);
        slate.Set("entry", cell);
        slate.Set("survivors", actualSite ? culvertRescueCount : 0);
        slate.Set("witness", actualSite ? culvertWitness : null);
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        if (def == null || !def.CanRun(slate, map))
            return;

        if (QuestUtility.GenerateQuestAndMakeAvailable(def, slate)?.GetFirstPartOfType<QuestPart_CulvertLamp>() != null)
            culvertLampIssued = true;
    }

    internal void ExposeCulvertLamp()
    {
        Scribe_Values.Look(ref culvertLampIssued, "culvertLampIssued");
        Scribe_Values.Look(ref culvertRescueCell, "culvertRescueCell", IntVec3.Invalid);
        Scribe_References.Look(ref culvertRescueMap, "culvertRescueMap");
        Scribe_Values.Look(ref culvertRescueCount, "culvertRescueCount");
        Scribe_References.Look(ref culvertWitness, "culvertWitness");
    }
}

public sealed class QuestNode_CulvertLamp : QuestNode
{
    protected override bool TestRunInt(Slate slate) => slate.Get<Map>("map") is { IsPlayerHome: true } &&
        slate.Get("entry", IntVec3.Invalid).IsValid && QuestPart_CulvertLamp.LampDef != null;

    protected override void RunInt()
    {
        Slate slate = QuestGen.slate;
        slate.Set("resolvedQuestName", "LastAutumn_CulvertLampName".Translate().RawText);
        string opening = (slate.Get("survivors", 0) > 0 ? "LastAutumn_CulvertLampSurvivorOpening".Translate() :
            "LastAutumn_CulvertLampMemorialOpening".Translate()).RawText;
        slate.Set("resolvedQuestDescription", opening + "\n\n" + "LastAutumn_CulvertLampInstructions".Translate(
            QuestPart_CulvertLamp.Radius, QuestPart_CulvertLamp.RequiredHours).RawText);
        var part = QuestGen.quest.AddPart<QuestPart_CulvertLamp>();
        part.home = slate.Get<Map>("map").Parent;
        part.site = slate.Get("entry", IntVec3.Invalid);
        part.survivors = slate.Get("survivors", 0);
        part.witness = slate.Get<Pawn>("witness");
        part.inSignalEnable = QuestGen.quest.InitiateSignal;
    }
}

public sealed class QuestPart_CulvertLamp : QuestPartActivable
{
    internal const int Radius = 14;
    internal const int RequiredHours = 3;
    internal static ThingDef LampDef => DefDatabase<ThingDef>.GetNamedSilentFail("LastAutumn_CulvertSignalLamp");
    internal MapParent home;
    internal IntVec3 site;
    internal int survivors;
    internal Pawn witness;
    private Building keptLamp;
    private int startedAt = -1;
    private int watchedHours;

    public override string DescriptionPart => quest.State == QuestState.Ongoing ?
        "LastAutumn_CulvertLampProgress".Translate(watchedHours, RequiredHours).RawText : null;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (signal.tag != inSignalEnable || quest.State != QuestState.Ongoing || home?.Map is not Map map)
            return;
        Find.LetterStack.ReceiveLetter("LastAutumn_CulvertLampName".Translate(), quest.description,
            LetterDefOf.NeutralEvent, new LookTargets(site, map));
    }

    public override void QuestPartTick()
    {
        if (quest.State != QuestState.Ongoing || Find.TickManager.TicksGame % 250 != 0)
            return;
        Map map = home?.Map;
        if (map == null || !map.IsPlayerHome)
        {
            quest.End(QuestEndOutcome.Fail);
            return;
        }

        if (!Qualifies(keptLamp, map))
        {
            keptLamp = null;
            startedAt = -1;
            watchedHours = 0;
            foreach (Thing thing in map.listerThings.ThingsOfDef(LampDef))
            {
                if (thing is not Building candidate || !Qualifies(candidate, map))
                    continue;
                keptLamp = candidate;
                startedAt = Find.TickManager.TicksGame;
                break;
            }
        }
        if (keptLamp == null)
            return;

        watchedHours = (Find.TickManager.TicksGame - startedAt) / GenDate.TicksPerHour;
        if (watchedHours < RequiredHours)
            return;

        Pawn speaker = witness != null && !witness.Dead && witness.MapHeld == map && witness.Faction == Faction.OfPlayer
            ? witness : null;
        TaggedString text = speaker != null ?
            (survivors > 1 ? "LastAutumn_CulvertLampFull".Translate(speaker.LabelShortCap) :
                "LastAutumn_CulvertLampPartial".Translate(speaker.LabelShortCap)) :
            "LastAutumn_CulvertLampMemorial".Translate();
        ThoughtDef memory = DefDatabase<ThoughtDef>.GetNamedSilentFail("LastAutumn_CulvertLightKept");
        if (memory != null)
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
                pawn.needs?.mood?.thoughts.memories.TryGainMemory(memory);

        Find.LetterStack.ReceiveLetter("LastAutumn_CulvertLampName".Translate(), text,
            LetterDefOf.PositiveEvent, new LookTargets(keptLamp));
        quest.End(QuestEndOutcome.Success, sendLetter: false);
    }

    private bool Qualifies(Building lamp, Map map) =>
        lamp?.Spawned == true && lamp.Map == map && lamp.Faction == Faction.OfPlayer &&
        !lamp.Position.Roofed(map) && (lamp.Position - site).LengthHorizontalSquared <= Radius * Radius &&
        lamp.GetComp<CompRefuelable>()?.HasFuel == true && lamp.GetComp<CompFlickable>()?.SwitchIsOn == true;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_References.Look(ref home, "home");
        Scribe_Values.Look(ref site, "site");
        Scribe_Values.Look(ref survivors, "survivors");
        Scribe_References.Look(ref witness, "witness");
        Scribe_References.Look(ref keptLamp, "keptLamp");
        Scribe_Values.Look(ref startedAt, "startedAt", -1);
        Scribe_Values.Look(ref watchedHours, "watchedHours");
    }
}
